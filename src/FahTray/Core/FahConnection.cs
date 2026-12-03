// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;

namespace FahTray.Core;

/// <summary>
/// Keeps a WebSocket open to the local client, reconnecting 1 s after it closes.
/// Events are raised on the synchronization context the connection was created on
/// (the UI thread).
/// </summary>
public sealed class FahConnection : IDisposable
{
    public static readonly Uri DefaultUri = new("ws://127.0.0.1:7396/api/websocket");

    // The client sends "ping" after 15 s of silence; Web Control gives up after 30 s.
    static readonly TimeSpan SilenceTimeout = TimeSpan.FromSeconds(30);
    static readonly TimeSpan ReconnectDelay = TimeSpan.FromSeconds(1);

    readonly Uri uri;
    readonly SynchronizationContext ui;
    readonly CancellationTokenSource stop = new();
    ClientWebSocket? socket;
    readonly SemaphoreSlim sendLock = new(1, 1); // a WebSocket allows one send at a time
    DateTime? lastCommandTime;

    public ClientState State { get; } = new();
    public bool Connected { get; private set; }

    /// <summary>Raised after the state changed or the connection opened or closed.</summary>
    public event Action? Changed;

    public FahConnection(Uri? uri = null)
    {
        this.uri = uri ?? DefaultUri;
        ui = SynchronizationContext.Current ?? new SynchronizationContext();
    }

    public void Start() => _ = Task.Run(RunAsync);

    async Task RunAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            try { await ConnectAndReceiveAsync(); }
            catch (Exception) when (!stop.IsCancellationRequested) { }
            catch (OperationCanceledException) { break; }

            Post(() =>
            {
                bool was = Connected || State.Root is not null;
                Connected = false;
                State.Reset();
                if (was) Changed?.Invoke();
            });

            try { await Task.Delay(ReconnectDelay, stop.Token); }
            catch (OperationCanceledException) { break; }
        }
    }

    async Task ConnectAndReceiveAsync()
    {
        using var ws = new ClientWebSocket();
        socket = ws;
        await ws.ConnectAsync(uri, stop.Token);

        var buffer = new byte[64 * 1024];
        using var message = new MemoryStream();

        while (ws.State == WebSocketState.Open)
        {
            using var silence = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            silence.CancelAfter(SilenceTimeout);

            message.SetLength(0);
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, silence.Token);
                if (result.MessageType == WebSocketMessageType.Close) return;
                message.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            var text = Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
            Post(() => OnMessage(text));
        }
    }

    void OnMessage(string text)
    {
        bool changed;
        try { changed = State.ApplyMessage(text); }
        catch (Exception) { return; } // ignore a malformed message rather than drop the connection

        bool opened = !Connected && State.Root is not null;
        if (opened) Connected = true;
        if (changed || opened) Changed?.Invoke();
    }

    /// <summary>Sets fold / pause / finish for one group, or all groups when group is null.</summary>
    public Task SendStateAsync(string state, string? group)
    {
        var cmd = new JsonObject
        {
            ["cmd"] = "state",
            ["state"] = state,
            ["time"] = NextTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
        };
        if (group is not null) cmd["group"] = group;
        return SendAsync(cmd.ToJsonString());
    }

    DateTime NextTime()
    {
        var t = NextCommandTime(DateTime.UtcNow, lastCommandTime);
        lastCommandTime = t;
        return t;
    }

    /// <summary>
    /// The client drops a state command whose time, in whole seconds, isn't later than
    /// the last one it accepted (App::validateChange). Keep each command at least a
    /// second after the previous one so quick clicks aren't lost; the client allows
    /// 65 minutes of clock skew.
    /// </summary>
    public static DateTime NextCommandTime(DateTime now, DateTime? last) =>
        last is DateTime l && now < l.AddSeconds(1) ? l.AddSeconds(1) : now;

    async Task SendAsync(string text)
    {
        var ws = socket;
        if (ws is null || ws.State != WebSocketState.Open) return;
        await sendLock.WaitAsync();
        try
        {
            await ws.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, stop.Token);
        }
        catch (Exception) { } // the receive loop notices a broken connection and reconnects
        finally { sendLock.Release(); }
    }

    void Post(Action action) => ui.Post(_ => { if (!stop.IsCancellationRequested) action(); }, null);

    public void Dispose()
    {
        stop.Cancel();
        try { socket?.Abort(); } catch { }
    }
}
