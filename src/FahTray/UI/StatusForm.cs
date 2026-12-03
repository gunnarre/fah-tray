// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using FahTray.Core;

namespace FahTray.UI;

/// <summary>
/// The classic status window that opens above the tray: title line, Fold / Pause /
/// Finish toolbar with total PPD, the Folding Slots table, the selected unit's details
/// and a status bar. Everything except the slots table is painted here.
/// </summary>
sealed class StatusForm : Form
{
    readonly SlotsTable table = new();
    readonly ToolTip toolTip = new();
    readonly List<(Rectangle Rect, Action Click)> hits = [];
    ClientView view = ClientView.Offline();
    Point mouse = new(-1, -1);

    // Layout, recomputed in DoLayout.
    Rectangle header, closeBox, toolbar, ppdBox, slotsBox, detailsBox, footer, footerLink;
    Rectangle[] actionButtons = [];

    public event Action<string?, RunState>? Command;
    public event Action? OpenWebControl;

    /// <summary>When the window last hid itself because it lost focus.</summary>
    public DateTime LastAutoHide { get; private set; }

    public StatusForm()
    {
        Text = "fah-tray";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        BackColor = Theme.Window;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;

        table.GroupCommand += (g, a) => Command?.Invoke(g, a);
        table.OpenWebControl += () => OpenWebControl?.Invoke();
        table.SelectionChanged += () => { DoLayout(); Invalidate(); };
        Controls.Add(table);
    }

    float K => DeviceDpi / 96f;
    int S(float v) => (int)Math.Round(v * K);

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
            cp.ExStyle |= 0x80;       // WS_EX_TOOLWINDOW: no Alt+Tab entry
            return cp;
        }
    }

    public void SetView(ClientView v)
    {
        view = v;
        table.SetView(v);
        DoLayout();
        Invalidate();
    }

    /// <summary>Shows the window above the tray, at the bottom-right of the screen with the cursor.</summary>
    public void ShowAtTray()
    {
        DoLayout();
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(area.Right - Width - S(12), area.Bottom - Height - S(12));
        Show();
        Activate();
    }

    void DoLayout()
    {
        int w = S(540), pad = S(10);
        int y = 0;
        header = new Rectangle(0, y, w, S(30));
        closeBox = new Rectangle(w - S(32), S(3), S(28), S(24));
        y = header.Bottom + S(8);

        toolbar = new Rectangle(pad, y, S(72) * 3 + S(8), S(60));
        actionButtons = Enumerable.Range(0, 3)
            .Select(i => new Rectangle(toolbar.X + i * S(76), toolbar.Y, S(72), S(60))).ToArray();
        ppdBox = new Rectangle(toolbar.Right + S(10), y - S(6), w - pad - toolbar.Right - S(10), S(66));
        y = toolbar.Bottom + S(6);

        int legend = S(9);
        int tableH = table.PreferredHeight;
        int maxTable = Screen.FromPoint(Cursor.Position).WorkingArea.Height - S(380);
        tableH = Math.Min(tableH, Math.Max(S(120), maxTable));
        slotsBox = new Rectangle(pad, y, w - 2 * pad, legend + S(10) + tableH + S(7));
        table.Bounds = new Rectangle(slotsBox.X + S(6), slotsBox.Y + legend + S(10), slotsBox.Width - S(12), tableH);
        y = slotsBox.Bottom + S(6);

        int detailRows = 7 + (SelectedUnit?.RetryText is not null ? 1 : 0);
        detailsBox = new Rectangle(pad, y, w - 2 * pad, legend + S(8) + detailRows * S(19) + S(8));
        y = detailsBox.Bottom + S(8);

        footer = new Rectangle(0, y, w, S(30));
        y = footer.Bottom;

        var size = new Size(w, y);
        if (ClientSize != size)
        {
            var bottomRight = new Point(Right, Bottom);
            ClientSize = size;
            if (Visible) Location = new Point(bottomRight.X - Width, bottomRight.Y - Height);
        }
    }

    UnitView? SelectedUnit => view.Units.FirstOrDefault(u => u.Id == table.SelectedId);

    bool Single => view.Groups.Count == 1;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        hits.Clear();

        using (var p = new Pen(Theme.WindowBorder)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);

        PaintHeader(g);
        PaintToolbar(g);

        Fieldset(g, ppdBox, "Points Per Day");
        Theme.Text(g, view.Connected ? Format.Number(view.TotalPpd) : "—", Theme.UiLarge,
            new Rectangle(ppdBox.X + S(10), ppdBox.Y + S(10), ppdBox.Width - S(20), ppdBox.Height - S(14)), Color.Black);

        string slotsTitle = "Folding Slots";
        if (Single) slotsTitle += " · " + view.Groups[0].Resources;
        Fieldset(g, slotsBox, slotsTitle);

        Fieldset(g, detailsBox, "Selected Work Unit");
        PaintDetails(g);

        PaintFooter(g);
    }

    void Fieldset(Graphics g, Rectangle r, string title)
    {
        int legendH = S(18);
        int top = r.Y + legendH / 2;
        using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, r.X, top, r.Width - 1, r.Bottom - top - 1);
        int tw = Theme.Width(title, Theme.UiTitle) + S(8);
        var lr = new Rectangle(r.X + S(8), r.Y, Math.Min(tw, r.Width - S(16)), legendH);
        using (var b = new SolidBrush(Theme.Window)) g.FillRectangle(b, lr);
        Theme.Text(g, title, Theme.UiTitle, lr, Color.Black, TextFormatFlags.HorizontalCenter, ellipsis: true);
    }

    void PaintHeader(Graphics g)
    {
        using (var b = new System.Drawing.Drawing2D.LinearGradientBrush(header, Theme.HeaderTop, Theme.HeaderBottom, 90f))
            g.FillRectangle(b, Rectangle.Inflate(header, -1, -1) with { Y = 1, Height = header.Height - 1 });
        using (var p = new Pen(Color.FromArgb(0x9a, 0x9a, 0x9a))) g.DrawLine(p, 1, header.Bottom - 1, header.Right - 2, header.Bottom - 1);

        int x = S(10);
        string name = view.Connected ? $"Client: {view.MachName}" : "Client: local";
        int nw = Theme.Width(name, Theme.UiTitle);
        Theme.Text(g, name, Theme.UiTitle, new Rectangle(x, header.Y, nw + 2, header.Height), Color.Black, TextFormatFlags.NoPadding);
        x += nw + S(8);

        x += Theme.Chip(g, view.Connected ? "Online" : "Offline", Theme.UiTitle,
            view.Connected ? Theme.Green : Theme.OfflineChip, new Point(x, header.Y + S(6)), S(18), K) + S(8);

        var state = new Rectangle(x, header.Y, closeBox.X - x - S(4), header.Height);
        Theme.Text(g, view.StateText, Theme.UiText, state, Color.Black, TextFormatFlags.NoPadding, ellipsis: true);

        if (closeBox.Contains(mouse))
            using (var b = new SolidBrush(Color.FromArgb(0xc8, 0xc8, 0xc8))) g.FillRectangle(b, closeBox);
        using (var p = new Pen(Color.FromArgb(0x33, 0x33, 0x33), 1.6f * K))
        {
            float cx = closeBox.X + closeBox.Width / 2f, cy = closeBox.Y + closeBox.Height / 2f, h = 4 * K;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawLine(p, cx - h, cy - h, cx + h, cy + h);
            g.DrawLine(p, cx + h, cy - h, cx - h, cy + h);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.Default;
        }
        hits.Add((closeBox, Hide));
    }

    void PaintToolbar(Graphics g)
    {
        var actions = new[] { RunState.Fold, RunState.Pause, RunState.Finish };
        for (int i = 0; i < 3; i++)
        {
            var a = actions[i];
            var r = actionButtons[i];
            bool pressed = view.Connected && view.MachineState == a;
            // Finish needs a group that is folding; paused groups can only be folded.
            bool enabled = view.Connected && (a != RunState.Finish || view.CanFinish);
            Theme.Bevel(g, r, pressed, enabled && r.Contains(mouse));
            var color = !enabled ? Theme.Disabled : pressed ? Color.FromArgb(0x1a, 0x1a, 0x1a) : Color.FromArgb(0x6a, 0x6a, 0x6a);
            Theme.ActionGlyph(g, a, new RectangleF(r.X + (r.Width - S(22)) / 2f, r.Y + S(9), S(22), S(22)), color, 1.4f * K * 22 / 24);
            string label = Theme.ActionLabel(a) + (Single ? "" : " all");
            Theme.Text(g, label, Theme.UiText, new Rectangle(r.X, r.Y + S(33), r.Width, S(20)),
                enabled ? Color.Black : Theme.Disabled, TextFormatFlags.HorizontalCenter);
            if (enabled) hits.Add((r, () => Command?.Invoke(null, a)));
        }
    }

    void PaintDetails(Graphics g)
    {
        var u = SelectedUnit;
        int lx = detailsBox.X + S(10), lw = S(112), vx = lx + lw + S(8);
        int vw = detailsBox.Right - S(10) - vx;
        int y = detailsBox.Y + S(18), rh = S(19);

        if (u is null)
        {
            Theme.Text(g, view.Connected ? "No work unit" : "—", Theme.UiItalic,
                new Rectangle(vx, y, vw, rh), Theme.Muted);
            return;
        }

        var grp = view.Groups.FirstOrDefault(x => x.Key == u.Group);
        void Row(string label, string value, Color? color = null)
        {
            Theme.Text(g, label, Theme.UiTitle, new Rectangle(lx, y, lw, rh), Color.Black, TextFormatFlags.Right | TextFormatFlags.NoPadding);
            Theme.Text(g, value, Theme.UiText, new Rectangle(vx, y, vw, rh), color ?? Color.Black, TextFormatFlags.NoPadding, ellipsis: true);
            y += rh;
        }

        Row("PRCG", u.Prcg);
        Row("Resources", $"{grp?.Title ?? u.Group} · {u.Description}");

        Theme.Text(g, "Status", Theme.UiTitle, new Rectangle(lx, y, lw, rh), Color.Black, TextFormatFlags.Right | TextFormatFlags.NoPadding);
        Theme.Chip(g, u.StatusText, Theme.UiText, Theme.UnitColor(u), new Point(vx, y + S(1)), rh - S(2), K, u.Kind);
        y += rh;

        Row("ETA", u.EtaPastDeadline ? u.EtaLong + " (after the deadline)" : u.EtaLong, u.EtaPastDeadline ? Theme.Warning : null);
        Row("Estimated PPD", u.Ppd is double ppd ? Format.Number(ppd) : "—");
        Row("Estimated TPF", u.Tpf);
        Row("Timeout", u.TimeoutPassed ? u.Timeout + " (passed)" : u.Timeout, u.TimeoutPassed ? Theme.Warning : null);
        if (u.RetryText is not null) Row("Upload", u.RetryText);
    }

    void PaintFooter(Graphics g)
    {
        using (var b = new SolidBrush(Theme.HeaderBottom)) g.FillRectangle(b, footer.X + 1, footer.Y, footer.Width - 2, footer.Height - 1);
        using (var p = new Pen(Theme.Line)) g.DrawLine(p, footer.X + 1, footer.Y, footer.Right - 2, footer.Y);

        const string link = "Open Web Control";
        int lw = Theme.Width(link, Theme.Ui) + S(2);
        footerLink = new Rectangle(footer.Right - S(10) - lw, footer.Y, lw, footer.Height);
        string total = view.Connected ? $"Total Estimated Points Per Day: {Format.Number(view.TotalPpd)}" : "Waiting for the client…";
        Theme.Text(g, total, Theme.Ui, new Rectangle(S(10), footer.Y, footerLink.X - S(20), footer.Height), Color.Black, TextFormatFlags.NoPadding, ellipsis: true);
        using (var f = new Font(Theme.Ui, FontStyle.Underline))
            Theme.Text(g, link, f, footerLink, footerLink.Contains(mouse) ? Color.FromArgb(0, 0, 0x80) : Theme.Link, TextFormatFlags.NoPadding);
        hits.Add((footerLink, () => OpenWebControl?.Invoke()));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var was = hits.FirstOrDefault(h => h.Rect.Contains(mouse)).Rect;
        mouse = e.Location;
        var now = hits.FirstOrDefault(h => h.Rect.Contains(mouse)).Rect;
        Cursor = now.IsEmpty ? Cursors.Default : Cursors.Hand;
        if (was != now) Invalidate();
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
        if (e.Button == MouseButtons.Left)
            hits.FirstOrDefault(h => h.Rect.Contains(e.Location)).Click?.Invoke();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) Hide();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        // A flyout closes when you click elsewhere, like the clock or volume flyouts.
        if (Visible)
        {
            LastAutoHide = DateTime.UtcNow;
            Hide();
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Closing (Alt+F4) only hides it; the tray app owns the window.
        if (e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
        }
        base.OnFormClosing(e);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        DoLayout();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) toolTip.Dispose();
        base.Dispose(disposing);
    }
}
