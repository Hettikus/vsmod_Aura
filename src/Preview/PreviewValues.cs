using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

internal sealed partial class Effects
{
    // One operation's contribution at the current inputs, before combined caps or vanilla callbacks.
    private OperationPrediction? PreviewValues(Definition def, Entity host, int tier, ItemStack? stack,
        EnvironmentSample sample, StatSample? stats, float magnitude, float? snapshot, List<OperationPreview> values, ref bool complete,
        CountSample? counts = null)
    {
        if (def.Reactions.Length > 0) complete = false;
        if (def.Operations is [ReactionMarker]) return null;
        var settings = def.Spec.ToJson()["operations"]!;
        for (int i = 0; i < def.Operations.Length; i++)
        {
            var op = def.Operations[i];
            var data = settings[i]!;
            string type = (string)data["type"]!;
            void Add(string parameter, double value) => values.Add(new(type, parameter, value));
            if (op is IPreviewableOperation custom)
            {
                var prediction = custom.Preview(host, tier, magnitude);
                complete &= prediction.IsComplete;
                if (!prediction.CanApply) return prediction;
                if (prediction.Value.HasValue) Add(prediction.Parameter, prediction.Value.Value);
                continue;
            }
            if (op.GetType().Assembly != typeof(Effects).Assembly) { complete = false; continue; }
            var scale = Scaling.Of(op);
            if (op is MovementModifier move && !MovementEnabled(move) || op is ActionSpeed && !actionSpeedEnabled ||
                op is ModifyEntityProperty && !propertiesEnabled ||
                !pollingEnabled && scale?.Source is ("altitude" or "external")) continue;
            double factor = scale?.Input.Counter is {} counter ? scale.Normalize(counts!.Get(counter)) :
                scale?.Source == "stat" ? scale.Normalize(scale.Input.StatValue(stats!)) :
                scale?.Source == "external" ? scale.Normalize(scale.Input.ExternalValue(sample.External)) :
                scale?.Factor(stack, host) ?? 1;
            switch (op)
            {
                case DropAggro aggro: Add("radius", aggro.Radius); break;
                case ModifyStat stat:
                    if (stat.Amount(tier) is float amount) Add((string)data["stat"]!, Response.Scale(amount * factor, magnitude));
                    else complete = false;
                    break;
                case ModifyEntityProperty property when !property.Field.Boolean:
                    var token = data["value"] ?? data["valueByTier"]?[tier.ToString(System.Globalization.CultureInfo.InvariantCulture)];
                    if (token == null) complete = false;
                    else Add(property.Field.Name, property.Scaled((double)token, factor * magnitude));
                    break;
                case MovementModifier step:
                    double n = step.Scaled(factor * magnitude);
                    Add("value", step.Multiply ? Math.Max(0,n) : n);
                    break;
                case ScaledMultiplier multiplier: Add("multiplier", Math.Max(0, 1 + (multiplier.Scaled(factor)-1)*magnitude)); break;
                case ModifyStackLimit limit: Add("slots", limit.Bonus(tier)); break;
                case ModifyHealth or ModifyHealthPercent or HealthPulse or ModifyMaxHealth:
                    double hp = data["percent"] is {} percent
                        ? ((op is ModifyMaxHealth ? snapshot : null) ?? host.GetBehavior<EntityBehaviorHealth>()?.MaxHealth ?? 0)
                            * ((float)percent / 100f) : (float)data["value"]!;
                    Add(op is HealthPulse ? "hpPerPulse" : "hp", Response.Scale(hp, magnitude));
                    break;
                case ModifyBodyTemperature temperature:
                    Add("degreesPerPulse", temperature.Amount(magnitude));
                    Add("targetTemperature", temperature.Target(host.GetBehavior<EntityBehaviorBodyTemperature>()!));
                    break;
                case ModifyTemporalStabilityPercent: Add("percent", (float)data["percent"]! * magnitude); break;
                case DamageReduction reduction: Add("value", reduction.Amount(magnitude)); break;
                case DamageModifier damage: Add("multiplier", damage.Factor(magnitude)); break;
                case NaturalRegenMultiplier regen: Add("multiplier", Response.Multiply(regen.Multiplier, magnitude)); break;
                case NightVision vision: Add("strength", Math.Min(1,vision.Strength * magnitude)); break;
                case NightVisionProsequor per: Add("perceptionBonus", per.Bonus); complete = false; break;
                case EmitLight light: Add("brightness", Math.Clamp(Math.Round(light.Light[2] * magnitude),0,31)); break;
                case EffectDefense defense:
                    if (defense.Magnitude is double mag) Add("magnitude", mag * magnitude);
                    if (defense.Duration is double duration) Add("duration", duration * magnitude);
                    break;
            }
        }
        return null;
    }
}
