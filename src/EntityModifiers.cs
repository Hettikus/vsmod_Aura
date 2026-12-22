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
    internal byte[] Light { get; private set; } = [];

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 2 || settings["lightHSV"] is not JArray { Count: 3 } hsv)
            throw new ArgumentException("emitLight requires whileEnabled and lightHSV [hue,saturation,brightness]");
        int[] limits = [63, 7, 31];
        Light = hsv.Select((value, i) => value.Type == JTokenType.Integer &&
            byte.TryParse(value.ToString(), out byte n) && n <= limits[i] ? n :
            throw new ArgumentException("Light ranges are 0–63, 0–7 and 0–31")).ToArray();
    }
}

internal sealed class TemporalStabilityDrain : IAuraOperation
{
    internal double Multiplier { get; private set; }
    public void Configure(JObject settings, bool periodic)
    {
        Multiplier = Definition.Number(settings["value"]);
        if (periodic || settings.Count != 2 || Multiplier is < 0 or > 1)
            throw new ArgumentException("temporalStabilityDrain requires whileEnabled and a value from 0 to 1");
    }
}

internal sealed class NaturalRegenMultiplier : IAuraOperation
{
    internal float Multiplier { get; private set; }

    public void Configure(JObject settings, bool periodic)
    {
        Multiplier = Definition.Number(settings["value"]);
        if (periodic || settings.Count != 2 || Multiplier < 0)
            throw new ArgumentException("naturalRegenMultiplier requires whileEnabled and a nonnegative value");
    }
}

// The same callback handles ordinary damage, healing and immunity.
// Resolve names once against the running game, including 1.23-only types.
internal sealed class DamageModifier : Protection
{
    private readonly HashSet<EnumDamageType> types = new();
    private float multiplier;
    private bool immune;

    public override void Configure(JObject settings, bool periodic)
    {
        if (periodic) throw new ArgumentException("Damage modifiers require whileEnabled");
        if ((string?)settings["type"] == "aura:healingMultiplier")
        {
            types.Add(EnumDamageType.Heal);
            multiplier = Definition.Number(settings["value"]);
            if (settings.Count != 2 || multiplier < 0)
                throw new ArgumentException("healingMultiplier requires a nonnegative value");
            return;
        }

        immune = (string?)settings["type"] == "aura:damageImmunity";
        if (settings.Count != (immune ? 2 : 3) || settings["damageTypes"] is not JArray { Count: > 0 } names)
            throw new ArgumentException("Specify damageTypes and a value for resistance only");
        multiplier = immune ? 0 : 1 - Definition.Number(settings["value"]);
        if (multiplier < 0) throw new ArgumentException("Damage resistance cannot exceed 1");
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
                throw new ArgumentException($"Unknown damage type '{token}'");
        }
        return result;
    }

    // Mirror only live Aura subscriptions. Never invoke a damage callback to probe a type.
    private static readonly ConditionalWeakTable<Entity, List<(DamageModifier Source, float Factor)>> active = new();

    internal static EnumDamageType LeastResisted(Entity host, EnumDamageType[] candidates)
    {
        var best = candidates[0];
        if (candidates.Length == 1 || !active.TryGetValue(host, out var modifiers)) return best;
        double highest = -1;
        foreach (var type in candidates)
        {
            double factor = 1;
            foreach (var (modifier, applied) in modifiers)
            {
                if (!modifier.types.Contains(type)) continue;
                if (applied == 0) { factor = 0; break; }
                factor *= applied;
            }
            if (factor > highest) { highest = factor; best = type; }
        }
        return best;
    }

    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorHealth>() != null;

    protected override Action Subscribe(Entity host, float magnitude)
    {
        float applied = immune ? 0 : Response.Multiply(multiplier, magnitude);
        if (types.Count == 0 || applied == 1) return static () => {};
        var hp = host.GetBehavior<EntityBehaviorHealth>()!;
        // Timed effects reach this delegate once per payout. Passive regeneration
        // writes Health directly, and revive sets HP rather than adding a heal.
        float Scale(float amount, DamageSource source) =>
            amount > 0 && types.Contains(source.Type) &&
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

internal sealed class HeatResistantHands : IAuraOperation
{
    internal bool Holding { get; private set; }
    internal bool Crafting { get; private set; }

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name != "type" &&
            (p.Name is not ("allowHolding" or "allowCrafting") || p.Value.Type != JTokenType.Boolean)))
            throw new ArgumentException("heatResistantHands requires whileEnabled and boolean permissions");
        Holding = (bool?)settings["allowHolding"] ?? false;
        Crafting = (bool?)settings["allowCrafting"] ?? false;
        if (!Holding && !Crafting) throw new ArgumentException("Enable at least one hot item permission");
    }
}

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
        byte[]? light = null;
        double drain = 1, regen = 1;
        bool holding = false, crafting = false, deprived = false, water = false;
        foreach (var effect in active)
        foreach (var operation in effect.Definition.Operations)
        {
            if (operation is EmitLight glow && glow.Light[2] > 0)
            {
                byte brightness = (byte)Math.Clamp(Math.Round(glow.Light[2] * effect.Response.Magnitude), 0, 31);
                if (brightness > 0) light = ColorUtil.MergeLightHSV(light, [glow.Light[0], glow.Light[1], brightness]);
            }
            if (operation is TemporalStabilityDrain stability)
                drain *= Response.Multiply(stability.Multiplier, effect.Response.Magnitude);
            if (operation is NaturalRegenMultiplier recovery)
                regen = Math.Min(float.MaxValue, regen * Response.Multiply(recovery.Multiplier, effect.Response.Magnitude));
            if (operation is OxygenDeprivation) deprived = true;
            if (operation is WaterBreathing) water = true;
            if (operation is HeatResistantHands permission)
            {
                holding |= permission.Holding;
                crafting |= permission.Crafting;
            }
        }

        if (regen == 1) regeneration.Remove(host);
        else regeneration[host] = (float)Math.Min(float.MaxValue, regen);
        OxygenDeprivation.Sync(host, deprived, water);
        if (holding || crafting) hands[host] = (holding, crafting);
        else hands.Remove(host);

        var tree = host.WatchedAttributes;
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

    internal static void Patch(Harmony harmony)
    {
        HarmonyMethod Hook(string name) => new(typeof(EntityModifiers), name);
        foreach (var type in new[] { typeof(Entity), typeof(EntityPlayer), typeof(EntityItem) })
            harmony.Patch(AccessTools.DeclaredPropertyGetter(type, nameof(Entity.LightHsv)), postfix: Hook(nameof(MergeLight)));

        harmony.Patch(AccessTools.PropertySetter(typeof(EntityBehaviorBreathe), nameof(EntityBehaviorBreathe.HasAir)),
            prefix: new HarmonyMethod(typeof(OxygenDeprivation), nameof(OxygenDeprivation.BeforeSetAir)));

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
