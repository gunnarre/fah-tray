// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Nodes;

namespace FahTray.Core;

/// <summary>
/// The client's state document, kept in step with the messages the client sends.
/// The first message after connecting is the whole state (a JSON object); every later
/// message is an update <c>[key1, ..., lastKey, value]</c>, applied the same way as
/// Web Control's <c>updatable.js</c>. The client also sends the string <c>"ping"</c>
/// when it has been quiet for 15 s.
/// </summary>
public sealed class ClientState
{
    public JsonObject? Root { get; private set; }

    public void Reset() => Root = null;

    /// <summary>Applies one message. Returns true when the state changed.</summary>
    public bool ApplyMessage(string text)
    {
        var node = JsonNode.Parse(text);
        switch (node)
        {
            case JsonObject obj:
                Root = obj;
                return true;
            case JsonArray update when Root is not null:
                ApplyUpdate(Root, update);
                return true;
            default:
                return false; // "ping", or an update before the full state
        }
    }

    public static void ApplyUpdate(JsonNode root, JsonArray update)
    {
        if (update.Count < 2) return;

        JsonNode container = root;
        int last = update.Count - 2;

        for (int i = 0; i < last; i++)
        {
            var key = update[i];
            var child = Get(container, key);
            if (child is null)
            {
                child = IsIndex(update[i + 1]) ? new JsonArray() : new JsonObject();
                Set(container, key, child);
            }
            container = child;
        }

        var lastKey = update[last];
        var value = update[update.Count - 1]?.DeepClone();

        if (container is JsonArray arr && IsIndex(lastKey))
        {
            int index = lastKey!.GetValue<int>();
            if (index == -1) arr.Add(value);
            else if (index == -2)
            {
                if (value is JsonArray items)
                    foreach (var item in items) arr.Add(item?.DeepClone());
            }
            else if (value is null)
            {
                if (0 <= index && index < arr.Count) arr.RemoveAt(index);
            }
            else Set(arr, lastKey, value);
        }
        else if (container is JsonObject obj)
        {
            var name = KeyString(lastKey);
            if (value is null) obj.Remove(name);
            else obj[name] = value;
        }
    }

    static bool IsIndex(JsonNode? key) =>
        key is JsonValue v && v.GetValueKind() == JsonValueKind.Number;

    static string KeyString(JsonNode? key) =>
        key is JsonValue v && v.TryGetValue<string>(out var s) ? s : key?.ToJsonString() ?? "";

    static JsonNode? Get(JsonNode container, JsonNode? key)
    {
        if (container is JsonArray arr)
        {
            if (!IsIndex(key)) return null;
            int i = key!.GetValue<int>();
            return 0 <= i && i < arr.Count ? arr[i] : null;
        }
        return ((JsonObject)container)[KeyString(key)];
    }

    static void Set(JsonNode container, JsonNode? key, JsonNode? value)
    {
        if (container is JsonArray arr)
        {
            int i = key!.GetValue<int>();
            while (arr.Count <= i) arr.Add(null);
            arr[i] = value;
        }
        else ((JsonObject)container)[KeyString(key)] = value;
    }
}
