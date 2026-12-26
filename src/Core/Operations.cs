using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

public readonly record struct EffectContext(Entity Host, string Key, int Tier)
{
    internal bool Equipment { get; init; }
    internal float? MaxHealthSnapshot { get; init; }
    internal Dictionary<string,float>? ScaledValues { get; init; }
    internal Vintagestory.API.Common.ItemStack? Stack { get; init; }
    public EffectOrigin? Origin { get; init; }
    public float MagnitudeFactor { get; init; } = 1;
    public int StackCount { get; init; } = 1;
    public int? StackLimit { get; init; }
}

/// Each instance is configured once per definition. Store per-host state separately using Key.
public interface IAuraOperation
{
    void Configure(JObject settings, bool periodic);
    void Activate(EffectContext context) { }
    void Pulse(EffectContext context) { }
    void Deactivate(EffectContext context) { }
}

internal sealed class ModifyStat : IAuraOperation
{
    internal Scaling? Scale { get; private set; }
    internal string Stat => stat;
    private string stat = "";
    private float? value;
    private readonly Dictionary<int, float> tiers = new();

    public void Configure(JObject settings, bool periodic)
    {
        foreach (var field in settings.Properties())
            if (field.Name is not ("type" or "stat" or "operation" or "value" or "valueByTier" or "scaling"))
                throw AuraValidationException.At(field.Value, "A supported modifyStat field");
        Scale = Scaling.Read(settings["scaling"]);
        if (settings["stat"]?.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)settings["stat"]))
            throw AuraValidationException.ForField(settings, "stat", "A nonempty stat name");
        stat = (string)settings["stat"]!;
        if (periodic || ((string?)settings["operation"] ?? "add") != "add")
            throw AuraValidationException.ForField(settings, "operation", "modifyStat requires whileEnabled, a stat and add");
        if (settings["valueByTier"] is JObject table && settings["value"] == null)
        {
            foreach (var pair in table)
            {
                if (!int.TryParse(pair.Key, out int tier) || tier < 1) throw AuraValidationException.ForField(table, pair.Key, "A positive tier");
                tiers.Add(tier, Definition.Number(pair.Value));
            }
            if (tiers.Count == 0) throw AuraValidationException.At(table, "At least one tier");
        }
        else if (settings["valueByTier"] == null) value = Definition.Number(settings, "value");
        else throw new ArgumentException("Use one value or valueByTier");
    }

    public void Activate(EffectContext context) =>
        ApplyFactor(context, Scale?.Factor(context.Stack, context.Host) ?? 1);

    internal float? Amount(int tier) => value ?? (tiers.TryGetValue(tier, out var n) ? n : null);

    internal void ApplyFactor(EffectContext context, double factor)
    {
        float amount;
        if (value is float fixedValue) amount = fixedValue;
        else if (!tiers.TryGetValue(context.Tier, out amount))
        {
            context.Host.Api?.Logger.Warning("[Aura] Missing tier {0} for {1}", context.Tier, stat);
            return;
        }
        float total = Response.Scale(amount * context.StackCount * factor, context.MagnitudeFactor);
        if (!float.IsFinite(total)) throw new OverflowException($"Stacked stat {stat} is out of range");
        if (context.ScaledValues is {} values)
        {
            if (values.TryGetValue(context.Key, out float last) && last == total) return;
            values[context.Key] = total;
        }
        context.Host.Stats.Set(stat, context.Key, total, false);
    }

    public void Deactivate(EffectContext context) => context.Host.Stats.Remove(stat, context.Key);
}

/// Instant actions execute once, without an active record or replay on restore.
public interface IInstantOperation : IAuraOperation
{
    bool CanApply(Entity host);
    void ApplyOnce(Entity host, float magnitudeFactor);
}

// The runtime reads this operation during reconciliation, so changing a tier never
// temporarily removes the previous limit or replays the affected effects.
internal sealed class ModifyStackLimit : IAuraOperation
{
    internal bool ByTag { get; private set; }
    internal string Code { get; private set; } = "";
    private int? fixedBonus;
    private readonly Dictionary<int, int> tiers = new();

    public void Configure(JObject settings, bool periodic)
    {
        foreach (var field in settings.Properties())
            if (field.Name is not ("type" or "scope" or "effect" or "tag" or "value" or "valueByTier"))
                throw AuraValidationException.At(field.Value, "A supported modifyStackLimit field");
        ByTag = ((string?)settings["scope"] ?? "sameEffect") switch
        {
            "sameEffect" => false, "sameType" => true,
            _ => throw AuraValidationException.ForField(settings, "scope", "sameEffect or sameType")
        };
        Code = (string?)settings[ByTag ? "tag" : "effect"] ?? "";
        if (periodic || settings[ByTag ? "effect" : "tag"] != null ||
            !System.Text.RegularExpressions.Regex.IsMatch(Code, ByTag ? @"^([\w.-]+:)?[\w.-]+$" : @"^[\w.-]+:[\w.-]+$"))
            throw new ArgumentException("Expected whileEnabled and the appropriate stack target");
        if (settings["value"] is { Type: JTokenType.Integer } value && settings["valueByTier"] == null)
            fixedBonus = (int)value;
        else if (settings["valueByTier"] is JObject { Count: > 0 } table && settings["value"] == null)
        {
            foreach (var pair in table)
            {
                if (!int.TryParse(pair.Key, out int tier) || tier < 1 || pair.Value?.Type != JTokenType.Integer)
                    throw AuraValidationException.ForField(table, pair.Key, "A positive tier with an integer stack bonus");
                tiers.Add(tier, (int)pair.Value);
            }
        }
        else throw new ArgumentException("Use one integer value or valueByTier table");
    }

    internal int Bonus(int tier) => fixedBonus ?? tiers.GetValueOrDefault(tier);
}
