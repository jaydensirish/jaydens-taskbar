using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace JaydensTaskbar
{
    /// <summary>The taskbar's own settings, opened from the gear. Every change applies right away.</summary>
    sealed class SettingsWindow : GlassPopup
    {
        static readonly string[] Swatches = { "", "#FF4F8B", "#FF8A3D", "#FFC83D", "#3DDC84", "#2FB5FF", "#7B61FF", "#B45CFF" };
        readonly List<Border> swatchDots = new();

        public SettingsWindow() : base(activatable: true)
        {
            Title = "Jayden's Taskbar settings";
            var s = App.Settings;
            var stack = new StackPanel { Width = 410, Margin = new Thickness(22, 14, 18, 18) };

            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 6), Background = Brushes.Transparent };
            var close = IconButton("", 12, Dismiss);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(new TextBlock { Text = "Jayden's Taskbar", FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            header.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            stack.Children.Add(header);

            Section(stack, "Look");
            stack.Children.Add(Choice("Glass", new[] { "Liquid", "Frosted" }, s.GlassMode, v => s.GlassMode = v));
            stack.Children.Add(Choice("Theme", new[] { "Auto", "Clear", "Accent", "Midnight" }, s.Theme, v => s.Theme = v));
            stack.Children.Add(AccentRow(s));
            stack.Children.Add(Choice("Icons", new[] { "Color", "Glass tint" }, s.MonoIcons ? "Glass tint" : "Color", v => s.MonoIcons = v == "Glass tint"));

            Section(stack, "Motion");
            stack.Children.Add(Toggle("Magnify icons under the mouse", s.Magnify, v => s.Magnify = v));
            stack.Children.Add(Toggle("Jelly bounce", s.Jelly, v => s.Jelly = v));
            stack.Children.Add(Toggle("Light follows the mouse", s.Shimmer, v => s.Shimmer = v));
            stack.Children.Add(Toggle("Ripple where you click", s.Ripple, v => s.Ripple = v));
            stack.Children.Add(Toggle("Pour in and drain on Ctrl+Alt+T", s.PourIn, v => s.PourIn = v));
            stack.Children.Add(Toggle("Edge glows to the music", s.BeatGlow, v => s.BeatGlow = v));

            Section(stack, "Behavior");
            stack.Children.Add(Toggle("Show the Spotify song", s.ShowMusic, v => s.ShowMusic = v));
            stack.Children.Add(Toggle("Hide in fullscreen apps", s.HideInFullscreen, v => s.HideInFullscreen = v));
            stack.Children.Add(Toggle("Start with Windows", s.StartWithWindows, v => s.StartWithWindows = v));
            stack.Children.Add(Toggle("Show in screenshots (the glass stops updating)", s.ShowInScreenshots, v => s.ShowInScreenshots = v));

            var foot = new DockPanel { Margin = new Thickness(0, 16, 0, 0), LastChildFill = true };
            var quit = TextButton("Quit", App.Instance.Quit);
            var restart = TextButton("Restart", App.Instance.Restart);
            DockPanel.SetDock(quit, Dock.Right);
            DockPanel.SetDock(restart, Dock.Right);
            foot.Children.Add(quit);
            foot.Children.Add(restart);
            foot.Children.Add(new TextBlock { Text = "Ctrl+Alt+T turns the taskbar on and off.", Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            stack.Children.Add(foot);

            Body.Child = stack;
            KeyDown += (_, e) => { if (e.Key == Key.Escape) Dismiss(); };
        }

        static void Section(Panel parent, string name) =>
            parent.Children.Add(new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.SemiBold, Opacity = 0.75, Margin = new Thickness(0, 14, 0, 4) });

        static void Save() => App.Settings.Apply();

        FrameworkElement Choice(string label, string[] options, string current, Action<string> set)
        {
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4) };
            var group = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(group, Dock.Right);
            foreach (var o in options)
            {
                var rb = new RadioButton { Content = o, GroupName = "settings-" + label, IsChecked = o == current, Style = (Style)FindResource("Segment") };
                rb.Checked += (_, _) => { set(o); Save(); };
                group.Children.Add(rb);
            }
            row.Children.Add(group);
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        FrameworkElement Toggle(string label, bool value, Action<bool> set)
        {
            var cb = new CheckBox { Content = label, IsChecked = value, Style = (Style)FindResource("Switch") };
            cb.Click += (_, _) => { set(cb.IsChecked == true); Save(); };
            return cb;
        }

        FrameworkElement AccentRow(Settings s)
        {
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 4) };
            var dots = new StackPanel { Orientation = Orientation.Horizontal };
            DockPanel.SetDock(dots, Dock.Right);
            foreach (var hex in Swatches)
            {
                var dot = new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Margin = new Thickness(3, 0, 3, 0), BorderThickness = new Thickness(2),
                    Cursor = Cursors.Hand, Tag = hex, ToolTip = hex == "" ? "Windows accent color" : null,
                    Background = new SolidColorBrush(Theme.Parse(hex) ?? Theme.WindowsAccent()),
                };
                dot.MouseLeftButtonUp += (_, _) => { s.Accent = hex; Save(); MarkSwatch(s); };
                swatchDots.Add(dot);
                dots.Children.Add(dot);
            }
            MarkSwatch(s);
            row.Children.Add(dots);
            row.Children.Add(new TextBlock { Text = "Accent", VerticalAlignment = VerticalAlignment.Center });
            return row;
        }

        void MarkSwatch(Settings s)
        {
            foreach (var d in swatchDots)
            {
                if ((string)d.Tag == (s.Accent ?? "")) d.SetResourceReference(Border.BorderBrushProperty, "Fg");
                else d.BorderBrush = Brushes.Transparent;
            }
        }

        Button TextButton(string text, Action click)
        {
            var b = new Button { Style = (Style)FindResource("BarButton"), Height = 32, Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(6, 0, 0, 0), Content = new TextBlock { Text = text } };
            b.SetResourceReference(BackgroundProperty, "Hover");
            b.Click += (_, _) => click();
            return b;
        }
    }
}
