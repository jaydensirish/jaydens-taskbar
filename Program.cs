using System;
using System.Threading;

namespace JaydensTaskbar
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length >= 2 && args[0] == "--guard") return Guard.Run(args[1]);
            if (args.Length >= 1 && args[0] == "--quit") { Messaging.Post(Messaging.Quit); return 0; }
            if (args.Length >= 1 && args[0] == "--selftest") return SelfTest.Run();
            if (args.Length >= 1 && (args[0] == "--restore" || args[0] == "--uninstall"))
            {
                // panic button: stop the running taskbar, then put Windows' taskbar back no matter what
                if (Messaging.Post(Messaging.Quit))
                    for (int i = 0; i < 50 && Messaging.IsRunning(); i++) Thread.Sleep(100);
                WindowsTaskbar.Restore(Settings.Load(), force: true);
                // uninstall also removes the startup entry; after that the folder can simply be deleted
                if (args[0] == "--uninstall")
                    using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                        run?.DeleteValue("JaydensTaskbar", false);
                return 0;
            }

            using var mutex = new Mutex(true, Guard.MutexName, out bool first);
            if (!first)
            {
                // A second start opens settings in the running taskbar, unless it is our own restart.
                if (Array.IndexOf(args, "--wait") < 0) { Messaging.Post(Messaging.OpenSettings); return 0; }
                try { if (!mutex.WaitOne(TimeSpan.FromSeconds(15))) return 0; }
                catch (AbandonedMutexException) { }
            }

            var app = new App();
            App.ScreenshotMode = Array.IndexOf(args, "--shot") >= 0;
            app.InitializeComponent();
            int code = app.Run();
            try { mutex.ReleaseMutex(); } catch (ApplicationException) { }
            return code;
        }
    }
}
