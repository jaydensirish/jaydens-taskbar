using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows.Media;
using ManagedShell.ShellFolders;
using ManagedShell.WindowsTasks;

namespace JaydensTaskbar
{
    /// <summary>One slot on the bar: a pinned app, a window, or a window of a pinned app.</summary>
    public sealed class AppItem : INotifyPropertyChanged
    {
        static readonly Dictionary<string, ShellItem> ExeIcons = new(StringComparer.OrdinalIgnoreCase);
        static readonly string[] Props = { nameof(Icon), nameof(Title), nameof(IsActive), nameof(IsFlashing), nameof(Progress), nameof(HasProgress) };
        readonly ShellItem shell;

        public PinnedApp Pin { get; }
        public ApplicationWindow Window { get; }
        public string Key { get; }

        public AppItem(PinnedApp pin, ApplicationWindow window)
        {
            Pin = pin;
            Window = window;
            Key = window != null ? "w" + window.Handle : "p" + pin.Key;
            shell = pin?.Shell;
            // unpinned windows: the exe's 48 px shell icon is sharper than the 32 px window icon
            if (shell == null && window != null && !window.IsUWP && File.Exists(window.WinFileName)
                && !ExeIcons.TryGetValue(window.WinFileName, out shell))
                ExeIcons[window.WinFileName] = shell = new ShellItem(window.WinFileName);
            if (shell != null) shell.PropertyChanged += OnChanged;
            if (window != null) window.PropertyChanged += OnChanged;
        }

        public ImageSource Icon => shell?.ExtraLargeIcon ?? Window?.Icon;
        public string Title => Window?.Title ?? Pin?.Name;
        public bool IsRunning => Window != null;
        public bool IsActive => Window?.State == ApplicationWindow.WindowState.Active;
        public bool IsFlashing => Window?.State == ApplicationWindow.WindowState.Flashing;
        // TBPF_NORMAL = 2, TBPF_ERROR = 4, TBPF_PAUSED = 8; the value is 0..65534
        public bool HasProgress => Window != null && ((int)Window.ProgressState & (2 | 4 | 8)) != 0;
        public double Progress => HasProgress ? Math.Clamp(Window.ProgressValue / 65534.0, 0, 1) : 0;

        public event PropertyChangedEventHandler PropertyChanged;

        void OnChanged(object sender, PropertyChangedEventArgs e)
        {
            foreach (var p in Props) PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
        }

        public void Detach()
        {
            if (shell != null) shell.PropertyChanged -= OnChanged;
            if (Window != null) Window.PropertyChanged -= OnChanged;
        }
    }
}
