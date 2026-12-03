// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using FahTray.Core;

namespace FahTray.UI;

/// <summary>
/// Draws the tray icon: a folding glyph plus a status badge. Badges differ in shape as
/// well as colour (disc, ring, triangle, zzz, dot) so they read without colour vision.
/// </summary>
static class TrayIcons
{
    static readonly Color Glyph = ColorTranslator.FromHtml("#ffbe42");
    static readonly Color Grey = ColorTranslator.FromHtml("#8a8a8a");
    static readonly Color Red = ColorTranslator.FromHtml("#ff6b5b");
    static readonly Color Yellow = ColorTranslator.FromHtml("#ffd000");
    static readonly Color Teal = ColorTranslator.FromHtml("#00cc99");
    static readonly Color Green = ColorTranslator.FromHtml("#4caf50");
    static readonly Color Edge = ColorTranslator.FromHtml("#202020");

    static readonly Dictionary<(TrayBadge, int), Icon> cache = new();

    public static Icon Get(TrayBadge badge, int size)
    {
        if (!cache.TryGetValue((badge, size), out var icon))
            cache[(badge, size)] = icon = Create(badge, size);
        return icon;
    }

    public static Bitmap Draw(TrayBadge badge, int size)
    {
        var bmp = new Bitmap(size, size);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);
        float k = size / 24f; // the glyph is designed on a 24 px grid

        bool grey = badge is TrayBadge.Paused or TrayBadge.Offline;
        using (var pen = new Pen(grey ? Grey : Glyph, 2.2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawEllipse(pen, 3 * k, 3 * k, 18 * k, 18 * k);
            g.DrawBezier(pen, 7 * k, 9 * k, 9.5f * k, 7 * k, 14.5f * k, 7 * k, 17 * k, 9 * k);
            g.DrawBezier(pen, 7 * k, 15 * k, 9.5f * k, 17 * k, 14.5f * k, 17 * k, 17 * k, 15 * k);
            g.DrawLine(pen, 9 * k, 12 * k, 15 * k, 12 * k);
        }

        // Badge in the bottom-right corner (zzz top-right), with a dark edge so it stands
        // off the glyph on light and dark taskbars.
        float d = 11 * k, x = size - d, y = size - d;
        switch (badge)
        {
            case TrayBadge.Failed:
                Disc(g, Red, x, y, d);
                Bang(g, Color.White, x + d / 2, y, d);
                break;
            case TrayBadge.Offline:
                using (var edge = new Pen(Edge, 4.2f * k)) g.DrawEllipse(edge, x + 1.6f * k, y + 1.6f * k, d - 3.2f * k, d - 3.2f * k);
                using (var ring = new Pen(Grey, 2.2f * k)) g.DrawEllipse(ring, x + 1.6f * k, y + 1.6f * k, d - 3.2f * k, d - 3.2f * k);
                break;
            case TrayBadge.Attention:
                var tri = new[] { new PointF(x + d / 2, y - 0.5f * k), new PointF(size - 0.3f * k, size - 0.6f * k), new PointF(x + 0.3f * k, size - 0.6f * k) };
                using (var b = new SolidBrush(Yellow)) g.FillPolygon(b, tri);
                using (var p = new Pen(Edge, 1f * k) { LineJoin = LineJoin.Round }) g.DrawPolygon(p, tri);
                Bang(g, Edge, x + d / 2, y + 1.5f * k, d - 1.5f * k);
                break;
            case TrayBadge.Paused:
                Zzz(g, size, k);
                break;
            case TrayBadge.Finishing:
                Disc(g, Teal, x + 2 * k, y + 2 * k, d - 2 * k);
                break;
            default:
                Disc(g, Green, x + 2 * k, y + 2 * k, d - 2 * k);
                break;
        }
        return bmp;
    }

    static void Disc(Graphics g, Color c, float x, float y, float d)
    {
        using var b = new SolidBrush(c);
        using var p = new Pen(Edge, Math.Max(1, d / 8));
        g.FillEllipse(b, x, y, d - 0.5f, d - 0.5f);
        g.DrawEllipse(p, x, y, d - 0.5f, d - 0.5f);
    }

    static void Bang(Graphics g, Color c, float cx, float top, float h)
    {
        using var p = new Pen(c, Math.Max(1.2f, h / 6)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(p, cx, top + h * 0.25f, cx, top + h * 0.58f);
        using var b = new SolidBrush(c);
        float r = Math.Max(0.8f, h / 11);
        g.FillEllipse(b, cx - r, top + h * 0.72f, 2 * r, 2 * r);
    }

    static void Zzz(Graphics g, int size, float k)
    {
        // Three Zs rising to the top-right, white over a dark outline.
        var path = new GraphicsPath();
        void Z(float x, float y, float w)
        {
            path.StartFigure();
            path.AddLines(new[] { new PointF(x, y), new PointF(x + w, y), new PointF(x, y + w), new PointF(x + w, y + w) });
        }
        float s = size / 24f;
        Z(12.5f * s, 9 * s, 3.2f * s);
        Z(16.5f * s, 5 * s, 3.2f * s);
        Z(20f * s, 1 * s, 3.2f * s);
        using (var outline = new Pen(Edge, 3.2f * k) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawPath(outline, path);
        using (var white = new Pen(Color.White, 1.4f * k) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawPath(white, path);
    }

    static Icon Create(TrayBadge badge, int size)
    {
        using var bmp = Draw(badge, size);
        var h = bmp.GetHicon();
        try { return (Icon)Icon.FromHandle(h).Clone(); }
        finally { DestroyIcon(h); }
    }

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr handle);
}
