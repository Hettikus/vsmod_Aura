using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed partial class Effects
{
    private const int AltitudeIntervalMs = 2000;
    private readonly Dictionary<Entity, AltitudeWatch> altitudes = new();

    private PositionTracker? positions;
    internal PositionTracker Positions => positions ??= new(Schedule);
    private const PositionChange HeightChanges = PositionChange.Vertical | PositionChange.Dimension;

    private sealed class AltitudeWatch
    {
        internal readonly HashSet<Effect> Members = new();
        internal PositionTracker.Subscription? Listener;
        internal int Environmental;
        internal bool Updating;
        internal ExternalValues? External;
        internal void Acquire(Effect effect, Catalog catalog, Action<Exception> error, Action<Entity> notify)
        {
            if (effect.Definition.ExternalKeys.Length > 0)
                (External ??= new(catalog, effect.Host, error, notify)).Acquire(effect.Definition.ExternalKeys);
        }
        internal void Stop()
        {
            Listener?.Dispose();
            Listener = null;
            if (External != null)
            {
                foreach (var e in Members) External.Release(e.Definition.ExternalKeys);
                External = null;
            }
        }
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
            watch.Stop();
            if (enabled)
            {
                if (host is not EntityPlayer { Alive: false }) StartAltitude(host, watch, now, true);
                continue;
            }
            foreach (var effect in watch.Members.ToArray())
            {
                if (!watch.Members.Contains(effect)) continue;
                if (effect.Definition.PollConditions)
                {
                    Recheck(effect, true);
                    // An "any" condition can still pass via a non-polled branch.
                    if (effect.Count == 0 || !watch.Members.Contains(effect)) continue;
                }
                effect.Run((op, ctx) =>
                {
                    if (op is MovementModifier { Scale.Source: "altitude" or "external" } step)
                        effect.MovementValues?.Remove(step);
                    if (op is ScaledMultiplier { Scale.Source: "altitude" or "external" } multiplier)
                        effect.MultiplierValues?.Remove(multiplier);
                    if (op is ModifyEntityProperty { Scale.Source: "altitude" or "external" } property)
                        effect.PropertyValues?.Remove(property);
                    if (op is not ModifyStat { Scale.Source: "altitude" or "external" }) return;
                    ctx.ScaledValues?.Remove(ctx.Key);
                    op.Deactivate(ctx);
                }, error);
            }
            SyncScaledModifiers(host);
        }
        rearm();
    }

    private void WatchAltitude(Effect effect)
    {
        var host = effect.Host;
        if (!altitudes.TryGetValue(host, out var watch))
        {
            watch = new();
            altitudes.Add(host, watch);
            if (pollingEnabled && host is not EntityPlayer { Alive: false })
                StartAltitude(host, watch, clock(), false);
        }
        // A new grant can have sampled another elevation mid-interval, even
        // if the player returns to the previous height before the next check.
        else if (watch.Listener is {} listener &&
                 (BlockPosition.Read(host).Since(listener.Last) & HeightChanges) != 0)
            listener.Invalidated = true;

        if (!watch.Members.Add(effect)) return;
        if (watch.Listener != null) watch.Acquire(effect, catalog, error, ExternalChanged);
        if (effect.Definition.Environmental || effect.Definition.ExternalKeys.Length > 0)
        {
            watch.Environmental++;
            if (watch.Listener != null) watch.Listener.EverySample = true;
        }
    }

    private void UnwatchAltitude(Effect effect)
    {
        if (!altitudes.TryGetValue(effect.Host, out var watch) || !watch.Members.Remove(effect)) return;
        watch.External?.Release(effect.Definition.ExternalKeys);
        if ((effect.Definition.Environmental || effect.Definition.ExternalKeys.Length > 0) && --watch.Environmental == 0 && watch.Listener != null)
            watch.Listener.EverySample = false;
        if (watch.Members.Count > 0) return;
        watch.Stop();
        altitudes.Remove(effect.Host);
    }

    private void StartAltitude(Entity host, AltitudeWatch watch, long now, bool refresh)
    {
        watch.Stop();
        if (!pollingEnabled) return;
        watch.Listener = Positions.Subscribe(host, now, AltitudeIntervalMs, HeightChanges,
            (time, pos, changes) => Poll(host, time, watch, pos.Y, (changes & HeightChanges) != 0));
        watch.Listener.EverySample = watch.Environmental > 0;
        foreach (var e in watch.Members) watch.Acquire(e, catalog, error, ExternalChanged);
        if (refresh) Poll(host, now, watch, watch.Listener.Last.Y, true, true);
    }

    private bool deferExternal = true;

    internal void SetDeferExternal(bool enabled)
    {
        if (deferExternal == enabled) return;
        deferExternal = enabled;
        if (!enabled)
            foreach (var host in altitudes.Keys.ToArray()) ExternalChanged(host);
    }

    private void ExternalChanged(Entity host)
    {
        if (deferExternal || !pollingEnabled || balancing.Contains(host) ||
            !altitudes.TryGetValue(host, out var watch) || watch.Listener == null || watch.Updating) return;
        Poll(host, clock(), watch, 0, false, notificationsOnly: true);
    }

    private void Poll(Entity host, long now, AltitudeWatch watch, double y, bool moved,
        bool initial = false, bool notificationsOnly = false)
    {
        // A notification caused by this update stays dirty for the next regular sample.
        watch.Updating = true;
        try { ProcessSample(host, now, watch, y, moved, initial, notificationsOnly); }
        finally { watch.Updating = false; }
    }

    private void ProcessSample(Entity host, long now, AltitudeWatch watch, double y, bool moved,
        bool initial, bool notificationsOnly)
    {
        bool externalChanged = !initial && watch.External?.Refresh(notificationsOnly) == true;
        if (notificationsOnly && !externalChanged) return;
        double? altitude = null;
        if (!notificationsOnly) watch.Sample?.Reset();
        bool changed = false;
        // Stat listeners can remove grants while updating a contribution.
        foreach (var effect in watch.Members.ToArray())
        {
            if (!watch.Members.Contains(effect) || effect.Expired(now)) continue;
            var def = effect.Definition;
            if (def.PollConditions && (initial || (!notificationsOnly && def.Environmental) || (moved && def.AltitudeCondition) ||
                watch.External?.Changed(def.ExternalConditions) == true))
            {
                watch.Sample ??= new();
                watch.Sample.External = watch.External;
                Recheck(effect, true, watch.Sample);
            }
            if (effect.Count == 0 || !watch.Members.Contains(effect)) continue;
            bool height = moved && def.AltitudeScaling;
            bool external = def.ExternalScaling.Length > 0 && (initial || watch.External?.Changed(def.ExternalScaling) == true);
            if (!height && !external) continue;
            if (height) altitude ??= NumericInput.Altitude(host, y);
            changed |= UpdateScales(effect, height ? altitude : null, external ? watch.External : null, initial);
        }
        if (changed) SyncScaledModifiers(host);
    }

    private bool UpdateScales(Effect effect, double? altitude, ExternalValues? external, bool initial,
        StatSample? stats = null, StatSample? previous = null)
    {
        bool changed = false;
        effect.Run((op, ctx) =>
        {
            var scale = Scaling.Of(op);
            double factor;
            if (scale?.Source == "altitude" && altitude.HasValue) factor = scale.Normalize(altitude.Value);
            else if (scale?.Source == "external" && external != null &&
                     (initial || external.Changed(scale.Input.ExternalKeys)))
                factor = scale.Normalize(scale.Input.ExternalValue(external));
            else if (scale?.Source == "stat" && stats != null &&
                     (initial || stats.Changed(previous!, scale.Input.StatKeys)))
                factor = scale.Normalize(scale.Input.StatValue(stats));
            else return;
            if (op is ModifyStat stat) stat.ApplyFactor(ctx, factor);
            if (op is MovementModifier step && MovementEnabled(step)) changed |= step.Sample(effect, factor);
            if (op is ScaledMultiplier multiplier && MultiplierEnabled(multiplier)) changed |= multiplier.Sample(effect, factor);
            if (propertiesEnabled && op is ModifyEntityProperty property) changed |= property.Sample(effect, factor);
        }, error);
        return changed;
    }
}
