using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

internal sealed class EmitLight : IAuraOperation
{
    internal static byte[] DefaultLight => [0, 0, 10];
    internal byte[] Light { get; private set; } = [];

    internal bool Additive { get; private set; }
    internal bool BoostOnly { get; private set; }
    internal int Rgb { get; private set; }

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "operation" or "lightHSV" or "value")))
            throw new ArgumentException("emitLight requires whileEnabled and accepts operation, lightHSV or value");
        Additive = settings["operation"] switch
        {
            null or JValue { Value: "set" } => false,
            JValue { Value: "add" } => true,
            _ => throw new ArgumentException("Expected set or add for emitLight")
        };
        if (settings["value"] is {} amount)
        {
            if (!Additive || settings["lightHSV"] != null || amount.Type != JTokenType.Integer ||
                !byte.TryParse(amount.ToString(), out byte boost) || boost > 31)
                throw new ArgumentException("Brightness-only value requires add, 0–31 and no lightHSV");
            BoostOnly = true;
            Light = [0, 0, boost];
            return;
        }
        if (settings["lightHSV"] == null) Light = DefaultLight;
        else
        {
            if (settings["lightHSV"] is not JArray { Count: 3 } hsv)
                throw new ArgumentException("Expected lightHSV [hue,saturation,brightness]");
            int[] limits = [63, 7, 31];
            Light = hsv.Select((value, i) => value.Type == JTokenType.Integer &&
                byte.TryParse(value.ToString(), out byte n) && n <= limits[i] ? n :
                throw new ArgumentException("Light ranges are 0–63, 0–7 and 0–31")).ToArray();
        }
        // Convert once at full intensity. Weight by effective brightness during balancing.
        Rgb = ColorUtil.Hsv2Rgb((Light[0] * 4 << 16) | ((Light[1] * 255 + 3) / 7 << 8) | 255);
    }
}

internal struct LightMix
{
    private byte[]? baseline;
    private int added, boost;
    private long red, green, blue;
    private EmitLight? first;
    private bool mixed;

    internal void Include(EmitLight source, double magnitude)
    {
        var hsv = source.Light;
        byte strength = (byte)Math.Clamp(Math.Round(hsv[2] * magnitude), 0, 31);
        if (strength == 0) return;
        if (source.BoostOnly) { boost += strength; return; }
        if (source.Additive) added += strength;
        else baseline = ColorUtil.MergeLightHSV(baseline, [hsv[0], hsv[1], strength]);

        first ??= source;
        mixed |= first.Light[0] != hsv[0] || first.Light[1] != hsv[1];
        red += (source.Rgb >> 16) * strength;
        green += ((source.Rgb >> 8) & 255) * strength;
        blue += (source.Rgb & 255) * strength;
    }

    internal readonly byte[]? Resolve()
    {
        if (first == null || (added == 0 && boost == 0)) return baseline;
        byte brightness = (byte)Math.Min(31, (baseline?[2] ?? 0) + added + boost);
        if (added == 0) return [baseline![0], baseline[1], brightness];
        if (!mixed) return [first.Light[0], first.Light[1], brightness];

        // Normalize together so source order and the brightness cap cannot bias the hue.
        double scale = 255d / Math.Max(red, Math.Max(green, blue));
        var hsv = ColorUtil.RgbToHsvInts((int)Math.Round(red * scale), (int)Math.Round(green * scale),
            (int)Math.Round(blue * scale));
        return [(byte)((int)Math.Round(hsv[0] * 64d / 255) % 64), (byte)Math.Round(hsv[1] * 7d / 255), brightness];
    }
}

internal sealed class TemporalStabilityDrain : IAuraOperation
{
    internal double Multiplier { get; private set; }
    public void Configure(JObject settings, bool periodic)
    {
        Multiplier = Definition.Number(settings, "value");
        if (periodic || settings.Count != 2 || Multiplier is < 0 or > 1)
            throw AuraValidationException.ForField(settings, "value", "temporalStabilityDrain requires whileEnabled and a value from 0 to 1");
    }
}

internal sealed class NaturalRegenMultiplier : IAuraOperation
{
    internal float Multiplier { get; private set; }

    public void Configure(JObject settings, bool periodic)
    {
        Multiplier = Definition.Number(settings, "value");
        if (periodic || settings.Count != 2 || Multiplier < 0)
            throw AuraValidationException.ForField(settings, "value", "naturalRegenMultiplier requires whileEnabled and a nonnegative value");
    }
}

// The same callback handles ordinary damage, healing and immunity.
// Resolve names once against the running game, including 1.23-only types.
internal sealed class DamageModifier : Protection
{
    private readonly HashSet<EnumDamageType> types = new();
    private float multiplier;
    private bool immune;
    internal float Factor(float magnitude) => immune ? 0 : Response.Multiply(multiplier, magnitude);

    public override void Configure(JObject settings, bool periodic)
    {
        if (periodic) throw new ArgumentException("Damage modifiers require whileEnabled");
        if ((string?)settings["type"] == "aura:healingMultiplier")
        {
            types.Add(EnumDamageType.Heal);
            multiplier = Definition.Number(settings, "value");
            if (settings.Count != 2 || multiplier < 0)
                throw AuraValidationException.ForField(settings, "value", "healingMultiplier requires a nonnegative value");
            return;
        }

        immune = (string?)settings["type"] == "aura:damageImmunity";
        if (settings.Count != (immune ? 2 : 3) || settings["damageTypes"] is not JArray { Count: > 0 } names)
            throw new ArgumentException("Specify damageTypes and a value for resistance only");
        multiplier = immune ? 0 : 1 - Definition.Number(settings, "value");
        if (multiplier < 0) throw AuraValidationException.ForField(settings, "value", "Damage resistance cannot exceed 1");
        types.UnionWith(ParseTypes(names));
    }

    internal static List<EnumDamageType> ParseTypes(JArray names)
    {
        var result = new List<EnumDamageType>();
        foreach (var token in names)
        {
            string? name = token.Type == JTokenType.String ? (string?)token : null;
            if (Enum.TryParse<EnumDamageType>(name, out var type) && Enum.GetName(type) == name)
                result.Add(type);
            else if (name is not ("Tearing" or "Lava"))
                throw AuraValidationException.At(token, "A supported damage type");
        }
        return result;
    }

    // Mirror only live Aura subscriptions. Never invoke a damage callback to probe a type.
    private static readonly ConditionalWeakTable<Entity, List<(DamageModifier Source, float Factor)>> active = new();

    internal static double Multiplier(Entity host, EnumDamageType type)
    {
        if (!active.TryGetValue(host, out var modifiers)) return 1;
        double factor = 1;
        foreach (var (modifier, applied) in modifiers)
        {
            if (!modifier.types.Contains(type)) continue;
            if (applied == 0) return 0;
            factor = Math.Min(double.MaxValue, factor * applied);
        }
        return factor;
    }

    internal static EnumDamageType LeastResisted(Entity host, EnumDamageType[] candidates)
    {
        if (candidates is not { Length: > 0 }) throw new ArgumentException("Supply at least one damage type", nameof(candidates));
        var best = candidates[0];
        double highest = Multiplier(host, best);
        for (int i = 1; i < candidates.Length; i++)
        {
            double factor = Multiplier(host, candidates[i]);
            if (factor > highest) { highest = factor; best = candidates[i]; }
        }
        return best;
    }

    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorHealth>() != null;

    protected override Action Subscribe(Entity host, float magnitude, bool equipment)
    {
        float applied = Factor(magnitude);
        if (types.Count == 0 || applied == 1) return static () => {};
        var hp = host.GetBehavior<EntityBehaviorHealth>()!;
        // Timed effects reach this delegate once per payout. Passive regeneration
        // writes Health directly, and revive sets HP rather than adding a heal.
        float Scale(float amount, DamageSource source) =>
            amount > 0 && types.Contains(source.Type) &&
            !(applied == 0 && IncomingHit.Defer(host, source, equipment)) &&
            !(source.Type == EnumDamageType.Heal && source.Source == EnumDamageSource.Revive)
                ? Math.Min(float.MaxValue, amount * applied) : amount;
        hp.onDamaged += Scale;
        var modifiers = active.GetOrCreateValue(host);
        modifiers.Add((this, applied));
        return () =>
        {
            hp.onDamaged -= Scale;
            modifiers.Remove((this, applied));
            if (modifiers.Count == 0) active.Remove(host);
        };
    }
}

internal abstract class HotItemPermission : IAuraOperation
{
    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("Hot item permissions require whileEnabled and take no parameters");
    }
}

internal sealed class HeatResistHold : HotItemPermission { }
internal sealed class HeatResistCraft : HotItemPermission { }

internal sealed class EntityModifiers
{
    private readonly Dictionary<Entity, (bool Holding, bool Crafting)> hands = new();

    internal bool AllowsHotItem(Entity player, bool crafting) =>
        hands.TryGetValue(player, out var allowed) && (crafting ? allowed.Crafting : allowed.Holding);

    private readonly Dictionary<Entity, float> regeneration = new();
    internal float Regeneration(Entity host) => regeneration.GetValueOrDefault(host, 1f);

    private const string LightKey = "aura:lightHSV";
    private const string DrainKey = "aura:temporalDrain";

    // Publish only the resolved values. Rebuild them from active sources after
    // stack balancing, so a client never has to resolve providers or timers.
    internal void Sync(Entity host, IEnumerable<Effect> active)
    {
        LightMix lights = new();
        double drain = 1, regen = 1;
        bool holding = false, crafting = false, deprived = false, water = false;
        foreach (var effect in active)
        foreach (var operation in effect.Definition.Operations)
        {
            if (operation is EmitLight glow) lights.Include(glow, effect.Response.Magnitude);
            if (operation is TemporalStabilityDrain stability)
                drain *= Response.Multiply(stability.Multiplier, effect.Response.Magnitude);
            if (operation is NaturalRegenMultiplier recovery)
                regen = Math.Min(float.MaxValue, regen * Response.Multiply(recovery.Multiplier, effect.Response.Magnitude));
            if (operation is OxygenDeprivation) deprived = true;
            if (operation is WaterBreathing) water = true;
            if (operation is HeatResistHold) holding = true;
            if (operation is HeatResistCraft) crafting = true;
        }

        if (regen == 1) regeneration.Remove(host);
        else regeneration[host] = (float)Math.Min(float.MaxValue, regen);
        OxygenDeprivation.Sync(host, deprived, water);
        if (holding || crafting) hands[host] = (holding, crafting);
        else hands.Remove(host);

        var tree = host.WatchedAttributes;
        var light = lights.Resolve();
        if (light == null)
        {
            if (tree.HasAttribute(LightKey)) tree.RemoveAttribute(LightKey);
        }
        else if (!light.AsSpan().SequenceEqual(tree.GetBytes(LightKey)))
            tree.SetBytes(LightKey, (byte[])light.Clone());

        if (drain == 1)
        {
            if (tree.HasAttribute(DrainKey)) tree.RemoveAttribute(DrainKey);
        }
        else if (tree.GetDouble(DrainKey, 1) != drain) tree.SetDouble(DrainKey, drain);
    }

    private static HarmonyMethod Hook(string name) => new(typeof(EntityModifiers), name);

    internal static void PatchLighting(Harmony harmony)
    {
        foreach (var type in new[] { typeof(Entity), typeof(EntityPlayer), typeof(EntityItem) })
            harmony.Patch(AccessTools.DeclaredPropertyGetter(type, nameof(Entity.LightHsv)), postfix: Hook(nameof(MergeLight)));

    }

    internal static void PatchOxygen(Harmony harmony)
    {
        harmony.Patch(AccessTools.PropertySetter(typeof(EntityBehaviorBreathe), nameof(EntityBehaviorBreathe.HasAir)),
            prefix: new HarmonyMethod(typeof(OxygenDeprivation), nameof(OxygenDeprivation.BeforeSetAir)));

    }

    internal static void PatchStability(Harmony harmony)
    {
        var stability = typeof(EntityBehaviorTemporalStabilityAffected);
        harmony.Patch(AccessTools.PropertySetter(stability, nameof(EntityBehaviorTemporalStabilityAffected.OwnStability)),
            prefix: Hook(nameof(RestoreVelocity)));
        harmony.Patch(AccessTools.Method(stability, nameof(EntityBehaviorTemporalStabilityAffected.OnGameTick)),
            prefix: Hook(nameof(BeginTick)), finalizer: Hook(nameof(EndTick)));
    }

    private static void MergeLight(Entity __instance, ref byte[]? __result)
    {
        if (__instance.WatchedAttributes?.GetBytes(LightKey) is not { Length: 3 } light ||
            __instance is EntityPlayer player && player.Player?.WorldData.CurrentGameMode == EnumGameMode.Spectator) return;
        __result = __result == null ? (byte[])light.Clone() : ColorUtil.MergeLightHSV(__result, light);
    }

    // VS 1.22.7 and 1.23 compute gain from velocity, assign OwnStability,
    // then use the original velocity to integrate the following tick. Only
    // scale the numerator. Prosequor retains ownership of its rate divisor.
    [ThreadStatic] private static EntityBehaviorTemporalStabilityAffected? pending;
    [ThreadStatic] private static double original;

    private static void BeginTick(EntityBehaviorTemporalStabilityAffected __instance)
    {
        if (pending != null || __instance.TempStabChangeVelocity >= 0) return;
        double factor = __instance.entity.WatchedAttributes.GetDouble(DrainKey, 1);
        if (factor == 1) return;
        pending = __instance;
        original = __instance.TempStabChangeVelocity;
        __instance.TempStabChangeVelocity = original * factor;
    }

    private static void RestoreVelocity(EntityBehaviorTemporalStabilityAffected __instance)
    {
        if (!ReferenceEquals(pending, __instance)) return;
        pending = null;
        __instance.TempStabChangeVelocity = original;
    }

    // A disconnected player or disabled temporal stability can return early.
    private static void EndTick(EntityBehaviorTemporalStabilityAffected __instance) => RestoreVelocity(__instance);
}
