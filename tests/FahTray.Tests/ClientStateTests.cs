// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Nodes;
using FahTray.Core;

namespace FahTray.Tests;

public class ClientStateTests
{
    static JsonObject Apply(string root, params string[] updates)
    {
        var state = new ClientState();
        Assert.True(state.ApplyMessage(root));
        foreach (var u in updates) state.ApplyMessage(u);
        return state.Root!;
    }

    [Fact]
    public void SetsAValue()
    {
        var root = Apply("""{"units":[{"wu_progress":0.1}]}""", """["units",0,"wu_progress",0.098]""");
        Assert.Equal(0.098, root["units"]![0]!["wu_progress"]!.GetValue<double>());
    }

    [Fact]
    public void CreatesMissingObjectsAndArrays()
    {
        var root = Apply("{}", """["groups","x","config","paused",true]""", """["units",0,"id","a"]""");
        Assert.True(root["groups"]!["x"]!["config"]!["paused"]!.GetValue<bool>());
        Assert.IsType<JsonArray>(root["units"]);
        Assert.Equal("a", root["units"]![0]!["id"]!.GetValue<string>());
    }

    [Fact]
    public void PushesAndAppendsToArrays()
    {
        var root = Apply("""{"units":[{"id":"a"}]}""",
            """["units",-1,{"id":"b"}]""",
            """["units",-2,[{"id":"c"},{"id":"d"}]]""");
        var ids = root["units"]!.AsArray().Select(u => u!["id"]!.GetValue<string>());
        Assert.Equal(["a", "b", "c", "d"], ids);
    }

    [Fact]
    public void RemovesArrayItemsAndKeys()
    {
        var root = Apply("""{"units":[{"id":"a"},{"id":"b","pause_reason":"x"}]}""",
            """["units",1,"pause_reason",null]""",
            """["units",0,null]""");
        var units = root["units"]!.AsArray();
        Assert.Single(units);
        Assert.Equal("b", units[0]!["id"]!.GetValue<string>());
        Assert.False(units[0]!.AsObject().ContainsKey("pause_reason"));
    }

    [Fact]
    public void HandlesTheDefaultGroupsEmptyKey()
    {
        var root = Apply("""{"groups":{"":{"config":{"paused":false}}}}""", """["groups","","config","paused",true]""");
        Assert.True(root["groups"]![""]!["config"]!["paused"]!.GetValue<bool>());
    }

    [Fact]
    public void IgnoresPingAndUpdatesBeforeTheState()
    {
        var state = new ClientState();
        Assert.False(state.ApplyMessage("""["units",0,"eta","1h"]"""));
        Assert.Null(state.Root);
        state.ApplyMessage("{}");
        Assert.False(state.ApplyMessage("\"ping\""));
    }

    [Fact]
    public void AFullStateReplacesTheOldOne()
    {
        var state = new ClientState();
        state.ApplyMessage("""{"a":1}""");
        state.ApplyMessage("""{"b":2}""");
        Assert.False(state.Root!.ContainsKey("a"));
    }
}
