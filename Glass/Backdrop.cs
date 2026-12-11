using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static JaydensTaskbar.Native;

namespace JaydensTaskbar.Glass
{
    /// <summary>
    /// Copies the screen pixels behind a rectangle into a bitmap about 30 times a second, on a background thread.
    /// Our own windows are excluded from capture (WDA_EXCLUDEFROMCAPTURE), so the copy shows what is behind them.
    /// Unchanged frames are skipped, and the rate drops while nothing changes.
    /// </summary>
    public sealed class Backdrop : IDisposable
    {
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly object gate = new();
        volatile bool running = true, frozen, paused;
        Int32Rect rect, probe;          // rect: screen pixels; probe: area inside rect used for brightness
        byte[] pending;
        int pw, ph;
        bool scheduled;
        double luma = 0.5;

        public WriteableBitmap Bitmap { get; private set; }
        public double Luma => luma;     // 0..1 brightness of the probe area
        public event Action Changed;    // a new frame is in Bitmap (UI thread)

        public Backdrop()
        {
            new Thread(Loop) { IsBackground = true, Name = "Backdrop", Priority = ThreadPriority.AboveNormal }.Start();
        }

        public void SetRect(Int32Rect r) { lock (gate) rect = r; }
        public void SetProbe(Int32Rect r) { lock (gate) probe = r; }
        public bool Frozen { get => frozen; set => frozen = value; } // keep the last frame (screenshot mode)
        public bool Paused { get => paused; set => paused = value; } // nothing to show: stop capturing
        public void Dispose() => running = false;

        unsafe void Loop()
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), dib = IntPtr.Zero, old = IntPtr.Zero;
            byte* bits = null;
            int w = 0, h = 0, still = 0;
            byte[] last = null;
            try
            {
                while (running)
                {
                    Int32Rect r, pr;
                    lock (gate) { r = rect; pr = probe; }
                    if (!frozen && !paused && r.Width > 0 && r.Height > 0)
                    {
                        if (r.Width != w || r.Height != h)
                        {
                            if (dib != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(dib); }
                            w = r.Width; h = r.Height;
                            var bmi = new BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
                            dib = CreateDIBSection(screen, ref bmi, 0, out IntPtr p, IntPtr.Zero, 0);
                            bits = (byte*)p;
                            old = SelectObject(mem, dib);
                            last = null;
                        }
                        BitBlt(mem, 0, 0, w, h, screen, r.X, r.Y, SRCCOPY | CAPTUREBLT);
                        GdiFlush();
                        var span = new ReadOnlySpan<byte>(bits, w * h * 4);
                        if (last == null || !span.SequenceEqual(last))
                        {
                            last ??= new byte[span.Length];
                            span.CopyTo(last);
                            luma = MeasureLuma(bits, w, h, pr);
                            Publish(last, w, h);
                            still = 0;
                        }
                        else still++;
                    }
                    Thread.Sleep(frozen || paused ? 100 : still > 20 ? 90 : 30);
                }
            }
            catch (Exception e) { Log.Error("Backdrop capture stopped", e); }
            finally
            {
                if (dib != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(dib); }
                DeleteDC(mem);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        static unsafe double MeasureLuma(byte* bits, int w, int h, Int32Rect pr)
        {
            int x0 = Math.Clamp(pr.X, 0, w), y0 = Math.Clamp(pr.Y, 0, h);
            int x1 = Math.Clamp(pr.X + pr.Width, 0, w), y1 = Math.Clamp(pr.Y + pr.Height, 0, h);
            if (x1 - x0 < 2 || y1 - y0 < 2) { x0 = 0; y0 = 0; x1 = w; y1 = h; }
            double sum = 0; int n = 0;
            for (int y = y0; y < y1; y += 4)
                for (int x = x0; x < x1; x += 6)
                {
                    byte* px = bits + ((long)y * w + x) * 4;
                    sum += 0.0722 * px[0] + 0.7152 * px[1] + 0.2126 * px[2];
                    n++;
                }
            return n == 0 ? 0.5 : sum / n / 255.0;
        }

        void Publish(byte[] src, int w, int h)
        {
            lock (gate)
            {
                if (pending == null || pending.Length != src.Length) pending = new byte[src.Length];
                Buffer.BlockCopy(src, 0, pending, 0, src.Length);
                pw = w; ph = h;
                if (scheduled) return;
                scheduled = true;
            }
            ui.BeginInvoke(DispatcherPriority.Render, new Action(Apply));
        }

        void Apply()
        {
            lock (gate)
            {
                scheduled = false;
                if (pending == null) return;
                if (Bitmap == null || Bitmap.PixelWidth != pw || Bitmap.PixelHeight != ph)
                    Bitmap = new WriteableBitmap(pw, ph, 96, 96, PixelFormats.Bgr32, null);
                Bitmap.WritePixels(new Int32Rect(0, 0, pw, ph), pending, pw * 4, 0);
            }
            Changed?.Invoke();
        }
    }
}
