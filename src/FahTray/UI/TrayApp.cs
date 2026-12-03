// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Diagnostics;
using FahTray.Core;
using Microsoft.Win32;

namespace FahTray.UI;

/// <summary>The tray icon, its menu, the status window and the connection to the client.</summary>
sealed class TrayApp : ApplicationContext
{
    public const string WebControlUrl = "http://127.0.0.1:7396";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string SettingsKey = @"Software\FahTray";
    const string AppName = "FahTray";

    readonly FahConnection connection;
    readonly NotifyIcon tray;
    readonly StatusForm form = new();
    readonly System.Windows.Forms.Timer tick = new() { Interval = 1000 };
    readonly ToolStripMenuItem foldItem, pauseItem, finishItem, startupItem, notifyErrorsItem, notifyFinishItem;

    ClientView view = ClientView.Offline();
    TrayBadge? shownBadge;
    int shownIconSize;
    string? notifiedFailure;   // the failure last announced, so each is announced once
    readonly FinishWatcher finishWatcher = new();

    public TrayApp()
    {
        // Make sure the form's handle exists so the connection posts to this UI thread.
        _ = form.Handle;
        connection = new FahConnection();

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Show status", null, (_, _) => ShowStatus()) { Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add("Open Web Control", null, (_, _) => OpenWebControl());
        menu.Items.Add(new ToolStripSeparator());
        foldItem = new ToolStripMenuItem("Fold", null, (_, _) => Send(null, RunState.Fold));
        pauseItem = new ToolStripMenuItem("Pause", null, (_, _) => Send(null, RunState.Pause));
        finishItem = new ToolStripMenuItem("Finish and stop", null, (_, _) => Send(null, RunState.Finish));
        menu.Items.AddRange([foldItem, pauseItem, finishItem]);
        menu.Items.Add(new ToolStripSeparator());
        startupItem = new ToolStripMenuItem("Start with Windows", null, (_, _) => ToggleStartup());
        notifyErrorsItem = new ToolStripMenuItem("Notify on errors", null, (_, _) => Toggle(ErrorsSetting));
        notifyFinishItem = new ToolStripMenuItem("Notify when Finish completes", null, (_, _) => Toggle(FinishSetting));
        menu.Items.AddRange([startupItem, notifyErrorsItem, notifyFinishItem]);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit tray app (folding keeps running)", null, (_, _) => Quit());
        menu.Opening += (_, _) => UpdateMenu();

        tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ToggleStatus(); };
        tray.BalloonTipClicked += (_, _) => ShowStatus();

        form.Command += Send;
        form.OpenWebControl += OpenWebControl;

        connection.Changed += Refresh;
        tick.Tick += (_, _) => Refresh();
        tick.Start();

        Refresh();
        connection.Start();
    }

    void Refresh()
    {
        view = ClientView.Build(connection.State.Root, connection.Connected, DateTimeOffset.UtcNow);

        int size = SystemInformation.SmallIconSize.Width;
        if (shownBadge != view.Badge || shownIconSize != size)
        {
            tray.Icon = TrayIcons.Get(view.Badge, size);
            shownBadge = view.Badge;
            shownIconSize = size;
        }
        tray.Text = view.Tooltip.Length <= 127 ? view.Tooltip : view.Tooltip[..127];

        NotifyFailure();
        NotifyFinished();
        if (form.Visible) form.SetView(view);
    }

    /// <summary>Announces a red error (tray badge Failed) once, when it first appears.</summary>
    void NotifyFailure()
    {
        if (!view.Connected) return; // keep the last one across a reconnect
        var reason = view.FailureReason;
        if (reason is not null && reason != notifiedFailure && Setting(ErrorsSetting))
            tray.ShowBalloonTip(10000, "fah-tray: error",
                reason + "\nClick for details; Web Control has the log.", ToolTipIcon.Error);
        notifiedFailure = reason;
    }

    /// <summary>After Finish on every group, announces when folding has stopped.</summary>
    void NotifyFinished()
    {
        if (!finishWatcher.Update(view) || !Setting(FinishSetting)) return;

        int uploading = view.Units.Count(u => u.Result is null && !u.IsFoldingSlot);
        tray.ShowBalloonTip(10000, "Folding finished",
            "All work units are done and folding has stopped." +
            (uploading > 0 ? $" {uploading} result{(uploading == 1 ? " is" : "s are")} still uploading." : ""),
            ToolTipIcon.Info);
    }

    void UpdateMenu()
    {
        bool on = view.Connected;
        foldItem.Enabled = pauseItem.Enabled = on;
        finishItem.Enabled = on && view.CanFinish;
        foldItem.Checked = on && view.MachineState == RunState.Fold;
        pauseItem.Checked = on && view.MachineState == RunState.Pause;
        finishItem.Checked = on && view.MachineState == RunState.Finish;
        startupItem.Checked = StartupEnabled;
        notifyErrorsItem.Checked = Setting(ErrorsSetting);
        notifyFinishItem.Checked = Setting(FinishSetting);
    }

    /// <summary>
    /// Every Fold / Pause / Finish goes through here: the toolbar, the group buttons and
    /// the tray menu alike, so they all behave the same.
    /// </summary>
    void Send(string? group, RunState action)
    {
        var command = Theme.ActionCommand(action);
        if (view.CommandTargets(group, action) is { } groups)
            foreach (var g in groups) _ = connection.SendStateAsync(command, g);
        else
            _ = connection.SendStateAsync(command, null);
    }

    void ToggleStatus()
    {
        // Clicking the tray icon while the window is open first takes its focus away,
        // which hides it; don't open it again on the same click.
        if (form.Visible || (DateTime.UtcNow - form.LastAutoHide).TotalMilliseconds < 400) form.Hide();
        else ShowStatus();
    }

    void ShowStatus()
    {
        form.SetView(view);
        form.ShowAtTray();
    }

    static void OpenWebControl()
    {
        try { Process.Start(new ProcessStartInfo(WebControlUrl) { UseShellExecute = true }); }
        catch (Exception) { }
    }

    static bool StartupEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppName) is string;
        }
    }

    static void ToggleStartup()
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (key.GetValue(AppName) is string) key.DeleteValue(AppName, false);
        else key.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
    }

    const string ErrorsSetting = "NotifyErrors";
    const string FinishSetting = "NotifyFinished";

    /// <summary>A checkbox setting under HKCU\Software\FahTray; on unless set to 0.</summary>
    static bool Setting(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(SettingsKey);
        return key?.GetValue(name) is not int v || v != 0;
    }

    static void Toggle(string name)
    {
        bool on = Setting(name);
        using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
        key.SetValue(name, on ? 0 : 1, RegistryValueKind.DWord);
    }

    void Quit()
    {
        tick.Stop();
        tray.Visible = false;
        connection.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tick.Dispose();
            tray.Dispose();
            form.Dispose();
            connection.Dispose();
        }
        base.Dispose(disposing);
    }
}
