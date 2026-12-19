using System;
using System.Text;
using Dalamud.Interface.GameFonts;
using Dalamud.Plugin.Services;

namespace FeishinHonorific;

/// <summary>
/// text widths in the nameplate font (Axis 18). titles are centred, so one that changes width
/// makes the line jump around.
/// </summary>
public sealed class GlyphMetrics
{
    private const string FontPath = "common/font/AXIS_18.fdt";
    private const int MissingGlyphWidth = 9; // a guess, the game draws something else

    private readonly FdtReader fdt;

    private GlyphMetrics(FdtReader fdt) => this.fdt = fdt;

    /// <summary>null if the font can't be read, then we count characters instead.</summary>
    public static GlyphMetrics? TryLoad(IDataManager data, IPluginLog log)
    {
        try
        {
            var file = data.GetFile(FontPath);
            if (file != null)
                return new GlyphMetrics(new FdtReader(file.Data));
            log.Warning($"{FontPath} not found; scrolling will count characters instead of pixels.");
        }
        catch (Exception e)
        {
            log.Warning(e, $"Couldn't read {FontPath}; scrolling will count characters instead of pixels.");
        }
        return null;
    }

    /// <summary>width in pixels, kerning included.</summary>
    public int Width(string s)
    {
        var total = 0;
        var prev = -1;
        foreach (var rune in s.EnumerateRunes())
        {
            var cp = rune.Value;
            var glyph = fdt.FindGlyph(cp);
            total += glyph is { } g ? g.BoundingWidth + g.NextOffsetX : MissingGlyphWidth;
            if (prev >= 0)
                total += fdt.GetDistance(prev, cp);
            prev = cp;
        }
        return total;
    }
}
