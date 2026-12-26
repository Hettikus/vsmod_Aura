using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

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

internal sealed class TemporalStabilityRecovery : ScaledMultiplier
{
    public override void Configure(JObject settings, bool periodic)
    {
        foreach (var field in settings.Properties())
            if (field.Name is not ("type" or "value" or "scaling"))
                throw AuraValidationException.At(field.Value, "A supported temporalStabilityRecovery field");
        Multiplier = Definition.Number(settings, "value");
        if (periodic || Multiplier < 0)
            throw AuraValidationException.ForField(settings, "value", "temporalStabilityRecovery requires whileEnabled and a nonnegative value");
        Scale = Scaling.Read(settings["scaling"]);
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

internal sealed partial class EntityModifiers
{
    private readonly Dictionary<Entity, (bool Holding, bool Crafting)> hands = new();

    internal bool AllowsHotItem(Entity player, bool crafting) =>
        hands.TryGetValue(player, out var allowed) && (crafting ? allowed.Crafting : allowed.Holding);

    private readonly Dictionary<Entity, float> regeneration = new();
    internal float Regeneration(Entity host) => regeneration.GetValueOrDefault(host, 1f);

    private const string DrainKey = "aura:temporalDrain";

    private const string RecoveryKey = "aura:temporalRecovery";

    internal static void PublishRecovery(Entity host, double value) => PublishRate(host, RecoveryKey, value);

    private static void PublishRate(Entity host, string key, double value)
    {
        var tree = host.WatchedAttributes;
        if (value == 1)
        {
            if (tree.HasAttribute(key)) tree.RemoveAttribute(key);
        }
        else if (tree.GetDouble(key, 1) != value) tree.SetDouble(key, value);
    }

    // Publish only the resolved values. Rebuild them from active sources after
    // stack balancing, so a client never has to resolve providers or timers.
    internal void Sync(Entity host, IEnumerable<Effect> active)
    {
        LightMix lights = new();
        HiddenParts hidden = HiddenParts.None;
        HashSet<string>? custom = null;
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
            if (operation is HidePlayerShape hide)
            {
                hidden |= hide.Mask;
                if (hide.Elements.Length > 0) (custom ??= new(StringComparer.Ordinal)).UnionWith(hide.Elements);
            }
            if (operation is HeatResistHold) holding = true;
            if (operation is HeatResistCraft) crafting = true;
        }

        if (host is EntityPlayer player) HidePlayerShape.Publish(player, hidden, custom);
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

        PublishRate(host, DrainKey, drain);
    }

    private static HarmonyMethod Hook(string name) => new(typeof(EntityModifiers), name);

    internal static void PatchStability(Harmony harmony)
    {
        var stability = typeof(EntityBehaviorTemporalStabilityAffected);
        harmony.Patch(AccessTools.PropertySetter(stability, nameof(EntityBehaviorTemporalStabilityAffected.OwnStability)),
            prefix: Hook(nameof(RestoreVelocity)));
        harmony.Patch(AccessTools.Method(stability, nameof(EntityBehaviorTemporalStabilityAffected.OnGameTick)),
            prefix: Hook(nameof(BeginTick)), finalizer: Hook(nameof(EndTick)));
    }

    // VS 1.22.7 and 1.23 compute gain from velocity, assign OwnStability,
    // then use the original velocity to integrate the following tick. Only
    // scale the numerator. Prosequor retains ownership of its rate divisor.
    [ThreadStatic] private static EntityBehaviorTemporalStabilityAffected? pending;
    [ThreadStatic] private static double original;

    private static void BeginTick(EntityBehaviorTemporalStabilityAffected __instance)
    {
        double velocity = __instance.TempStabChangeVelocity;
        if (pending != null || velocity == 0) return;
        double factor = __instance.entity.WatchedAttributes.GetDouble(velocity > 0 ? RecoveryKey : DrainKey, 1);
        if (factor == 1) return;
        pending = __instance;
        original = velocity;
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
