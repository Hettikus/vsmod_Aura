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
