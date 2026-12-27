using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

// Only scalar fields read by vanilla. Never resolve arbitrary paths from provider input.
internal sealed record PropertyField(string Name, System.Func<EntityProperties,double> Read,
    Action<EntityProperties,double> Write, bool Boolean = false, bool Replicate = true)
{
    internal static readonly Dictionary<string,PropertyField> Fields = new PropertyField[]
    {
        new("weight", p => p.Weight, (p,v) => p.Weight = (float)v),
        new("knockbackResistance", p => p.KnockbackResistance, (p,v) => p.KnockbackResistance = (float)v),
        new("fallDamageMultiplier", p => p.FallDamageMultiplier, (p,v) => p.FallDamageMultiplier = (float)v, Replicate:false),
        new("climbTouchDistance", p => p.ClimbTouchDistance, (p,v) => p.ClimbTouchDistance = (float)v),
        new("eyeHeight", p => p.EyeHeight, (p,v) => p.EyeHeight = v),
        new("swimmingEyeHeight", p => p.SwimmingEyeHeight, (p,v) => p.SwimmingEyeHeight = v),
        new("idleSoundChance", p => p.IdleSoundChance, (p,v) => p.IdleSoundChance = (float)v),
        new("canClimb", p => p.CanClimb ? 1 : 0, (p,v) => p.CanClimb = v != 0, true),
        new("canClimbAnywhere", p => p.CanClimbAnywhere ? 1 : 0, (p,v) => p.CanClimbAnywhere = v != 0, true),
        new("rotateModelOnClimb", p => p.RotateModelOnClimb ? 1 : 0, (p,v) => p.RotateModelOnClimb = v != 0, true),
        new("fallDamage", p => p.FallDamage ? 1 : 0, (p,v) => p.FallDamage = v != 0, true, false)
    }.ToDictionary(f => f.Name);
}

internal sealed class ModifyEntityProperty : IAuraOperation
{
    internal PropertyField Field { get; private set; } = null!;
    internal bool Multiply { get; private set; }
    internal Scaling? Scale { get; private set; }
    private double value;
    private Dictionary<int,double>? tiers;

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not
            ("type" or "property" or "operation" or "value" or "valueByTier" or "scaling")) ||
            !PropertyField.Fields.TryGetValue((string?)settings["property"] ?? "", out var field))
            throw AuraValidationException.ForField(settings, "property", "Expected a continuous entity property modifier with a supported property");
        Field = field;
        string operation = (string?)settings["operation"] ?? (field.Boolean ? "set" : "add");
        if (field.Boolean ? operation != "set" || settings["scaling"] != null : operation is not ("add" or "multiply"))
            throw new ArgumentException("Boolean properties require unscaled set, numbers support add or multiply");
        Multiply = operation == "multiply";
        Scale = Scaling.Read(settings["scaling"]);
        double Read(JToken? token)
        {
            if (field.Boolean)
            {
                if (token?.Type != JTokenType.Boolean) throw AuraValidationException.At(token ?? settings, "A boolean property value");
                return (bool)token ? 1 : 0;
            }
            Definition.Number(token);
            return (double)token!;
        }
        if (settings["valueByTier"] == null) value = Read(settings["value"]);
        else if (settings["value"] == null && settings["valueByTier"] is JObject { Count: > 0 } table)
        {
            tiers = new();
            foreach (var pair in table)
                if (!int.TryParse(pair.Key, out int tier) || tier < 1 || !tiers.TryAdd(tier, Read(pair.Value)))
                    throw new ArgumentException("Invalid property tier");
        }
        else throw new ArgumentException("Use one value or valueByTier");
    }

    internal bool HasMagnitude(int tier) => !Field.Boolean &&
        (tiers == null ? value : tiers.GetValueOrDefault(tier, Multiply ? 1 : 0)) != (Multiply ? 1 : 0);

    internal double Scaled(double amount, double factor) =>
        Multiply ? 1 + (amount - 1) * factor : amount * factor;

    internal bool Sample(Effect e, double? factor = null)
    {
        double amount = value;
        if (tiers != null && !tiers.TryGetValue(e.Tier, out amount)) return false;
        double next = Scaled(amount, factor ?? Scale?.Factor(e.Link?.Stack, e.Host) ?? 1);
        if (!Field.Boolean) next = Scaled(next, e.Response.Magnitude);
        var values = e.PropertyValues ??= new();
        if (values.TryGetValue(this, out var previous) && previous == next) return false;
        values[this] = next;
        return true;
    }
}

internal struct PropertyTotal()
{
    private double sum;
    private double product = 1;
    private int votes;
    internal void Add(ModifyEntityProperty op, double amount)
    {
        if (op.Field.Boolean) votes |= amount == 0 ? 1 : 2;
        else if (op.Multiply) product *= amount;
        else sum += amount;
    }
    internal readonly double Resolve(double baseline) => votes switch
    {
        1 => 0, 2 => 1, 3 => baseline, _ => (baseline + sum) * product
    };
}

internal sealed class PropertyOverrides
{
    internal const string Key = "aura:entityProperties";
    private readonly Dictionary<PropertyField,double> original = new();
    private readonly Dictionary<PropertyField,double> last = new();

    // A shallow copy isolates the scalar fields while preserving initialized behaviors,
    // renderers and other references. EntityProperties.Clone creates fresh behavior lists.
    private static readonly System.Func<object,object> Copy = AccessTools.DeclaredMethod(typeof(object), "MemberwiseClone")
        .CreateDelegate<System.Func<object,object>>();
    private static readonly Action<Entity,EntityProperties> Assign = AccessTools.PropertySetter(typeof(Entity), nameof(Entity.Properties))
        .CreateDelegate<Action<Entity,EntityProperties>>();

    private EntityProperties? owned;

    internal void Apply(Entity host, Dictionary<PropertyField,double>? values)
    {
        if (host.Properties == null) return;
        if (owned != host.Properties)
        {
            original.Clear();
            if (values == null || values.Count == 0) return;
            owned = (EntityProperties)Copy(host.Properties);
            Assign(host, owned);
        }
        foreach (var field in original.Keys)
            if (values == null || !values.ContainsKey(field))
            {
                field.Write(owned, original[field]);
                original.Remove(field);
            }
        if (values == null) return;
        foreach (var (field, amount) in values)
        {
            original.TryAdd(field, field.Read(owned));
            field.Write(owned, amount);
        }
    }

    internal void Resolve(Entity host, Dictionary<PropertyField,PropertyTotal>? totals)
    {
        Dictionary<PropertyField,double>? values = null;
        if (totals != null)
        {
            values = new();
            foreach (var (field,total) in totals)
            {
                double baseline = original.TryGetValue(field, out double b) ? b : field.Read(host.Properties);
                double amount = total.Resolve(baseline);
                if (double.IsFinite(amount) && Math.Abs(amount) <= float.MaxValue)
                    values[field] = amount;
            }
        }
        Apply(host, values);
        bool changed = false;
        foreach (var field in PropertyField.Fields.Values)
        {
            if (!field.Replicate) continue;
            if (original.TryGetValue(field, out double baseline) && field.Read(host.Properties) != baseline)
            {
                double current = field.Read(host.Properties);
                if (last.TryGetValue(field, out double previous) && previous == current) continue;
                last[field] = current;
                changed = true;
            }
            else changed |= last.Remove(field);
        }
        if (!changed) return;
        var snapshot = new TreeAttribute();
        foreach (var (field,amount) in last) snapshot.SetDouble(field.Name, amount);
        host.WatchedAttributes.SetAttribute(Key, snapshot);
    }

    internal static void ClearSaved(Entity host)
    {
        if (host.WatchedAttributes.GetTreeAttribute(Key) is { } tree && tree.Any())
            host.WatchedAttributes.SetAttribute(Key, new TreeAttribute());
    }
}

internal sealed class PropertyClient : IDisposable
{
    private readonly ICoreClientAPI? api;
    private readonly Dictionary<Entity,Action> listeners = new();
    private readonly Dictionary<Entity,PropertyOverrides> overrides = new();

    internal PropertyClient(ICoreClientAPI? api)
    {
        this.api = api;
        if (api == null) return;
        api.Event.OnEntityLoaded += Attach;
        api.Event.OnEntitySpawn += Attach;
        api.Event.OnEntityDespawn += Detach;
    }

    internal void Attach(Entity host)
    {
        if (!listeners.ContainsKey(host))
        {
            Action listener = () => Read(host);
            host.WatchedAttributes.RegisterModifiedListener(PropertyOverrides.Key, listener);
            listeners.Add(host, listener);
        }
        Read(host);
    }

    private void Read(Entity host)
    {
        Dictionary<PropertyField,double>? values = null;
        if (host.WatchedAttributes.GetTreeAttribute(PropertyOverrides.Key) is {} tree)
            foreach (var (name, attr) in tree)
                if (PropertyField.Fields.TryGetValue(name, out var field) && field.Replicate && attr is DoubleAttribute d &&
                    double.IsFinite(d.value) && Math.Abs(d.value) <= float.MaxValue)
                    (values ??= new())[field] = d.value;
        if (values == null)
        {
            if (overrides.Remove(host, out var previous)) previous.Apply(host, null);
            return;
        }
        if (!overrides.TryGetValue(host, out var state)) overrides.Add(host, state = new());
        state.Apply(host, values);
    }

    internal void Detach(Entity host, EntityDespawnData reason)
    {
        if (listeners.Remove(host, out var listener)) host.WatchedAttributes.UnregisterListener(listener);
        if (overrides.Remove(host, out var state)) state.Apply(host, null);
    }

    public void Dispose()
    {
        if (api != null)
        {
            api.Event.OnEntityLoaded -= Attach;
            api.Event.OnEntitySpawn -= Attach;
            api.Event.OnEntityDespawn -= Detach;
        }
        foreach (var host in listeners.Keys.ToArray()) Detach(host, null!);
    }
}

internal sealed partial class Effects
{
    private bool propertiesEnabled;
    private readonly Dictionary<Entity,PropertyOverrides> propertyStates = new();

    private void SyncProperties(Entity host)
    {
        Dictionary<PropertyField,PropertyTotal>? totals = null;
        if (propertiesEnabled && active.TryGetValue(host, out var map))
            foreach (var e in map.Values)
            {
                if (e.Count == 0 || e.PropertyValues == null) continue;
                totals ??= new();
                foreach (var (op,amount) in e.PropertyValues)
                {
                    if (!totals.TryGetValue(op.Field, out var total)) total = new();
                    total.Add(op, amount);
                    totals[op.Field] = total;
                }
            }
        if (totals == null)
        {
            if (propertyStates.Remove(host, out var old)) old.Resolve(host, null);
            return;
        }
        if (!propertyStates.TryGetValue(host, out var state)) propertyStates.Add(host, state = new());
        state.Resolve(host, totals);
    }

    internal void SetEntityProperties(bool enabled)
    {
        if (propertiesEnabled == enabled) return;
        propertiesEnabled = enabled;
        RefreshSwitch(e => e.HasProperties);
    }

    private void RefreshSwitch(System.Func<Definition,bool> affectedBySwitch)
    {
        foreach (var (host,map) in active.ToArray())
        {
            bool affected = false;
            foreach (var e in map.Values)
            {
                if (!e.Enabled || !affectedBySwitch(e.Definition)) continue;
                affected = true;
                if (e.Definition.SwitchableOnly)
                {
                    UnwatchConditions(e);
                    WatchConditions(e);
                }
                if (e.Count > 0 && e.MeetsConditions)
                {
                    UnwatchScaling(e);
                    e.PropertyValues = null;
                    e.MultiplierValues = null;
                    e.MovementValues = null;
                    Watch(e);
                }
            }
            if (affected) Balance(host);
        }
        rearm();
    }

    internal void ClearStaleProperties(Entity host)
    {
        if (!active.ContainsKey(host)) { Stepping.Publish(host); Climbing.Clear(host); FallGravity.Publish(host); GroundMovement.Publish(host); }
        if (host is EntityPlayer && !active.ContainsKey(host))
        {
            SmithingSpeed.Publish(host, 1);
            EntityModifiers.PublishStabilityRates(host, 1, 1);
        }
        if (!propertyStates.ContainsKey(host)) PropertyOverrides.ClearSaved(host);
    }
}
