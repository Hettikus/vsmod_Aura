using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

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

    internal static EnumDamageType LeastResisted(Entity host, EnumDamageType[] candidates, float? amount = null)
    {
        if (candidates is not { Length: > 0 }) throw new ArgumentException("Supply at least one damage type", nameof(candidates));
        if (amount is float n && (!float.IsFinite(n) || n < 0)) throw new ArgumentOutOfRangeException(nameof(amount));
        double Score(EnumDamageType type)
        {
            double multiplier = Multiplier(host, type);
            if (amount is not float incoming) return multiplier;
            float scaled = (float)Math.Min(float.MaxValue, incoming * multiplier);
            return DamageReduction.Adjust(host, type, scaled);
        }
        var best = candidates[0];
        double highest = Score(best);
        for (int i = 1; i < candidates.Length; i++)
        {
            double score = Score(candidates[i]);
            if (score > highest) { highest = score; best = candidates[i]; }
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
