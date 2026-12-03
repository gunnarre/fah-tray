// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

namespace FahTray;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length is 2 or 3 && args[0] == "--snapshot")
            return UI.Snapshot.Run(args[1], args.Length == 3 ? args[2] : null);

        using var single = new Mutex(true, @"Local\FahTray-single-instance", out bool first);
        if (!first) return 0;

        Application.Run(new UI.TrayApp());
        return 0;
    }
}
