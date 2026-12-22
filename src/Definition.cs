using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace Aura;

internal sealed record Definition(EffectSpec Spec, string[] Tags, string[] Exclusions, string[] HostExclusions,
    string? Icon, Period? Lifetime, Period? Interval, IAuraOperation[] Operations, StackRules Rules)
{
    internal EffectDefense[] Defenses { get; } = Operations.OfType<EffectDefense>().ToArray();
    internal Condition[] Conditions { get; init; } = [];
    internal bool NeedsStack => Conditions.Any(c => c.FromStack) || Operations.Any(op => op is ModifyStat { Scale.FromStack: true } or ModifyEntityProperty { Scale.FromStack: true });
    internal bool HasProperties { get; } = Operations.Any(o => o is ModifyEntityProperty);
    internal bool PropertiesOnly { get; } = Operations.All(o => o is ModifyEntityProperty);
    internal bool PollConditions => Conditions.Any(c => c.Polled);
    internal WearDuration? Wear { get; init; }
    internal static bool IsInstant(IAuraOperation op) => op is IInstantOperation or CleanseOperation;
    internal bool IsItem => Operations[0] is IItemOperation;
    internal string Code => Spec.Code;

    internal static float Number(JToken? token)
    {
        if (token?.Type is JTokenType.Float or JTokenType.Integer && float.IsFinite((float)token)) return (float)token;
        throw new ArgumentException("Expected a finite number");
    }

    internal static bool ValidTag(string tag) => Regex.IsMatch(tag, @"^([\w.-]+:)?[\w.-]+$");

    internal static string[] TagsOf(JToken? token)
    {
        if (token == null) return [];
        if (token is not JArray list) throw new ArgumentException("Expected a tag array");
        return list.Select(t => t.Type == JTokenType.String && ValidTag(t.ToString())
            ? t.ToString() : throw new ArgumentException("Invalid tag")).Distinct().ToArray();
    }

    internal static Period ReadPeriod(JToken node)
    {
        if (node["value"]?.Type is not (JTokenType.Integer or JTokenType.Float))
            throw new ArgumentException("Expected numeric duration or interval");
        var period = new Period((double)node["value"]!, (string?)node["unit"] ?? "");
        period.Resolve(new(1, 24, 30, 360));
        return period;
    }

}

internal sealed partial class Catalog
{
    private readonly Dictionary<string, Func<IAuraOperation>> factories = new();
    internal IEnumerable<string> RegisteredTypes => factories.Keys.Order(StringComparer.Ordinal);
    private bool closed;
    internal void RegisterBuiltins()
    {
        Register<EffectDefense>("aura:effectImmunity");
        Register<EffectDefense>("aura:effectResistance");
        Register<CleanseOperation>("aura:cleanse");
        Register<ModifyEntityProperty>("aura:modifyEntityProperty");
        Register<ModifyItemStat>("aura:modifyItemStat");
        Register<SilentArmor>("aura:silentArmor");
        Register<ModifyStat>("aura:modifyStat");
        Register<ModifyStackLimit>("aura:modifyStackLimit");
        Register<ModifyMaxHealth>("aura:modifyMaxHealth");
        Register<ModifyMaxHealthPercent>("aura:modifyMaxHealthPercent");
        Register<AllowCharacterSelection>("aura:allowCharacterSelection");
        Register<ModifyHealth>("aura:modifyHealth");
        Register<ModifyHealthPercent>("aura:modifyHealthPercent");
        Register<ModifyTemporalStabilityPercent>("aura:modifyTemporalStabilityPercent");
        Register<EmitLight>("aura:emitLight");
        Register<TemporalStabilityDrain>("aura:temporalStabilityDrain");
        Register<DamageModifier>("aura:damageResistance");
        Register<DamageModifier>("aura:damageImmunity");
        Register<DamageModifier>("aura:healingMultiplier");
        Register<NaturalRegenMultiplier>("aura:naturalRegenMultiplier");
        Register<OxygenDeprivation>("aura:oxygenDeprivation");
        Register<WaterBreathing>("aura:waterBreathing");
        Register<PreventFreezing>("aura:preventFreezing");
        Register<HeatResistantHands>("aura:heatResistantHands");
        Register<NightVision>("aura:nightVision");
        Register<NightVisionProsequor>("aura:nightVisionProsequor");
    }

    internal void Register<T>(string code) where T : IAuraOperation, new()
    {
        if (closed || !Regex.IsMatch(code, @"^[\w.-]+:[\w.-]+$") || !factories.TryAdd(code, () => new T()))
            throw new ArgumentException($"Invalid, duplicate or late registration {code}");
    }

    internal void CloseRegistration() => closed = true;
}
