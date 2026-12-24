using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FeishinHonorific.Windows;

namespace FeishinHonorific;

public sealed class Plugin : IDalamudPlugin
{
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IChatGui ChatGui { get; private set; } = null!;
    [PluginService] internal static IDataManager DataManager { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private const string CommandName = "/feishin";

    private readonly Configuration config;
    private readonly INowPlayingSource source;
    private readonly TitleUpdater updater;
    private readonly WindowSystem windowSystem = new("FeishinHonorific");
    private readonly ConfigWindow configWindow;

    public Plugin()
    {
        config = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        if (config.Migrate())
            config.Save();

        source = new FeishinSource(config);
        var metrics = GlyphMetrics.TryLoad(DataManager, Log);
        updater = new TitleUpdater(config, source, metrics, PluginInterface, Framework, ClientState);
        configWindow = new ConfigWindow(config, source, updater, metrics);
        windowSystem.AddWindow(configWindow);

        CommandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open settings. /feishin on|off|toggle to enable or disable the title.",
        });

        PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi += configWindow.Toggle;
        PluginInterface.UiBuilder.OpenMainUi += configWindow.Toggle;
    }

    public void Dispose()
    {
        PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
        PluginInterface.UiBuilder.OpenConfigUi -= configWindow.Toggle;
        PluginInterface.UiBuilder.OpenMainUi -= configWindow.Toggle;
        CommandManager.RemoveHandler(CommandName);
        windowSystem.RemoveAllWindows();

        updater.Dispose(); // clears the title
        source.Dispose();
    }

#if DEBUG
    /// <summary>for ui-sweep: "debug pages" writes every page and its window to the log, "debug page name" opens one, "debug page none" closes them</summary>
    private bool DebugPage(string args)
    {
        if (args == "debug pages") Log.Information("ui-pages {\"Settings\":\"FeishinHonorificConfig\"}");
        else if (args.StartsWith("debug page ", System.StringComparison.Ordinal)) configWindow.IsOpen = args != "debug page none";
        else return false;
        return true;
    }
#endif

    private void OnCommand(string command, string args)
    {
#if DEBUG
        if (DebugPage(args.Trim())) return;
#endif
        bool? enable = args.Trim().ToLowerInvariant() switch
        {
            "on" => true,
            "off" => false,
            "toggle" => !config.Enabled,
            _ => null,
        };

        if (enable is not { } value)
        {
            configWindow.Toggle();
            return;
        }

        config.Enabled = value;
        config.Save();
        updater.MarkDirty();
        ChatGui.Print($"Feishin title {(value ? "on" : "off")}.");
    }
}
