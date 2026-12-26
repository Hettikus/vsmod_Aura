using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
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

internal sealed class ModifyBodyTemperature : IAuraOperation
{
    private float amount;
    private float? target;

    public void Configure(JObject settings, bool periodic)
    {
        if (!periodic)
            throw AuraValidationException.ForField(settings, "type", "modifyBodyTemperature requires an interval trigger");
        foreach (var field in settings.Properties())
            if (field.Name is not ("type" or "value" or "targetTemperature"))
                throw AuraValidationException.At(field.Value, "A supported modifyBodyTemperature field");
        amount = Definition.Number(settings, "value");
        if (amount == 0)
            throw AuraValidationException.ForField(settings, "value", "A nonzero change in °C per pulse");
        if (settings["targetTemperature"] is {} specified)
        {
            target = Definition.Number(specified);
            if (target is < 31 or > 45)
                throw AuraValidationException.At(specified, "A target from 31 to 45 °C");
        }
    }

    internal float Amount(float magnitude) => Response.Scale(amount, magnitude);
    internal float Target(EntityBehaviorBodyTemperature body) => target ?? body.NormalBodyTemperature;

    public void Pulse(EffectContext context)
    {
        if (!context.Host.Alive || context.Host.GetBehavior<EntityBehaviorBodyTemperature>() is not {} body) return;
        float current = body.CurBodyTemperature;
        float limit = Target(body);
        float step = Amount(context.MagnitudeFactor);
        // A target limits this pulse only. Never undo warming or cooling from another source.
        if (step > 0 && current < limit)
            body.CurBodyTemperature = Math.Min(current + step, limit);
        else if (step < 0 && current > limit)
            body.CurBodyTemperature = Math.Max(current + step, limit);
    }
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
