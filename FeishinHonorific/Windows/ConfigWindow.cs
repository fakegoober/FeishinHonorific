using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.Windowing;

namespace FeishinHonorific.Windows;

public class ConfigWindow : Window
{
    private static readonly NowPlaying SampleSong = new("Example Song Title", "Example Artist", "Example Album", "2024", true);

    // Catppuccin Mocha: https://catppuccin.com/palette
    private static readonly Vector3 Mauve = Hex(0xcba6f7);
    private static readonly Vector3 Text = Hex(0xcdd6f4);
    private static readonly Vector3 Crust = Hex(0x11111b);

    /// <summary>colour presets.</summary>
    private static readonly (string Name, Vector3? Color, Vector3? Glow)[] Presets =
    [
        ("Default", null, null),
        ("Mauve", Mauve, null),
        ("Mauve glow", Text, Mauve),
        ("Mauve on Crust", Mauve, Crust),
    ];

    private static Vector3 Hex(uint rgb) =>
        new(((rgb >> 16) & 0xff) / 255f, ((rgb >> 8) & 0xff) / 255f, (rgb & 0xff) / 255f);

    private readonly Configuration config;
    private readonly INowPlayingSource source;
    private readonly TitleUpdater updater;
    private readonly GlyphMetrics? metrics;

    public ConfigWindow(Configuration config, INowPlayingSource source, TitleUpdater updater, GlyphMetrics? metrics)
        : base("Feishin Honorific###FeishinHonorificConfig")
    {
        Size = new Vector2(420, 0);
        SizeCondition = ImGuiCond.FirstUseEver;
        // the presets and icon rows need this width
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(400, 300), MaximumSize = new Vector2(float.MaxValue) };
        this.config = config;
        this.source = source;
        this.updater = updater;
        this.metrics = metrics;
    }

    public override void Draw()
    {
        ImGui.PushTextWrapPos(0);
        DrawStatus();
        ImGui.Separator();

        var enabled = config.Enabled;
        if (ImGui.Checkbox("Show song as title", ref enabled))
        {
            config.Enabled = enabled;
            Changed();
        }

        DrawTitleSettings();
        ImGui.Spacing();
        DrawPreview();
        ImGui.Spacing();

        if (ImGui.CollapsingHeader("Feishin connection"))
            DrawConnection();
        ImGui.PopTextWrapPos();
    }

    private void DrawStatus()
    {
        var status = source.Status;
        var color = status == "Connected" ? ImGuiColors.HealerGreen : ImGuiColors.DalamudYellow;
        ImGui.TextColored(color, $"Feishin: {status}");
        if (updater.HonorificError is { } err)
            ImGui.TextColored(ImGuiColors.DalamudRed, $"Honorific: {err}");

        var np = source.Current;
        ImGui.TextDisabled(np == null ? "Nothing playing" : $"{(np.IsPlaying ? "Playing" : "Paused")}: {np.Artist} - {np.Name}");
    }

    private void DrawTitleSettings()
    {
        ImGui.Text("Mode:");
        foreach (var mode in Enum.GetValues<TitleMode>())
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(mode.ToString(), config.Mode == mode))
            {
                config.Mode = mode;
                Changed();
            }
        }

        switch (config.Mode)
        {
            case TitleMode.Cycle:
                DrawCycleLines();
                break;
            case TitleMode.Scroll:
                DrawScroll();
                break;
            default:
                var format = config.Format;
                if (ImGui.InputText("Format", ref format, 128))
                {
                    config.Format = format;
                    Changed();
                }
                break;
        }
        ImGui.TextDisabled("Placeholders: {name} {artist} {album} {year} {icon}");

        var playIcon = config.PlayingIcon;
        ImGui.SetNextItemWidth(60);
        if (ImGui.InputText("Playing icon", ref playIcon, 8))
        {
            config.PlayingIcon = playIcon;
            Changed();
        }
        ImGui.SameLine();
        var pauseIcon = config.PausedIcon;
        ImGui.SetNextItemWidth(60);
        if (ImGui.InputText("Paused icon", ref pauseIcon, 8))
        {
            config.PausedIcon = pauseIcon;
            Changed();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("\u2225"))
        {
            config.PausedIcon = Configuration.PauseBars;
            Changed();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("||"))
        {
            config.PausedIcon = "||";
            Changed();
        }

        var prefix = config.IsPrefix;
        if (ImGui.Checkbox("Show above name (prefix)", ref prefix))
        {
            config.IsPrefix = prefix;
            Changed();
        }

        var paused = config.ShowWhenPaused;
        if (ImGui.Checkbox("Keep title while paused", ref paused))
        {
            config.ShowWhenPaused = paused;
            Changed();
        }

        if (OptionalColor("Color", config.Color, out var c))
        {
            config.Color = c;
            Changed();
        }
        if (OptionalColor("Glow", config.Glow, out var g))
        {
            config.Glow = g;
            Changed();
        }

        ImGui.TextDisabled("Presets:");
        foreach (var (name, color, glow) in Presets)
        {
            ImGui.SameLine();
            if (ImGui.SmallButton(name))
            {
                config.Color = color;
                config.Glow = glow;
                Changed();
            }
        }
    }

    private void DrawScroll()
    {
        var frame = config.ScrollFrame;
        if (ImGui.InputText("Frame", ref frame, 128))
        {
            config.ScrollFrame = frame;
            Changed();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Stays still. {scroll} marks where the scrolling text goes.");

        var text = config.ScrollText;
        if (ImGui.InputText("Scrolling text", ref text, 128))
        {
            config.ScrollText = text;
            Changed();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Slides inside the frame when it doesn't fit in 32 characters.\n" +
                             "Padded to a constant pixel width so the icons stay still.");

        var speed = config.ScrollSpeed;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderFloat("Speed (chars/sec)", ref speed, Configuration.MinScrollSpeed, Configuration.MaxScrollSpeed, "%.1f"))
        {
            config.ScrollSpeed = speed;
            Changed();
        }
        ImGui.TextColored(ImGuiColors.DalamudGrey,
            "Smooth for you. Other players (via sync plugins) only see a snapshot about every 5s; " +
            "Single or Cycle mode reads better for them.");
        if (metrics == null)
            ImGui.TextColored(ImGuiColors.DalamudOrange, "Couldn't read the game font: scrolling by character count, icons may wobble.");
    }

    private void DrawCycleLines()
    {
        var seconds = config.CycleSeconds;
        ImGui.SetNextItemWidth(150);
        if (ImGui.SliderInt("Seconds per line", ref seconds, Configuration.MinCycleSeconds, 60))
        {
            config.CycleSeconds = seconds;
            Changed();
        }

        var lines = config.CycleFormats;
        var remove = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (ImGui.InputText($"##cycle{i}", ref line, 128))
            {
                lines[i] = line;
                Changed();
            }
            ImGui.SameLine();
            if (ImGui.SmallButton($"x##cycleDel{i}") && lines.Length > 1)
                remove = i;
        }

        if (remove >= 0)
        {
            config.CycleFormats = [.. lines[..remove], .. lines[(remove + 1)..]];
            Changed();
        }
        if (ImGui.SmallButton("+ Add line"))
        {
            config.CycleFormats = [.. lines, "{icon} {name} {icon}"];
            Changed();
        }
    }

    /// <summary>checkbox and colour picker. true if changed.</summary>
    private static bool OptionalColor(string label, Vector3? value, out Vector3? result)
    {
        result = value;
        var on = value.HasValue;
        var changed = ImGui.Checkbox($"##{label}On", ref on);
        if (changed)
            result = on ? Vector3.One : null;

        ImGui.SameLine();
        if (!on)
        {
            ImGui.TextDisabled(label);
            return changed;
        }

        var color = result ?? Vector3.One;
        if (ImGui.ColorEdit3(label, ref color, ImGuiColorEditFlags.NoInputs))
        {
            result = color;
            changed = true;
        }
        return changed;
    }

    private void DrawPreview()
    {
        var np = source.Current ?? SampleSong;
        // preview shows the title even when pause would hide it
        var parts = TitleFormatter.Render(np, config, TitleFormatter.CycleStep(config), ignorePause: true);
        var shownFor = TimeSpan.FromMilliseconds(Environment.TickCount64);
        var title = parts == null ? string.Empty : TitleFormatter.Fit(parts, config, TitleFormatter.ScrollStep(config, parts, shownFor), metrics == null ? null : metrics.Width);
        var length = parts?.Length ?? 0;

        ImGui.Text("Preview:");
        ImGui.SameLine();
        if (config.Color is { } c)
            ImGui.TextColored(new Vector4(c, 1), $"«{title}»");
        else
            ImGui.Text($"«{title}»");

        var over = length > TitleFormatter.MaxLength;
        var note = !over ? string.Empty
            : parts != null && TitleFormatter.Scrolls(parts, config) ? $" (scrolling {length})"
            : $" (cut from {length})";
        ImGui.TextColored(over ? ImGuiColors.DalamudOrange : ImGuiColors.DalamudGrey,
            $"{Math.Min(length, TitleFormatter.MaxLength)}/{TitleFormatter.MaxLength}{note}");
    }

    private void DrawConnection()
    {
        var host = config.Host;
        if (ImGui.InputText("Host", ref host, 128))
            config.Host = host;

        var port = config.Port;
        if (ImGui.InputInt("Port", ref port))
            config.Port = Math.Clamp(port, 1, 65535);

        var user = config.Username;
        if (ImGui.InputText("Username", ref user, 128))
            config.Username = user;

        var pass = config.Password;
        if (ImGui.InputText("Password", ref pass, 128, ImGuiInputTextFlags.Password))
            config.Password = pass;

        ImGui.TextDisabled("Shown in Feishin: Settings -> Window -> Remote. Saved in plaintext.");

        if (ImGui.Button("Save & reconnect"))
        {
            config.Save();
            source.Reconnect();
        }
    }

    private void Changed()
    {
        config.Save();
        updater.MarkDirty();
    }
}
