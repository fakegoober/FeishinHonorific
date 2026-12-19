using System;
using System.Numerics;
using Dalamud.Configuration;

namespace FeishinHonorific;

/// <summary>how the title is built. new modes also go in TitleFormatter.</summary>
public enum TitleMode
{
    /// <summary>one format line, cut with "…" if it's too long.</summary>
    Single,

    /// <summary>rotates through CycleFormats.</summary>
    Cycle,

    /// <summary>a fixed frame with scrolling text in the middle.</summary>
    Scroll,
}

[Serializable]
public class Configuration : IPluginConfiguration
{
    // bump when settings change shape, and handle it in Migrate()
    public int Version { get; set; } = 4;

    public bool Enabled { get; set; } = true;

    // same as Feishin's settings > window > remote
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 4333;
    public string Username { get; set; } = "feishin";
    public string Password { get; set; } = string.Empty; // saved in plain text

    // placeholders: {name} {artist} {album} {year} {icon}
    public TitleMode Mode { get; set; } = TitleMode.Single;
    public string PlayingIcon { get; set; } = "♪";
    public string PausedIcon { get; set; } = PauseBars; // as wide as ♪, so pausing doesn't shift the title

    public string Format { get; set; } = "{icon} {name} {icon}";

    // arrays, not List<T>: loading a config appends to a default List instead of replacing it
    public int CycleSeconds { get; set; } = 10;
    public string[] CycleFormats { get; set; } =
    [
        "{icon} Listening to Feishin {icon}",
        "{icon} {artist} {icon}",
        "{icon} {name} {icon}",
    ];

    // ScrollText goes where {scroll} is. every scroll step is a new title sync plugins pass on
    public string ScrollFrame { get; set; } = "{icon} {scroll} {icon}";
    public string ScrollText { get; set; } = "{artist} - {name}";
    public float ScrollSpeed { get; set; } = 5f; // characters per second

    public bool IsPrefix { get; set; } = false;
    public Vector3? Color { get; set; } = null;
    public Vector3? Glow { get; set; } = null;
    public bool ShowWhenPaused { get; set; } = false;

    public const string BoxedRoman2 = "\uE0C2"; // SeIconChar.BoxedRoman2
    public const int MinCycleSeconds = 5;
    public const float MinScrollSpeed = 2f; // slower looks broken
    public const float MaxScrollSpeed = 8f; // faster looks like flicker
    public const string PauseBars = "\u2225"; // ∥ is in the nameplate font, ‖ isn't and shows as "="

    /// <summary>upgrades older settings. true if something changed.</summary>
    public bool Migrate()
    {
        if (Version >= 4)
            return false;
        // old pause icons: ‖ showed as "=" and boxed II was wide enough to shift the title
        if (PausedIcon is "‖" or BoxedRoman2)
            PausedIcon = PauseBars;
        // version 4 also narrowed the speed range
        ScrollSpeed = Math.Clamp(ScrollSpeed, MinScrollSpeed, MaxScrollSpeed);
        Version = 4;
        return true;
    }

    public void Save() => Plugin.PluginInterface.SavePluginConfig(this);
}
