using System;
using System.IO;

namespace JaydensTaskbar
{
    /// <summary>JaydensTaskbar.exe --selftest: checks the trickiest pure logic, writes the result to selftest.txt next to the exe.</summary>
    static class SelfTest
    {
        public static int Run()
        {
            string result;
            try
            {
                Dock();
                Matching();
                result = "PASS";
            }
            catch (Exception e) { result = "FAIL: " + e.Message; }
            File.WriteAllText(Path.Combine(Settings.Dir, "selftest.txt"), result + Environment.NewLine);
            return result == "PASS" ? 0 : 1;
        }

        static void Check(bool ok, string what)
        {
            if (!ok) throw new Exception(what);
        }

        static void Dock()
        {
            const double slot = 46;
            var w = new double[5];

            var (shift, grow) = BarWindow.Dock(100, 5, slot, 0, w);
            Check(Math.Abs(shift) < 1e-9 && Math.Abs(grow) < 1e-9, "magnify off still moves icons");

            // mouse over the middle icon of five
            double x = 2.5 * slot;
            (shift, grow) = BarWindow.Dock(x, 5, slot, 1, w);
            Check(Math.Abs(w[2] - 1.5 * slot) < 1e-9 && w[2] > w[1] && w[2] > w[3], "the icon under the mouse is not the biggest");
            Check(Math.Abs(shift + w[0] + w[1] + w[2] / 2 - x) < 1e-9, "the icon under the mouse moved");
            Check(grow > 0 && Math.Abs(shift + grow / 2) < 1e-9, "the row does not spread evenly both ways");

            // mouse beyond either end counts as at the end, and never reads past the array
            var (s1, g1) = BarWindow.Dock(-50, 5, slot, 1, w);
            var (s2, g2) = BarWindow.Dock(0, 5, slot, 1, w);
            Check(s1 == s2 && g1 == g2, "mouse left of the row is not clamped");
            BarWindow.Dock(9999, 5, slot, 1, w);
        }

        static void Matching()
        {
            const string chrome = @"C:\Program Files\Google\Chrome\Application\chrome.exe";
            Check(PinnedApp.MatchesFor(chrome, "Google Chrome", chrome.ToUpperInvariant()), "Chrome: exact path match is case sensitive");
            Check(PinnedApp.MatchesFor(@"C:\Users\x\AppData\Local\Discord\Update.exe", "Discord",
                @"C:\Users\x\AppData\Local\Discord\app-1.0.9\Discord.exe"), "Discord (pinned via Update.exe) not matched by name");
            Check(PinnedApp.MatchesFor(@"C:\Users\x\AppData\Local\Roblox\Versions\version-1\RobloxPlayerLauncher.exe", "Roblox Player",
                @"C:\Users\x\AppData\Local\Roblox\Versions\version-1\RobloxPlayerBeta.exe"), "Roblox game window not matched to its launcher pin");
            Check(PinnedApp.MatchesFor(@"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win32\EpicGamesLauncher.exe", "Epic Games Launcher",
                @"C:\Program Files (x86)\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe"), "Epic launcher in another folder not matched");
            Check(!PinnedApp.MatchesFor(@"C:\Windows\explorer.exe", "File Explorer", @"C:\Program Files\Notepad++\notepad++.exe"), "unrelated app matched");
            Check(!PinnedApp.MatchesFor(null, "Roblox Player", null), "missing exe path matched");
        }
    }
}
