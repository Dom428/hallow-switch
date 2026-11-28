// Hallow Switch - "--snap <folder>": the switcher and Settings drawn to PNGs in dark and light, from a made-up desktop only
// (FakeWinApi.Sample: invented apps and titles, pictures drawn by Synthetic). Nothing is saved; no hotkey, hook, tray or pipe, and no
// real window is looked at.
using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace HallowSwitch
{
    public static class Snaps
    {
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                var c = new Controller(true);
                Action<string, Action<SwitchPopup>, string, string, int> shot = (name, setup, mode, text, select) =>
                {
                    var p = c.MakePopup(); if (setup != null) setup(p);
                    p.Monitors = c.MonitorCount;
                    p.Fill(c.CurrentList(null), select, mode);
                    p.SizeFor(1920, 1040);
                    if (text != null) p.Text = text;
                    if (name == "confirm") { p.Select(p.Shown.FindIndex(w => w.IsGame)); p.AskClose(p.SelectedWin); }
                    Snap.Save(p, Path.Combine(dir, "switcher-" + name + "-" + look + ".png"), p.Width, 0);
                    p.Close();
                };
                shot("default", null, "hotkey", null, 1);
                shot("search", null, "hotkey", "es", 1);
                shot("fuzzy", null, "hotkey", "inbx", 1);
                shot("grouped", p => p.GroupByMonitor = true, "hotkey", null, 1);
                shot("compact", p => p.Thumbnails = false, "hotkey", null, 1);
                shot("alttab", null, "alttab", null, 1);
                shot("confirm", null, "hotkey", null, 1);
                shot("nomatch", null, "hotkey", "spreadsheet", 1);

                var sw = new SettingsWindow(c);
                Snap.Save(sw, Path.Combine(dir, "settings-" + look + ".png"), 760, 0);
                Snap.Save(sw, Path.Combine(dir, "settings-narrow-" + look + ".png"), 560, 0);   // v1.1: the window's minimum width
                c.S.ReplaceAltTab = true; sw.Build();
                Snap.Save(sw, Path.Combine(dir, "settings-alttab-on-" + look + ".png"), 760, 0);
                sw.CloseForReal();

                var n = new Notice(); n.SetMessage("triangle-exclamation", "Windows didn't let that window come to the front - click it in the taskbar.");
                Snap.Save(n, Path.Combine(dir, "notice-" + look + ".png"), 420, 0); n.Close();
            }
            Console.WriteLine("Snapshots in " + dir);
        }
    }
}
