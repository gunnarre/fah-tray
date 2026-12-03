// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Drawing.Drawing2D;
using FahTray.Core;

namespace FahTray.UI;

/// <summary>Colours, fonts and small drawing helpers for the classic (FAHControl v7) look.</summary>
static class Theme
{
    static Color C(string hex) => ColorTranslator.FromHtml(hex);

    public static readonly Color Window = C("#dcdcdc");
    public static readonly Color WindowBorder = C("#7a7a7a");
    public static readonly Color HeaderTop = C("#ececec");
    public static readonly Color HeaderBottom = C("#d2d2d2");
    public static readonly Color Line = C("#a8a8a8");
    public static readonly Color GridLine = C("#c4c4c4");
    public static readonly Color RowLine = C("#e4e4e4");
    public static readonly Color TableHeader = C("#ececec");
    public static readonly Color GroupRow = C("#f2f2f2");
    public static readonly Color GroupRowLine = C("#dddddd");
    public static readonly Color Selected = C("#a9a9a9");
    public static readonly Color Muted = C("#595959");
    public static readonly Color ProgressFill = C("#46668a");
    public static readonly Color ProgressTrack = C("#ececec");
    public static readonly Color ButtonFace = C("#e6e6e6");
    public static readonly Color ButtonPressed = C("#c4c4c4");
    public static readonly Color ButtonEdge = C("#8a8a8a");
    public static readonly Color Link = C("#0000cc");
    public static readonly Color FailedLine = C("#ffe3df");
    public static readonly Color FailedText = C("#a01e10");
    public static readonly Color Warning = C("#c0392b");

    public static readonly Color Green = C("#2fe02f");
    public static readonly Color Teal = C("#00cc99"); // Web Control's finishing colour
    public static readonly Color Orange = C("#ffb347");
    public static readonly Color Blue = C("#8fd0ff");
    public static readonly Color Amber = C("#ffd36b");
    public static readonly Color Red = C("#ff6b5b");
    public static readonly Color Neutral = C("#e0e0e0");
    public static readonly Color Disabled = C("#a8a8a8");
    public static readonly Color OfflineChip = C("#b8b8b8");

    public static readonly Font Ui = new("Segoe UI", 9f);
    public static readonly Font UiBold = new("Segoe UI", 9f, FontStyle.Bold);
    public static readonly Font UiTitle = new("Segoe UI", 9.75f, FontStyle.Bold);
    public static readonly Font UiText = new("Segoe UI", 9.75f);
    public static readonly Font UiSmall = new("Segoe UI", 8.25f);
    public static readonly Font UiItalic = new("Segoe UI", 9f, FontStyle.Italic);
    public static readonly Font UiLarge = new("Segoe UI", 15f);
    public static readonly Font Mono = new("Consolas", 9f);
    public static readonly Font MonoSmall = new("Consolas", 8.25f);

    public static Color StatusColor(StatusKind kind) => kind switch
    {
        StatusKind.Running => Green,
        StatusKind.Paused => Orange,
        StatusKind.Transfer => Blue,
        StatusKind.Wait => Amber,
        StatusKind.Failed => Red,
        _ => Neutral,
    };

    public static Color UnitColor(UnitView u) => u.Finishing ? Teal : StatusColor(u.Kind);

    public static (string Text, Color Color) GroupChip(GroupView g) =>
        g.Failed ? ("Failed", Red) : g.State switch
        {
            RunState.Pause => ("Paused", Orange),
            RunState.Finish => ("Finishing", Teal),
            _ => ("Folding", Green),
        };

    const TextFormatFlags Base = TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;

    public static void Text(Graphics g, string text, Font font, Rectangle r, Color color,
        TextFormatFlags align = TextFormatFlags.Left, bool ellipsis = false)
    {
        var flags = Base | align | (ellipsis ? TextFormatFlags.EndEllipsis : 0);
        TextRenderer.DrawText(g, text, font, r, color, flags);
    }

    public static int Width(string text, Font font) =>
        TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width;

    /// <summary>A text chip: coloured box behind the label, optional icon before it.</summary>
    public static int Chip(Graphics g, string text, Font font, Color back, Point at, int height, float k,
        StatusKind? icon = null)
    {
        int pad = (int)Math.Round(3 * k);
        int iconW = icon is StatusKind.Wait or StatusKind.Failed ? (int)Math.Round(12 * k) : 0;
        int w = Width(text, font) + 2 * pad + iconW;
        var r = new Rectangle(at.X, at.Y, w, height);
        using (var b = new SolidBrush(back)) g.FillRectangle(b, r);
        if (iconW > 0) StatusIcon(g, icon!.Value, new Rectangle(r.X + pad, r.Y, iconW, height), k);
        Text(g, text, font, new Rectangle(r.X + pad + iconW, r.Y, w - 2 * pad - iconW, height), Color.Black,
            TextFormatFlags.Left | TextFormatFlags.NoPadding);
        return w;
    }

    /// <summary>Clock for waiting, cross for failed: state isn't carried by colour alone.</summary>
    static void StatusIcon(Graphics g, StatusKind kind, Rectangle box, float k)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float d = 9 * k, x = box.X, y = box.Y + (box.Height - d) / 2f;
        using var pen = new Pen(Color.Black, Math.Max(1, 1.2f * k));
        if (kind == StatusKind.Wait)
        {
            g.DrawEllipse(pen, x, y, d, d);
            float cx = x + d / 2, cy = y + d / 2;
            g.DrawLine(pen, cx, cy, cx, y + 2 * k);
            g.DrawLine(pen, cx, cy, cx + 2.2f * k, cy);
        }
        else
        {
            pen.Width = Math.Max(1.2f, 1.6f * k);
            g.DrawLine(pen, x + 1 * k, y + 1 * k, x + d - 1 * k, y + d - 1 * k);
            g.DrawLine(pen, x + d - 1 * k, y + 1 * k, x + 1 * k, y + d - 1 * k);
        }
        g.SmoothingMode = old;
    }

    /// <summary>Raised (or sunken when pressed) classic button face.</summary>
    public static void Bevel(Graphics g, Rectangle r, bool pressed, bool hot)
    {
        using (var b = new SolidBrush(pressed ? ButtonPressed : hot ? Color.FromArgb(0xf0, 0xf0, 0xf0) : ButtonFace))
            g.FillRectangle(b, r);
        var light = pressed ? WindowBorder : Color.White;
        var dark = pressed ? Color.White : WindowBorder;
        using var pl = new Pen(light);
        using var pd = new Pen(dark);
        using var po = new Pen(ButtonEdge);
        g.DrawRectangle(po, r.X, r.Y, r.Width - 1, r.Height - 1);
        g.DrawLine(pl, r.X + 1, r.Y + 1, r.Right - 2, r.Y + 1);
        g.DrawLine(pl, r.X + 1, r.Y + 1, r.X + 1, r.Bottom - 2);
        g.DrawLine(pd, r.X + 1, r.Bottom - 2, r.Right - 2, r.Bottom - 2);
        g.DrawLine(pd, r.Right - 2, r.Y + 1, r.Right - 2, r.Bottom - 2);
    }

    /// <summary>Fold (play), Pause (bars) or Finish (play + bar) glyph centred in box.</summary>
    public static void ActionGlyph(Graphics g, RunState action, RectangleF box, Color color, float stroke)
    {
        var old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Math.Min(box.Width, box.Height) / 24f;
        float ox = box.X + (box.Width - 24 * s) / 2, oy = box.Y + (box.Height - 24 * s) / 2;
        PointF P(float x, float y) => new(ox + x * s, oy + y * s);
        using var pen = new Pen(color, stroke) { LineJoin = LineJoin.Round };
        switch (action)
        {
            case RunState.Fold:
                g.DrawPolygon(pen, new[] { P(7, 4), P(19, 12), P(7, 20) });
                break;
            case RunState.Pause:
                g.DrawRectangle(pen, ox + 6 * s, oy + 4 * s, 4 * s, 16 * s);
                g.DrawRectangle(pen, ox + 14 * s, oy + 4 * s, 4 * s, 16 * s);
                break;
            default:
                g.DrawPolygon(pen, new[] { P(5, 4), P(15, 12), P(5, 20) });
                g.DrawRectangle(pen, ox + 16 * s, oy + 4 * s, 3 * s, 16 * s);
                break;
        }
        g.SmoothingMode = old;
    }

    public static string ActionLabel(RunState a) => a switch
    {
        RunState.Fold => "Fold",
        RunState.Pause => "Pause",
        _ => "Finish",
    };

    public static string ActionCommand(RunState a) => a switch
    {
        RunState.Fold => "fold",
        RunState.Pause => "pause",
        _ => "finish",
    };
}
