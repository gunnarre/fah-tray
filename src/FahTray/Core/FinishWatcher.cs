// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

namespace FahTray.Core;

/// <summary>
/// Tells when a Finish of the whole machine has completed. Finish on every group arms
/// it; each group pauses itself when its last unit is done (Group.cpp), so groups finish
/// one by one. Fires once every group is paused and no unit is folding. Folding any group
/// again, or pausing while units are still folding, cancels it.
/// </summary>
public sealed class FinishWatcher
{
    public bool Armed { get; private set; }

    /// <summary>Feed every new view; returns true once when the finish has completed.</summary>
    public bool Update(ClientView view)
    {
        if (!view.Connected) return false; // wait for the client to come back
        if (view.Groups.Count > 0 && view.AllState == RunState.Finish) { Armed = true; return false; }
        if (!Armed) return false;

        if (view.AllStopped) { Armed = false; return true; }
        bool stillFinishing = view.Groups.All(g => g.State != RunState.Fold) &&
                              view.Groups.Any(g => g.State == RunState.Finish);
        if (!stillFinishing) Armed = false;
        return false;
    }
}
