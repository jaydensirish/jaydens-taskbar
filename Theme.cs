using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace JaydensTaskbar
{
    /// <summary>Light/dark mode, accent color, glass materials and the shared brushes.</summary>
    public static class Theme
    {
        public readonly record struct Material(double Blur, double BlurMix, double Refraction, double Bevel, double Chroma,
            double Saturation, double Rim, Color Tint, double TintA, double Shadow);

        public static bool Light { get; private set; } = true;
        public static Color Accent { get; private set; } = Color.FromRgb(0, 120, 215);
        public static event Action Changed;

        public static void Init()
        {
            Read();
            Apply(Application.Current.Resources, PopupDarkText);
            SystemEvents.UserPreferenceChanged += (_, _) => Application.Current.Dispatcher.BeginInvoke(new Action(Refresh));
            Settings.Changed += Refresh;
        }

        static void Read()
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            Light = k?.GetValue("SystemUsesLightTheme") is int v && v != 0;
            Accent = Parse(App.Settings.Accent) ?? WindowsAccent();
        }

        static void Refresh()
        {
            Read();
            Apply(Application.Current.Resources, PopupDarkText);
            Changed?.Invoke();
        }

        public static Color WindowsAccent()
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\DWM");
            return k?.GetValue("AccentColor") is int abgr ? Color.FromRgb((byte)abgr, (byte)(abgr >> 8), (byte)(abgr >> 16)) : Color.FromRgb(0, 120, 215);
        }

        public static Color? Parse(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return null;
            try { return (Color)ColorConverter.ConvertFromString(hex); }
            catch (FormatException) { return null; }
        }

        public static Material Current => Make(false);
        public static Material Popup => Make(true);

        static Material Make(bool popup)
        {
            var s = App.Settings;
            bool liquid = s.GlassMode != "Frosted";
            var m = liquid
                ? new Material(10, 0.25, 14, 16, 1.2, 1.5, 0.55, Colors.White, 0, 0)
                : new Material(24, 1.0, 5, 12, 0.4, 1.6, 0.40, Colors.White, 0, 0);
            (Color tint, double a) = s.Theme switch
            {
                "Clear" => (Light ? Colors.White : Colors.Black, 0.05),
                "Accent" => (Accent, 0.34),
                "Midnight" => (Color.FromRgb(10, 14, 38), 0.58),
                _ => Light ? (Colors.White, liquid ? 0.30 : 0.42) : (Color.FromRgb(20, 20, 26), liquid ? 0.40 : 0.50),
            };
            if (popup)
            {
                // popups hold text over anything, so they are more frosted
                a = Math.Min(0.88, a + 0.32);
                m = m with { Blur = Math.Max(m.Blur, 20), BlurMix = Math.Max(m.BlurMix, 0.8), Refraction = m.Refraction * 0.6 };
            }
            return m with { Tint = tint, TintA = a, Shadow = Light ? 0.22 : 0.38 };
        }

        public static double Lum(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

        /// <summary>How bright the glass looks: tint mixed with the screen behind it.</summary>
        public static double Brightness(Material m, double backdropLuma) => m.TintA * Lum(m.Tint) + (1 - m.TintA) * backdropLuma;

        public static bool PopupDarkText => Brightness(Popup, 0.5) > 0.55;

        /// <summary>Sets the text and fill brushes in a resource dictionary (app-wide, or the bar's own).</summary>
        public static void Apply(ResourceDictionary res, bool darkText)
        {
            var fg = darkText ? Color.FromRgb(0x16, 0x16, 0x1C) : Colors.White;
            res["FgColor"] = fg;
            res["Fg"] = Brush(fg, 0xFF);
            res["Fg2"] = Brush(fg, 0xA0);
            res["Hover"] = Brush(fg, darkText ? (byte)0x16 : (byte)0x1E);
            res["Press"] = Brush(fg, darkText ? (byte)0x24 : (byte)0x2E);
            res["Track"] = Brush(fg, 0x33);
            res["Accent"] = Brush(Accent, 0xFF);
            res["AccentFg"] = Brush(Lum(Accent) > 0.6 ? Colors.Black : Colors.White, 0xFF);
            res["TipBg"] = darkText ? Brush(Colors.White, 0xF0) : Brush(Color.FromRgb(0x20, 0x20, 0x28), 0xF0);
            res["TipFg"] = Brush(fg, 0xFF);
        }

        static SolidColorBrush Brush(Color c, byte alpha)
        {
            var b = new SolidColorBrush(Color.FromArgb(alpha, c.R, c.G, c.B));
            b.Freeze();
            return b;
        }
    }
}
