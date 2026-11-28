// Hallow Switch - made-up window pictures and app icons for --snap and test mode (drawn here - never a capture of anything real).
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowSwitch
{
    public static class Synthetic
    {
        static readonly Dictionary<string, ImageSource> cache = new Dictionary<string, ImageSource>();
        static SolidColorBrush B(string hex) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); b.Freeze(); return b; }
        static SolidColorBrush B(byte a, string hex) { var c = (Color)ColorConverter.ConvertFromString(hex); var b = new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); b.Freeze(); return b; }

        // a picture of a made-up window: kind 1 document, 2 mail, 3 code, 4 game, 5 files, 6 terminal, 7 music, 8 calculator
        public static ImageSource Thumb(Win w)
        {
            var key = w.FakeKind + "|" + w.FakeColor + "|" + w.FakeAspect;
            ImageSource img; if (cache.TryGetValue(key, out img)) return img;
            int W = 320, H = (int)Math.Round(W / Math.Max(0.5, w.FakeAspect));
            if (H > 420) { H = 420; W = (int)Math.Round(H * w.FakeAspect); }
            var acc = B(w.FakeColor ?? "#4A6FA5");
            var dv = new DrawingVisual();
            using (var g = dv.RenderOpen())
            {
                var rnd = new Random(w.FakeKind * 7919 + (w.FakeColor ?? "").GetHashCode());
                bool dark = w.FakeKind == 3 || w.FakeKind == 6 || w.FakeKind == 4 || w.FakeKind == 8;
                g.DrawRectangle(B(dark ? "#1E1E24" : "#F7F7F9"), null, new Rect(0, 0, W, H));
                if (w.FakeKind != 4) g.DrawRectangle(dark ? B("#2C2C34") : B("#E6E6EC"), null, new Rect(0, 0, W, 22));   // title bar
                if (w.FakeKind != 4) for (int i = 0; i < 3; i++) g.DrawEllipse(B(dark ? "#5A5A66" : "#B4B4C0"), null, new Point(W - 14 - i * 16, 11), 4, 4);
                switch (w.FakeKind)
                {
                    case 1:   // document: a toolbar strip and lines of text on a page
                        g.DrawRectangle(acc, null, new Rect(0, 22, W, 16));
                        g.DrawRectangle(B("#FFFFFF"), new Pen(B("#DADAE2"), 1), new Rect(W * 0.12, 48, W * 0.76, H - 56));
                        g.DrawRectangle(B("#30303A"), null, new Rect(W * 0.18, 62, W * 0.4, 9));
                        for (double y = 82; y < H - 20; y += 12) g.DrawRectangle(B("#B8B8C4"), null, new Rect(W * 0.18, y, W * (0.45 + rnd.NextDouble() * 0.2), 5));
                        break;
                    case 2:   // mail: a folder list, a message list, a reading pane
                        g.DrawRectangle(acc, null, new Rect(0, 22, W * 0.22, H - 22));
                        for (int i = 0; i < 6; i++) g.DrawRectangle(B(150, "#FFFFFF"), null, new Rect(10, 36 + i * 18, W * 0.14, 6));
                        for (int i = 0; i < 7; i++) { g.DrawRectangle(B(i == 0 ? "#DCE8F8" : "#FFFFFF"), new Pen(B("#E2E2EA"), 1), new Rect(W * 0.22, 22 + i * 34, W * 0.3, 34)); g.DrawRectangle(B("#50505C"), null, new Rect(W * 0.25, 30 + i * 34, W * 0.18, 5)); g.DrawRectangle(B("#A8A8B4"), null, new Rect(W * 0.25, 42 + i * 34, W * 0.22, 4)); }
                        for (double y = 40; y < H - 16; y += 11) g.DrawRectangle(B("#BCBCC8"), null, new Rect(W * 0.56, y, W * (0.28 + rnd.NextDouble() * 0.1), 4));
                        break;
                    case 3:   // code: a side bar and coloured lines
                        g.DrawRectangle(B("#25252D"), null, new Rect(0, 22, W * 0.2, H - 22));
                        for (int i = 0; i < 9; i++) g.DrawRectangle(B("#55555F"), null, new Rect(10, 34 + i * 14, W * 0.12, 5));
                        var cols = new[] { "#C586C0", "#9CDCFE", "#DCDCAA", "#4EC9B0", "#CE9178", "#6A9955" };
                        for (double y = 32; y < H - 10; y += 11) { double x = W * 0.24 + rnd.Next(0, 4) * 10; for (int s = 0; s < 3; s++) { double len = 14 + rnd.NextDouble() * 50; if (x + len > W - 8) break; g.DrawRectangle(B(cols[rnd.Next(cols.Length)]), null, new Rect(x, y, len, 5)); x += len + 6; } }
                        g.DrawRectangle(acc, null, new Rect(0, H - 10, W, 10));
                        break;
                    case 4:   // game: sky, sun, hills
                        var sky = new LinearGradientBrush(Color.FromRgb(16, 24, 64), (Color)ColorConverter.ConvertFromString(w.FakeColor ?? "#1E7F6E"), 90); sky.Freeze();
                        g.DrawRectangle(sky, null, new Rect(0, 0, W, H));
                        g.DrawEllipse(B("#FFD27A"), null, new Point(W * 0.72, H * 0.34), H * 0.1, H * 0.1);
                        var hill = new StreamGeometry();
                        using (var c = hill.Open()) { c.BeginFigure(new Point(0, H * 0.72), true, true); c.LineTo(new Point(W * 0.25, H * 0.56), true, false); c.LineTo(new Point(W * 0.45, H * 0.7), true, false); c.LineTo(new Point(W * 0.7, H * 0.52), true, false); c.LineTo(new Point(W, H * 0.68), true, false); c.LineTo(new Point(W, H), true, false); c.LineTo(new Point(0, H), true, false); }
                        hill.Freeze(); g.DrawGeometry(B("#0E1A1C"), null, hill);
                        g.DrawRectangle(B(160, "#000000"), null, new Rect(10, 10, 70, 10));
                        g.DrawRectangle(B("#E0424C"), null, new Rect(12, 12, 46, 6));
                        break;
                    case 5:   // files: a navigation pane and folder icons
                        g.DrawRectangle(B("#EFEFF4"), null, new Rect(0, 22, W * 0.24, H - 22));
                        for (int i = 0; i < 8; i++) g.DrawRectangle(B("#A0A0AC"), null, new Rect(12, 36 + i * 15, W * 0.14, 5));
                        for (int r = 0; r < 4; r++) for (int c2 = 0; c2 < 4; c2++)
                        {
                            double x = W * 0.3 + c2 * W * 0.17, y = 36 + r * (H - 50) / 4.0; if (y + 30 > H) continue;
                            g.DrawRoundedRectangle(r == 0 && c2 < 2 ? B("#7FA7D9") : acc, null, new Rect(x, y, W * 0.12, (H - 50) / 4.0 * 0.6), 3, 3);
                            g.DrawRectangle(B("#90909C"), null, new Rect(x, y + (H - 50) / 4.0 * 0.7, W * 0.1, 4));
                        }
                        break;
                    case 6:   // terminal: prompt lines
                        for (double y = 32; y < H - 10; y += 12) { g.DrawRectangle(B("#6ED28C"), null, new Rect(10, y, 18, 5)); g.DrawRectangle(B("#C8C8D0"), null, new Rect(34, y, 30 + rnd.NextDouble() * (W - 90), 5)); }
                        break;
                    case 7:   // music: cover art and a track list
                        g.DrawRectangle(acc, null, new Rect(16, 36, H * 0.42, H * 0.42));
                        g.DrawEllipse(B(120, "#FFFFFF"), null, new Point(16 + H * 0.21, 36 + H * 0.21), H * 0.1, H * 0.1);
                        for (int i = 0; i < 8; i++) { double y = 40 + i * 16; if (y > H - 14) break; g.DrawRectangle(B("#50505C"), null, new Rect(H * 0.42 + 32, y, W * 0.36, 5)); g.DrawRectangle(B("#A8A8B4"), null, new Rect(W - 40, y, 22, 5)); }
                        g.DrawRectangle(B("#E2E2EA"), null, new Rect(0, H - 28, W, 28)); g.DrawRectangle(acc, null, new Rect(20, H - 16, W * 0.45, 4));
                        break;
                    case 8:   // calculator: a display and a grid of keys
                        g.DrawRectangle(B("#F0F0F4"), null, new Rect(W * 0.5, 38, W * 0.44, 18));
                        for (int r = 0; r < 5; r++) for (int c2 = 0; c2 < 4; c2++)
                        {
                            double kw = (W - 30) / 4.0, kh = (H - 80) / 5.0;
                            g.DrawRoundedRectangle(c2 == 3 ? acc : B("#3A3A44"), null, new Rect(12 + c2 * (kw + 2), 66 + r * (kh + 2), kw - 2, kh - 2), 3, 3);
                        }
                        break;
                    default:
                        g.DrawRectangle(acc, null, new Rect(0, 22, W, H - 22));
                        break;
                }
            }
            var bmp = new RenderTargetBitmap(W, H, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv); bmp.Freeze();
            cache[key] = bmp; return bmp;
        }

        // a rounded square in the app's colour with its first letter (made-up apps have no real icon)
        public static ImageSource Icon(Win w)
        {
            var key = "icon|" + w.FakeColor + "|" + w.AppName;
            ImageSource img; if (cache.TryGetValue(key, out img)) return img;
            var dv = new DrawingVisual();
            using (var g = dv.RenderOpen())
            {
                g.DrawRoundedRectangle(B(w.FakeColor ?? "#4A6FA5"), null, new Rect(0, 0, 32, 32), 7, 7);
                var letter = string.IsNullOrEmpty(w.AppName) ? "?" : w.AppName.Substring(0, 1).ToUpperInvariant();
                var ft = new FormattedText(letter, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 19, Brushes.White, 1.0);
                g.DrawText(ft, new Point((32 - ft.Width) / 2, (32 - ft.Height) / 2));
            }
            var bmp = new RenderTargetBitmap(32, 32, 96, 96, PixelFormats.Pbgra32); bmp.Render(dv); bmp.Freeze();
            cache[key] = bmp; return bmp;
        }
    }

    // real app icons: the window's own (WM_GETICON / class icon), else the exe's - cached by window
    public static class WinIcons
    {
        static readonly Dictionary<IntPtr, ImageSource> byWindow = new Dictionary<IntPtr, ImageSource>();
        static readonly Dictionary<string, ImageSource> byExe = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
        public static ImageSource Of(Win w)
        {
            ImageSource img;
            if (byWindow.TryGetValue(w.Handle, out img)) return img;
            img = FromWindow(w.Handle) ?? FromExe(w.ExePath);
            if (byWindow.Count > 400) byWindow.Clear();
            byWindow[w.Handle] = img; return img;
        }
        static ImageSource FromWindow(IntPtr h)
        {
            try
            {
                IntPtr icon, r;
                foreach (var kind in new[] { 1, 2, 0 })   // ICON_BIG, ICON_SMALL2, ICON_SMALL
                {
                    // SMTO_ABORTIFHUNG | SMTO_BLOCK, 40 ms: a hung window never holds the switcher up
                    if (Native.SendMessageTimeout(h, 0x7F, new IntPtr(kind), IntPtr.Zero, 0x2 | 0x1, 40, out r) != IntPtr.Zero && r != IntPtr.Zero) return Convert(r);
                }
                icon = Native.GetClassLongPtr64(h, -14);   // GCLP_HICON
                if (icon == IntPtr.Zero) icon = Native.GetClassLongPtr64(h, -34);   // GCLP_HICONSM
                return icon == IntPtr.Zero ? null : Convert(icon);
            }
            catch { return null; }
        }
        static ImageSource FromExe(string exe)
        {
            if (string.IsNullOrEmpty(exe)) return null;
            ImageSource img; if (byExe.TryGetValue(exe, out img)) return img;
            try
            {
                var info = new Native.SHFILEINFO();
                Native.SHGetFileInfo(exe, 0, ref info, (uint)System.Runtime.InteropServices.Marshal.SizeOf(info), 0x100);   // SHGFI_ICON (large)
                if (info.hIcon != IntPtr.Zero) { img = Convert(info.hIcon); Native.DestroyIcon(info.hIcon); }
            }
            catch { }
            byExe[exe] = img; return img;
        }
        static ImageSource Convert(IntPtr hIcon)
        {
            var s = System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            s.Freeze(); return s;
        }
        public static void Forget(IntPtr h) { byWindow.Remove(h); }
    }
}
