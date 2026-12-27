using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

public enum PresentationHost { Entity, Block }

public readonly record struct EntityPresentationContext(ICoreClientAPI Api, Entity Host,
    string Id, string Code, int LayerIndex, int Tier, int StackCount, long ElapsedMs);
public readonly record struct BlockPresentationContext(ICoreClientAPI Api, BlockEntity Host,
    string Id, string Code, int LayerIndex, long ElapsedMs);

/// Configure may be called again when the layer's settings change. Never render in Configure.
public interface IAuraPresentation : IDisposable
{
    void Configure(JObject settings);
}

public interface IAuraEntityPresentation : IAuraPresentation
{
    void Activate(EntityPresentationContext context);
    void Update(EntityPresentationContext context) { }
    void Deactivate(EntityPresentationContext context);
}

public interface IAuraBlockPresentation : IAuraPresentation
{
    void Activate(BlockPresentationContext context);
    void Update(BlockPresentationContext context) { }
    void Deactivate(BlockPresentationContext context);
}

public sealed partial class AuraSystem
{
    /// Register on both sides in Start. The server needs no renderer or graphics resources.
    public void RegisterPresentation(string code, PresentationHost host, Action<JObject>? validate = null) =>
        catalog.Presentations.Register(code,host,validate);

    /// Register the actual implementation on the client after declaring its host.
    public void RegisterPresentationHandler<T>(string code) where T : IAuraPresentation, new() =>
        catalog.Presentations.RegisterHandler<T>(code);

    /// Client thread only. Refresh already visible handlers after provider-owned data arrives.
    public void NotifyPresentationChanged(Entity host) => hud?.NotifyPresentation(host);
    public void NotifyPresentationChanged(BlockEntity host) => hud?.NotifyPresentation(host);
}

internal sealed partial class Catalog
{
    internal readonly PresentationRegistry Presentations = new();
}

internal sealed class PresentationRegistry
{
    private readonly Dictionary<string,(PresentationHost Host, Action<JObject>? Validate)> types = new(StringComparer.Ordinal);
    private readonly Dictionary<string,Func<IAuraPresentation>> factories = new(StringComparer.Ordinal);
    internal bool Closed;

    internal void Register(string code, PresentationHost host, Action<JObject>? validate)
    {
        if (Closed || !Enum.IsDefined(host) || !ProviderLayer.Valid(code) || !types.TryAdd(code,(host,validate)))
            throw new ArgumentException($"Invalid, duplicate or late presentation registration {code}");
    }

    internal void RegisterHandler<T>(string code) where T : IAuraPresentation,new()
    {
        bool entity = typeof(IAuraEntityPresentation).IsAssignableFrom(typeof(T));
        bool block = typeof(IAuraBlockPresentation).IsAssignableFrom(typeof(T));
        if (Closed || entity == block || !types.TryGetValue(code,out var entry) ||
            entity != (entry.Host==PresentationHost.Entity) || !factories.TryAdd(code,static ()=>new T()))
            throw new ArgumentException($"Missing declaration, mismatched host, duplicate or late handler {code}");
    }

    internal void Validate(ProviderLayer layer,bool block,JObject settings)
    {
        if (!types.TryGetValue(layer.Type,out var entry) || (entry.Host==PresentationHost.Block)!=block)
            throw AuraValidationException.ForField(settings,"type","A registered presentation for this host");
        if (entry.Validate == null) return;
        try { entry.Validate((JObject)settings.DeepClone()); }
        catch (Exception ex) when (AuraValidationException.IsInput(ex))
        { throw AuraValidationException.Wrap(ex,settings).Context(prefix:settings.Path); }
    }

    internal IAuraPresentation? Create(string code,bool block) =>
        types.TryGetValue(code,out var entry) && (entry.Host==PresentationHost.Block)==block &&
        factories.TryGetValue(code,out var make) ? make() : null;
}

// Identity is kept outside the provider's JSON. Only entity layers require a wire envelope.
// Block clients already have the selected entry and its storage ID.
internal sealed record LayerIdentity(string Id,string Code,int Index,long Started,int Tier=1,int Count=1);

internal sealed record ProviderLayer(string Type,string AudienceName,float? Range) : VisualLayer(AudienceName,0)
{
    internal LayerIdentity? Identity { get; init; }
    internal static bool Valid(string? type) => !string.IsNullOrWhiteSpace(type) &&
        type.Contains(':') && !type.StartsWith("aura:",StringComparison.Ordinal) && Definition.ValidTag(type);

    internal static ProviderLayer ParseCustom(JObject o,string type,bool block)
    {
        string audience = o["audience"] == null ? "nearby" : (string?)o["audience"] ?? "";
        if (audience is not ("self" or "nearby" or "others") || block && audience!="nearby")
            throw new ArgumentException("Expected a valid audience for the presentation host");
        float? range = o["rangeMultiplier"] is {} token ? Definition.Number(token) : null;
        if (range is <.01f or >10 || o["attachment"] != null || o["$aura"] != null)
            throw new ArgumentException("Invalid rangeMultiplier or reserved presentation field");
        return new(type,audience,range);
    }

    internal static string Encode(Effect effect,int index,string settings)
    {
        // Balance and the private snapshot can ask for the same layer repeatedly.
        // An effect replacement gets fresh storage even if it retains the same ID.
        var wire = effect.ProviderWire ??= new string?[effect.Definition.Spec.Continuous.Length];
        if (wire[index] is {} cached) return cached;
        var key = new LayerIdentity(effect.Id,effect.Definition.Code,index,effect.PresentationStart ?? 0,
            effect.Tier,effect.Count);
        return wire[index] = "{\"$aura\":" + JsonConvert.SerializeObject(key) + ",\"settings\":" + settings + "}";
    }

    internal static ActiveLayer Decode(JToken token)
    {
        if (token is not JObject obj || obj["$aura"] is not JObject header) return ActiveLayer.ReadOne(token);
        var key = header.ToObject<LayerIdentity>();
        if (key == null || string.IsNullOrEmpty(key.Id) || key.Index is <0 or >7 || obj["settings"] is not JObject settings ||
            ActiveLayer.ReadOne(settings) is not { Visual:ProviderLayer custom } layer)
            throw new ArgumentException("Malformed provider presentation");
        return layer with { Visual=custom with { Identity=key } };
    }
}
