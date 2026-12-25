using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

internal abstract class PercentChange : IInstantOperation
{
    protected float Fraction { get; private set; }

    public virtual void Configure(JObject settings, bool periodic)
    {
        float percent = Definition.Number(settings, "percent");
        if (periodic || percent == 0 || Math.Abs(percent) > 100 ||
            settings.Properties().Any(p => p.Name is not ("type" or "percent") &&
                !(this is ModifyHealthPercent && p.Name == "damageTypes")))
            throw AuraValidationException.ForField(settings, "percent", "Expected an instant signed percent from -100 to 100, excluding zero");
        Fraction = percent / 100f;
    }

    public abstract bool CanApply(Entity host);
    public abstract void ApplyOnce(Entity host, float magnitudeFactor);
}

// Keep health changes on the vanilla pipeline so resistance, immunity and
// healing modifiers apply once to the recipient, including individual pulses.
internal static class HealthChange
{
    internal static bool CanApply(Entity host, float amount) => host.Alive &&
        host.GetBehavior<EntityBehaviorHealth>() is { MaxHealth: > 0 } health &&
        (amount < 0 || health.Health < health.MaxHealth);

    internal static EnumDamageType[]? ParseDamageTypes(JObject settings, float amount)
    {
        if (settings["damageTypes"] is not {} token) return null;
        if (amount >= 0 || token is not JArray { Count: > 0 } names)
            throw AuraValidationException.At(token, "A nonempty damageTypes array with negative HP");
        var types = DamageModifier.ParseTypes(names);
        if (types.Count == 0 || types.Contains(EnumDamageType.Heal))
            throw new ArgumentException("Specify a supported damage type and exclude Heal");
        return types.ToArray();
    }

    internal static void Apply(Entity host, float amount, EnumDamageType[]? types)
    {
        if (amount == 0) return;
        host.ReceiveDamage(new DamageSource
        {
            Source = EnumDamageSource.Internal,
            Type = amount > 0 ? EnumDamageType.Heal : types == null ? EnumDamageType.Injury : DamageModifier.LeastResisted(host, types),
            IgnoreInvFrames = true
        }, Math.Abs(amount));
    }
}

internal sealed class ModifyHealth : IInstantOperation
{
    private float amount;
    private EnumDamageType[]? types;
    public void Configure(JObject settings, bool periodic)
    {
        amount = Definition.Number(settings, "value");
        types = HealthChange.ParseDamageTypes(settings, amount);
        if (settings.Count != (types == null ? 2 : 3) || amount == 0 || periodic)
            throw AuraValidationException.ForField(settings, "value", "Expected a nonzero signed HP value");
    }

    public bool CanApply(Entity host) => HealthChange.CanApply(host, amount);
    public void ApplyOnce(Entity host, float magnitudeFactor) => HealthChange.Apply(host, Response.Scale(amount, magnitudeFactor), types);
}

internal sealed class ModifyHealthPercent : PercentChange
{
    private EnumDamageType[]? types;
    public override void Configure(JObject settings, bool periodic)
    {
        base.Configure(settings, periodic);
        types = HealthChange.ParseDamageTypes(settings, Fraction);
    }

    public override bool CanApply(Entity host) => HealthChange.CanApply(host, Fraction);
    public override void ApplyOnce(Entity host, float magnitudeFactor) =>
        HealthChange.Apply(host, Response.Scale(host.GetBehavior<EntityBehaviorHealth>()!.MaxHealth * Fraction, magnitudeFactor), types);
}

// Retained health operations use Aura's normal pulse phase and skip policy.
// The instant operation computes its amount from the recipient at payout.
internal sealed class HealthPulse(IInstantOperation change) : IAuraOperation
{
    public void Configure(JObject settings, bool periodic) => change.Configure(settings, false);

    public void Pulse(EffectContext context)
    {
        if (change.CanApply(context.Host)) change.ApplyOnce(context.Host, context.MagnitudeFactor);
    }
}

internal sealed class ModifyTemporalStabilityPercent : PercentChange
{
    public override bool CanApply(Entity host) => host.Alive &&
        host.GetBehavior<EntityBehaviorTemporalStabilityAffected>() is {} stability &&
        host.World.Config.GetBool("temporalStability", true) &&
        (Fraction > 0 ? stability.OwnStability < 1 : stability.OwnStability > 0);

    public override void ApplyOnce(Entity host, float magnitudeFactor)
    {
        var stability = host.GetBehavior<EntityBehaviorTemporalStabilityAffected>()!;
        stability.OwnStability = Math.Clamp(stability.OwnStability + Fraction * magnitudeFactor, 0, 1);
    }
}

// One subscription per active contribution. Compiled operations can be shared by links.
internal abstract class Protection : IAuraOperation
{
    private readonly Dictionary<string, Action> subscriptions = new();
    public virtual void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("Protection requires whileEnabled and only an operation type");
    }

    internal abstract bool Supports(Entity host);
    protected abstract Action Subscribe(Entity host, float magnitude, bool equipment);

    public void Activate(EffectContext context)
    {
        if (!subscriptions.ContainsKey(context.Key))
            subscriptions.Add(context.Key, Subscribe(context.Host, context.MagnitudeFactor, context.Equipment));
    }

    public void Deactivate(EffectContext context)
    {
        if (subscriptions.Remove(context.Key, out var unsubscribe)) unsubscribe();
    }
}

// Resolve the active set once so opposite effects never fight over the oxygen listener.
internal sealed class OxygenDeprivation : IAuraOperation
{
    private const string Key = "aura:airless";

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("oxygenDeprivation takes only its type and requires whileEnabled");
    }

    private static bool Exempt(Entity host) => host is EntityPlayer player &&
        player.Player?.WorldData?.CurrentGameMode is EnumGameMode.Creative or EnumGameMode.Spectator;

    // Vanilla rechecks the surroundings on both sides. Leave the reserve,
    // depletion, recovery and suffocation damage entirely to the game.
    internal static void BeforeSetAir(EntityBehaviorBreathe __instance, ref bool __0)
    {
        if (__0 && __instance.entity.WatchedAttributes.GetBool(Key) && !Exempt(__instance.entity))
            __0 = false;
    }

    internal static void Sync(Entity host, bool deprived, bool water)
    {
        var attrs = host.WatchedAttributes;
        bool block = deprived && !water;
        if (attrs.GetBool(Key) == block) return;
        if (block) attrs.SetBool(Key, true);
        else attrs.RemoveAttribute(Key);
        if (host.GetBehavior<EntityBehaviorBreathe>() is not {} breath) return;
        if (block)
        {
            if (!Exempt(host)) breath.HasAir = false;
        }
        else if (host is not EntityPlayer player || player.Player?.WorldData != null)
        {
            breath.Check();
            if (water) WaterBreathing.SupplyAir(host, breath);
        }
    }
}

internal sealed class WaterBreathing : Protection
{
    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorBreathe>() != null;

    // Match the eye position and liquid surface test in EntityBehaviorBreathe.Check.
    private static bool Submerged(Entity host)
    {
        var p = host.Pos;
        double y = p.Y + (host.Swimming ? host.Properties.SwimmingEyeHeight : host.Properties.EyeHeight);
        var pos = new BlockPos((int)(p.X + host.LocalEyePos.X), (int)y,
            (int)(p.Z + host.LocalEyePos.Z), p.Dimension);
        var block = host.World.BlockAccessor.GetBlock(pos, BlockLayersAccess.FluidOrSolid);
        return block.IsLiquid() && block.BlockMaterial == EnumBlockMaterial.Water && block.LiquidLevel / 7f > y % 1;
    }

    internal static void SupplyAir(Entity host, EntityBehaviorBreathe breath)
    {
        if (!breath.HasAir && Submerged(host)) breath.HasAir = true;
    }

    protected override Action Subscribe(Entity host, float magnitude, bool equipment)
    {
        var breath = host.GetBehavior<EntityBehaviorBreathe>()!;
        void Supply() => SupplyAir(host, breath);
        Supply();
        host.WatchedAttributes.RegisterModifiedListener("oxygen", Supply);
        return () =>
        {
            host.WatchedAttributes.UnregisterListener(Supply);
            // The vanilla player check requires an online player during teardown.
            if (host is not EntityPlayer player || host.World.PlayerByUid(player.PlayerUID)?.WorldData != null)
                breath.Check();
        };
    }
}

internal sealed class PreventFreezing : Protection
{
    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorBodyTemperature>() != null;

    internal static float FilterCold(float damage, DamageSource source) =>
        source.Source == EnumDamageSource.Weather && source.Type == EnumDamageType.Frost ? 0 : damage;

    protected override Action Subscribe(Entity host, float magnitude, bool equipment)
    {
        var temperature = host.GetBehavior<EntityBehaviorBodyTemperature>()!;
        var health = host.GetBehavior<EntityBehaviorHealth>();
        void Warm()
        {
            if (temperature.CurBodyTemperature < temperature.NormalBodyTemperature)
                temperature.CurBodyTemperature = temperature.NormalBodyTemperature;
        }
        Warm();
        host.WatchedAttributes.SetFloat("freezingEffectStrength", 0);
        host.WatchedAttributes.RegisterModifiedListener("bodyTemp", Warm);
        // Existing cold exposure can still deal damage before the next temperature update.
        if (health != null) health.onDamaged += FilterCold;
        return () =>
        {
            host.WatchedAttributes.UnregisterListener(Warm);
            if (health != null) health.onDamaged -= FilterCold;
        };
    }
}

internal class ModifyMaxHealth : IAuraOperation
{
    internal virtual bool Percentage => false;
    private float amount;

    public void Configure(JObject settings, bool periodic)
    {
        amount = Definition.Number(settings, Percentage ? "percent" : "value");
        if (settings.Count != 2 || periodic || amount <= 0)
            throw AuraValidationException.ForField(settings, Percentage ? "percent" : "value", "A positive continuous max HP bonus");
    }

    public void Activate(EffectContext context)
    {
        float bonus = Percentage ? context.MaxHealthSnapshot!.Value * (amount / 100f) : amount;
        if (!float.IsFinite(bonus)) throw new ArgumentException("Max HP bonus overflow");
        context.Host.Stats.Set("maxhealthExtraPoints", context.Key, Response.Scale(bonus, context.MagnitudeFactor), false);
    }

    public void Deactivate(EffectContext context) => context.Host.Stats.Remove("maxhealthExtraPoints", context.Key);
}

internal sealed class ModifyMaxHealthPercent : ModifyMaxHealth
{
    internal override bool Percentage => true;
}

// Vanilla checks this flag for .charsel and clears it after confirmation.
internal sealed class AllowCharacterSelection : IInstantOperation
{
    private const string Permission = "allowcharselonce";

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("allowCharacterSelection is instant and takes no parameters");
    }

    public bool CanApply(Entity host) => host is EntityPlayer { Alive: true } player &&
        !host.WatchedAttributes.GetBool(Permission) &&
        player.Player?.WorldData?.CurrentGameMode != EnumGameMode.Creative;

    public void ApplyOnce(Entity host, float magnitudeFactor) => host.WatchedAttributes.SetBool(Permission, true);
}
