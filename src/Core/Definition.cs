using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace Aura;

internal sealed record Definition(EffectSpec Spec, string[] Tags, string[] Exclusions, string[] HostExclusions,
    string? Icon, Period? Lifetime, Period? Interval, IAuraOperation[] Operations, StackRules Rules)
{
    internal string? PatchFailure { get; init; }
    internal Activation Activation { get; init; } = Activation.Equipped;
    internal Reaction[] Reactions { get; init; } = [];
    internal Reaction[] LifecycleRules { get; init; } = [];
    internal int RuleCount => Reactions.Length + (Hit == null ? 0 : 1);
    internal HitRule Rule(int index) => Hit == null ? Reactions[index].Filter : index == 0 ? Hit : Reactions[index-1].Filter;
    internal int? Charges => RuleCount == 0 ? null : Rule(0).Charges;
    internal HitRule? Hit { get; init; }
    internal HostOperation[] HostOperations { get; init; } = [];
    internal bool ConsumesHost { get; init; }
    internal EffectSpec[] WearerEffects { get; init; } = [];
    internal IconRegion? IconUV { get; init; }
    internal ModifyStackLimit[] StackLimits { get; } = Operations.OfType<ModifyStackLimit>().ToArray();
    internal EffectDefense[] Defenses { get; } = Operations.OfType<EffectDefense>().ToArray();
    internal Condition[] Conditions { get; init; } = [];
    internal bool NeedsStack => Conditions.Any(c => c.FromStack) || Operations.Any(op => Scaling.Of(op)?.FromStack == true);
    internal bool HasProperties { get; } = Operations.Any(o => o is ModifyEntityProperty);
    internal bool HasStepping { get; } = Operations.Any(o => o is MovementModifier { Kind: MovementKind.StepHeight or MovementKind.StepSpeed });
    internal bool HasClimbing { get; } = Operations.Any(o => o is WallClimbing or MovementModifier { Kind: MovementKind.ClimbSpeed });
    internal bool HasActionSpeed { get; } = Operations.Any(o => o is ActionSpeed);
    internal bool SwitchableOnly { get; } = Operations.All(o => o is ModifyEntityProperty or ActionSpeed or MovementModifier { Kind: MovementKind.StepHeight or MovementKind.StepSpeed or MovementKind.ClimbSpeed } or WallClimbing);
    internal bool Environmental { get; init; }
    internal MovementState MovementMask { get; init; }
    internal bool AltitudeCondition { get; init; }
    internal bool AltitudeScaling { get; } = Operations.Any(op => Scaling.Of(op)?.Source == "altitude");
    internal string[] StatKeys { get; init; } = [];
    internal CountKey[] CountConditions { get; init; } = [];
    internal CountKey[] CountScales { get; init; } = [];
    internal bool UsesCounts => CountConditions.Length != 0 || CountScales.Length != 0;
    internal string[] StatOutputs { get; init; } = [];
    internal NumericInput[] StatScales { get; init; } = [];
    internal bool ScalesReady(StatSample? stats)
    {
        foreach (var input in StatScales)
            if (stats == null || !double.IsFinite(input.StatValue(stats))) return false;
        return true;
    }
    internal string[] ExternalConditions { get; init; } = [];
    internal string[] ExternalScaling { get; init; } = [];
    internal string[] ExternalKeys { get; init; } = [];
    internal bool PollConditions => MovementMask != 0 || Environmental || AltitudeCondition || ExternalConditions.Length > 0;
    internal bool NeedsSlowPoll => Environmental || AltitudeCondition || AltitudeScaling || ExternalKeys.Length > 0;
    internal WearDuration? Wear { get; init; }
    internal static bool IsInstant(IAuraOperation op) => op is IInstantOperation or DropAggro or CleanseOperation or ModifyWatchedAttribute or Teleport;
    internal bool IsBlock => Spec.IsBlock;
    internal bool IsItem => Operations.Length == 0 ? !IsBlock : Operations[0] is IAuraItemOperation;
    internal bool StoredModifier => IsBlock || IsItem;
    internal string Code => Spec.Code;

    internal static float Number(JObject owner, string key) => owner[key] is {} value
        ? Number(value) : throw AuraValidationException.ForField(owner, key, "A finite number");

    internal static float Number(JToken? token)
    {
        if (token?.Type is JTokenType.Float or JTokenType.Integer && float.IsFinite((float)token)) return (float)token;
        throw token == null ? new ArgumentException("Expected a finite number") :
            AuraValidationException.At(token, "A finite number");
    }

    internal static bool ValidTag(string tag) => Regex.IsMatch(tag, @"^([\w.-]+:)?[\w.-]+$");

    internal static string[] TagsOf(JToken? token)
    {
        if (token == null) return [];
        if (token is not JArray list) throw AuraValidationException.At(token, "An array of tags");
        return list.Select(t => t.Type == JTokenType.String && ValidTag(t.ToString())
            ? t.ToString() : throw AuraValidationException.At(t, "A tag or domain:tag")).Distinct().ToArray();
    }

    internal static Period ReadPeriod(JToken node)
    {
        if (node is not JObject obj) throw AuraValidationException.At(node, "A time period");
        if (node["value"]?.Type is not (JTokenType.Integer or JTokenType.Float) ||
            !double.IsFinite((double)node["value"]!) || (double)node["value"]! <= 0)
            throw AuraValidationException.ForField(obj, "value", "A positive finite duration or interval");
        if (node["unit"]?.Type != JTokenType.String)
            throw AuraValidationException.ForField(obj, "unit", "A supported time unit");
        var period = new Period((double)node["value"]!, (string)node["unit"]!);
        try { period.Resolve(new(1, 24, 30, 360)); }
        catch (ArgumentException) { throw AuraValidationException.ForField(obj, "unit", "milliseconds, seconds, minutes, hours, gameHours, gameDays, gameMonths or gameYears"); }
        catch (OverflowException) { throw AuraValidationException.ForField(obj, "value", "A time representable in milliseconds"); }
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
        Register<DropAggro>("aura:dropAggro");
        Register<Teleport>("aura:teleport");
        Register<CleanseOperation>("aura:cleanse");
        Register<ModifyWatchedAttribute>("aura:modifyWatchedAttribute");
        Register<WallClimbing>("aura:wallClimbing");
        Register<MovementModifier>("aura:groundSpeed");
        Register<MovementModifier>("aura:terrainPenaltyResistance");
        Register<MovementModifier>("aura:fallGravity");
        Register<MovementModifier>("aura:climbingSpeed");
        Register<MovementModifier>("aura:stepHeight");
        Register<MovementModifier>("aura:stepUpSpeed");
        Register<ActionSpeed>("aura:actionSpeed");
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
        Register<ModifyBodyTemperature>("aura:modifyBodyTemperature");
        Register<ModifyTemporalStabilityPercent>("aura:modifyTemporalStabilityPercent");
        Register<EmitLight>("aura:emitLight");
        Register<TemporalStabilityRate>("aura:temporalStabilityDrain");
        Register<TemporalStabilityRate>("aura:temporalStabilityRecovery");
        Register<Deflect>("aura:deflect");
        Register<DamageReduction>("aura:damageReduction");
        Register<DamageModifier>("aura:damageResistance");
        Register<DamageModifier>("aura:damageImmunity");
        Register<DamageModifier>("aura:healingMultiplier");
        Register<NaturalRegenMultiplier>("aura:naturalRegenMultiplier");
        Register<OxygenDeprivation>("aura:oxygenDeprivation");
        Register<WaterBreathing>("aura:waterBreathing");
        Register<PreventFreezing>("aura:preventFreezing");
        Register<HidePlayerShape>("aura:hidePlayerShape");
        Register<HeatResistHold>("aura:heatResistHold");
        Register<HeatResistCraft>("aura:heatResistCraft");
        Register<NightVision>("aura:nightVision");
        Register<NightVisionProsequor>("aura:nightVisionProsequor");
    }

    internal void Register<T>(string code, Func<OperationState>? availability = null) where T : IAuraOperation, new()
    {
        bool item = typeof(IAuraItemOperation).IsAssignableFrom(typeof(T));
        bool block = typeof(IAuraBlockOperation).IsAssignableFrom(typeof(T));
        bool combat = typeof(IAuraCombatReaction).IsAssignableFrom(typeof(T));
        if (combat && (item || block || typeof(IInstantOperation).IsAssignableFrom(typeof(T))))
            throw new ArgumentException("Combat reactions require a dedicated operation type");
        bool provider = (item || block) && typeof(T) != typeof(ModifyItemStat) && typeof(T) != typeof(SilentArmor);
        if (provider && (item && block || typeof(IInstantOperation).IsAssignableFrom(typeof(T)) ||
            code.StartsWith("aura:", StringComparison.Ordinal)))
            throw new ArgumentException("Use one lasting host interface and your own namespace");
        if (closed || !Regex.IsMatch(code, @"^[\w.-]+:[\w.-]+$") || !factories.TryAdd(code, () => new T()))
            throw new ArgumentException($"Invalid, duplicate or late registration {code}");
        HasHostProviders |= provider;
        HasCombatReactions |= combat;
        if (availability != null) availabilityChecks.Add(code, availability);
    }

    internal void CloseRegistration() => closed = true;
}
