using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed partial class Effects
{
    internal int RemoveMatching(Entity host, Func<Effect, bool> match, bool includeExpired = false)
    {
        if (!active.TryGetValue(host, out var map)) return 0;
        long now = clock();
        var matches = map.Values.Where(e => (includeExpired || !e.Expired(now)) && match(e)).ToArray();
        return matches.Length == 0 ? 0 : RemoveBatch(matches, "removed");
    }

    internal bool Remove(Entity host, string source) => RemoveBySource(host, source) > 0;

    internal int RemoveBySource(Entity host, string source)
    {
        if (string.IsNullOrWhiteSpace(source)) return 0;
        var matches = active.GetValueOrDefault(host)?.Values.Where(e => e.Source == source).ToArray() ?? [];
        if (matches.Length != 0) return RemoveBatch(matches, "removed");
        // Grants remain in the save until their provider confirms or withdraws them after load.
        if (SavedId(host, source) is not string saved) return 0;
        Rows(host)!.RemoveAttribute(saved);
        return 1;
    }

    internal bool RemoveInstance(Entity host, string id, string reason = "removed")
    {
        if (active.GetValueOrDefault(host)?.GetValueOrDefault(id) is not { } effect) return false;
        RemoveBatch([effect], reason);
        return true;
    }

    private EffectChange Drop(Effect effect, string reason)
    {
        var host = effect.Host;
        var map = active[host];
        map.Remove(effect.Id);
        if (effect.Definition.Defenses.Length != 0) defenseGraphs.Remove(host);
        if (effect.Definition.StackLimits.Length != 0) UntrackStackProvider(effect);
        if (map.Count == 0) active.Remove(host);
        Rows(host)?.RemoveAttribute(effect.Id);
        var snapshot = effect.Snapshot(clock());
        Bind(effect, null);
        Stop(effect);
        return new(host, reason, snapshot);
    }

    private int RemoveBatch(Effect[] effects, string reason)
    {
        List<Effect>? endings = null;
        if (!Administrative && reason is "expired" or "cleansed" or "depleted" or "removed")
            foreach (var e in effects)
                if (e.Count > 0 && e.Definition.Reactions.Length > 0 && Present(e) &&
                    (reason != "removed" || e.Link == null)) (endings ??= new()).Add(e);
        var changes = effects.Where(Present).Select(e => Drop(e, reason)).ToArray();
        foreach (var host in effects.Select(e => e.Host).Distinct()) Balance(host);
        rearm();
        foreach (var change in changes) notify(change);
        if (endings != null) foreach (var e in endings) Lifecycle(e,reason,true);
        return changes.Length;
    }

    private void UnwatchScaling(Effect effect)
    {
        if (effect.Count > 0 && !effect.Definition.PollConditions) UnwatchAltitude(effect);
        if (effect.Listeners != null)
        {
            CancelDeferredScale(effect);
            foreach (var listener in effect.Listeners) effect.Host.WatchedAttributes.UnregisterListener(listener);
            effect.Listeners = null;
        }
    }

    private void Deactivate(Effect effect)
    {
        UnwatchScaling(effect);
        effect.PropertyValues = null;
        effect.MultiplierValues = null;
        effect.MovementValues = null;
        if (effect.Count > 0) effect.Run((op, ctx) => op.Deactivate(ctx), error);
        effect.ScaledValues = null;
        effect.Count = 0;
    }

    private void Stop(Effect effect)
    {
        StopAnimations(effect);
        UnwatchConditions(effect);
        effect.Reserved = false;
        Schedule.Set(effect.Wake, null);
        Deactivate(effect);
    }

    internal void Detach(Entity host)
    {
        Modifiers.Sync(host, []);
        ActiveLayer.Publish(host, []);
        Stepping.Publish(host);
        Climbing.Clear(host);
        FallGravity.Publish(host);
        GroundMovement.Publish(host);
        if (host is Vintagestory.API.Common.EntityPlayer)
        {
            SmithingSpeed.Publish(host, 1);
            EntityModifiers.PublishStabilityRates(host, 1, 1);
        }
        reactions.Remove(host);
        eventIndex.Remove(host);
        transitions.Remove(host);
        bonuses.Remove(host);
        if (propertyStates.Remove(host, out var state)) state.Resolve(host, null);
        else PropertyOverrides.ClearSaved(host);
        if (!active.Remove(host, out var map)) return;
        stackProviders.Remove(host);
        defenseGraphs.Remove(host);
        foreach (var effect in map.Values) { Bind(effect, null); Stop(effect); }
        rearm();
    }

    internal void Clear()
    {
        ClearBlockEffects(false);
        ClearHosts();
        bonuses.Clear();
        foreach (var host in active.Keys.ToArray()) Detach(host);
    }

    internal int Uninstall(IEnumerable<Entity> loaded)
    {
        if (clearing) return 0;
        if (!Disabled) Generation = checked(Generation + 1);
        Disabled = clearing = true;
        bonuses.Clear();
        int removed = 0;
        try
        {
            ClearBlockEffects(true);
            ClearHosts();
            // Include dormant records, unconfirmed grants and hosts outside LoadedEntities.
            foreach (var host in active.Keys.Concat(loaded).Distinct().ToArray())
            {
                if (host.Attributes.HasAttribute("aura") || host.Attributes.HasAttribute(EffectStorage.Key)) removed++;
                host.Attributes.RemoveAttribute(EffectStorage.Key);
                Detach(host);
                host.Attributes.RemoveAttribute("aura");
            }
        }
        finally { clearing = false; }
        return removed;
    }

    internal bool Resume()
    {
        if (clearing) return false;
        Disabled = false;
        return true;
    }
}
