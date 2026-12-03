// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Nodes;
using FahTray.Core;

namespace FahTray.Tests;

/// <summary>
/// Fold / Pause / Finish rules. The toolbar, the group buttons and the tray menu all send
/// through ClientView.CommandTargets, so these cover every entry point.
/// </summary>
public class CommandTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T16:00:00Z");

    // Fixture: default group and CPU paused, Nvidia and Ellesmere folding.
    static JsonObject Fixture() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "state.json")))!.AsObject();

    static void Update(JsonObject root, string update) =>
        ClientState.ApplyUpdate(root, JsonNode.Parse(update)!.AsArray());

    static ClientView Build(JsonObject root) => ClientView.Build(root, true, Now);

    [Fact]
    public void FinishAllIsOneCommandForAllGroups()
    {
        // One command without a group: per-group commands sent together would be
        // dropped by the client after the first (same timestamp second).
        var v = Build(Fixture());
        Assert.Null(v.CommandTargets(null, RunState.Finish));
    }

    [Fact]
    public void FinishOnAPausedGroupSendsNothing()
    {
        var v = Build(Fixture());
        Assert.Empty(v.CommandTargets("CPU", RunState.Finish)!);
        Assert.Empty(v.CommandTargets("", RunState.Finish)!);
        Assert.Equal(["Nvidia"], v.CommandTargets("Nvidia", RunState.Finish));
    }

    [Fact]
    public void FoldAndPauseGoToTheGroupOrToAll()
    {
        var v = Build(Fixture());
        Assert.Null(v.CommandTargets(null, RunState.Fold));
        Assert.Null(v.CommandTargets(null, RunState.Pause));
        Assert.Equal(["CPU"], v.CommandTargets("CPU", RunState.Fold));
        Assert.Equal([""], v.CommandTargets("", RunState.Pause));
    }

    [Fact]
    public void APausedGroupWithFinishSetStaysPaused()
    {
        // What the client does with Finish on a paused group: finish set, still paused.
        var root = Fixture();
        Update(root, """["groups","Nvidia","config","paused",true]""");
        Update(root, """["groups","Nvidia","config","finish",true]""");
        Update(root, """["units",0,"pause_reason","Paused by user"]""");
        var v = Build(root);
        var g = v.Groups.Single(x => x.Key == "Nvidia");
        Assert.Equal(RunState.Pause, g.State);
        var u = g.Units.Single();
        Assert.Equal("Paused", u.StatusText);
        Assert.False(u.Finishing);
    }

    [Fact]
    public void FinishIsPressedWhenFoldingGroupsFinishAndTheRestArePaused()
    {
        var root = Fixture();
        Assert.Null(Build(root).MachineState);
        Update(root, """["groups","Nvidia","config","finish",true]""");
        Update(root, """["groups","Ellesmere","config","finish",true]""");
        var v = Build(root);
        Assert.Equal(RunState.Finish, v.MachineState);
        Assert.True(v.CanFinish);
    }

    [Fact]
    public void NothingToFinishWhenAllArePaused()
    {
        var root = Fixture();
        Update(root, """["groups","Nvidia","config","paused",true]""");
        Update(root, """["groups","Ellesmere","config","paused",true]""");
        var v = Build(root);
        Assert.Equal(RunState.Pause, v.MachineState);
        Assert.False(v.CanFinish); // Finish all is greyed out
    }

    [Fact]
    public void CommandTimesAreAtLeastASecondApart()
    {
        var t0 = new DateTime(2026, 12, 3, 12, 0, 0, 900, DateTimeKind.Utc);
        Assert.Equal(t0, FahConnection.NextCommandTime(t0, null));
        // A second command 50 ms later moves to the next whole second.
        var t1 = FahConnection.NextCommandTime(t0.AddMilliseconds(50), t0);
        Assert.Equal(t0.AddSeconds(1), t1);
        Assert.True(t1.Second > t0.Second);
        // Later commands use the clock again.
        var later = t0.AddSeconds(10);
        Assert.Equal(later, FahConnection.NextCommandTime(later, t1));
    }

    [Fact]
    public void FinishWithSomeGroupsAlreadyPausedIsAnnouncedWhenDone()
    {
        var w = new FinishWatcher();
        var root = Fixture();
        Update(root, """["groups","Nvidia","config","finish",true]""");
        Update(root, """["groups","Ellesmere","config","finish",true]""");
        Assert.False(w.Update(Build(root)));
        Assert.True(w.Armed);

        // Both finish: the client pauses each group and the units leave RUN.
        foreach (var name in new[] { "Nvidia", "Ellesmere" })
        {
            Update(root, $$"""["groups","{{name}}","config","paused",true]""");
            Update(root, $$"""["groups","{{name}}","config","finish",false]""");
        }
        var units = root["units"]!.AsArray();
        while (units.Count > 0) units.RemoveAt(0);
        Assert.True(w.Update(Build(root)));
    }
}
