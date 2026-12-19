using System;
using System.Collections.Generic;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace FeishinHonorific;

/// <summary>a title before the length limit. Head and Tail stay put, Body gets cut or scrolled.</summary>
public sealed record TitleParts(string Head, string Body, string Tail)
{
    public int Length => Head.Length + Body.Length + Tail.Length;
    public override string ToString() => Head + Body + Tail;
}

/// <summary>turns a song and settings into title text and Honorific json.</summary>
public static partial class TitleFormatter
{
    /// <summary>Honorific rejects longer titles.</summary>
    public const int MaxLength = 32;

    private const string ScrollMarker = "{scroll}";

    /// <summary>goes between the end and the start of looping text.</summary>
    private const string ScrollGap = "  •  ";

    /// <summary>new text waits this long before moving.</summary>
    private const double ScrollHoldSeconds = 2.0;

    /// <summary>with less room than this we cut instead of scrolling.</summary>
    private const int MinScrollWidth = 6;

    /// <summary>overflow smaller than this looks like jitter when scrolled, so it's cut.</summary>
    private const int MinOverflow = 4;

    /// <summary>characters kept free for padding.</summary>
    private const int PadSlack = 4;

    private const char NarrowPad = ' '; // 5px
    private const char WidePad = '\u3000'; // 18px, ideographic space

    [GeneratedRegex(@"\{(\w+)\}")]
    private static partial Regex TokenRegex();

    /// <summary>
    /// the title before the length limit, or null for none.
    /// ignorePause is for the preview.
    /// </summary>
    public static TitleParts? Render(NowPlaying? np, Configuration config, long cycleStep, bool ignorePause = false)
    {
        if (np == null || (!np.IsPlaying && !config.ShowWhenPaused && !ignorePause))
            return null;

        TitleParts parts;
        if (config.Mode == TitleMode.Scroll)
        {
            var frame = config.ScrollFrame;
            var at = frame.IndexOf(ScrollMarker, StringComparison.OrdinalIgnoreCase);
            parts = at < 0
                ? new TitleParts(string.Empty, Fill(frame, np, config).Trim(), string.Empty)
                : new TitleParts(
                    Fill(frame[..at], np, config).TrimStart(),
                    Fill(config.ScrollText, np, config).Trim(),
                    Fill(frame[(at + ScrollMarker.Length)..], np, config).TrimEnd());
        }
        else
        {
            parts = new TitleParts(string.Empty, Fill(FormatFor(config, cycleStep), np, config).Trim(), string.Empty);
        }

        return parts.ToString().Trim().Length == 0 ? null : parts;
    }

    /// <summary>which cycle line is up. 0 outside Cycle mode.</summary>
    public static long CycleStep(Configuration config) => config.Mode == TitleMode.Cycle
        ? Environment.TickCount64 / 1000 / Math.Max(config.CycleSeconds, Configuration.MinCycleSeconds)
        : 0;

    /// <summary>the format line for Single and Cycle mode.</summary>
    public static string FormatFor(Configuration config, long cycleStep)
    {
        var lines = config.CycleFormats;
        return config.Mode == TitleMode.Cycle && lines.Length > 0 ? lines[cycleStep % lines.Length] : config.Format;
    }

    /// <summary>room left for the scrolling text.</summary>
    private static int CharBudget(TitleParts p) => MaxLength - p.Head.Length - p.Tail.Length;

    /// <summary>Scroll mode, and the text clearly doesn't fit.</summary>
    public static bool Scrolls(TitleParts p, Configuration config) =>
        config.Mode == TitleMode.Scroll
        && CharBudget(p) >= MinScrollWidth
        && p.Body.Length - CharBudget(p) >= MinOverflow;

    /// <summary>how many characters the text has moved.</summary>
    public static long ScrollStep(Configuration config, TitleParts? parts, TimeSpan shownFor)
    {
        if (parts == null || !Scrolls(parts, config))
            return 0;
        var speed = Math.Clamp(config.ScrollSpeed, Configuration.MinScrollSpeed, Configuration.MaxScrollSpeed);
        return Math.Max(0, (long)((shownFor.TotalSeconds - ScrollHoldSeconds) * speed));
    }

    /// <summary>
    /// scrolls or cuts a title to fit. with measure, every scroll frame is padded to the same
    /// pixel width so the icons stay still.
    /// </summary>
    public static string Fit(TitleParts p, Configuration config, long scrollStep, Func<string, int>? measure = null)
    {
        if (!Scrolls(p, config))
            return Truncate(p.ToString(), MaxLength);

        var budget = CharBudget(p);
        var loop = p.Body + ScrollGap;
        var start = (int)(scrollStep % loop.Length);
        var body = measure == null
            ? Window(loop, start, budget)
            : PixelWindow(loop, start, budget, measure);
        return p.Head + body + p.Tail;
    }

    /// <summary>len characters of the loop, without splitting a surrogate pair.</summary>
    private static string Window(string loop, int start, int len)
    {
        var window = (loop + loop).Substring(start, len);
        if (window.Length > 0 && char.IsLowSurrogate(window[0]))
            window = " " + window[1..];
        if (window.Length > 0 && char.IsHighSurrogate(window[^1]))
            window = window[..^1] + " ";
        return window;
    }

    /// <summary>
    /// pads with spaces to get close to a fixed width without going over. may drop up to 3
    /// characters for a better fit. padding goes right so the left edge stays put.
    /// </summary>
    private static string PixelWindow(string loop, int start, int budget, Func<string, int> measure)
    {
        var target = TargetWidth(loop, budget - PadSlack, measure);
        var narrow = Math.Max(1, measure(NarrowPad.ToString()));
        var wide = Math.Max(1, measure(WidePad.ToString()));

        var kMax = 0;
        for (var k = 1; k <= budget && measure(Window(loop, start, k)) <= target; k++)
            kMax = k;

        var best = Window(loop, start, kMax);
        var bestLeftover = int.MaxValue;
        for (var k = kMax; k >= Math.Max(0, kMax - 3); k--) // largest k wins ties
        {
            var text = Window(loop, start, k);
            var room = target - measure(text);
            for (var w = 0; k + w <= budget && w * wide <= room; w++)
            {
                var n = Math.Min((room - w * wide) / narrow, budget - k - w);
                var leftover = room - w * wide - n * narrow;
                if (leftover < bestLeftover)
                {
                    bestLeftover = leftover;
                    best = text + new string(NarrowPad, n) + new string(WidePad, w);
                }
            }
        }
        return best;
    }

    private static (string Loop, int Len, Func<string, int> Measure, int Width) targetCache;

    /// <summary>the narrowest window in the loop, so every position can reach it. cached.</summary>
    private static int TargetWidth(string loop, int len, Func<string, int> measure)
    {
        var c = targetCache;
        if (c.Loop == loop && c.Len == len && c.Measure == measure)
            return c.Width;

        var min = int.MaxValue;
        for (var s = 0; s < loop.Length; s++)
            min = Math.Min(min, measure(Window(loop, s, len)));
        targetCache = (loop, len, measure, min);
        return min;
    }

    /// <summary>single pass, so a song called "{artist}" isn't expanded again.</summary>
    public static string Fill(string format, NowPlaying np, Configuration config)
    {
        var values = new Dictionary<string, string>
        {
            ["name"] = np.Name,
            ["artist"] = np.Artist,
            ["album"] = np.Album,
            ["year"] = np.Year,
            ["icon"] = np.IsPlaying ? config.PlayingIcon : config.PausedIcon,
        };
        return TokenRegex().Replace(format, m =>
            values.TryGetValue(m.Groups[1].Value.ToLowerInvariant(), out var v) ? v : m.Value);
    }

    /// <summary>cuts with "…", without splitting a surrogate pair.</summary>
    public static string Truncate(string s, int max)
    {
        if (s.Length <= max)
            return s;

        var cut = max - 1;
        if (char.IsHighSurrogate(s[cut - 1]))
            cut--;
        return s[..cut].TrimEnd() + "…";
    }

    /// <summary>payload for Honorific's SetCharacterTitle.</summary>
    public static string ToJson(string title, Configuration config) => JsonSerializer.Serialize(new
    {
        Title = title,
        config.IsPrefix,
        Color = Vec(config.Color),
        Glow = Vec(config.Glow),
    });

    // the serializer skips Vector3's fields, so list them
    private static object? Vec(Vector3? v) => v is { } x ? new { x.X, x.Y, x.Z } : null;
}
