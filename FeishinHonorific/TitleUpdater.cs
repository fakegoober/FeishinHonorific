using System;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;
using Dalamud.Plugin.Services;

namespace FeishinHonorific;

/// <summary>
/// decides when to send a title to Honorific, on the framework thread.
/// song and settings changes wait a moment, cycle and scroll steps go out right away.
/// </summary>
public sealed class TitleUpdater : IDisposable
{
    private const int LocalPlayerIndex = 0;
    private static readonly TimeSpan Debounce = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan HonorificRetry = TimeSpan.FromSeconds(5);

    private readonly Configuration config;
    private readonly INowPlayingSource source;
    private readonly IFramework framework;
    private readonly IClientState clientState;
    private readonly GlyphMetrics? metrics;
    private readonly ICallGateSubscriber<int, string, object> setTitle;
    private readonly ICallGateSubscriber<int, object> clearTitle;
    private readonly ICallGateSubscriber<object> honorificReady;

    private NowPlaying? lastSnapshot;
    private long lastCycleStep;
    private TitleParts? lastParts; // title before the length limit
    private DateTime bodySince; // when the scrolling text last changed
    private long lastScrollStep;
    private bool dirty = true;
    private bool force = true;
    private string? pending; // what we want Honorific to have, null for no title
    private DateTime pendingSince;
    private string? lastSent; // what it has from us
    private DateTime retryAt;

    /// <summary>why the last call failed, or null.</summary>
    public string? HonorificError { get; private set; }

    public TitleUpdater(Configuration config, INowPlayingSource source, GlyphMetrics? metrics, IDalamudPluginInterface pi, IFramework framework, IClientState clientState)
    {
        this.config = config;
        this.source = source;
        this.framework = framework;
        this.clientState = clientState;
        this.metrics = metrics;

        setTitle = pi.GetIpcSubscriber<int, string, object>("Honorific.SetCharacterTitle");
        clearTitle = pi.GetIpcSubscriber<int, object>("Honorific.ClearCharacterTitle");
        honorificReady = pi.GetIpcSubscriber<object>("Honorific.Ready");

        try { honorificReady.Subscribe(ForceResend); }
        catch (Exception e) { Plugin.Log.Warning(e, "Couldn't subscribe to Honorific.Ready; relying on retries."); }

        framework.Update += OnUpdate;
        clientState.Login += ForceResend;
        clientState.TerritoryChanged += OnTerritoryChanged;
    }

    /// <summary>settings changed, redraw next frame.</summary>
    public void MarkDirty() => dirty = true;

    /// <summary>Honorific may have lost the title (zone change, login, reload).</summary>
    public void ForceResend()
    {
        force = true;
        retryAt = DateTime.MinValue;
    }

    private void OnTerritoryChanged(uint _) => ForceResend();

    private void OnUpdate(IFramework _)
    {
        if (!clientState.IsLoggedIn)
            return;

        var now = DateTime.UtcNow;
        var snapshot = source.Current;
        var songChanged = !Equals(snapshot, lastSnapshot);
        var cycleStep = TitleFormatter.CycleStep(config);
        var scrollStep = TitleFormatter.ScrollStep(config, lastParts, now - bodySince);
        if (dirty || songChanged || cycleStep != lastCycleStep || scrollStep != lastScrollStep)
        {
            // song or settings changes wait, ticks don't
            var debounce = songChanged || dirty;
            lastSnapshot = snapshot;
            lastCycleStep = cycleStep;
            dirty = false;

            var parts = Decide(snapshot, cycleStep);
            // restart scrolling only for new text, not when the icon flips to paused
            if (parts?.Body != lastParts?.Body)
            {
                bodySince = now;
                scrollStep = 0;
            }
            else
            {
                scrollStep = TitleFormatter.ScrollStep(config, parts, now - bodySince);
            }
            lastParts = parts;
            lastScrollStep = scrollStep;

            var json = parts == null ? null : TitleFormatter.ToJson(TitleFormatter.Fit(parts, config, scrollStep, metrics == null ? null : metrics.Width), config);
            if (json != pending)
            {
                pending = json;
                pendingSince = debounce ? now : DateTime.MinValue;
            }
        }

        if (now < retryAt)
            return;
        if (pending == lastSent && !force)
            return;
        // clearing is instant. new titles wait, so skipping songs sends one update
        if (pending != null && !force && now - pendingSince < Debounce)
            return;

        Send(pending, now);
    }

    /// <summary>title to show, or null for none.</summary>
    private TitleParts? Decide(NowPlaying? snapshot, long cycleStep) =>
        config.Enabled ? TitleFormatter.Render(snapshot, config, cycleStep) : null;

    private void Send(string? json, DateTime now)
    {
        try
        {
            if (json != null)
                setTitle.InvokeAction(LocalPlayerIndex, json);
            else if (lastSent != null)
                clearTitle.InvokeAction(LocalPlayerIndex);

            lastSent = json;
            force = false;
            HonorificError = null;
        }
        catch (IpcNotReadyError)
        {
            HonorificError = "Honorific isn't loaded";
            retryAt = now + HonorificRetry;
        }
        catch (Exception e)
        {
            HonorificError = e.Message;
            retryAt = now + HonorificRetry;
            Plugin.Log.Warning(e, "Honorific IPC call failed");
        }
    }

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        clientState.Login -= ForceResend;
        clientState.TerritoryChanged -= OnTerritoryChanged;
        try { honorificReady.Unsubscribe(ForceResend); } catch { /* never subscribed */ }

        if (lastSent == null)
            return;
        // don't leave a title behind
        framework.RunOnFrameworkThread(() =>
        {
            try { clearTitle.InvokeAction(LocalPlayerIndex); }
            catch (Exception e) { Plugin.Log.Warning(e, "Couldn't clear title on unload"); }
        });
    }
}
