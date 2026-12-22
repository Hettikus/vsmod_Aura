using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed partial class Effects
{
    private const int AltitudeIntervalMs = 2000;
    private readonly Dictionary<Entity, AltitudeWatch> altitudes = new();

    private sealed class AltitudeWatch
    {
        internal readonly HashSet<Effect> Members = new();
        internal required Action<long> Wake;
        internal double LastY;
        internal EnvironmentSample? Sample;
    }

    private bool pollingEnabled = true;

    internal void SetPolling(bool enabled)
    {
        if (enabled == pollingEnabled) return;
        pollingEnabled = enabled;
        long now = clock();
        foreach (var (host, watch) in altitudes.ToArray())
        {
            if (altitudes.GetValueOrDefault(host) != watch) continue;
            watch.LastY = double.NaN;
            if (enabled)
            {
                if (host is not EntityPlayer { Alive: false }) PollAltitude(host, now);
                continue;
            }
            Schedule.Set(watch.Wake, null);
            foreach (var effect in watch.Members.ToArray())
            {
                if (!watch.Members.Contains(effect)) continue;
                if (effect.Definition.PollConditions) { Recheck(effect, true); continue; }
                effect.Run((op, ctx) =>
                {
                    if (op is ModifyEntityProperty { Scale.Source: "altitude" } property)
                        effect.PropertyValues?.Remove(property);
                    if (op is not ModifyStat { Scale.Source: "altitude" }) return;
                    ctx.ScaledValues?.Remove(ctx.Key);
                    op.Deactivate(ctx);
                }, error);
            }
            SyncProperties(host);
        }
        rearm();
    }

    private void WatchAltitude(Effect effect)
    {
        var host = effect.Host;
        if (!altitudes.TryGetValue(host, out var watch))
        {
            watch = new() { Wake = now => PollAltitude(host, now), LastY = pollingEnabled ? Math.Floor(host.Pos.Y) : double.NaN };
            altitudes.Add(host, watch);
            if (pollingEnabled && host is not EntityPlayer { Alive: false }) Schedule.Set(watch.Wake, clock() + AltitudeIntervalMs);
        }
        // An effect joining mid-interval may have sampled a different height.
        else if (pollingEnabled && watch.LastY != Math.Floor(host.Pos.Y)) watch.LastY = double.NaN;
        watch.Members.Add(effect);
    }

    private void UnwatchAltitude(Effect effect)
    {
        if (!altitudes.TryGetValue(effect.Host, out var watch) ||
            !watch.Members.Remove(effect) || watch.Members.Count > 0) return;
        Schedule.Set(watch.Wake, null);
        altitudes.Remove(effect.Host);
    }

    private void PollAltitude(Entity host, long now)
    {
        if (!pollingEnabled || !altitudes.TryGetValue(host, out var watch)) return;
        if (Schedule.Timing is not {} timing) { Poll(host, now, watch); return; }
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try { Poll(host, now, watch); }
        finally { timing.Polling.Record(System.Diagnostics.Stopwatch.GetTimestamp() - start); }
    }

    private void Poll(Entity host, long now, AltitudeWatch watch)
    {
        Schedule.Set(watch.Wake, now + AltitudeIntervalMs);
        double y = Math.Floor(host.Pos.Y);
        bool moved = watch.LastY != y;
        watch.LastY = y;
        double altitude = moved ? NumericInput.Altitude(host, y) : double.NaN;
        watch.Sample?.Reset();
        bool changed = false;
        // Stat listeners can remove grants while updating a contribution.
        foreach (var effect in watch.Members.ToArray())
        {
            if (!watch.Members.Contains(effect) || effect.Expired(now)) continue;
            if (effect.Definition.PollConditions) Recheck(effect, true, watch.Sample ??= new());
            if (!moved || effect.Count == 0 || !watch.Members.Contains(effect)) continue;
            effect.Run((op, ctx) =>
            {
                if (op is ModifyStat { Scale: { Source: "altitude" } scale } stat)
                    stat.ApplyFactor(ctx, scale.Normalize(altitude));
                if (propertiesEnabled && op is ModifyEntityProperty { Scale: { Source: "altitude" } source } property)
                {
                    changed |= property.Sample(effect, source.Normalize(altitude));
                }
            }, error);
        }
        if (changed) SyncProperties(host);
    }
}
