using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Interop;
using static JaydensTaskbar.Native;

namespace JaydensTaskbar
{
    /// <summary>Finds, reads and restores the real Windows taskbar.</summary>
    static class WindowsTaskbar
    {
        const uint ABM_GETSTATE = 4, ABM_SETSTATE = 10;
        const int ABS_ALWAYSONTOP = 2;

        /// <summary>Explorer's own Shell_TrayWnd (skips the one our tray service makes).</summary>
        public static IntPtr Find()
        {
            IntPtr h = IntPtr.Zero;
            while ((h = FindWindowEx(IntPtr.Zero, h, "Shell_TrayWnd", null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(h, out int pid);
                try
                {
                    using var p = Process.GetProcessById(pid);
                    if (p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase)) return h;
                }
                catch (ArgumentException) { }
                catch (InvalidOperationException) { }
            }
            return IntPtr.Zero;
        }

        public static int GetState()
        {
            var d = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), hWnd = Find() };
            return (int)SHAppBarMessage(ABM_GETSTATE, ref d);
        }

        /// <summary>Puts the Windows taskbar back the way it was. Used after a crash (guard, next start) and by --restore.</summary>
        public static void Restore(Settings s, bool force)
        {
            if (!force && !s.TaskbarHiddenByUs) return;
            Log.Info("Restoring the Windows taskbar");
            var d = new APPBARDATA
            {
                cbSize = Marshal.SizeOf<APPBARDATA>(),
                hWnd = Find(),
                lParam = (IntPtr)(s.OriginalTaskbarState >= 0 ? s.OriginalTaskbarState : ABS_ALWAYSONTOP),
            };
            SHAppBarMessage(ABM_SETSTATE, ref d);
            const uint show = SWP_SHOWWINDOW | SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE;
            if (d.hWnd != IntPtr.Zero) SetWindowPos(d.hWnd, IntPtr.Zero, 0, 0, 0, 0, show);
            IntPtr sec = IntPtr.Zero;
            while ((sec = FindWindowEx(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero)
                SetWindowPos(sec, IntPtr.Zero, 0, 0, 0, 0, show);
            // apps re-add their tray icons to Explorer when they hear this
            SendNotifyMessage(HWND_BROADCAST, RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
            s.TaskbarHiddenByUs = false;
            s.Save();
        }
    }

    /// <summary>A second copy of the exe that waits for the taskbar to exit and restores Windows' taskbar if it crashed.</summary>
    static class Guard
    {
        public const string MutexName = "JaydensTaskbar.Instance";

        public static void Start()
        {
            try
            {
                Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"--guard {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true })?.Dispose();
            }
            catch (Exception e) { Log.Error("Guard did not start", e); }
        }

        public static int Run(string pidText)
        {
            if (!int.TryParse(pidText, out int pid)) return 1;
            try
            {
                using var p = Process.GetProcessById(pid);
                p.WaitForExit();
            }
            catch (ArgumentException) { } // already gone
            catch (Exception e) { Log.Error("Guard wait failed", e); }

            // A restarted copy holds the mutex: it does its own recovery.
            if (Mutex.TryOpenExisting(MutexName, out var m)) { m.Dispose(); return 0; }

            var s = Settings.Load();
            if (s.TaskbarHiddenByUs)
            {
                Log.Info("Guard: the taskbar stopped without cleaning up");
                WindowsTaskbar.Restore(s, force: true);
            }
            return 0;
        }
    }

    /// <summary>Hidden message window: hotkey, and commands from --quit / a second start.</summary>
    static class Messaging
    {
        public const int Quit = 0x8001, OpenSettings = 0x8002; // WM_APP + n
        const string Title = "JaydensTaskbar.Messages";

        public static bool Post(int msg)
        {
            var h = FindWindowEx(HWND_MESSAGE, IntPtr.Zero, null, Title);
            return h != IntPtr.Zero && PostMessage(h, msg, IntPtr.Zero, IntPtr.Zero);
        }

        public static bool IsRunning() => FindWindowEx(HWND_MESSAGE, IntPtr.Zero, null, Title) != IntPtr.Zero;

        public static HwndSource Create(HwndSourceHook hook)
        {
            var src = new HwndSource(new HwndSourceParameters(Title) { ParentWindow = HWND_MESSAGE, WindowStyle = 0 });
            src.AddHook(hook);
            return src;
        }
    }
}
