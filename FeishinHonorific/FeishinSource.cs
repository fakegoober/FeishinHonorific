using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace FeishinHonorific;

/// <summary>
/// reads Feishin's remote control websocket in the background.
/// we log in if asked to, then get "state" once and "song" / "playback" on changes.
/// </summary>
public sealed class FeishinSource : INowPlayingSource
{
    private static readonly TimeSpan MinDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxDelay = TimeSpan.FromSeconds(30);
    private const WebSocketCloseStatus AuthFailedCode = (WebSocketCloseStatus)4004;

    private readonly Configuration config;
    private readonly CancellationTokenSource cts = new();
    private readonly Task loop;

    private volatile NowPlaying? current;
    private volatile string status = "Starting";
    private volatile ClientWebSocket? socket;
    private volatile bool reconnectNow;

    // only the background loop touches these
    private NowPlaying? track;
    private bool playing;

    public NowPlaying? Current => current;
    public string Status => status;

    public FeishinSource(Configuration config)
    {
        this.config = config;
        loop = Task.Run(() => RunAsync(cts.Token));
    }

    public void Reconnect()
    {
        reconnectNow = true;
        socket?.Abort();
    }

    private async Task RunAsync(CancellationToken token)
    {
        var delay = MinDelay;
        while (!token.IsCancellationRequested)
        {
            using var ws = new ClientWebSocket();
            socket = ws;
            try
            {
                status = "Connecting";
                await ws.ConnectAsync(new Uri($"ws://{config.Host}:{config.Port}"), token);

                if (config.Username.Length > 0 || config.Password.Length > 0)
                {
                    status = "Authenticating";
                    var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{config.Username}:{config.Password}"));
                    var msg = JsonSerializer.Serialize(new { @event = "authenticate", header = $"Basic {basic}" });
                    await ws.SendAsync(Encoding.UTF8.GetBytes(msg), WebSocketMessageType.Text, true, token);
                }

                await ReceiveLoopAsync(ws, token, () => delay = MinDelay);

                status = ws.CloseStatus == AuthFailedCode
                    ? "Auth failed: check username/password"
                    : "Disconnected";
                if (ws.CloseStatus == AuthFailedCode)
                    delay = MaxDelay; // don't hammer Feishin with a wrong password
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                status = $"Unreachable ({e.Message})";
            }

            // Feishin closed, so clear the title right away
            track = null;
            current = null;
            socket = null;

            if (reconnectNow)
            {
                reconnectNow = false;
                delay = MinDelay;
                continue;
            }

            try { await Task.Delay(delay, token); }
            catch (OperationCanceledException) { break; }
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, MaxDelay.Ticks));
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken token, Action onConnected)
    {
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();

        while (ws.State == WebSocketState.Open)
        {
            var result = await ws.ReceiveAsync(buffer, token);
            if (result.MessageType == WebSocketMessageType.Close)
                return;

            message.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage)
                continue;

            if (Handle(message.GetBuffer().AsMemory(0, (int)message.Length)))
            {
                status = "Connected";
                onConnected();
            }
            message.SetLength(0);
        }
    }

    /// <summary>handles one message. true for the first "state" one.</summary>
    private bool Handle(ReadOnlyMemory<byte> json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (!root.TryGetProperty("event", out var ev) || !root.TryGetProperty("data", out var data))
                return false;

            var isState = false;
            switch (ev.GetString())
            {
                case "state":
                    isState = true;
                    track = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("song", out var s) ? ParseSong(s) : null;
                    playing = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("status", out var st) && IsPlaying(st);
                    break;
                case "song":
                    track = ParseSong(data);
                    break;
                case "playback":
                    playing = IsPlaying(data);
                    break;
                default:
                    return false; // position, volume and so on don't matter
            }

            current = track is null ? null : track with { IsPlaying = playing };
            return isState;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static bool IsPlaying(JsonElement e) => e.ValueKind == JsonValueKind.String && e.GetString() == "playing";

    private static NowPlaying? ParseSong(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Object)
            return null;

        var year = e.TryGetProperty("releaseYear", out var y) && y.ValueKind == JsonValueKind.Number ? y.GetInt32().ToString() : string.Empty;
        return new NowPlaying(Str(e, "name"), Str(e, "artistName"), Str(e, "album"), year, false);
    }

    private static string Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    public void Dispose()
    {
        cts.Cancel();
        socket?.Abort();
        // the loop ends on its own, waiting here would stall the game
        loop.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
    }
}
