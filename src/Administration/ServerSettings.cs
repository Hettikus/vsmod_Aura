using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed class ServerSettings
{
    private bool? patches, detailed, deferExternal, properties, testing, timing, actionSpeed, stepping, climbing, velocityFallDamage;
    internal const string DefaultDeferredRoots = "temporalStability,hunger";
    private string? exclusions, deferredRoots;
    public string DeferredWatchedAttributes { get => deferredRoots ?? DefaultDeferredRoots; set => deferredRoots = value; }
    private bool? watchedDiagnostics, watchedNonPlayers;
    private int? threshold, reportInterval;
    public bool EnableWatchedAttributeDiagnostics { get => watchedDiagnostics ?? false; set => watchedDiagnostics = value; }
    public bool WatchedAttributeIncludeNonPlayers { get => watchedNonPlayers ?? false; set => watchedNonPlayers = value; }
    public int WatchedAttributeThreshold { get => threshold ?? 5; set => threshold = Math.Clamp(value, 0, 1000); }
    public int WatchedAttributeReportInterval { get => reportInterval ?? 60; set => reportInterval = Math.Clamp(value, 1, 3600); }
    private int? range, reactionDepth;
    public int MaxReactionDepth { get => reactionDepth ?? 8; set => reactionDepth = Math.Clamp(value,1,32); }
    public int NearbyRange { get => range ?? 50; set => range = Math.Clamp(value,1,256); }
    internal bool NeedsDefaults => watchedDiagnostics == null || watchedNonPlayers == null || threshold == null || reportInterval == null ||
        reactionDepth == null || deferredRoots == null || deferExternal == null || range == null || velocityFallDamage == null || climbing == null || exclusions == null || stepping == null || actionSpeed == null || properties == null || testing == null || timing == null || detailed == null || patches == null;
    public bool EnableVelocityFallDamage { get => velocityFallDamage ?? true; set => velocityFallDamage = value; }
    public bool EnableClimbingEffects { get => climbing ?? true; set => climbing = value; }
    public string WallClimbingExclusions { get => exclusions ?? WallFilter.Defaults; set => exclusions = value; }
    public bool EnableSteppingEffects { get => stepping ?? true; set => stepping = value; }
    public bool EnableActionSpeedEffects { get => actionSpeed ?? true; set => actionSpeed = value; }
    public bool EnableEntityPropertyEffects { get => properties ?? false; set => properties = value; }
    public bool EnablePatchDiagnostics { get => patches ?? false; set => patches = value; }
    public bool EnableTestingCommands { get => testing ?? false; set => testing = value; }
    public bool EnableDetailedApplicationReports { get => detailed ?? false; set => detailed = value; }
    public bool EnableTimingDiagnostics { get => timing ?? false; set => timing = value; }
    public bool DeferExternalNotifications { get => deferExternal ?? true; set => deferExternal = value; }
    public bool EnablePollingEffects { get; set; } = true;
}

public sealed partial class AuraSystem
{
    private int nearbyRange = 50;
    private bool areaPolling = true;
    private bool testingEnabled;
    private const string ServerFile = "aura-server.json";

    private void OnServerSettings(string name, ref EnumHandling handling, IAttribute data) =>
        server.Event.EnqueueMainThreadTask(ReadServerSettings, "aura-server-settings");

    private void ReadServerSettings()
    {
        if (disposed) return;
        ServerSettings? settings;
        try
        {
            settings = server.LoadModConfig<ServerSettings>(ServerFile);
            if (settings == null)
            {
                if (File.Exists(Path.Combine(GamePaths.ModConfig, ServerFile)))
                    throw new InvalidDataException("Config is empty");
                settings = new();
            }
            if (settings.NeedsDefaults) server.StoreModConfig(settings, ServerFile);
        }
        catch (Exception ex)
        {
            server.Logger.Warning("[Aura] Cannot read {0}: {1}", ServerFile, ex.Message);
            return;
        }
        if (nearbyRange != settings.NearbyRange)
            foreach (var player in online) QueueHud(player);
        nearbyRange = settings.NearbyRange;
        runtime.MaxReactionDepth = settings.MaxReactionDepth;
        if (settings.EnablePatchDiagnostics) GameHooks.Patches.LogInstalled(message => server.Logger.Notification(message));
        testingEnabled = settings.EnableTestingCommands;
        runtime.DetailedReports = settings.EnableDetailedApplicationReports;
        if (settings.EnableTimingDiagnostics) runtime.Schedule.Timing ??= new();
        else runtime.Schedule.Timing = null;
        runtime.VelocityFallDamage = settings.EnableVelocityFallDamage;
        runtime.SetClimbing(settings.EnableClimbingEffects, settings.WallClimbingExclusions);
        runtime.SetStepping(settings.EnableSteppingEffects);
        runtime.SetActionSpeed(settings.EnableActionSpeedEffects);
        runtime.SetEntityProperties(settings.EnableEntityPropertyEffects);
        areaPolling = settings.EnablePollingEffects;
        areas?.Enable(areaPolling && !runtime.Disabled);
        runtime.SetPolling(settings.EnablePollingEffects);
        runtime.SetDeferExternal(settings.DeferExternalNotifications);
        runtime.SetDeferredWatchedAttributes(settings.DeferredWatchedAttributes);
        ConfigureWatched(settings);
    }
}
