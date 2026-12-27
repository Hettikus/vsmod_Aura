using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

// Per-effect samples belong to the recipient. Compiled operations can be shared.
internal abstract class ScaledMultiplier : IAuraOperation
{
    internal double Multiplier { get; private protected set; }
    internal Scaling? Scale { get; private protected set; }
    public abstract void Configure(JObject settings, bool periodic);

    internal double Scaled(double factor) => Multiplier * factor + (1 - factor);

    internal bool Sample(Effect effect, double? factor = null)
    {
        double scaled = Scaled(factor ?? Scale?.Factor(effect.Link?.Stack, effect.Host) ?? 1);
        double value = Math.Max(0, 1 + (scaled - 1) * effect.Response.Magnitude);
        var values = effect.MultiplierValues ??= new();
        if (values.TryGetValue(this, out var previous) && previous == value) return false;
        values[this] = value;
        return true;
    }
}

internal sealed partial class Effects
{
    private bool MultiplierEnabled(ScaledMultiplier op) => op is not ActionSpeed || actionSpeedEnabled;

    private void SyncScaledModifiers(Entity host)
    {
        SyncProperties(host);
        SyncMovement(host);
        if (host is not EntityPlayer) return;
        // Sum logs so large opposing contributions cancel before the final clamp.
        double smithing = 0, drain = 0, recovery = 0;
        if (active.TryGetValue(host, out var map))
            foreach (var effect in map.Values)
            {
                if (effect.Count == 0 || effect.MultiplierValues == null) continue;
                foreach (var (op, factor) in effect.MultiplierValues)
                {
                    if (op is TemporalStabilityRate rate)
                    {
                        if (rate.Drain) drain += Math.Log(factor);
                        else recovery += Math.Log(factor);
                    }
                    else if (actionSpeedEnabled && op is ActionSpeed speed && (speed.Actions & SpeedAction.Smithing) != 0)
                        smithing += Math.Log(factor);
                }
            }
        SmithingSpeed.Publish(host, (float)Math.Clamp(Math.Exp(smithing), 0.5, 2));
        EntityModifiers.PublishStabilityRates(host, Math.Min(float.MaxValue, Math.Exp(drain)),
            Math.Min(float.MaxValue, Math.Exp(recovery)));
    }
}
