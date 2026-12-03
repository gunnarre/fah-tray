// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using FahTray.Core;

namespace FahTray.UI;

/// <summary>
/// The "Folding Slots" table: a heading per resource group (with its state chip and
/// Fold / Pause / Finish buttons), a failure line when the client paused the group,
/// and a row per work unit. With a single group the heading is left out.
/// </summary>
sealed class SlotsTable : Control
{
    abstract record Row(int Height);
    sealed record HeadingRow(GroupView Group, int H) : Row(H);
    // A pale red line with an Open Web Control link, under a group the client paused.
    sealed record AlertRow(string Text, int H) : Row(H);
    sealed record EmptyRow(string Text, int H) : Row(H);
    sealed record UnitRow(UnitView Unit, int H) : Row(H);

    readonly List<Row> rows = [];
    readonly List<(Rectangle Rect, Action Click)> hits = [];
    readonly List<(Rectangle Rect, string Tip)> tips = [];
    readonly ToolTip toolTip = new() { InitialDelay = 300, ReshowDelay = 100 };
    string? shownTip;
    Point mouse = new(-1, -1);

    ClientView view = ClientView.Offline();

    public string? SelectedId { get; private set; }

    public event Action<string?, RunState>? GroupCommand;
    public event Action? OpenWebControl;
    public event Action? SelectionChanged;

    public SlotsTable()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
    }

    float K => DeviceDpi / 96f;
    int S(float v) => (int)Math.Round(v * K);

    public void SetView(ClientView v)
    {
        view = v;
        rows.Clear();
        int unitH = S(22), headH = S(32), lineH = S(24);

        if (!v.Connected)
            rows.Add(new EmptyRow("Not connected to the Folding@home client (127.0.0.1:7396).", unitH));
        else if (v.Groups.Count == 0)
            rows.Add(new EmptyRow("The client has no resource groups.", unitH));
        else
        {
            bool single = v.Groups.Count == 1;
            foreach (var g in v.Groups)
            {
                if (!single) rows.Add(new HeadingRow(g, headH));
                if (g.Failed) rows.Add(new AlertRow(g.FailedText!, lineH));
                if (g.Units.Count == 0) rows.Add(new EmptyRow("No work unit", unitH));
                foreach (var u in g.Units) rows.Add(new UnitRow(u, unitH));
            }
        }

        var ids = v.Units.Select(u => u.Id).ToList();
        var old = SelectedId;
        if (SelectedId is null || !ids.Contains(SelectedId)) SelectedId = ids.FirstOrDefault();
        if (old != SelectedId) SelectionChanged?.Invoke();
        Invalidate();
    }

    public int PreferredHeight => S(22) + rows.Sum(r => r.Height) + 2;

    // Column widths from the mockup; Description takes the rest.
    int[] Columns(int width)
    {
        int[] fixedW = [S(52), S(100), 0, S(104), S(62), S(74)];
        fixedW[2] = Math.Max(S(40), width - fixedW.Sum());
        return fixedW;
    }

    static readonly string[] Headers = ["Project", "Status", "Description", "Progress", "ETA", "PPD"];

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        hits.Clear();
        tips.Clear();
        int w = ClientSize.Width - 2;
        var cols = Columns(w);

        using (var border = new Pen(Theme.WindowBorder))
            g.DrawRectangle(border, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

        // Header row.
        int y = 1, hh = S(22);
        using (var b = new SolidBrush(Theme.TableHeader)) g.FillRectangle(b, 1, y, w, hh);
        using (var p = new Pen(Theme.Line)) g.DrawLine(p, 1, y + hh - 1, w, y + hh - 1);
        int x = 1;
        for (int i = 0; i < cols.Length; i++)
        {
            Theme.Text(g, Headers[i], Theme.Ui, new Rectangle(x + S(4), y, cols[i] - S(6), hh), Color.Black);
            if (i < cols.Length - 1)
                using (var p = new Pen(Theme.GridLine)) g.DrawLine(p, x + cols[i] - 1, y, x + cols[i] - 1, y + hh - 2);
            x += cols[i];
        }
        y += hh;

        foreach (var row in rows)
        {
            var r = new Rectangle(1, y, w, row.Height);
            switch (row)
            {
                case HeadingRow h: PaintHeading(g, h.Group, r); break;
                case AlertRow a: PaintAlert(g, a.Text, r); break;
                case EmptyRow em:
                    Theme.Text(g, em.Text, Theme.UiItalic, new Rectangle(r.X + S(56), r.Y, r.Width - S(60), r.Height), Theme.Muted, ellipsis: true);
                    using (var p = new Pen(Theme.RowLine)) g.DrawLine(p, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
                    break;
                case UnitRow u: PaintUnit(g, u.Unit, r, cols); break;
            }
            y += row.Height;
        }
    }

    void PaintHeading(Graphics g, GroupView grp, Rectangle r)
    {
        using (var b = new SolidBrush(Theme.GroupRow)) g.FillRectangle(b, r);
        using (var p = new Pen(Theme.GroupRowLine))
        {
            g.DrawLine(p, r.X, r.Y, r.Right, r.Y);
            g.DrawLine(p, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
        }

        // Buttons from the right.
        int bh = S(24), bx = r.Right - S(4);
        var actions = new[] { RunState.Finish, RunState.Pause, RunState.Fold };
        foreach (var a in actions)
        {
            string label = Theme.ActionLabel(a);
            int bw = S(12) + S(4) + Theme.Width(label, Theme.Ui) + S(14);
            bx -= bw;
            var br = new Rectangle(bx, r.Y + (r.Height - bh) / 2, bw, bh);
            bool pressed = grp.State == a && !grp.Failed;
            // A paused group can only be folded, as in Web Control: Finish does nothing to it.
            bool enabled = !(a == RunState.Finish && grp.State == RunState.Pause);
            Theme.Bevel(g, br, pressed, enabled && br.Contains(mouse));
            Theme.ActionGlyph(g, a, new RectangleF(br.X + S(7), br.Y + (bh - S(12)) / 2f, S(12), S(12)),
                !enabled ? Theme.Disabled : pressed ? Color.FromArgb(0x1a, 0x1a, 0x1a) : Color.FromArgb(0x6a, 0x6a, 0x6a), 2 * K * 12 / 24);
            Theme.Text(g, label, Theme.Ui, new Rectangle(br.X + S(23), br.Y, bw - S(25), bh), enabled ? Color.Black : Theme.Disabled);
            var key = grp.Key;
            if (enabled) hits.Add((br, () => GroupCommand?.Invoke(key, a)));
            bx -= S(2);
        }

        // Title and chip on the left, ellipsised to fit before the buttons.
        int tx = r.X + S(6);
        var (chip, chipColor) = Theme.GroupChip(grp);
        int chipW = Theme.Width(chip, Theme.UiSmall) + S(6);
        int maxTitle = Math.Max(S(40), bx - tx - chipW - S(14));
        int titleW = Math.Min(Theme.Width(grp.Heading, Theme.UiBold) + S(2), maxTitle);
        var titleRect = new Rectangle(tx, r.Y, titleW, r.Height);
        Theme.Text(g, grp.Heading, Theme.UiBold, titleRect, Color.FromArgb(0x33, 0x33, 0x33), TextFormatFlags.NoPadding, ellipsis: true);
        Theme.Chip(g, chip, Theme.UiSmall, chipColor, new Point(tx + titleW + S(6), r.Y + (r.Height - S(16)) / 2), S(16), K);

        if (grp.ResourcesTooltip.Length > 0 || titleW < Theme.Width(grp.Heading, Theme.UiBold))
            tips.Add((titleRect, grp.ResourcesTooltip.Length > 0 ? $"{grp.Heading}\n{grp.ResourcesTooltip}" : grp.Heading));
    }

    void PaintAlert(Graphics g, string message, Rectangle r)
    {
        using (var b = new SolidBrush(Theme.FailedLine)) g.FillRectangle(b, r);
        using (var p = new Pen(Theme.RowLine)) g.DrawLine(p, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
        const string link = "Open Web Control";
        int lw = Theme.Width(link, Theme.Ui) + S(4);
        var lr = new Rectangle(r.Right - lw - S(6), r.Y, lw, r.Height);
        var text = new Rectangle(r.X + S(6), r.Y, lr.X - r.X - S(12), r.Height);
        Theme.Text(g, message, Theme.Ui, text, Theme.FailedText, ellipsis: true);
        using (var f = new Font(Theme.Ui, FontStyle.Underline))
            Theme.Text(g, link, f, lr, Theme.Link);
        hits.Add((lr, () => OpenWebControl?.Invoke()));
        tips.Add((text, message));
    }

    void PaintUnit(Graphics g, UnitView u, Rectangle r, int[] cols)
    {
        bool sel = u.Id == SelectedId;
        using (var b = new SolidBrush(sel ? Theme.Selected : Color.White)) g.FillRectangle(b, r);
        using (var p = new Pen(Theme.RowLine)) g.DrawLine(p, r.X, r.Bottom - 1, r.Right, r.Bottom - 1);
        var fg = sel ? Color.White : Color.Black;
        int x = r.X, pad = S(4);
        Rectangle Cell(int i) { var c = new Rectangle(x + pad, r.Y, cols[i] - 2 * pad, r.Height); return c; }

        Theme.Text(g, u.Project, Theme.Mono, Cell(0), fg, TextFormatFlags.NoPadding);
        x += cols[0];

        var sc = Cell(1);
        int chipH = S(16);
        g.SetClip(new Rectangle(x, r.Y, cols[1], r.Height));
        Theme.Chip(g, u.StatusText, Theme.Mono, Theme.UnitColor(u), new Point(sc.X - S(2), r.Y + (r.Height - chipH) / 2), chipH, K, u.Kind);
        g.ResetClip();
        x += cols[1];

        Theme.Text(g, u.Description, Theme.Mono, Cell(2), fg, TextFormatFlags.NoPadding, ellipsis: true);
        tips.Add((new Rectangle(x, r.Y, cols[2], r.Height), u.Description));
        x += cols[2];

        if (u.Progress is double prog)
        {
            var bar = new Rectangle(x + pad, r.Y + S(3), cols[3] - 2 * pad, r.Height - S(6));
            using (var b = new SolidBrush(Theme.ProgressTrack)) g.FillRectangle(b, bar);
            int fill = (int)Math.Round(bar.Width * prog);
            using (var b = new SolidBrush(Theme.ProgressFill)) g.FillRectangle(b, bar.X, bar.Y, fill, bar.Height);
            using (var p = new Pen(Theme.ButtonEdge)) g.DrawRectangle(p, bar.X, bar.Y, bar.Width - 1, bar.Height - 1);
            // Text is white over the fill and dark over the empty track, so it stays
            // readable wherever the edge of the fill falls.
            var font = u.Kind == StatusKind.Wait ? Theme.UiSmall : Theme.MonoSmall;
            // GDI+ text, because GDI text (TextRenderer) doesn't reliably honour the clip.
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            var oldHint = g.TextRenderingHint;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var dark = new SolidBrush(Color.FromArgb(0x1a, 0x1a, 0x1a)))
            {
                g.SetClip(new Rectangle(bar.X + fill, bar.Y, bar.Width - fill, bar.Height));
                g.DrawString(u.ProgressText, font, dark, bar, fmt);
            }
            g.SetClip(new Rectangle(bar.X, bar.Y, fill, bar.Height));
            g.DrawString(u.ProgressText, font, Brushes.White, bar, fmt);
            g.ResetClip();
            g.TextRenderingHint = oldHint;
        }
        else Theme.Text(g, "—", Theme.Mono, Cell(3), fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        x += cols[3];

        var etaColor = u.EtaPastDeadline ? (sel ? Color.MistyRose : Theme.Warning) : fg;
        Theme.Text(g, u.Eta, Theme.Mono, Cell(4), etaColor, TextFormatFlags.NoPadding);
        if (u.EtaPastDeadline) tips.Add((new Rectangle(x, r.Y, cols[4], r.Height), "May not finish before the deadline"));
        x += cols[4];

        Theme.Text(g, u.Ppd is double ppd ? Format.Number(ppd) : "—", Theme.Mono, Cell(5), fg,
            TextFormatFlags.Right | TextFormatFlags.NoPadding);

        var id = u.Id;
        hits.Add((r, () =>
        {
            if (SelectedId == id) return;
            SelectedId = id;
            Invalidate();
            SelectionChanged?.Invoke();
        }));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        mouse = e.Location;
        bool hand = hits.Any(h => h.Rect.Contains(e.Location));
        Cursor = hand ? Cursors.Hand : Cursors.Default;

        var tip = tips.LastOrDefault(t => t.Rect.Contains(e.Location)).Tip;
        if (tip != shownTip)
        {
            shownTip = tip;
            toolTip.SetToolTip(this, tip ?? "");
        }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        mouse = new Point(-1, -1);
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        // Buttons and links are added before the row they sit in, so take the first match
        // for headings; unit rows have no inner targets.
        var hit = hits.FirstOrDefault(h => h.Rect.Contains(e.Location));
        hit.Click?.Invoke();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) toolTip.Dispose();
        base.Dispose(disposing);
    }
}
