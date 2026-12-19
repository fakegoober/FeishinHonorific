using System;

namespace FeishinHonorific;

/// <summary>what the player is doing. a new one on every change, compared by value.</summary>
public sealed record NowPlaying(string Name, string Artist, string Album, string Year, bool IsPlaying);

/// <summary>anything that knows what's playing. only hands out immutable snapshots, so no locks.</summary>
public interface INowPlayingSource : IDisposable
{
    /// <summary>null when nothing is playing or we're not connected.</summary>
    NowPlaying? Current { get; }

    /// <summary>connection status shown in settings.</summary>
    string Status { get; }

    /// <summary>reconnects now, e.g. after changing settings.</summary>
    void Reconnect();
}
