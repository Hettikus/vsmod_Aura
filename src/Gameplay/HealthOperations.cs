using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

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

    internal static void Apply(Entity host, float amount, EnumDamageType[]? types, Entity? cause = null)
    {
        if (amount == 0) return;
        host.ReceiveDamage(new DamageSource
        {
            Source = EnumDamageSource.Internal,
            CauseEntity = amount < 0 && cause != host ? cause : null,
            Type = amount > 0 ? EnumDamageType.Heal : types == null ? EnumDamageType.Injury : DamageModifier.LeastResisted(host, types, Math.Abs(amount)),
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
    public void ApplyOnce(Entity host, float magnitudeFactor) => ApplyReaction(host,magnitudeFactor,null);
    internal void ApplyReaction(Entity host, float magnitudeFactor, Entity? cause) =>
        HealthChange.Apply(host, Response.Scale(amount, magnitudeFactor), types,cause);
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
    public override void ApplyOnce(Entity host, float magnitudeFactor) => ApplyReaction(host,magnitudeFactor,null);
    internal void ApplyReaction(Entity host, float magnitudeFactor, Entity? cause) =>
        HealthChange.Apply(host, Response.Scale(host.GetBehavior<EntityBehaviorHealth>()!.MaxHealth * Fraction, magnitudeFactor), types,cause);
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
