using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using static JaydensTaskbar.Native;

namespace JaydensTaskbar.Glass
{
    /// <summary>
    /// Fills its parent and draws one liquid-glass shape (a rounded box) over a live copy of the screen behind it.
    /// The owner sets the shape and light fields, then calls Commit().
    /// </summary>
    public sealed class GlassLayer : Grid
    {
        readonly GlassEffect fx = new();
        readonly Image blurImage = new() { Stretch = Stretch.Fill };
        readonly BlurEffect blur = new() { KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance };
        readonly ImageBrush sharp = new() { Stretch = Stretch.Fill };
        Backdrop backdrop;
        Window window;
        IntPtr hwnd;
        Theme.Material material;
        Int32Rect lastRect;
        bool hasBackdrop, freezeAfterFrame, live = true, excluded, paused;

        // shape, in DIPs of this layer
        public double CenterX, CenterY, HalfX, HalfY, Radius = 18;
        // light
        public double LightX = -0.35, LightY = -0.94, Sheen, SheenX;
        public Color GlowColor = Colors.White;
        public double Glow;
        public double RippleX, RippleY, RippleT = -1, RippleStrength = 1;
        public double ShapeOpacity = 1;

        /// <summary>Brightness (0..1) of the screen behind the probe area.</summary>
        public double Luma => backdrop?.Luma ?? 0.5;
        public event Action FrameArrived;

        public GlassLayer()
        {
            IsHitTestVisible = false;
            var clip = new Grid { ClipToBounds = true, Background = Brushes.Transparent };
            blurImage.Effect = blur;
            clip.Children.Add(blurImage);
            Children.Add(clip);
            fx.Sharp = sharp;
            Effect = fx;
            SetMaterial(Theme.Current);
            SizeChanged += (_, _) => { SyncRect(); Commit(); };
        }

        // never ask for space: the backdrop bitmap must not size the window
        protected override Size MeasureOverride(Size constraint)
        {
            base.MeasureOverride(constraint);
            return new Size(0, 0);
        }

        /// <summary>Start capturing. Call once the window has its handle.</summary>
        public void Attach(Window w)
        {
            window = w;
            hwnd = new WindowInteropHelper(w).Handle;
            backdrop = new Backdrop();
            backdrop.Changed += OnFrame;
            w.LocationChanged += (_, _) => SyncRect();
            w.IsVisibleChanged += (_, _) => UpdatePause();
            w.Closed += (_, _) => backdrop.Dispose();
            UpdatePause();
            SetLive(!(App.ScreenshotMode || App.Settings.ShowInScreenshots));
            SyncRect();
        }

        /// <summary>Stop capturing while there is nothing to show (also stops while the window is hidden).</summary>
        public bool Paused
        {
            get => paused;
            set { paused = value; UpdatePause(); }
        }

        void UpdatePause()
        {
            if (backdrop != null) backdrop.Paused = paused || window?.IsVisible != true;
        }

        /// <summary>
        /// Live: we are hidden from screen capture and the glass updates continuously.
        /// Not live (screenshot mode): take one clean frame, then become visible to capture and keep that frame.
        /// </summary>
        public void SetLive(bool isLive)
        {
            live = isLive;
            if (hwnd == IntPtr.Zero) return;
            excluded = SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
            if (!excluded)
            {
                Log.Info($"SetWindowDisplayAffinity failed ({Marshal.GetLastWin32Error()}); glass shows tint only");
                backdrop.Frozen = true;
                hasBackdrop = false;
                Commit();
                return;
            }
            backdrop.Frozen = false;
            freezeAfterFrame = !live;
        }

        public void SyncRect()
        {
            if (backdrop == null || ActualWidth < 1 || PresentationSource.FromVisual(this) == null) return;
            var tl = PointToScreen(new Point(0, 0));
            var dpi = VisualTreeHelper.GetDpi(this);
            var rect = new Int32Rect((int)Math.Round(tl.X), (int)Math.Round(tl.Y),
                (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
            if (rect.Equals(lastRect)) return;
            lastRect = rect;
            backdrop.SetRect(rect);
            if (!live && excluded)
            {
                // screenshot mode and we moved: hide for one clean frame again, then freeze it
                SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE);
                backdrop.Frozen = false;
                freezeAfterFrame = true;
            }
        }

        /// <summary>Area (DIPs of this layer) whose brightness Luma reports.</summary>
        public void SetProbe(Rect r)
        {
            if (backdrop == null) return;
            var dpi = VisualTreeHelper.GetDpi(this);
            backdrop.SetProbe(new Int32Rect((int)(r.X * dpi.DpiScaleX), (int)(r.Y * dpi.DpiScaleY), (int)(r.Width * dpi.DpiScaleX), (int)(r.Height * dpi.DpiScaleY)));
        }

        public void SetMaterial(Theme.Material m)
        {
            material = m;
            blur.Radius = m.Blur;
            Commit();
        }

        void OnFrame()
        {
            var bmp = backdrop.Bitmap;
            if (blurImage.Source != bmp)
            {
                blurImage.Source = bmp;
                sharp.ImageSource = bmp;
            }
            hasBackdrop = true;
            Commit();
            if (freezeAfterFrame)
            {
                freezeAfterFrame = false;
                backdrop.Frozen = true;
                // a capture may still be running: become visible to capture only after it is done, or it would copy the glass itself
                var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
                wait.Tick += (_, _) =>
                {
                    wait.Stop();
                    if (backdrop.Frozen && !live) SetWindowDisplayAffinity(hwnd, WDA_NONE);
                };
                wait.Start();
            }
            FrameArrived?.Invoke();
        }

        public void Commit()
        {
            var m = material;
            fx.Set(0, ActualWidth, ActualHeight, 1.0, Sheen);
            fx.Set(1, CenterX, CenterY, Math.Max(HalfX, 0), Math.Max(HalfY, 0));
            fx.Set(2, Radius, m.Bevel, m.Refraction, m.BlurMix);
            fx.Set(3, m.Tint.R / 255.0, m.Tint.G / 255.0, m.Tint.B / 255.0, m.TintA);
            fx.Set(4, LightX, LightY, m.Rim, SheenX);
            fx.Set(5, GlowColor.R / 255.0, GlowColor.G / 255.0, GlowColor.B / 255.0, Glow);
            fx.Set(6, RippleX, RippleY, Math.Max(RippleT, 0), RippleT >= 0 ? RippleStrength : 0);
            fx.Set(7, m.Shadow, ShapeOpacity, m.Saturation, m.Chroma);
            fx.Set(8, hasBackdrop ? 1 : 0, 0, 0, 0);
        }
    }

    static class Spring
    {
        /// <summary>Damped spring step (small sub-steps keep it stable).</summary>
        public static void Step(ref double x, ref double v, double target, double k, double c, double dt)
        {
            int n = Math.Max(1, (int)Math.Ceiling(dt * 240));
            double h = dt / n;
            for (int i = 0; i < n; i++)
            {
                v += (k * (target - x) - c * v) * h;
                x += v * h;
            }
        }
    }
}
