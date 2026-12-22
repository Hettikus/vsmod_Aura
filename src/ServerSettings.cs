using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed class ServerSettings
{
    private bool? properties, testing, timing;
    internal bool NeedsDefaults => properties == null || testing == null || timing == null;
    public bool EnableEntityPropertyEffects { get => properties ?? false; set => properties = value; }
    public bool EnableTestingCommands { get => testing ?? false; set => testing = value; }
    public bool EnableTimingDiagnostics { get => timing ?? false; set => timing = value; }
    public bool EnablePollingEffects { get; set; } = true;
}

public sealed partial class AuraSystem
{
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
        testingEnabled = settings.EnableTestingCommands;
        if (settings.EnableTimingDiagnostics) runtime.Schedule.Timing ??= new();
        else runtime.Schedule.Timing = null;
        runtime.SetEntityProperties(settings.EnableEntityPropertyEffects);
        runtime.SetPolling(settings.EnablePollingEffects);
    }
}
