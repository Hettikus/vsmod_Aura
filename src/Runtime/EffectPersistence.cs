using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed partial class Effect
{
    internal TreeAttribute Save()
    {
        var row = new TreeAttribute();
        if (Origin != null) row["origin"] = Origin.Save();
        if (MaxHealthSnapshot is float hp) row.SetFloat("maxHp", hp);
        if (Link?.Wearer != true) Budget?.Write(row);
        row.SetString("code", Definition.Code);
        row.SetString("spec", Definition.Spec.Json);
        if (Definition.Spec.PersistThroughDeath) row.SetBool("persistThroughDeath", true);
        if (PausedAt is long paused) row.SetLong("pausedAt", paused);
        if (Displaced != 0) row.SetLong("displaced", Displaced);
        row.SetString("source", Source);
        row.SetBool("grant", Grant);
        if (Link != null)
        {
            row.SetBool("linked", true);
            if (ReferenceEquals(Link.Owner, Host.Attributes)) row.SetBool("selfLinked", true);
        }
        row.SetBool("enabled", Enabled);
        row.SetInt("tier", Tier);
        row.SetLong("order", Order);
        if (InstanceMagnitude != 1) row.SetFloat("instanceMagnitude", InstanceMagnitude);
        if (Rate != 1) row.SetDouble("durationRate", Rate);
        if (Rounding != 0) row.SetDouble("rounding", Rounding);
        if (Timer.Duration is long duration) row.SetLong("duration", duration);
        if (Timer.End is long end) row.SetLong("end", end);
        if (Timer.Interval is long interval) row.SetLong("interval", interval);
        if (Timer.Next is long next) row.SetLong("next", next);
        return row;
    }
}

internal sealed partial class Effects
{
    private static ITreeAttribute? Root(Entity host) => host.Attributes.GetTreeAttribute("aura");
    private static ITreeAttribute? Rows(Entity host) =>
        Root(host) is {} root && SaveFormat.Readable(root) ? root.GetTreeAttribute("instances") : null;

    private void Store(Effect effect)
    {
        if (effect.Transient) return;
        var root = effect.Host.Attributes.GetOrAddTreeAttribute("aura");
        root.SetInt("schemaVersion", SaveFormat.EntityVersion);
        root.SetLong("generation", Generation);
        root.GetOrAddTreeAttribute("instances")[effect.Id] = effect.Save();
    }

    private void DiscardInvalid(Entity host)
    {
        if (host.Attributes.GetTreeAttribute(EffectStorage.Key) is {} passive &&
            (Disabled || passive.GetLong("generation") != Generation))
            host.Attributes.RemoveAttribute(EffectStorage.Key);
        if (Root(host) is { } root && SaveFormat.Readable(root) && (Disabled || root.GetLong("generation") != Generation))
            host.Attributes.RemoveAttribute("aura");
    }

    private static string? SavedId(Entity host, string source) =>
        Rows(host)?.FirstOrDefault(pair => (pair.Value as ITreeAttribute)?.GetString("source") == source).Key;

    private static bool RestoringGrant(Entity host, Definition def, string source, int tier, bool grant) =>
        grant && SavedId(host, source) is string id && Rows(host)?.GetTreeAttribute(id) is {} row &&
        row.GetBool("grant") && row.GetInt("tier") == tier && row.GetString("spec") == def.Spec.Json;

    internal void Restore(Entity host, bool player)
    {
        ClearStaleProperties(host);
        if (!active.ContainsKey(host)) Modifiers.Sync(host, []);
        DiscardInvalid(host);
        if (player && host.Attributes.GetTreeAttribute(EffectStorage.Key) is {} passive &&
            passive.GetTreeAttribute("effects") is {} stored)
        {
            long current = clock();
            long elapsed = current - passive.GetLong("checkpoint", current);
            passive.SetLong("checkpoint", current);
            foreach (var pair in stored)
                if (pair.Value is ITreeAttribute entry && entry.TryGetLong("end") is long deadline)
                {
                    if (entry.TryGetLong("pausedAt") is long paused)
                    {
                        if (!host.Alive) continue;
                        entry.RemoveAttribute("pausedAt");
                        entry.SetLong("end", checked(deadline + (current - paused)));
                    }
                    else entry.SetLong("end", checked(deadline + elapsed));
                }
        }
        if (Disabled || active.ContainsKey(host) || Root(host) is not { } root || !SaveFormat.Readable(root) ||
            Rows(host) is not { } rows) return;
        long now = clock();
        long shift = player ? now - root.GetLong("checkpoint", now) : 0;
        if (player) root.SetLong("checkpoint", now);
        foreach (var (id, value) in rows.ToArray())
        {
            if (value is not ITreeAttribute row) continue;
            try
            {
                long? Read(string key) => row.HasAttribute(key) ? row.GetLong(key) : null;
                // Death and offline time overlap. Shift from a single anchor.
                long? pausedAt = Read("pausedAt");
                var timer = new TimerState(Read("duration"), Read("end"), Read("interval"), Read("next"))
                    .Shift(pausedAt.HasValue ? now - pausedAt.Value : shift);
                HitBudget.ShiftSaved(row, 0, pausedAt.HasValue ? now - pausedAt.Value : shift);
                if (pausedAt != null)
                {
                    if (host.Alive) { row.RemoveAttribute("pausedAt"); pausedAt = null; }
                    else { row.SetLong("pausedAt", now); pausedAt = now; }
                }
                if (timer.End <= now) { rows.RemoveAttribute(id); continue; }
                if (timer.End is long end) row.SetLong("end", end);
                if (timer.Next is long next) row.SetLong("next", next);
                long order = row.TryGetLong("order") ?? ++sequence;
                sequence = Math.Max(sequence, Math.Max(order, row.GetLong("displaced")));
                if (row.GetString("spec") is not string json) { rows.RemoveAttribute(id); continue; }
                if (row.GetBool("grant") || row.GetString("source") is not string source) continue;
                var def = catalog.Compile(EffectSpec.Parse(json));
                if (def.StoredModifier || def.Code != row.GetString("code") || !Allowed(host, def) ||
                    Definition.IsInstant(def.Operations[0]) ||
                    timer.Interval <= 0 || timer.Interval.HasValue != timer.Next.HasValue ||
                    timer.Interval.HasValue != def.Interval.HasValue || timer.End.HasValue != timer.Duration.HasValue) continue;
                Add(new Effect
                {
                    Budget = HitBudget.Load(def, row, null, calendar),
                    Host = host, Definition = def, Id = id, Source = source, Tier = row.GetInt("tier"),
                    InstanceMagnitude = Effect.SavedMagnitude(row),
                    Rate = row.GetDouble("durationRate", 1), Rounding = row.GetDouble("rounding"),
                    Enabled = true, Grant = false, Timer = timer, PausedAt = pausedAt, Wake = null!, Displaced = row.GetLong("displaced"),
                    Origin = row.GetTreeAttribute("origin") is { } origin ? EffectOrigin.Read(origin) : null,
                    MaxHealthSnapshot = row.HasAttribute("maxHp") ? row.GetFloat("maxHp") : null, Order = order
                });
            }
            catch (Exception ex) { error(ex); }
        }
        Balance(host, silent: true);
        rearm();
    }
}
