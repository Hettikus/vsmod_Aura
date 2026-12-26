using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed partial class Effects
{
    // An applied snapshot belongs to its recipient. A linked effect belongs
    // to the storage supplying it, even when it targets someone else.
    private IEnumerable<Effect> OwnedBy(EntityPlayer player)
    {
        if (active.TryGetValue(player, out var live))
            foreach (var effect in live.Values)
                if (effect.Link == null) yield return effect;
        if (links.TryGetValue(player.Attributes, out var outgoing))
            foreach (var effect in outgoing) yield return effect;
    }

    internal void DispelOnDeath(EntityPlayer player)
    {
        long now = clock();
        var victims = new List<Effect>();
        var paused = new List<Effect>();
        foreach (var effect in OwnedBy(player))
        {
            if (!effect.Definition.Spec.PersistThroughDeath || effect.Expired(now))
            {
                victims.Add(effect);
                continue;
            }
            if (effect.PausedAt != null || (effect.Presentation==null && effect.Timer.Due == null && (effect.Budget?.LastDeadline ?? 0) <= now)) continue;
            effect.PausedAt = now;
            StopAnimations(effect);
            Schedule.Set(effect.Wake, null);
            Store(effect);
            paused.Add(effect);
        }

        // The flag is copied to each saved row so an absent provider does
        // not have to be loaded or its JSON compiled during death cleanup.
        var live = active.GetValueOrDefault(player);
        if (Rows(player) is {} rows)
        {
            foreach (var (id, value) in rows.ToArray())
            {
                if (live?.ContainsKey(id) == true) continue;
                if (value is ITreeAttribute row && row.GetBool("linked") && !row.GetBool("selfLinked")) continue;
                if (!Keep(value, now)) rows.RemoveAttribute(id);
            }
        }
        if (player.Attributes.GetTreeAttribute(EffectStorage.Key)?.GetTreeAttribute("effects") is {} stored)
        {
            foreach (var (id, value) in stored.ToArray())
                if (!Keep(value, now)) stored.RemoveAttribute(id);
            if (!stored.Any()) player.Attributes.RemoveAttribute(EffectStorage.Key);
        }

        bool stopAltitude = altitudes.TryGetValue(player, out var watch);
        if (stopAltitude) watch!.Stop();
        if (victims.Count > 0) RemoveBatch(victims.ToArray(), "death");
        else if (paused.Count > 0 || stopAltitude) rearm();
        foreach (var host in paused.Select(e=>e.Host).Distinct()) ActiveLayer.Publish(host,Participants(host).Where(e=>e.Count>0));
        foreach (var effect in paused)
            if (Present(effect)) notify(new(effect.Host, "deathPaused", effect.Snapshot(now)));
    }

    private static bool Keep(IAttribute value, long now)
    {
        if (value is not ITreeAttribute row || !row.GetBool("persistThroughDeath")) return false;
        if (row.HasAttribute("pausedAt")) return true;
        if (row.TryGetLong("end") <= now) return false;
        if (row.HasAttribute("end") || row.HasAttribute("next") || row.HasAttribute("reactions") || row.GetLong("cooldownUntil") > now) row.SetLong("pausedAt", now);
        return true;
    }

    internal void ResumeAfterDeath(EntityPlayer player)
    {
        long now = clock();
        var resumed = new List<Effect>();
        foreach (var effect in OwnedBy(player))
        {
            if (effect.PausedAt is not long paused) continue;
            effect.Timer = effect.Timer.Shift(now - paused);
            effect.Budget?.Shift(paused,now - paused);
            effect.PausedAt = null;
            StartAnimations(effect,now);
            if (effect.Link != null) effect.Link = effect.Link with { End = effect.Timer.End };
            Store(effect);
            Schedule.Set(effect.Wake, effect.Due);
            resumed.Add(effect);
        }
        // Live rows have already been rewritten. Shift remaining dormant
        // grants and player storage exactly once, including self-links.
        ResumeSaved(Rows(player), now);
        ResumeSaved(player.Attributes.GetTreeAttribute(EffectStorage.Key)?.GetTreeAttribute("effects"), now);
        if (altitudes.TryGetValue(player, out var watch)) StartAltitude(player, watch, now, true);
        else if (resumed.Count == 0) return;
        rearm();
        foreach (var host in resumed.Select(e=>e.Host).Distinct()) ActiveLayer.Publish(host,Participants(host).Where(e=>e.Count>0));
        foreach (var effect in resumed)
            if (Present(effect)) notify(new(effect.Host, "deathResumed", effect.Snapshot(now)));
    }

    private static void ResumeSaved(ITreeAttribute? rows, long now)
    {
        if (rows == null) return;
        foreach (var (_, value) in rows)
        {
            if (value is not ITreeAttribute row || row.TryGetLong("pausedAt") is not long paused) continue;
            if (row.TryGetLong("end") is long end) row.SetLong("end", checked(end + (now - paused)));
            if (row.TryGetLong("next") is long next) row.SetLong("next", checked(next + (now - paused)));
            HitBudget.ShiftSaved(row, paused, now - paused);
            row.RemoveAttribute("pausedAt");
        }
    }
}
