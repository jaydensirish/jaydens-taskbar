using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using JaydensTaskbar.Glass;
using ManagedShell.WindowsTasks;
using Microsoft.Win32;
using static JaydensTaskbar.Native;

namespace JaydensTaskbar
{
    /// <summary>The floating glass pill. The window is a full-width transparent strip at the bottom of the screen.</summary>
    public partial class BarWindow : Window
    {
        const double PillH = 54, BottomGap = 10, WinH = 132, Slot = 46, Gravity = 2600;
        const double BaseCy = WinH - BottomGap - PillH / 2, DropR = PillH / 2 * 0.72;
        public const double PillTopFromBottom = BottomGap + PillH;

        enum Phase { Hidden, Falling, Live, Draining, Dropping }

        readonly ObservableCollection<AppItem> items = new();
        readonly DispatcherTimer idle = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
        readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
        readonly MonoEffect mono = new();
        readonly ImageBrush art = new() { Stretch = Stretch.UniformToFill };
        readonly TranslateTransform leftMove = new(), rightMove = new();
        List<PinnedApp> pins = new();
        double[] widths = new double[32];
        IntPtr hwnd;
        Phase phase = Phase.Hidden;
        Action drained;
        bool rendering, interactive = true, darkText, fullscreenHidden;
        TimeSpan lastTick;
        Point lastIdleCursor, lastFrameCursor;
        int ticks;

        // the pill: left and right edges, center height and half height, each on a spring
        double L, R, vL, vR, cy = BaseCy, vy, hy = PillH / 2, vhy;
        double magnify, magnifyTarget, glow, rippleT = -1, rippleX, rippleY;
        FrameworkElement hoveredSlot;

        public bool Busy => phase is Phase.Falling or Phase.Draining or Phase.Dropping;

        public BarWindow()
        {
            InitializeComponent();
            Apps.ItemsSource = items;
            ArtBox.Background = art;
            LeftGroup.RenderTransform = leftMove;
            RightGroup.RenderTransform = rightMove;
            Theme.Apply(Resources, darkText);

            var shell = App.Instance.Shell;
            var view = (CollectionView)shell.Tasks.GroupedWindows;
            ((INotifyCollectionChanged)view).CollectionChanged += (_, _) => SyncItems();
            if (view.SourceCollection is INotifyCollectionChanged source) source.CollectionChanged += (_, _) => SyncItems();
            // stay above other always-on-top windows when the active window changes
            shell.TasksService.WindowActivated += (_, _) => { if (IsVisible) SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE); };
            shell.FullScreenHelper.FullScreenApps.CollectionChanged += (_, _) => UpdateFullscreen();
            Pins.Changed += LoadPins;
            Settings.Changed += ApplySettings;
            Theme.Changed += () => { Glass.SetMaterial(Theme.Current); UpdateForeground(force: true); };
            App.Instance.Music.Changed += MusicChanged;
            App.Instance.Music.TrackChanged += SongPop;
            Glass.FrameArrived += () => UpdateForeground(force: false);
            SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(new Action(Place));
            Strip.SizeChanged += (_, _) => Kick();
            idle.Tick += Idle;
            clock.Tick += (_, _) => Tick();

            ApplySettings();
            Tick();
            LoadPins();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            SetExStyle(hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, 0);
            HwndSource.FromHwnd(hwnd).AddHook(NoActivate);
            Glass.Attach(this);
        }

        // clicks never take focus from the app you are using
        static IntPtr NoActivate(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != WM_MOUSEACTIVATE) return IntPtr.Zero;
            handled = true;
            return (IntPtr)MA_NOACTIVATE;
        }

        void Place()
        {
            Left = 0;
            Width = SystemParameters.PrimaryScreenWidth;
            Height = WinH;
            Top = SystemParameters.PrimaryScreenHeight - WinH;
        }

        void ApplySettings()
        {
            Resources["IconFx"] = App.Settings.MonoIcons ? mono : null;
            Glass.SetLive(!(App.ScreenshotMode || App.Settings.ShowInScreenshots));
            MusicChanged();
            UpdateFullscreen();
            Kick();
        }

        #region Show and hide (pour in, drain)

        public void Appear()
        {
            Place();
            if (!IsVisible) Show();
            UpdateLayout();
            double mid = Root.ActualWidth / 2;
            vL = vR = vy = vhy = 0;
            if (App.Settings.PourIn)
            {
                // a drop falls from above, lands, and spreads into the pill
                phase = Phase.Falling;
                L = mid - DropR; R = mid + DropR; hy = DropR; cy = -DropR;
            }
            else
            {
                phase = Phase.Live;
                (L, R) = Targets(0, 0);
                cy = BaseCy; hy = PillH / 2;
            }
            idle.Start();
            clock.Start();
            Kick();
        }

        public void Disappear(Action done)
        {
            drained = done;
            HideTip();
            if (phase == Phase.Hidden || !App.Settings.PourIn || !IsVisible) { Finish(); return; }
            phase = Phase.Draining; // shrink back into a drop, which then falls away
            Kick();
        }

        void Finish()
        {
            phase = Phase.Hidden;
            Rest();
            idle.Stop();
            clock.Stop();
            Hide();
            var d = drained;
            drained = null;
            d?.Invoke();
        }

        void UpdateFullscreen()
        {
            bool hide = App.Settings.HideInFullscreen && App.Instance.Shell.FullScreenHelper.FullScreenApps.Count > 0;
            if (hide == fullscreenHidden) return;
            fullscreenHidden = hide;
            Glass.Paused = hide;
            if (hide) Popups.CloseAll();
            else if (hwnd != IntPtr.Zero) SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            // fully transparent pixels let clicks through, so a faded-out bar is out of the way
            BeginAnimation(OpacityProperty, new DoubleAnimation(hide ? 0 : 1, TimeSpan.FromSeconds(hide ? 0.15 : 0.3)));
        }

        #endregion

        #region Animation loop

        void Kick()
        {
            if (rendering || phase == Phase.Hidden) return;
            rendering = true;
            lastTick = TimeSpan.Zero;
            CompositionTarget.Rendering += OnRender;
        }

        void Rest()
        {
            if (!rendering) return;
            rendering = false;
            CompositionTarget.Rendering -= OnRender;
        }

        void OnRender(object sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastTick) return;
            double dt = lastTick == TimeSpan.Zero ? 1 / 60.0 : Math.Clamp((now - lastTick).TotalSeconds, 1 / 240.0, 1 / 20.0);
            lastTick = now;
            try { Step(dt); }
            catch (Exception ex) { Log.Error("Frame failed", ex); Rest(); }
        }

        (double, double) Targets(double leftShift, double rightShift)
        {
            double w = Strip.ActualWidth, x = (Root.ActualWidth - w) / 2;
            return (x + leftShift, x + w + rightShift);
        }

        void Step(double dt)
        {
            var s = App.Settings;
            var cursor = CursorInWindow();
            bool overPill = phase == Phase.Live && cursor.X >= L - 6 && cursor.X <= R + 6 && cursor.Y >= cy - hy - 24 && cursor.Y <= Root.ActualHeight + 1;

            var (leftShift, rightShift) = Magnify(cursor, dt, overPill && s.Magnify);
            leftMove.X = leftShift;
            rightMove.X = rightShift;
            var (tl, tr) = Targets(leftShift, rightShift);
            double mid = (tl + tr) / 2, baseHy = PillH / 2;
            double k = 230, c = s.Jelly ? 15 : 2 * Math.Sqrt(k);

            switch (phase)
            {
                case Phase.Falling:
                    vy += Gravity * dt;
                    cy += vy * dt;
                    L = mid - DropR; R = mid + DropR; hy = DropR;
                    if (cy >= BaseCy)
                    {
                        cy = BaseCy; vy = 0;
                        phase = Phase.Live;
                        vL = -520; vR = 520;            // splash outwards
                        vhy = s.Jelly ? -240 : 0;       // and squash
                    }
                    break;
                case Phase.Live:
                    Spring.Step(ref L, ref vL, tl, k, c, dt);
                    Spring.Step(ref R, ref vR, tr, k, c, dt);
                    break;
                case Phase.Draining:
                    Spring.Step(ref L, ref vL, mid - DropR, k, c, dt);
                    Spring.Step(ref R, ref vR, mid + DropR, k, c, dt);
                    if (R - L < 2 * DropR + 4) { phase = Phase.Dropping; vy = -140; }
                    break;
                case Phase.Dropping:
                    vy += Gravity * dt;
                    cy += vy * dt;
                    if (cy - hy > Root.ActualHeight) { Finish(); return; }
                    break;
            }

            if (phase is Phase.Live or Phase.Draining)
            {
                // jelly: thinner while stretching fast, then a wobble back
                double stretch = s.Jelly ? Math.Clamp((vR - vL) * 0.00022, -0.08, 0.12) : 0;
                Spring.Step(ref hy, ref vhy, phase == Phase.Live ? baseHy * (1 - stretch) : DropR, 420, s.Jelly ? 14 : 41, dt);
            }

            // the buttons fade with the pill's width, so they never stick out of the glass
            double fullW = Math.Max(tr - tl, 1);
            Strip.Opacity = phase is Phase.Live or Phase.Draining ? Math.Clamp(((R - L) / fullW - 0.55) / 0.4, 0, 1) : 0;

            // shimmer: the light swings toward the mouse when it is near
            double dx = Math.Max(0, Math.Max(L - cursor.X, cursor.X - R));
            double dy = Math.Max(0, Math.Max(cy - hy - cursor.Y, cursor.Y - cy - hy));
            double near = s.Shimmer && phase == Phase.Live ? Math.Exp(-Math.Sqrt(dx * dx + dy * dy) / 160) : 0;
            var toMouse = new Vector(cursor.X - (L + R) / 2, cursor.Y - cy);
            if (toMouse.Length > 0.1) toMouse.Normalize();
            var light = new Vector(-0.35, -0.94) * (1 - near) + toMouse * near;
            if (light.Length > 0.01) light.Normalize();

            if (rippleT >= 0)
            {
                rippleT += dt / 0.65;
                if (rippleT >= 1) rippleT = -1;
            }

            // beat glow: quick to rise with the music, slow to fade
            var music = App.Instance.Music;
            double beat = s.BeatGlow && music.IsPlaying && phase == Phase.Live ? Math.Min(1, music.Peak() * 1.25) : 0;
            glow += (beat - glow) * Math.Min(1, dt * (beat > glow ? 22 : 5));
            if (MusicPill.Visibility == Visibility.Visible) SeekScale.ScaleX = music.Progress;

            Glass.CenterX = (L + R) / 2; Glass.CenterY = cy;
            Glass.HalfX = (R - L) / 2; Glass.HalfY = hy; Glass.Radius = hy;
            Glass.LightX = light.X; Glass.LightY = light.Y;
            Glass.Sheen = near; Glass.SheenX = cursor.X;
            Glass.RippleX = rippleX; Glass.RippleY = rippleY; Glass.RippleT = rippleT;
            Glass.Glow = glow * 0.9; Glass.GlowColor = Theme.Accent;
            Glass.Commit();
            Glass.SetProbe(new Rect(L, cy - hy, Math.Max(R - L, 1), Math.Max(2 * hy, 1)));
            if (hoveredSlot != null) PlaceTip();

            bool moving = Math.Abs(vL) + Math.Abs(vR) + Math.Abs(vhy) > 0.5 || Math.Abs(L - tl) + Math.Abs(R - tr) > 0.3;
            bool cursorMoved = cursor != lastFrameCursor;
            lastFrameCursor = cursor;
            bool busy = phase != Phase.Live || moving || Math.Abs(magnify - magnifyTarget) > 0.002 || rippleT >= 0
                        || glow > 0.004 || beat > 0 || (near > 0.01 && cursorMoved);
            if (!busy) Rest();
        }

        /// <summary>Dock-style magnify. Returns how far the left and right ends of the apps row moved.</summary>
        (double, double) Magnify(Point cursor, double dt, bool active)
        {
            int n = items.Count;
            double appsLeft = n > 0 ? Apps.TranslatePoint(new Point(0, 0), Root).X : 0;
            magnifyTarget = active && n > 0 && cursor.X >= appsLeft - Slot / 2 && cursor.X <= appsLeft + (n + 0.5) * Slot ? 1 : 0;
            magnify += (magnifyTarget - magnify) * Math.Min(1, dt * 10);
            if (magnifyTarget == 0 && magnify < 0.002) magnify = 0;
            if (n == 0) return (0, 0);

            if (widths.Length < n) widths = new double[n * 2];
            var (shift, grow) = Dock(cursor.X - appsLeft, n, Slot, magnify, widths);
            double left = shift;
            for (int i = 0; i < n; i++)
            {
                if (Apps.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement el)
                {
                    var (scale, move) = Transforms(el);
                    scale.ScaleX = scale.ScaleY = widths[i] / Slot;
                    move.X = left + widths[i] / 2 - (i + 0.5) * Slot;
                }
                left += widths[i];
            }
            return (shift, shift + grow);
        }

        /// <summary>
        /// Magnify math. x is the mouse position along a row of n slots. Fills widths and returns how far the row's
        /// left end moves (so the icon under the mouse stays put) and how much wider the row gets.
        /// </summary>
        public static (double shift, double grow) Dock(double x, int n, double slot, double magnify, double[] widths)
        {
            x = Math.Clamp(x, 0, n * slot);
            int under = Math.Min((int)(x / slot), n - 1);
            double total = 0, before = 0;
            for (int i = 0; i < n; i++)
            {
                double d = (x - (i + 0.5) * slot) / slot;
                widths[i] = slot * (1 + 0.5 * magnify * Math.Exp(-d * d / 2));
                total += widths[i];
                if (i < under) before += widths[i];
            }
            before += (x / slot - under) * widths[under];
            return (x - before, total - n * slot);
        }

        static (ScaleTransform, TranslateTransform) Transforms(FrameworkElement el)
        {
            if (el.RenderTransform is TransformGroup g && g.Children.Count == 2 && g.Children[0] is ScaleTransform st && g.Children[1] is TranslateTransform tt)
                return (st, tt);
            var scale = new ScaleTransform();
            var move = new TranslateTransform();
            el.RenderTransformOrigin = new Point(0.5, 1);
            el.RenderTransform = new TransformGroup { Children = { scale, move } };
            return (scale, move);
        }

        Point CursorInWindow()
        {
            GetCursorPos(out var p);
            return PresentationSource.FromVisual(this) == null ? new Point(-9999, -9999) : PointFromScreen(new Point(p.X, p.Y));
        }

        void Idle(object sender, EventArgs e)
        {
            if (phase == Phase.Hidden) return;
            var c = CursorInWindow();
            double w = Root.ActualWidth, h = Root.ActualHeight;
            // only the pill (and the show-desktop corner) takes clicks; the rest of the strip is see-through
            bool inside = !fullscreenHidden && phase == Phase.Live && (
                    (c.X >= L - 6 && c.X <= R + 6 && c.Y >= cy - hy - 26 && c.Y <= h + 1)
                    || (c.X >= w - Corner.ActualWidth - 1 && c.Y >= h - Corner.ActualHeight && c.Y <= h + 1))
                || Mouse.Captured != null;
            if (inside != interactive)
            {
                interactive = inside;
                if (inside) SetExStyle(hwnd, 0, WS_EX_TRANSPARENT);
                else SetExStyle(hwnd, WS_EX_TRANSPARENT, 0);
            }
            Popups.CloseOnOutsideClick();
            if (fullscreenHidden) return;
            if (c != lastIdleCursor)
            {
                lastIdleCursor = c;
                if (c.Y > -160) Kick();
            }
            if (App.Settings.BeatGlow && App.Instance.Music.IsPlaying) Kick();
        }

        protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseDown(e);
            if (!App.Settings.Ripple || phase != Phase.Live) return;
            var p = e.GetPosition(Root);
            if (p.X < L || p.X > R || p.Y < cy - hy) return;
            rippleX = p.X; rippleY = p.Y; rippleT = 0;
            Kick();
        }

        void UpdateForeground(bool force)
        {
            // dark or light text depending on how bright the glass looks right now
            double b = Theme.Brightness(Theme.Current, Glass.Luma);
            bool dark = darkText ? b > 0.45 : b > 0.57;
            if (dark == darkText && !force) return;
            darkText = dark;
            Theme.Apply(Resources, dark);
            mono.SetColor((Color)Resources["FgColor"]);
        }

        #endregion

        #region Apps

        void LoadPins()
        {
            pins = Pins.Load(App.Settings);
            SyncItems();
        }

        /// <summary>Pins first (each replaced by its open windows), then other windows in the order they opened.</summary>
        void SyncItems()
        {
            var source = ((CollectionView)App.Instance.Shell.Tasks.GroupedWindows).SourceCollection as IEnumerable<ApplicationWindow>;
            var windows = source?.Where(w => w.ShowInTaskbar).ToList() ?? new List<ApplicationWindow>();
            var used = new HashSet<ApplicationWindow>();
            var desired = new List<(string key, PinnedApp pin, ApplicationWindow win)>();
            foreach (var pin in pins)
            {
                var mine = windows.Where(w => !used.Contains(w) && pin.Matches(w.WinFileName)).ToList();
                if (mine.Count == 0) desired.Add(("p" + pin.Key, pin, null));
                foreach (var w in mine) { used.Add(w); desired.Add(("w" + w.Handle, pin, w)); }
            }
            foreach (var w in windows)
                if (!used.Contains(w)) desired.Add(("w" + w.Handle, null, w));

            // move existing items instead of rebuilding, so slots keep their state
            for (int i = 0; i < desired.Count; i++)
            {
                var d = desired[i];
                int at = -1;
                for (int j = i; j < items.Count; j++)
                    if (items[j].Key == d.key && items[j].Pin == d.pin) { at = j; break; }
                if (at == i) continue;
                if (at > i) items.Move(at, i);
                else items.Insert(i, new AppItem(d.pin, d.win));
            }
            while (items.Count > desired.Count)
            {
                items[^1].Detach();
                items.RemoveAt(items.Count - 1);
            }
            Kick();
        }

        static AppItem ItemOf(object sender) => (AppItem)((FrameworkElement)sender).DataContext;

        void App_MouseUp(object sender, MouseButtonEventArgs e)
        {
            var item = ItemOf(sender);
            if (e.ChangedButton == MouseButton.Left) Activate(item);
            else if (e.ChangedButton == MouseButton.Middle) Launch(item);
            else if (e.ChangedButton == MouseButton.Right) AppMenu(item, (FrameworkElement)sender);
        }

        static void Activate(AppItem item)
        {
            var w = item.Window;
            if (w == null) Launch(item);
            else if (w.State == ApplicationWindow.WindowState.Active && !w.IsMinimized) w.Minimize();
            else w.BringToFront();
        }

        static void Launch(AppItem item)
        {
            try
            {
                var w = item.Window;
                if (item.Pin != null) Start(item.Pin.File, null);
                else if (w != null && w.IsUWP && !string.IsNullOrEmpty(w.AppUserModelID)) Start("explorer.exe", @"shell:AppsFolder\" + w.AppUserModelID);
                else if (w != null && File.Exists(w.WinFileName)) Start(w.WinFileName, null);
            }
            catch (Exception ex) { Log.Error("Could not start app", ex); }
        }

        static void Start(string file, string args) =>
            Process.Start(new ProcessStartInfo(file) { Arguments = args ?? "", UseShellExecute = true })?.Dispose();

        void AppMenu(AppItem item, FrameworkElement anchor)
        {
            var w = item.Window;
            var entries = new List<(string, string, Action)> { ("", "New window", () => Launch(item)) };
            if (item.Pin != null)
                entries.Add(("", "Unpin from taskbar", () => Pins.Unpin(App.Settings, item.Pin)));
            else if (w != null && !w.IsUWP && File.Exists(w.WinFileName))
                entries.Add(("", "Pin to taskbar", () => Pins.Pin(App.Settings, w.WinFileName,
                    string.IsNullOrWhiteSpace(w.WinFileDescription) ? Path.GetFileNameWithoutExtension(w.WinFileName) : w.WinFileDescription)));
            if (w != null) entries.Add(("", "Close window", () => w.Close()));
            Popups.Show(new GlassMenu(entries), anchor);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.ChangedButton != MouseButton.Right || (e.OriginalSource as FrameworkElement)?.DataContext is AppItem) return;
            Popups.Show(new GlassMenu(new List<(string, string, Action)>
            {
                ("", "Taskbar settings", App.Instance.OpenSettings),
                ("", "Task Manager", () => SendKeys(VK_CONTROL, VK_SHIFT, VK_ESCAPE)),
                (null, null, null),
                ("", "Restart taskbar", App.Instance.Restart),
                ("", "Quit taskbar", App.Instance.Quit),
            }), null);
        }

        void App_Enter(object sender, MouseEventArgs e)
        {
            hoveredSlot = (FrameworkElement)sender;
            TipText.Text = ItemOf(sender).Title;
            PlaceTip();
            Tip.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromSeconds(0.15)) { BeginTime = TimeSpan.FromSeconds(0.25) });
        }

        void App_Leave(object sender, MouseEventArgs e) => HideTip();

        void HideTip()
        {
            hoveredSlot = null;
            Tip.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromSeconds(0.1)));
        }

        void PlaceTip()
        {
            if (hoveredSlot == null || PresentationSource.FromVisual(hoveredSlot) == null) return;
            Tip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var top = hoveredSlot.TransformToAncestor(Root).Transform(new Point(hoveredSlot.ActualWidth / 2, 0));
            double x = Math.Clamp(top.X - Tip.DesiredSize.Width / 2, 4, Math.Max(4, Root.ActualWidth - Tip.DesiredSize.Width - 4));
            Tip.Margin = new Thickness(x, Math.Max(2, top.Y - Tip.DesiredSize.Height - 6), 0, 0);
        }

        #endregion

        #region Buttons

        void Start_Click(object sender, RoutedEventArgs e) => SendKeys(VK_LWIN);
        void Search_Click(object sender, RoutedEventArgs e) => SendKeys(VK_LWIN, 0x53);   // Win+S
        void TaskView_Click(object sender, RoutedEventArgs e) => SendKeys(VK_LWIN, VK_TAB);
        void Quick_Click(object sender, RoutedEventArgs e) => SendKeys(VK_LWIN, 0x41);    // Win+A
        void Bell_Click(object sender, RoutedEventArgs e) => SendKeys(VK_LWIN, 0x4E);     // Win+N
        void Corner_Click(object sender, MouseButtonEventArgs e) => SendKeys(VK_LWIN, 0x44); // Win+D
        void Gear_Click(object sender, RoutedEventArgs e) => App.Instance.OpenSettings();
        void Tray_Click(object sender, RoutedEventArgs e) => Popups.Toggle(() => new TrayDrawer(App.Instance.Tray), TrayButton);
        void Clock_Click(object sender, RoutedEventArgs e) => Popups.Toggle(() => new CalendarPopup(), ClockButton);

        void Tick()
        {
            var now = DateTime.Now;
            TimeText.Text = now.ToString("t");
            DateText.Text = now.ToString("d");
            var (level, muted) = App.Instance.Music.Volume();
            VolGlyph.Text = muted || level < 0.01 ? "" : level < 0.34 ? "" : level < 0.67 ? "" : "";
            if (ticks++ % 15 == 0) NetGlyph.Text = HasWifi() ? "" : "";
            // a paused song hides after a while
            if ((MusicPill.Visibility == Visibility.Visible) != (App.Settings.ShowMusic && App.Instance.Music.Visible)) MusicChanged();
        }

        static bool HasWifi()
        {
            try
            {
                return NetworkInterface.GetAllNetworkInterfaces().Any(n =>
                    n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211);
            }
            catch (NetworkInformationException) { return false; }
        }

        #endregion

        #region Music

        void MusicChanged()
        {
            var m = App.Instance.Music;
            MusicPill.Visibility = App.Settings.ShowMusic && m.Visible ? Visibility.Visible : Visibility.Collapsed;
            SongTitle.Text = m.Title;
            SongArtist.Text = m.Artist;
            art.ImageSource = m.Art;
            PlayGlyph.Text = m.IsPlaying ? "" : "";
            SeekScale.ScaleX = m.Progress;
            Kick();
        }

        // song pop: the pill stretches to show the new title, then settles back (the glass jelly follows)
        void SongPop()
        {
            if (!App.Settings.ShowMusic) return;
            var grow = new DoubleAnimationUsingKeyFrames();
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(240, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.35)), new BackEase { Amplitude = 0.4, EasingMode = EasingMode.EaseOut }));
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(240, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.8))));
            grow.KeyFrames.Add(new EasingDoubleKeyFrame(140, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(3.3)), new CubicEase { EasingMode = EasingMode.EaseInOut }));
            SongText.BeginAnimation(MaxWidthProperty, grow);
            var bounce = new DoubleAnimation(1.25, 1, TimeSpan.FromSeconds(0.6)) { EasingFunction = new ElasticEase { Oscillations = 2, Springiness = 4 } };
            ArtScale.BeginAnimation(ScaleTransform.ScaleXProperty, bounce);
            ArtScale.BeginAnimation(ScaleTransform.ScaleYProperty, bounce);
            Kick();
        }

        void Music_Enter(object sender, MouseEventArgs e) => Slide(MusicControls, 90);
        void Music_Leave(object sender, MouseEventArgs e) => Slide(MusicControls, 0);

        static void Slide(FrameworkElement el, double width) =>
            el.BeginAnimation(WidthProperty, new DoubleAnimation(width, TimeSpan.FromSeconds(0.22)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        void Prev_Click(object sender, RoutedEventArgs e) => App.Instance.Music.Previous();
        void PlayPause_Click(object sender, RoutedEventArgs e) => App.Instance.Music.PlayPause();
        void Next_Click(object sender, RoutedEventArgs e) => App.Instance.Music.Next();

        void Seek_Down(object sender, MouseButtonEventArgs e)
        {
            App.Instance.Music.Seek(Math.Clamp(e.GetPosition(Seek).X / Math.Max(Seek.ActualWidth, 1), 0, 1));
            e.Handled = true;
        }

        #endregion
    }
}
