using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

// Per-recipient HP reductions. The existing health postfix reads the total once,
// after vanilla delegates, regardless of the order in which effects were applied.
internal sealed class DamageReduction : Protection
{
    private EnumDamageType[] types = [];
    private float value;
    internal float Amount(float magnitude) => Response.Scale(value, magnitude);

    public override void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 3 || settings["damageTypes"] is not JArray { Count: > 0 } names)
            throw AuraValidationException.ForField(settings, "damageTypes", "A nonempty damageTypes array and value with whileEnabled");
        value = Definition.Number(settings, "value");
        if (value == 0) throw AuraValidationException.ForField(settings, "value", "A nonzero signed HP reduction");
        types = DamageModifier.ParseTypes(names).Distinct().ToArray();
    }

    private sealed class Contributions
    {
        internal readonly List<float> Values = new();
        internal double Total;
    }

    private static readonly ConditionalWeakTable<Entity, Dictionary<EnumDamageType, Contributions>> active = new();

    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorHealth>() != null;

    protected override Action Subscribe(Entity host, float magnitude, bool equipment)
    {
        float amount = Amount(magnitude);
        if (amount == 0 || types.Length == 0) return static () => {};
        var totals = active.GetOrCreateValue(host);
        foreach (var type in types)
        {
            if (!totals.TryGetValue(type, out var group)) totals.Add(type, group = new());
            group.Values.Add(amount);
            group.Total += amount;
        }
        return () =>
        {
            foreach (var type in types)
            {
                var group = totals[type];
                group.Values.Remove(amount);
                if (group.Values.Count == 0) totals.Remove(type);
                else group.Total = group.Values.Sum(v => (double)v);
            }
            if (totals.Count == 0) active.Remove(host);
        };
    }

    internal static double Total(Entity host, EnumDamageType type) =>
        active.TryGetValue(host, out var totals) && totals.TryGetValue(type, out var group) ? group.Total : 0;

    // Negative reductions cannot revive a blocked hit, an immunity or a zero heal.
    internal static float Adjust(Entity host, EnumDamageType type, float amount)
    {
        if (amount <= 0) return amount;
        return (float)Math.Clamp(amount - Total(host, type), 0, float.MaxValue);
    }
}
