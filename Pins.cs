using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ManagedShell.ShellFolders;
using Microsoft.Win32;

namespace JaydensTaskbar
{
    /// <summary>A pinned app: a .lnk file in the pins folder next to the exe.</summary>
    public sealed class PinnedApp
    {
        public string File { get; }
        public string Name { get; }
        public string Target { get; }      // exe the shortcut points to, or null
        public ShellItem Shell { get; }    // its 48 px icon loads in the background
        public string Key => Path.GetFileName(File);

        public PinnedApp(string file)
        {
            File = file;
            Name = Path.GetFileNameWithoutExtension(file);
            Target = Pins.ResolveTarget(file);
            Shell = new ShellItem(file);
        }

        /// <summary>Does a window of this exe belong to this pin? By exe path, exe name, or shortcut name.</summary>
        public bool Matches(string exePath) => MatchesFor(Target, Name, exePath);

        public static bool MatchesFor(string targetPath, string name, string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            if (targetPath != null && string.Equals(targetPath, exePath, StringComparison.OrdinalIgnoreCase)) return true;
            string proc = Pins.Norm(Path.GetFileNameWithoutExtension(exePath));
            string target = targetPath == null ? null : Pins.Norm(Path.GetFileNameWithoutExtension(targetPath));
            static bool Prefix(string a, string b) => b != null && b.Length >= 3 && a.StartsWith(b, StringComparison.Ordinal);
            return proc == target || Prefix(proc, Pins.Norm(name)) || Prefix(proc, target);
        }
    }

    public static class Pins
    {
        public static string Dir => Path.Combine(Settings.Dir, "pins");
        static string WindowsPins => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");

        public static event Action Changed;

        public static string Norm(string s) => s == null ? null : new string(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

        public static List<PinnedApp> Load(Settings s)
        {
            Directory.CreateDirectory(Dir);
            if (s.Pins == null)
            {
                s.Pins = CopyWindowsPins();
                s.Save();
            }
            return s.Pins.Select(n => Path.Combine(Dir, n)).Where(File.Exists).Select(f => new PinnedApp(f)).ToList();
        }

        /// <summary>First run: copy the Windows taskbar pins, in their taskbar order.</summary>
        static List<string> CopyWindowsPins()
        {
            if (!Directory.Exists(WindowsPins)) return new List<string>();
            // The order lives in a binary registry value that contains each shortcut's file name.
            byte[] order = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband", "Favorites", null) as byte[] ?? Array.Empty<byte>();
            int Rank(string f)
            {
                int i = order.AsSpan().IndexOf(Encoding.Unicode.GetBytes(Path.GetFileName(f)));
                return i < 0 ? int.MaxValue : i;
            }
            var files = Directory.GetFiles(WindowsPins, "*.lnk").OrderBy(Rank).ThenBy(File.GetCreationTimeUtc).ToList();
            foreach (var f in files) File.Copy(f, Path.Combine(Dir, Path.GetFileName(f)), true);
            Log.Info("Copied Windows pins: " + string.Join(", ", files.Select(Path.GetFileName)));
            return files.Select(Path.GetFileName).ToList();
        }

        public static void Pin(Settings s, string exePath, string name)
        {
            try
            {
                string file = Path.Combine(Dir, string.Concat(name.Split(Path.GetInvalidFileNameChars())) + ".lnk");
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                dynamic lnk = shell.CreateShortcut(file);
                lnk.TargetPath = exePath;
                lnk.WorkingDirectory = Path.GetDirectoryName(exePath);
                lnk.Save();
                s.Pins.Remove(Path.GetFileName(file));
                s.Pins.Add(Path.GetFileName(file));
                s.Save();
                Changed?.Invoke();
            }
            catch (Exception e) { Log.Error("Pin failed", e); }
        }

        public static void Unpin(Settings s, PinnedApp pin)
        {
            s.Pins.Remove(pin.Key);
            s.Save();
            try { File.Delete(pin.File); } catch (IOException) { }
            Changed?.Invoke();
        }

        public static string ResolveTarget(string lnk)
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                string t = shell.CreateShortcut(lnk).TargetPath;
                return string.IsNullOrEmpty(t) ? null : t;
            }
            catch (Exception e) { Log.Error("Could not read shortcut " + lnk, e); return null; }
        }
    }
}
