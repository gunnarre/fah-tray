// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Nodes;
using FahTray.Core;

namespace FahTray.Tests;

public class ClientViewTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-12-03T16:00:00Z");

    static JsonObject Fixture() =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "state.json")))!.AsObject();

    static ClientView Build(JsonObject root) => ClientView.Build(root, true, Now);

    static void Update(JsonObject root, string update) =>
        ClientState.ApplyUpdate(root, JsonNode.Parse(update)!.AsArray());

    /// <summary>Keeps only the named group and its units.</summary>
    static JsonObject OnlyGroup(JsonObject root, string key)
    {
        var groups = root["groups"]!.AsObject();
        foreach (var k in groups.Select(p => p.Key).Where(k => k != key).ToList()) groups.Remove(k);
        var units = root["units"]!.AsArray();
        for (int i = units.Count - 1; i >= 0; i--)
            if (units[i]!["group"]!.GetValue<string>() != key) units.RemoveAt(i);
        return root;
    }

    [Fact]
    public void SummarisesTheRealMachine()
    {
        var v = Build(Fixture());

        Assert.Equal("TEST-PC", v.MachName);
        Assert.Equal(["Default group · no CPUs or GPUs", "Group CPU · 8 CPUs", "Group Nvidia · GTX 1050 Ti", "Group Ellesmere · GTX 1050 Ti"],
            v.Groups.Select(g => g.Heading));
        Assert.Null(v.AllState);
        Assert.Equal("Running · 2 folding, 2 paused", v.StateText);
        Assert.Equal(139242 + 110252, v.TotalPpd);
        Assert.Equal(TrayBadge.Folding, v.Badge);
        Assert.Equal("fah-tray · Folding\n249,494 PPD · 2 of 2 folding", v.Tooltip);
        Assert.True(v.Tooltip.Length <= 127);
    }

    [Fact]
    public void DescribesARunningUnit()
    {
        var u = Build(Fixture()).Units.First();
        Assert.Equal("15510", u.Project);
        Assert.Equal("15510 (12, 28, 207)", u.Prcg);
        Assert.Equal("Running", u.StatusText);
        Assert.Equal(StatusKind.Running, u.Kind);
        Assert.Equal("NVIDIA GeForce GTX 1050 Ti", u.Description);
        Assert.Equal("19.80%", u.ProgressText);
        Assert.Equal("5h 41m", u.Eta);
        Assert.Equal(139242, u.Ppd);
        Assert.False(u.EtaPastDeadline);
        Assert.False(u.TimeoutPassed);
        // 1h 11m 04s since start / 19.8 frames
        Assert.Equal("3 mins 35 secs", u.Tpf);
    }

    [Fact]
    public void PausedGroupsDontCountTowardsPpd()
    {
        var root = Fixture();
        Update(root, """["groups","Nvidia","config","paused",true]""");
        Update(root, """["units",0,"pause_reason","Paused by user"]""");
        var v = Build(root);
        var u = v.Units.First();
        Assert.Equal("Paused", u.StatusText);
        Assert.Null(u.Ppd);
        Assert.Equal("—", u.Eta);
        Assert.Equal(110252, v.TotalPpd);
        Assert.Equal("Running · 1 folding, 3 paused", v.StateText);
        Assert.Equal("fah-tray · Folding\n110,252 PPD · 1 of 2 folding", v.Tooltip);
    }

    [Fact]
    public void AllPausedShowsThePausedBadge()
    {
        var root = Fixture();
        Update(root, """["groups","Nvidia","config","paused",true]""");
        Update(root, """["groups","Ellesmere","config","paused",true]""");
        var v = Build(root);
        Assert.Equal(RunState.Pause, v.AllState);
        Assert.Equal("Paused", v.StateText);
        Assert.Equal(TrayBadge.Paused, v.Badge);
    }

    [Fact]
    public void FinishingGroup()
    {
        var root = OnlyGroup(Fixture(), "Nvidia");
        Update(root, """["groups","Nvidia","config","finish",true]""");
        var v = Build(root);
        Assert.Equal("Finishing", v.StateText);
        Assert.Equal(TrayBadge.Finishing, v.Badge);
        Assert.Equal("Finishing", v.Units.Single().StatusText);
        Assert.True(v.Units.Single().Finishing);
        Assert.Equal(139242, v.TotalPpd);
    }

    [Fact]
    public void FinishingBadgeStaysWhileGroupsPauseOneByOne()
    {
        var root = Fixture();
        Update(root, """["groups","Nvidia","config","finish",true]""");
        Assert.Equal(TrayBadge.Folding, Build(root).Badge); // Ellesmere still folds
        Update(root, """["groups","Ellesmere","config","paused",true]""");
        Assert.Equal(TrayBadge.Finishing, Build(root).Badge);
    }

    [Fact]
    public void UploadWaitSortsAfterFoldingAndCountsDown()
    {
        var root = OnlyGroup(Fixture(), "Nvidia");
        Update(root, """["units",-1,{"id":"up","group":"Nvidia","state":"UPLOAD","gpus":[],"cpus":0,"progress":0.4,"retries":8,"delay":256,"wait":"2026-12-03T16:03:05Z","assignment":{"project":18000,"gpus":["gpu:101:00:00"]},"wu":{"run":1,"clone":2,"gen":3}}]""");
        Update(root, """["units",-1,{"id":"up2","group":"Nvidia","state":"UPLOAD","cpus":0,"progress":0.25,"assignment":{"project":18001}}]""");
        // Put the uploads first in the client's list to check sorting.
        var units = root["units"]!.AsArray();
        var running = units[0]!;
        units.RemoveAt(0);
        units.Add(running);

        var v = Build(root);
        var g = v.Groups.Single();
        Assert.Equal(["unit-a", "up", "up2"], g.Units.Select(u => u.Id));

        var wait = g.Units[1];
        Assert.Equal("Upload Wait", wait.StatusText);
        Assert.Equal(StatusKind.Wait, wait.Kind);
        Assert.Equal("retry in 3m 05s", wait.ProgressText);
        Assert.Equal(1 - 185.0 / 256, wait.Progress!.Value, 3);
        Assert.Equal("Retries: 8 · next in 3m 05s", wait.RetryText);
        Assert.Equal("NVIDIA GeForce GTX 1050 Ti", wait.Description); // from the assignment once the GPU is released
        Assert.Null(wait.Ppd);

        var up = g.Units[2];
        Assert.Equal("Uploading", up.StatusText);
        Assert.Equal(0.25, up.Progress);

        Assert.Equal(TrayBadge.Attention, v.Badge);
        Assert.Contains("1 upload waiting", v.Tooltip);
        Assert.Equal(139242, v.TotalPpd);
    }

    [Fact]
    public void GroupPausedByTheClientIsFailed()
    {
        var root = OnlyGroup(Fixture(), "Nvidia");
        Update(root, """["groups","Nvidia","config","paused",true]""");
        Update(root, """["groups","Nvidia","failed","Paused due too many failed Work Units."]""");
        Update(root, """["groups","Nvidia","lost_wus",5]""");
        Update(root, """["groups","Nvidia","failed_wus",5]""");
        var v = Build(root);
        var g = v.Groups.Single();
        Assert.True(g.Failed);
        Assert.Equal("Paused due too many failed Work Units. (5 failed in a row)", g.FailedText);
        Assert.Equal("Paused by client · too many failed units", v.StateText);
        Assert.Equal(TrayBadge.Failed, v.Badge);
    }

    [Fact]
    public void FailedResultShowsFailedBadge()
    {
        var root = OnlyGroup(Fixture(), "Nvidia");
        Update(root, """["units",0,"result","retries"]""");
        var v = Build(root);
        var u = v.Units.Single();
        Assert.Equal("Max Retries", u.StatusText);
        Assert.Equal(StatusKind.Failed, u.Kind);
        Assert.Null(u.Progress);
        Assert.Equal(TrayBadge.Failed, v.Badge);
    }

    [Fact]
    public void EtaPastDeadlineNeedsAttention()
    {
        var root = OnlyGroup(Fixture(), "Nvidia");
        Update(root, """["units",0,"eta","3d 1h"]""");
        var v = Build(root);
        Assert.True(v.Units.Single().EtaPastDeadline);
        Assert.Equal(TrayBadge.Attention, v.Badge);
    }

    [Fact]
    public void NumericEtaIsSeconds()
    {
        var root = OnlyGroup(Fixture(), "Nvidia");
        Update(root, """["units",0,"eta",185]""");
        Assert.Equal("3m 05s", Build(root).Units.Single().Eta);
    }

    [Fact]
    public void OfflineWhenNotConnected()
    {
        var v = ClientView.Build(Fixture(), false, Now);
        Assert.False(v.Connected);
        Assert.Equal(TrayBadge.Offline, v.Badge);
        Assert.Empty(v.Groups);
    }

    [Theory]
    [InlineData(8, 0, "8 CPUs")]
    [InlineData(0, 1, "GTX 1050 Ti")]
    [InlineData(0, 2, "2 GPUs")]
    [InlineData(6, 1, "6 CPUs + 1 GPU")]
    [InlineData(8, 3, "8 CPUs + 3 GPUs")]
    [InlineData(0, 0, "no CPUs or GPUs")]
    [InlineData(1, 0, "1 CPU")]
    public void ResourcesText(int cpus, int gpus, string expected)
    {
        var names = Enumerable.Repeat("NVIDIA GeForce GTX 1050 Ti", gpus).ToList();
        Assert.Equal(expected, ClientView.ResourcesText(cpus, names));
    }
}
