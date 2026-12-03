// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Nodes;
using FahTray.Core;

namespace FahTray.Tests;

public class NotificationTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T16:00:00Z");

    static JsonObject Fixture() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "state.json")))!.AsObject();

    static void Update(JsonObject root, string update) =>
        ClientState.ApplyUpdate(root, JsonNode.Parse(update)!.AsArray());

    static ClientView Build(JsonObject root) => ClientView.Build(root, true, Now);

    static JsonObject TwoFoldingGroups()
    {
        var root = Fixture();
        var groups = root["groups"]!.AsObject();
        groups.Remove("");
        groups.Remove("CPU");
        return root;
    }

    static void SetGroup(JsonObject root, string group, bool paused, bool finish)
    {
        Update(root, $$"""["groups","{{group}}","config","paused",{{(paused ? "true" : "false")}}]""");
        Update(root, $$"""["groups","{{group}}","config","finish",{{(finish ? "true" : "false")}}]""");
    }

    [Fact]
    public void FailureReasonNamesTheGroupOrUnit()
    {
        var root = Fixture();
        Assert.Null(Build(root).FailureReason);

        Update(root, """["units",0,"result","expired"]""");
        Assert.Equal("Work unit 15510 (12, 28, 207): Expired", Build(root).FailureReason);

        Update(root, """["groups","Ellesmere","failed","Paused due too many failed Work Units."]""");
        Assert.Equal("Group Ellesmere: Paused due too many failed Work Units.", Build(root).FailureReason);
    }

    [Fact]
    public void FinishOfTheWholeMachineIsAnnouncedOnceWhenEverythingStops()
    {
        var w = new FinishWatcher();
        var root = TwoFoldingGroups();
        Assert.False(w.Update(Build(root)));

        SetGroup(root, "Nvidia", false, true);
        SetGroup(root, "Ellesmere", false, true);
        Assert.False(w.Update(Build(root)));
        Assert.True(w.Armed);

        // Ellesmere's unit is done first: the client pauses that group.
        root["units"]!.AsArray().RemoveAt(1);
        SetGroup(root, "Ellesmere", true, false);
        Assert.False(w.Update(Build(root)));
        Assert.True(w.Armed);

        // Nvidia's unit is uploading: it no longer folds, and the group is paused.
        Update(root, """["units",0,"state","UPLOAD"]""");
        SetGroup(root, "Nvidia", true, false);
        Assert.True(w.Update(Build(root)));
        Assert.False(w.Update(Build(root)));
    }

    [Fact]
    public void FoldingAgainCancelsTheFinish()
    {
        var w = new FinishWatcher();
        var root = TwoFoldingGroups();
        SetGroup(root, "Nvidia", false, true);
        SetGroup(root, "Ellesmere", false, true);
        w.Update(Build(root));
        SetGroup(root, "Ellesmere", false, false);
        Assert.False(w.Update(Build(root)));
        Assert.False(w.Armed);
    }

    [Fact]
    public void PausingWhileUnitsAreFoldingIsNotAFinish()
    {
        var w = new FinishWatcher();
        var root = TwoFoldingGroups();
        SetGroup(root, "Nvidia", false, true);
        SetGroup(root, "Ellesmere", false, true);
        w.Update(Build(root));
        SetGroup(root, "Nvidia", true, false);
        SetGroup(root, "Ellesmere", true, false);
        Assert.False(w.Update(Build(root)));
        Assert.False(w.Armed);
    }

    [Fact]
    public void OfflineKeepsWaiting()
    {
        var w = new FinishWatcher();
        var root = TwoFoldingGroups();
        SetGroup(root, "Nvidia", false, true);
        SetGroup(root, "Ellesmere", false, true);
        w.Update(Build(root));
        Assert.False(w.Update(ClientView.Offline()));
        Assert.True(w.Armed);
    }
}
