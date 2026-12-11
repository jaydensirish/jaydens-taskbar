using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using JaydensTaskbar.Glass;
using ManagedShell.Common.Helpers;
using ManagedShell.WindowsTray;
using static JaydensTaskbar.Native;

namespace JaydensTaskbar
{
    /// <summary>A borderless window made of the same live glass as the bar. Opens with a springy grow, closes with a quick shrink.</summary>
    public class GlassPopup : Window
    {
        protected const double Edge = 18; // room around the glass for its shadow
        protected readonly GlassLayer Glass = new();
        protected readonly Border Body = new() { Margin = new Thickness(Edge) };
        readonly ScaleTransform zoom = new(0.65, 0.65);
        readonly bool activatable;
        double t, v, target = 1;
        bool animating, closing;
        TimeSpan last;

        public FrameworkElement Anchor { get; private set; }

        public GlassPopup(bool activatable = false)
        {
            this.activatable = activatable;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = activatable;
            Topmost = !activatable;
            ShowActivated = activatable;
            SizeToContent = SizeToContent.WidthAndHeight;
            SetResourceReference(FontFamilyProperty, "TextFont");
            SetResourceReference(ForegroundProperty, "Fg");
            FontSize = 12.5;
            Body.RenderTransform = zoom;
            Body.RenderTransformOrigin = new Point(0.5, 1);
            Body.Opacity = 0;
            var root = new Grid();
            root.Children.Add(Glass);
            root.Children.Add(Body);
            Content = root;
            Glass.ShapeOpacity = 0;
            Glass.SetMaterial(Theme.Popup);
            Theme.Changed += OnTheme;
            Closed += (_, _) => { Theme.Changed -= OnTheme; StopAnim(); };
            SizeChanged += (_, _) => Shape();
        }

        void OnTheme() => Glass.SetMaterial(Theme.Popup);

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var hwnd = new WindowInteropHelper(this).Handle;
            if (!activatable)
            {
                SetExStyle(hwnd, WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE, 0);
                HwndSource.FromHwnd(hwnd).AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                {
                    if (msg != WM_MOUSEACTIVATE) return IntPtr.Zero;
                    handled = true;
                    return (IntPtr)MA_NOACTIVATE;
                });
            }
            Glass.Attach(this);
        }

        /// <summary>Show just above the bar, centered on the anchor (or by the mouse when there is none).</summary>
        public void ShowAbove(FrameworkElement anchor)
        {
            Anchor = anchor;
            ShowAt(size =>
            {
                double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
                double scale = GetSystemMetrics(0) / sw; // screen pixels per DIP
                double x;
                if (anchor != null && PresentationSource.FromVisual(anchor) != null)
                    x = anchor.PointToScreen(new Point(anchor.ActualWidth / 2, 0)).X / scale - size.Width / 2;
                else
                {
                    GetCursorPos(out var p);
                    x = p.X / scale - Edge - 12;
                }
                return new Point(Math.Clamp(x, 6 - Edge, sw - size.Width + Edge - 6), sh - BarWindow.PillTopFromBottom - 10 - size.Height + Edge);
            });
        }

        public void ShowCentered() => ShowAt(size => new Point(
            (SystemParameters.PrimaryScreenWidth - size.Width) / 2,
            (SystemParameters.PrimaryScreenHeight - size.Height) / 2 - 30));

        /// <summary>Measure first, so the window (and its first screen capture) starts in the right place.</summary>
        protected void ShowAt(Func<Size, Point> place)
        {
            var root = (FrameworkElement)Content;
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var p = place(root.DesiredSize);
            Left = p.X;
            Top = p.Y;
            Show();
            Open();
        }

        protected void Open()
        {
            t = 0; v = 0; target = 1;
            StartAnim();
        }

        public void Dismiss()
        {
            if (closing) return;
            closing = true;
            target = 0;
            StartAnim();
        }

        void StartAnim()
        {
            if (animating) return;
            animating = true;
            last = TimeSpan.Zero;
            CompositionTarget.Rendering += Animate;
        }

        void StopAnim()
        {
            if (!animating) return;
            animating = false;
            CompositionTarget.Rendering -= Animate;
        }

        void Animate(object sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == last) return;
            double dt = last == TimeSpan.Zero ? 1 / 60.0 : Math.Clamp((now - last).TotalSeconds, 1 / 240.0, 1 / 20.0);
            last = now;
            Spring.Step(ref t, ref v, target, closing ? 500 : 300, closing ? 45 : 19, dt);
            if (closing && t < 0.04) { StopAnim(); Close(); return; }
            Shape();
            if (!closing && Math.Abs(t - 1) < 0.0005 && Math.Abs(v) < 0.01) { t = 1; Shape(); StopAnim(); }
        }

        void Shape()
        {
            double s = 0.65 + 0.35 * Math.Max(t, 0);
            double w = Math.Max(ActualWidth - 2 * Edge, 0), h = Math.Max(ActualHeight - 2 * Edge, 0);
            zoom.ScaleX = zoom.ScaleY = s;
            Body.Opacity = Math.Clamp(t * 1.4 - 0.2, 0, 1);
            Glass.HalfX = w / 2 * s;
            Glass.HalfY = h / 2 * s;
            Glass.CenterX = ActualWidth / 2;
            Glass.CenterY = Edge + h - h / 2 * s;
            Glass.Radius = Math.Min(18, Glass.HalfY);
            Glass.ShapeOpacity = Math.Clamp(t * 1.6, 0, 1);
            Glass.Commit();
        }

        protected TextBlock Glyph(string glyph, double size = 14)
        {
            var tb = new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            tb.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
            return tb;
        }

        protected Button IconButton(string glyph, double size, Action click)
        {
            var b = new Button { Style = (Style)FindResource("BarButton"), MinWidth = 30, Height = 30, Content = Glyph(glyph, size) };
            b.Click += (_, _) => click();
            return b;
        }
    }

    /// <summary>One bar popup at a time. Closes when you click somewhere else.</summary>
    static class Popups
    {
        static GlassPopup current;

        public static void Show(GlassPopup p, FrameworkElement anchor)
        {
            CloseAll();
            current = p;
            p.Closed += (_, _) => { if (current == p) current = null; };
            p.ShowAbove(anchor);
        }

        public static void Toggle<T>(Func<T> make, FrameworkElement anchor) where T : GlassPopup
        {
            if (current is T) CloseAll();
            else Show(make(), anchor);
        }

        public static void CloseAll()
        {
            var c = current;
            current = null;
            c?.Dismiss();
        }

        public static void CloseOnOutsideClick()
        {
            if (current == null || !MouseButtonDown()) return;
            GetCursorPos(out var p);
            var pt = new Point(p.X, p.Y);
            if (!Hit(current, pt) && !Hit(current.Anchor, pt)) CloseAll();
        }

        static bool Hit(FrameworkElement el, Point screen)
        {
            if (el == null || PresentationSource.FromVisual(el) == null) return false;
            var local = el.PointFromScreen(screen);
            return local.X >= 0 && local.Y >= 0 && local.X < el.ActualWidth && local.Y < el.ActualHeight;
        }
    }

    /// <summary>Simple glass right-click menu. An entry with null text is a separator.</summary>
    sealed class GlassMenu : GlassPopup
    {
        public GlassMenu(IEnumerable<(string glyph, string text, Action act)> entries)
        {
            var list = new StackPanel { Margin = new Thickness(5), MinWidth = 200 };
            foreach (var (glyph, text, act) in entries)
            {
                if (text == null)
                {
                    var sep = new Border { Height = 1, Margin = new Thickness(8, 4, 8, 4) };
                    sep.SetResourceReference(Border.BackgroundProperty, "Track");
                    list.Children.Add(sep);
                    continue;
                }
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                var glyphBlock = Glyph(glyph);
                glyphBlock.Width = 26;
                glyphBlock.TextAlignment = TextAlignment.Left;
                line.Children.Add(glyphBlock);
                line.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
                var row = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 8, 14, 8), Background = Brushes.Transparent, Child = line };
                row.MouseEnter += (_, _) => row.SetResourceReference(Border.BackgroundProperty, "Hover");
                row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
                row.MouseLeftButtonUp += (_, _) => { Dismiss(); act(); };
                list.Children.Add(row);
            }
            Body.Child = list;
        }
    }

    /// <summary>Pop-out drawer with the tray icons.</summary>
    sealed class TrayDrawer : GlassPopup
    {
        // these live in Windows' quick settings, which the bar's network/volume button opens
        static readonly Guid[] InQuickSettings = { new(NotificationArea.NETWORK_GUID), new(NotificationArea.VOLUME_GUID), new(NotificationArea.POWER_GUID) };
        readonly NotificationArea area;
        readonly WrapPanel panel = new() { Margin = new Thickness(6), MaxWidth = 5 * 40 };

        public TrayDrawer(NotificationArea area)
        {
            this.area = area;
            Body.Child = panel;
            Build();
            if (area?.TrayIcons != null)
            {
                area.TrayIcons.CollectionChanged += OnIcons;
                Closed += (_, _) => area.TrayIcons.CollectionChanged -= OnIcons;
            }
        }

        void OnIcons(object sender, NotifyCollectionChangedEventArgs e) => Dispatcher.BeginInvoke(new Action(Build));

        void Build()
        {
            panel.Children.Clear();
            if (area?.AllIcons != null)
                foreach (NotifyIcon icon in area.AllIcons)
                    if (Array.IndexOf(InQuickSettings, icon.GUID) < 0) panel.Children.Add(Make(icon));
            if (panel.Children.Count == 0)
                panel.Children.Add(new TextBlock { Text = "No tray icons", Margin = new Thickness(10, 8, 10, 8), Opacity = 0.7 });
        }

        FrameworkElement Make(NotifyIcon icon)
        {
            var img = new Image { Width = 18, Height = 18 };
            img.SetBinding(Image.SourceProperty, new Binding(nameof(NotifyIcon.Icon)) { Source = icon });
            var cell = new Border
            {
                Width = 38, Height = 38, CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Child = img,
                ToolTip = string.IsNullOrEmpty(icon.Title) ? null : icon.Title,
            };
            // forward the mouse to the app that owns the icon, like the real tray does
            uint Mouse() => MouseHelper.GetCursorPositionParam();
            cell.MouseEnter += (_, _) => { cell.SetResourceReference(Border.BackgroundProperty, "Hover"); icon.IconMouseEnter(Mouse()); };
            cell.MouseLeave += (_, _) => { cell.Background = Brushes.Transparent; icon.IconMouseLeave(Mouse()); };
            cell.MouseMove += (_, _) => icon.IconMouseMove(Mouse());
            cell.MouseDown += (_, e) => icon.IconMouseDown(e.ChangedButton, Mouse(), (int)GetDoubleClickTime());
            cell.MouseUp += (_, e) =>
            {
                icon.IconMouseUp(e.ChangedButton, Mouse(), (int)GetDoubleClickTime());
                if (e.ChangedButton == MouseButton.Left) Dismiss();
            };
            return cell;
        }
    }

    /// <summary>The clock's own glass calendar.</summary>
    sealed class CalendarPopup : GlassPopup
    {
        DateTime month = new(DateTime.Today.Year, DateTime.Today.Month, 1);
        readonly TextBlock title = new() { FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        readonly UniformGrid days = new() { Columns = 7 };

        public CalendarPopup()
        {
            var fmt = CultureInfo.CurrentCulture.DateTimeFormat;
            var now = DateTime.Now;
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var next = IconButton("", 12, () => { month = month.AddMonths(1); Build(); });
            var prev = IconButton("", 12, () => { month = month.AddMonths(-1); Build(); });
            DockPanel.SetDock(next, Dock.Right);
            DockPanel.SetDock(prev, Dock.Right);
            header.Children.Add(next);
            header.Children.Add(prev);
            header.Children.Add(title);
            var week = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 2) };
            for (int i = 0; i < 7; i++)
                week.Children.Add(new TextBlock { Text = fmt.ShortestDayNames[((int)fmt.FirstDayOfWeek + i) % 7], HorizontalAlignment = HorizontalAlignment.Center, FontSize = 11, Opacity = 0.6 });
            Body.Child = new StackPanel
            {
                Margin = new Thickness(16, 12, 16, 14),
                Width = 7 * 36,
                Children =
                {
                    new TextBlock { Text = now.ToString("t"), FontSize = 30, FontWeight = FontWeights.Light },
                    new TextBlock { Text = now.ToString("D"), Opacity = 0.75, Margin = new Thickness(0, 0, 0, 12) },
                    header, week, days,
                },
            };
            Build();
        }

        void Build()
        {
            title.Text = month.ToString("MMMM yyyy");
            days.Children.Clear();
            int offset = ((int)month.DayOfWeek - (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek + 7) % 7;
            var start = month.AddDays(-offset);
            for (int i = 0; i < 42; i++)
            {
                var d = start.AddDays(i);
                var label = new TextBlock { Text = d.Day.ToString(), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var cell = new Border { Width = 32, Height = 32, Margin = new Thickness(2), CornerRadius = new CornerRadius(16), Child = label };
                if (d == DateTime.Today)
                {
                    cell.SetResourceReference(Border.BackgroundProperty, "Accent");
                    label.SetResourceReference(TextBlock.ForegroundProperty, "AccentFg");
                    label.FontWeight = FontWeights.SemiBold;
                }
                else if (d.Month != month.Month) cell.Opacity = 0.4;
                days.Children.Add(cell);
            }
        }
    }

    /// <summary>Short glass message near the bottom of the screen that goes away by itself.</summary>
    sealed class HintToast : GlassPopup
    {
        public HintToast(string text)
        {
            Body.Child = new TextBlock { Text = text, Margin = new Thickness(18, 11, 18, 12), FontSize = 13, MaxWidth = 460, TextWrapping = TextWrapping.Wrap };
        }

        /// <summary>above: how much of the screen's bottom to keep clear (default: the Windows taskbar).</summary>
        public void ShowHint(double above = 48, double seconds = 3.5)
        {
            ShowAt(size => new Point(
                (SystemParameters.PrimaryScreenWidth - size.Width) / 2,
                SystemParameters.PrimaryScreenHeight - above - 14 - size.Height + Edge));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
            timer.Tick += (_, _) => { timer.Stop(); Dismiss(); };
            timer.Start();
        }
    }
}
