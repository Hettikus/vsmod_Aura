using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

/// Opt a custom operation into instance magnitude edits. Apply the supplied
/// magnitude factor to its numeric contribution, including on reactivation.
public interface IMagnitudeOperation : IAuraOperation { }

public sealed partial class AuraSystem
{
    /// Set the instance multiplier before resistance. One restores original strength.
    public bool SetMagnitude(Entity host, string id, double value) => runtime.EditMagnitude(host, id, value, false);

    /// Multiply this instance's current strength without changing its duration or stack order.
    public bool MultiplyMagnitude(Entity host, string id, double factor) => runtime.EditMagnitude(host, id, factor, true);
}

internal sealed partial class Effect
{
    internal float InstanceMagnitude = 1;
    internal bool MagnitudeDirty;

    internal static float SavedMagnitude(ITreeAttribute? row)
    {
        float value = row?.GetFloat("instanceMagnitude", 1) ?? 1;
        return float.IsFinite(value) && value >= 0 ? value : 1;
    }

    // Keep resistance caches independent of edits to individual recipients.
    internal Response WithMagnitude(Response response) => InstanceMagnitude == 1 ? response :
        response with { Magnitude = Response.Scale(response.Magnitude, InstanceMagnitude) };

    internal bool HasMagnitude()
    {
        foreach (var op in Definition.Operations)
            if (op switch
            {
                ModifyStat stat => stat.Amount(Tier) is float amount && amount != 0,
                ModifyEntityProperty property => property.HasMagnitude(Tier),
                MovementModifier move => move.Scaled(1) != move.Scaled(0),
                DamageModifier damage => damage.Factor(1) != damage.Factor(0),
                EffectDefense defense => defense.Magnitude.GetValueOrDefault() != 0 || defense.Duration.GetValueOrDefault() != 0,
                EmitLight light => light.Light[2] != 0,
                NightVision vision => vision.Strength != 0,
                ScaledMultiplier multiplier => multiplier.Multiplier != 1,
                NaturalRegenMultiplier regen => regen.Multiplier != 1,
                TemporalStabilityDrain drain => drain.Multiplier != 1,
                ModifyMaxHealth or HealthPulse or ModifyBodyTemperature or DamageReduction or NightVisionProsequor or IMagnitudeOperation => true,
                _ => false
            }) return true;
        foreach (var reaction in Definition.Reactions)
        foreach (var action in reaction.Actions)
            if (action.Instant is ModifyHealth or ModifyHealthPercent or ModifyTemporalStabilityPercent
                or ModifyWatchedAttribute { Numeric: true } or IMagnitudeOperation) return true;
        return false;
    }
}

internal sealed partial class Effects
{
    private void ChangeMagnitude(Effect effect, float value)
    {
        effect.InstanceMagnitude = value;
        effect.MagnitudeDirty = true;
        if (effect.Definition.Defenses.Length != 0) defenseGraphs.Remove(effect.Host);
    }

    internal bool EditMagnitude(Entity host, string id, double value, bool multiply)
    {
        if (Disabled || !double.IsFinite(value) || value < 0 ||
            active.GetValueOrDefault(host)?.GetValueOrDefault(id) is not {} effect ||
            effect.Expired(clock()) || !effect.HasMagnitude()) return false;
        if (multiply) value *= effect.InstanceMagnitude;
        if (value > float.MaxValue) return false;
        if ((float)value == effect.InstanceMagnitude) return true;
        ChangeMagnitude(effect, (float)value);
        Store(effect);
        Balance(host);
        rearm();
        return true;
    }
}
