using Newtonsoft.Json.Linq;

namespace Aura;

public enum OperationState
{
    NotRegistered, NotReady, Disabled, Unavailable, Available, PartiallyAvailable
}

/// A current server-side assessment of an operation type, independent of any target or specification.
public sealed record OperationCapability(string Code, OperationState State, string? Reason = null,
    string? ClientIntegration = null)
{
    public bool IsRegistered => State != OperationState.NotRegistered;
    public bool IsEnabled => State is OperationState.Available or OperationState.Unavailable or OperationState.PartiallyAvailable;
    public bool IsAvailable => State == OperationState.Available;
}

public sealed partial class AuraSystem
{
    private string? startupPatchFailure;

    /// Called only on discovery, never on a game tick. Return Available, Disabled or Unavailable.
    public void RegisterEffectType<T>(string code, Func<OperationState> availability) where T : IAuraOperation, new()
    {
        ArgumentNullException.ThrowIfNull(availability);
        catalog.Register<T>(code, availability);
    }

    /// Registry queries work during registration. The final set is known after server AssetsLoaded.
    public string[] GetRegisteredOperations() => catalog.RegisteredTypes.ToArray();
    public bool IsOperationRegistered(string code) => catalog.IsRegistered(code);
    public bool IsOperationEnabled(string code) => GetOperationCapability(code).IsEnabled;
    public bool IsOperationAvailable(string code) => GetOperationCapability(code).IsAvailable;
    public OperationCapability[] GetOperationCapabilities() =>
        GetRegisteredOperations().Select(GetOperationCapability).ToArray();

    /// This switch governs inputs within a specification, never an entire operation type.
    public bool IsPollingEnabled => initialized && !disposed && runtime is { Disabled: false, PollingEnabled: true };

    public OperationCapability GetOperationCapability(string code) => Capability(code, null);

    /// For mixed operation types, resolve the precise feature required by this operation.
    public OperationCapability GetOperationCapability(JObject operation)
    {
        if (operation["type"]?.Type != JTokenType.String) throw new ArgumentException("Expected operation type");
        string code = (string)operation["type"]!;
        if (code == "aura:hidePlayerShape") return Capability(code, PatchGroups.Feature(code,operation));
        if (code != "aura:modifyItemStat") return GetOperationCapability(code);
        var modifier = new ModifyItemStat();
        modifier.Configure(operation, false);
        return Capability(code, modifier.Stat);
    }

    public bool IsOperationAvailable(JObject operation) => GetOperationCapability(operation).IsAvailable;

    private OperationCapability Capability(string code, string? feature)
    {
        if (!catalog.IsRegistered(code)) return new(code, OperationState.NotRegistered);
        if (disposed) return new(code, OperationState.NotReady, "Aura has been disposed");
        if (startupPatchFailure != null) return new(code, OperationState.NotReady, startupPatchFailure);
        if (!initialized || runtime == null) return new(code, OperationState.NotReady, "Server world has not started");
        if (runtime.Disabled) return new(code, OperationState.Disabled, "Aura disabled for this world");
        if (runtime.DisabledBy(code) is {} setting) return new(code, OperationState.Disabled, setting);
        if (code == "aura:nightVisionProsequor")
        {
            // The server can check mod presence but cannot verify the bridge on a remote client.
            return server?.ModLoader?.IsModEnabled("prosequor") == true
                ? new(code, OperationState.Available, ClientIntegration: "prosequor")
                : new(code, OperationState.Unavailable, "Prosequor is not enabled on the server", "prosequor");
        }
        return GameHooks.Patches.Capability(code, feature) ?? catalog.ProviderCapability(code);
    }
}

internal sealed partial class Catalog
{
    private readonly Dictionary<string, Func<OperationState>> availabilityChecks = new(StringComparer.Ordinal);
    private readonly HashSet<string> checkingAvailability = new(StringComparer.Ordinal);

    internal bool IsRegistered(string code) => code != null && factories.ContainsKey(code);

    internal OperationCapability ProviderCapability(string code)
    {
        if (!availabilityChecks.TryGetValue(code, out var query)) return new(code, OperationState.Available);
        if (!checkingAvailability.Add(code)) return new(code, OperationState.Unavailable, "Recursive provider query");
        try
        {
            return query() switch
            {
                OperationState.Available => new(code, OperationState.Available),
                OperationState.Disabled => new(code, OperationState.Disabled, "Disabled by provider"),
                OperationState.Unavailable => new(code, OperationState.Unavailable, "Unavailable from provider"),
                _ => new(code, OperationState.Unavailable, "Invalid provider response")
            };
        }
        catch (Exception ex)
        {
            return new(code, OperationState.Unavailable, $"Provider check failed ({ex.GetType().Name})");
        }
        finally { checkingAvailability.Remove(code); }
    }
}

internal sealed partial class Effects
{
    internal bool PollingEnabled => pollingEnabled;

    // Use the effective runtime switches, including changes made after world startup.
    internal string? DisabledBy(string code) => code switch
    {
        "aura:modifyEntityProperty" when !propertiesEnabled => nameof(ServerSettings.EnableEntityPropertyEffects),
        "aura:actionSpeed" when !actionSpeedEnabled => nameof(ServerSettings.EnableActionSpeedEffects),
        "aura:stepHeight" or "aura:stepUpSpeed" when !steppingEnabled => nameof(ServerSettings.EnableSteppingEffects),
        "aura:wallClimbing" or "aura:climbingSpeed" when !climbingEnabled => nameof(ServerSettings.EnableClimbingEffects),
        _ => null
    };
}
