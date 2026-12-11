using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using ManagedShell;
using ManagedShell.AppBar;
using ManagedShell.Common.Enums;
using ManagedShell.WindowsTray;
using Microsoft.Win32;
using static JaydensTaskbar.Native;

namespace JaydensTaskbar
{
    /// <summary>Starts everything, and turns the glass taskbar on and off (Ctrl+Alt+T).</summary>
    public partial class App : Application
    {
        public static bool ScreenshotMode;
        public static Settings Settings { get; private set; }
        public static App Instance => (App)Current;

        public ShellManager Shell { get; private set; }
        public NotificationArea Tray { get; private set; } // only while the taskbar is on
        public Music Music { get; private set; }

        ExplorerHelper explorer;
        BarWindow bar;
        SettingsWindow settingsWindow;
        HwndSource messages;
        bool on, quitting;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            Settings = JaydensTaskbar.Settings.Load();
            Log.Info("Starting" + (ScreenshotMode ? " in screenshot mode" : ""));
            DispatcherUnhandledException += (_, a) => { Log.Error("UI error", a.Exception); a.Handled = true; };
            AppDomain.CurrentDomain.UnhandledException += (_, a) =>
            {
                Log.Error("Fatal error", a.ExceptionObject as Exception);
                WindowsTaskbar.Restore(Settings, force: false);
            };
            TaskScheduler.UnobservedTaskException += (_, a) => { Log.Error("Background task failed", a.Exception); a.SetObserved(); };
            SessionEnding += (_, _) => Cleanup();

            WindowsTaskbar.Restore(Settings, force: false); // the last run crashed: put Windows back first
            Guard.Start();
            ApplyStartup();
            Theme.Init();
            // our tooltips must not end up inside the glass's screen copy
            EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(TooltipOpened));

            var cfg = ShellManager.DefaultShellConfig;
            cfg.EnableTrayService = false; // the tray is started and stopped with the taskbar
            cfg.TaskIconSize = IconSize.Large;
            Shell = new ShellManager(cfg);

            Music = new Music();
            Music.Start();
            bar = new BarWindow();
            messages = Messaging.Create(WndProc);
            if (!RegisterHotKey(messages.Handle, 1, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, 'T'))
                Log.Info("Ctrl+Alt+T is already used by another app");
            JaydensTaskbar.Settings.Changed += ApplyStartup;
            if (Settings.Enabled) TurnOn();
        }

        static void TooltipOpened(object sender, RoutedEventArgs e)
        {
            if (PresentationSource.FromVisual((Visual)sender) is HwndSource src) SetWindowDisplayAffinity(src.Handle, WDA_EXCLUDEFROMCAPTURE);
        }

        static void ApplyStartup()
        {
            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
                if (Settings.StartWithWindows) run?.SetValue("JaydensTaskbar", $"\"{Environment.ProcessPath}\"");
                else run?.DeleteValue("JaydensTaskbar", false);
            }
            catch (Exception e) { Log.Error("Could not change the startup setting", e); }
        }

        IntPtr WndProc(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            switch (msg)
            {
                case WM_HOTKEY when w == (IntPtr)1: Toggle(); handled = true; break;
                case Messaging.Quit: Quit(); handled = true; break;
                case Messaging.OpenSettings: OpenSettings(); handled = true; break;
            }
            return IntPtr.Zero;
        }

        public void Toggle()
        {
            if (bar.Busy) return;
            if (on) TurnOff();
            else TurnOn();
        }

        void TurnOn()
        {
            if (on) return;
            on = true;
            try
            {
                Tray = new NotificationArea(NotificationArea.DEFAULT_PINNED, new TrayService(), new ExplorerTrayService());
                Tray.Initialize(); // apps now send their tray icons to us
            }
            catch (Exception e) { Log.Error("Tray failed to start", e); }
            explorer = new ExplorerHelper(Tray);
            if (!Settings.TaskbarHiddenByUs) Settings.OriginalTaskbarState = WindowsTaskbar.GetState();
            Settings.TaskbarHiddenByUs = true;
            Settings.Enabled = true;
            Settings.Save();
            explorer.HideExplorerTaskbar = true;
            bar.Appear();
            Log.Info("Taskbar on");
            if (!Settings.Welcomed)
            {
                // tell the user what changed on their system, once
                Settings.Welcomed = true;
                Settings.Save();
                new HintToast("Jayden's Taskbar has replaced the Windows taskbar" + (Settings.StartWithWindows ? " and will start with Windows" : "") +
                    ". Ctrl+Alt+T switches back. Change this with the gear on the right.").ShowHint(BarWindow.PillTopFromBottom + 6, 9);
            }
        }

        void TurnOff()
        {
            if (!on) return;
            on = false;
            Popups.CloseAll();
            Settings.Enabled = false;
            Settings.Save();
            bar.Disappear(() =>
            {
                RestoreWindows();
                new HintToast("Taskbar off. Press Ctrl+Alt+T to bring it back.").ShowHint();
                Log.Info("Taskbar off");
            });
        }

        void RestoreWindows()
        {
            if (explorer != null) explorer.HideExplorerTaskbar = false;
            Tray?.Dispose(); // apps move their tray icons back to Windows
            Tray = null;
            explorer = null;
            Settings.TaskbarHiddenByUs = false;
            Settings.Save();
        }

        public void OpenSettings()
        {
            Popups.CloseAll();
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow();
                settingsWindow.Closed += (_, _) => settingsWindow = null;
                settingsWindow.ShowCentered();
            }
            settingsWindow.Activate();
        }

        public void Restart()
        {
            Log.Info("Restarting");
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath, "--wait") { UseShellExecute = false })?.Dispose(); }
            catch (Exception e) { Log.Error("Restart failed", e); return; }
            Quit();
        }

        public void Quit()
        {
            if (quitting) return;
            quitting = true;
            Log.Info("Quitting");
            Cleanup();
            Shutdown();
        }

        void Cleanup()
        {
            try
            {
                Popups.CloseAll();
                if (on) RestoreWindows();
                on = false;
                if (messages != null) UnregisterHotKey(messages.Handle, 1);
                Shell?.Dispose();
                Music?.Dispose();
            }
            catch (Exception e)
            {
                Log.Error("Cleanup failed", e);
                WindowsTaskbar.Restore(Settings, force: true);
            }
        }
    }
}
