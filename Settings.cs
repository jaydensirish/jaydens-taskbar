using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace JaydensTaskbar
{
    /// <summary>All settings, saved as settings.json next to the exe.</summary>
    public sealed class Settings
    {
        public bool Enabled { get; set; } = true;
        public bool StartWithWindows { get; set; } = true;
        public string GlassMode { get; set; } = "Liquid";   // Liquid | Frosted
        public string Theme { get; set; } = "Auto";         // Auto | Clear | Accent | Midnight
        public string Accent { get; set; } = "";            // "" = Windows accent color, else #RRGGBB
        public bool MonoIcons { get; set; }
        public bool Magnify { get; set; } = true;
        public bool Jelly { get; set; } = true;
        public bool Shimmer { get; set; } = true;
        public bool Ripple { get; set; } = true;
        public bool PourIn { get; set; } = true;
        public bool BeatGlow { get; set; } = true;
        public bool ShowMusic { get; set; } = true;
        public bool HideInFullscreen { get; set; } = true;
        public bool ShowInScreenshots { get; set; }
        public List<string> Pins { get; set; }              // .lnk names in pins\, in order; null until copied from Windows

        // Safety net: how the Windows taskbar was before we hid it, and whether it is hidden right now.
        public int OriginalTaskbarState { get; set; } = -1;
        public bool TaskbarHiddenByUs { get; set; }
        public bool Welcomed { get; set; }      // the first-run notice was shown

        public static string Dir => AppContext.BaseDirectory;
        static string FilePath => Path.Combine(Dir, "settings.json");
        static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

        public static event Action Changed;

        public static Settings Load()
        {
            try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
            catch (FileNotFoundException) { return new Settings(); }
            catch (Exception e) { Log.Error("Settings unreadable, using defaults", e); return new Settings(); }
        }

        public void Save()
        {
            try
            {
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
                File.Move(tmp, FilePath, true);
            }
            catch (Exception e) { Log.Error("Settings save failed", e); }
        }

        /// <summary>Save and tell the taskbar to re-read.</summary>
        public void Apply()
        {
            Save();
            Changed?.Invoke();
        }
    }
}
