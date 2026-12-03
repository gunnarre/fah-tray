// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using FahTray.Core;

namespace FahTray.UI;

/// <summary>
/// <c>FahTray --snapshot &lt;folder&gt; [state.json]</c>: reads the client's state once, then saves the
/// status window and every tray badge as PNGs. For checking the look without clicking
/// through the tray; it never sends commands.
/// </summary>
static class Snapshot
{
    public static int Run(string folder, string? stateFile = null)
    {
        Directory.CreateDirectory(folder);

        using var conn = new FahConnection();
        ClientView view;
        if (stateFile is not null)
        {
            // A saved state message instead of the live client.
            var state = new ClientState();
            state.ApplyMessage(File.ReadAllText(stateFile));
            view = ClientView.Build(state.Root, true, DateTimeOffset.UtcNow);
        }
        else
        {
            conn.Start();
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (!conn.Connected && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(20);
            }
            view = ClientView.Build(conn.State.Root, conn.Connected, DateTimeOffset.UtcNow);
        }
        using (var form = new StatusForm())
        {
            form.SetView(view);
            form.CreateControl();
            using var bmp = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
            // DrawToBitmap leaves out child controls of a form that was never shown.
            foreach (Control c in form.Controls)
            {
                using var part = new Bitmap(c.Width, c.Height);
                c.DrawToBitmap(part, new Rectangle(Point.Empty, c.Size));
                using var g = Graphics.FromImage(bmp);
                g.DrawImage(part, c.Location);
            }
            bmp.Save(Path.Combine(folder, "status.png"));
        }

        var badges = Enum.GetValues<TrayBadge>().Reverse().ToArray();
        foreach (int size in new[] { 16, 24, 32 })
        {
            using var strip = new Bitmap(badges.Length * (size + 8) + 8, size + 16);
            using var g = Graphics.FromImage(strip);
            g.Clear(Color.FromArgb(0x20, 0x20, 0x20));
            for (int i = 0; i < badges.Length; i++)
            {
                using var icon = TrayIcons.Draw(badges[i], size);
                g.DrawImage(icon, 8 + i * (size + 8), 8);
            }
            strip.Save(Path.Combine(folder, $"tray-{size}.png"));
        }

        Console.WriteLine(view.Connected ? "connected" : "offline");
        return 0;
    }
}
