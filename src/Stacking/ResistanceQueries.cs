using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

public readonly record struct EffectResistanceInfo(bool Immune, double MagnitudeMultiplier, double DurationRate);

public sealed partial class AuraSystem
{
    /// Read live Aura defenses for incoming tags without applying or simulating an effect.
    public EffectResistanceInfo GetEffectResistance(Entity target, params string[] tags)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(tags);
        var response = runtime.IncomingTags(target, tags);
        return new(response.Immune, response.Magnitude, response.Rate);
    }

    public bool IsImmuneToEffect(Entity target, params string[] tags) => GetEffectResistance(target, tags).Immune;

    /// Aura damage modifiers only. Excludes armor, shields, deflections and other mods' callbacks.
    public double GetDamageMultiplier(Entity target, EnumDamageType type) => DamageModifier.Multiplier(target, type);
    public double GetFlatDamageReduction(Entity target, EnumDamageType type) => DamageReduction.Total(target, type);
    public bool IsImmuneToDamage(Entity target, EnumDamageType type) => GetDamageMultiplier(target, type) == 0;
    public EnumDamageType GetLeastResistedDamageType(Entity target, params EnumDamageType[] candidates) =>
        DamageModifier.LeastResisted(target, candidates);
    public EnumDamageType GetLeastResistedDamageTypeForAmount(Entity target, float amount, params EnumDamageType[] candidates) =>
        DamageModifier.LeastResisted(target, candidates, amount);
}

internal sealed partial class Effects
{
    internal Response IncomingTags(Entity target, string[] tags)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Incoming);
#endif
        if (tags.Length == 0 || !active.TryGetValue(target, out var map)) return Response.Normal;
        long now = clock();
        if (!balancing.Contains(target) && defenseGraphs.TryGetValue(target, out var graph))
            return graph.Incoming(tags, map.Values, now);
        return DefenseGraph.Live(map.Values, now).Resolve(tags);
    }
}
