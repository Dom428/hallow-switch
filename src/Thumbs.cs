// Hallow Switch - live thumbnails. DwmRegisterThumbnail asks the compositor to draw a window's live picture into a rectangle of
// our popup: no screenshot is taken, nothing is copied into our memory, and it costs almost nothing. The picture keeps its aspect
// ratio inside the tile's box, and the part that scrolls out of view is cropped (rcSource) so nothing is drawn outside the list.
using System;
using System.Collections.Generic;
using System.Windows;

namespace HallowSwitch
{
    public static class ThumbMath
    {
        // the source's aspect ratio, centred in the box, never bigger than the source itself
        public static Rect Fit(Rect box, double srcW, double srcH)
        {
            if (srcW <= 0 || srcH <= 0 || box.Width <= 0 || box.Height <= 0) return Rect.Empty;
            double k = Math.Min(Math.Min(box.Width / srcW, box.Height / srcH), 1.0);
            double w = srcW * k, h = srcH * k;
            return new Rect(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
        }
        // the visible part of a fitted thumbnail inside the viewport, and the part of the source it shows. false = nothing visible.
        public static bool Clip(Rect dest, Rect viewport, double srcW, double srcH, out Rect shownDest, out Rect shownSource)
        {
            shownDest = Rect.Empty; shownSource = Rect.Empty;
            if (dest.IsEmpty || viewport.IsEmpty) return false;
            var i = Rect.Intersect(dest, viewport);
            if (i.IsEmpty || i.Width < 1 || i.Height < 1) return false;
            double sx = srcW / dest.Width, sy = srcH / dest.Height;
            shownDest = i;
            shownSource = new Rect((i.X - dest.X) * sx, (i.Y - dest.Y) * sy, i.Width * sx, i.Height * sy);
            return true;
        }
        public static Native.RECT ToRect(Rect r) { return new Native.RECT { Left = (int)Math.Round(r.Left), Top = (int)Math.Round(r.Top), Right = (int)Math.Round(r.Right), Bottom = (int)Math.Round(r.Bottom) }; }
    }

    // the thumbnails of one popup (all in device pixels, relative to the popup's top-left)
    public class ThumbHost : IDisposable
    {
        readonly IntPtr dest;
        readonly Dictionary<IntPtr, IntPtr> thumbs = new Dictionary<IntPtr, IntPtr>();
        public ThumbHost(IntPtr destWindow) { dest = destWindow; }
        public int Count { get { return thumbs.Count; } }

        IntPtr Get(IntPtr src)
        {
            IntPtr t;
            if (thumbs.TryGetValue(src, out t)) return t;
            if (Native.DwmRegisterThumbnail(dest, src, out t) != 0) t = IntPtr.Zero;
            thumbs[src] = t; return t;
        }
        public Size SourceSize(IntPtr src)
        {
            var t = Get(src); if (t == IntPtr.Zero) return Size.Empty;
            Native.SIZE s; return Native.DwmQueryThumbnailSourceSize(t, out s) == 0 && s.cx > 0 && s.cy > 0 ? new Size(s.cx, s.cy) : Size.Empty;
        }
        // box and viewport in device pixels; false = no thumbnail (minimized, cloaked, refused)
        public bool Place(IntPtr src, Rect box, Rect viewport)
        {
            var t = Get(src); if (t == IntPtr.Zero) return false;
            var size = SourceSize(src); if (size.IsEmpty) { Hide(src); return false; }
            var fit = ThumbMath.Fit(box, size.Width, size.Height);
            Rect d, s;
            var p = new Native.DWM_THUMBNAIL_PROPERTIES { dwFlags = 0x1 | 0x2 | 0x4 | 0x8 | 0x10, opacity = 255, fSourceClientAreaOnly = false };
            if (!ThumbMath.Clip(fit, viewport, size.Width, size.Height, out d, out s)) { p.dwFlags = 0x8; p.fVisible = false; }
            else { p.fVisible = true; p.rcDestination = ThumbMath.ToRect(d); p.rcSource = ThumbMath.ToRect(s); }
            return Native.DwmUpdateThumbnailProperties(t, ref p) == 0 && p.fVisible;
        }
        public void Hide(IntPtr src)
        {
            IntPtr t; if (!thumbs.TryGetValue(src, out t) || t == IntPtr.Zero) return;
            var p = new Native.DWM_THUMBNAIL_PROPERTIES { dwFlags = 0x8, fVisible = false };
            Native.DwmUpdateThumbnailProperties(t, ref p);
        }
        public void HideAllBut(ICollection<IntPtr> keep) { foreach (var k in thumbs.Keys) if (!keep.Contains(k)) Hide(k); }
        public void Clear() { foreach (var t in thumbs.Values) if (t != IntPtr.Zero) Native.DwmUnregisterThumbnail(t); thumbs.Clear(); }
        public void Dispose() { Clear(); }
    }
}
