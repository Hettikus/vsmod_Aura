using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

public sealed record EffectStatus(string Id, string Code, string Source, int Tier, bool Enabled,
    long? RemainingMs, IReadOnlyList<string> Tags, string? Icon)
{
    public required EffectSpec Spec { get; init; }
    public float MagnitudeFactor { get; init; } = 1;
    public double DurationRate { get; init; } = 1;
    public long? BaseRemainingMs { get; init; }
    public bool IsImmuneSuppressed { get; init; }
    public bool IsPaused { get; init; }
    public bool IsSuppressed => Enabled && StackCount == 0 && RemainingMs != 0;
    public bool IsGrant { get; init; }
    public EffectOrigin? Origin { get; init; }
    public int StackCount { get; init; }
    public int? StackLimit { get; init; }
}
public sealed record EffectChange(Entity Host, string Reason, EffectStatus Status);

internal sealed class Effect
{
    internal required Definition Definition;
    internal required string Id;
    internal required string Source;
    internal required int Tier;
    internal required bool Enabled;
    internal required bool Grant;
    internal EffectOrigin? Origin;
    internal float? MaxHealthSnapshot;
    internal bool Reserved;
    internal string? Cycle;
    internal Response Response = Response.Normal;
    internal double Rate = 1;
    // Fraction of the final rounded-up millisecond that is outside the budget.
    internal double Rounding;
    internal double? BaseRemaining(long now) => Remaining(now) is long left ? Math.Max(0, (left - Rounding) * Rate) : null;
    internal static long CeilMs(double ms)
    {
        // Undo floating point noise when a rate change round-trips an integer.
        if (ms >= long.MaxValue) return long.MaxValue;
        double nearest = Math.Round(ms);
        return (long)(nearest > 0 && Math.Abs(nearest - ms) < 1e-8 ? nearest : Math.Ceiling(ms));
    }
    internal bool SetRate(double rate, long now)
    {
        if (Link != null) rate = 1;
        if (Rate == rate) return false;
        long anchor = PausedAt ?? now;
        if (Timer.End.HasValue && Link == null)
        {
            double ms = BaseRemaining(now)!.Value / rate;
            long actual = Math.Min(long.MaxValue - anchor, CeilMs(ms));
            Rounding = Math.Max(0, actual - ms);
            Timer = Timer with { End = anchor + actual };
        }
        Rate = rate;
        return true;
    }
    internal EnvironmentSample? Environment;
    internal bool MeetsConditions = true;
    internal List<Action>? ConditionListeners;
    internal int Count;
    internal int? Limit;
    internal long CommandId;
    internal long Order;
    internal long Displaced;
    internal StorageLink? Link;
    internal List<Action>? Listeners;
    internal Dictionary<ModifyEntityProperty,double>? PropertyValues;
    internal Dictionary<string,float>? ScaledValues;
    internal required TimerState Timer;
    internal required Entity Host;
    internal required Action<long> Wake;
    internal long? PausedAt;
    internal bool Expired(long now) => Timer.End <= (PausedAt ?? now);
    internal long? Remaining(long now) => Timer.End is long end ? Math.Max(0, end - (PausedAt ?? now)) : null;
    internal long? Due => PausedAt != null ? null : !Enabled || Count == 0 ? Timer.End : Timer.Due;

    internal EffectStatus Snapshot(long now) => new(Id, Definition.Code, Source, Tier, Enabled,
        Remaining(now), Array.AsReadOnly(Definition.Tags), Definition.Icon)
        { MagnitudeFactor = Response.Magnitude, DurationRate = Rate, IsImmuneSuppressed = Response.Immune,
            BaseRemainingMs = Rate == 1 && Rounding == 0 ? Remaining(now) : BaseRemaining(now) is double ms ? CeilMs(ms) : null,
            Spec = Definition.Spec, IsPaused = PausedAt != null, IsGrant = Grant, Origin = Origin, StackCount = Count, StackLimit = Limit };

    internal void Run(Action<IAuraOperation, EffectContext> step, Action<Exception> error)
    {
        for (int i = 0; i < Definition.Operations.Length; i++)
        {
            try { step(Definition.Operations[i], new(Host, $"aura-{Id}-{i}", Tier) {
                MagnitudeFactor = Response.Magnitude, Stack = Link?.Stack, MaxHealthSnapshot = MaxHealthSnapshot,
                ScaledValues = Definition.Operations[i] is ModifyStat { Scale: not null } ? ScaledValues ??= new() : null,
                Origin = Origin, StackCount = Count, StackLimit = Limit }); }
            catch (Exception ex) { error(ex); }
        }
    }

    internal TreeAttribute Save()
    {
        var row = new TreeAttribute();
        if (Origin != null) row["origin"] = Origin.Save();
        if (MaxHealthSnapshot is float hp) row.SetFloat("maxHp", hp);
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
        if (Rate != 1) row.SetDouble("durationRate", Rate);
        if (Rounding != 0) row.SetDouble("rounding", Rounding);
        if (Timer.Duration is long duration) row.SetLong("duration", duration);
        if (Timer.End is long end) row.SetLong("end", end);
        if (Timer.Interval is long interval) row.SetLong("interval", interval);
        if (Timer.Next is long next) row.SetLong("next", next);
        return row;
    }
}

internal sealed partial class Effects(Catalog catalog, Func<long> clock, Func<Calendar> calendar,
    Action<Exception> error, Action<EffectChange> notify, Action rearm)
{
    internal readonly Schedule Schedule = new();
    private readonly Dictionary<Entity, Dictionary<string, Effect>> active = new();
    internal EntityModifiers Modifiers { get; } = new();

    private readonly Dictionary<Entity, Dictionary<(bool ByTag, string Code, string Source), int>> bonuses = new();
    private long commandSequence;
    private long sequence;

    internal long Generation { get; private set; }
    internal bool Disabled { get; private set; }
    private bool clearing;

    internal void InitializeWorld(long generation, bool disabled)
    {
        Generation = generation;
        Disabled = disabled;
    }

    private void DiscardInvalid(Entity host)
    {
        if (host.Attributes.GetTreeAttribute(EffectStorage.Key) is {} passive &&
            (Disabled || passive.GetLong("generation") != Generation))
            host.Attributes.RemoveAttribute(EffectStorage.Key);
        if (Root(host) is { } root && (Disabled || root.GetLong("generation") != Generation))
            host.Attributes.RemoveAttribute("aura");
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

    private static bool Allowed(Entity host, Definition definition) =>
        (!definition.HasProperties || host.Properties != null) &&
        (!definition.Operations.Any(op => op is TemporalStabilityDrain) ||
            (host is Vintagestory.API.Common.EntityPlayer && host.GetBehavior<Vintagestory.GameContent.EntityBehaviorTemporalStabilityAffected>() != null)) &&
        (host is Vintagestory.API.Common.EntityPlayer || !definition.Operations.Any(op => op is NightVision or NightVisionProsequor or HeatResistantHands)) &&
        (!definition.Operations.Any(op => op is HealthPulse or ModifyMaxHealth or NaturalRegenMultiplier) ||
            host.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>() is { MaxHealth: > 0 }) &&
        (!definition.Operations.Any(op => op is OxygenDeprivation) ||
            host.GetBehavior<Vintagestory.GameContent.EntityBehaviorBreathe>() != null) &&
        definition.Operations.OfType<Protection>().All(op => op.Supports(host)) &&
        (definition.Exclusions.Length == 0 ||
        !host.Api.EntityTagRegistry.SlowEnumerateTagNames(host.Tags).Intersect(definition.Exclusions).Any());

    private static ITreeAttribute? Root(Entity host) => host.Attributes.GetTreeAttribute("aura");
    private static ITreeAttribute? Rows(Entity host) => Root(host)?.GetTreeAttribute("instances");

    private void Store(Effect effect)
    {
        var root = effect.Host.Attributes.GetOrAddTreeAttribute("aura");
        root.SetInt("schemaVersion", 1);
        root.SetLong("generation", Generation);
        root.GetOrAddTreeAttribute("instances")[effect.Id] = effect.Save();
    }

    private void Add(Effect effect)
    {
        if (!active.TryGetValue(effect.Host, out var map)) active.Add(effect.Host, map = new());
        if (effect.Definition.Operations.Any(op => op is ModifyMaxHealthPercent))
            effect.MaxHealthSnapshot ??= effect.Host.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>()!.MaxHealth;
        if (effect.CommandId == 0) effect.CommandId = ++commandSequence;
        map.Add(effect.Id, effect);
        Bind(effect, effect.Link);
        effect.Wake = now => Dispatch(effect, now);
        WatchConditions(effect);
        Schedule.Set(effect.Wake, effect.Due);
    }

    private void UnwatchScaling(Effect effect)
    {
        if (effect.Count > 0 && !effect.Definition.PollConditions) UnwatchAltitude(effect);
        if (effect.Listeners != null)
        {
            foreach (var listener in effect.Listeners) effect.Host.WatchedAttributes.UnregisterListener(listener);
            effect.Listeners = null;
        }
    }

    private void Deactivate(Effect effect)
    {
        UnwatchScaling(effect);
        effect.PropertyValues = null;
        if (effect.Count > 0) effect.Run((op, ctx) => op.Deactivate(ctx), error);
        effect.ScaledValues = null;
        effect.Count = 0;
    }

    private void Stop(Effect effect)
    {
        UnwatchConditions(effect);
        effect.Reserved = false;
        Schedule.Set(effect.Wake, null);
        Deactivate(effect);
    }

    internal int Count(Entity host, string code)
    {
        long now = clock();
        return active.TryGetValue(host, out var map)
            ? map.Values.Where(e => e.Definition.Code == code && !e.Expired(now)).Sum(e => e.Count) : 0;
    }

    internal int Limit(Entity host, string code) =>
        Capacity(host, code, new(null, 0, "refresh"), Participants(host));

    private long Bonus(Entity host, string code, bool byTag, IEnumerable<Effect>? candidates = null)
    {
        long total = 0;
        if (bonuses.TryGetValue(host, out var modifiers))
            foreach (var (key, bonus) in modifiers)
                if (key.ByTag == byTag && key.Code == code) total += bonus;
        if (active.TryGetValue(host, out var map))
        {
            long now = clock();
            foreach (var e in map.Values)
            {
                if (!e.Enabled || !e.MeetsConditions || e.Expired(now)) continue;
                if (!(candidates?.Contains(e) ?? e.Count > 0)) continue;
                foreach (var op in e.Definition.Operations)
                    if (op is ModifyStackLimit modifier && modifier.ByTag == byTag && modifier.Code == code) total += modifier.Bonus(e.Tier);
            }
        }
        return total;
    }

    internal bool SetModifier(Entity host, string code, string source, int bonus, bool byTag = false)
    {
        if (Disabled || string.IsNullOrWhiteSpace(source) || !System.Text.RegularExpressions.Regex.IsMatch(code, byTag ? @"^([\w.-]+:)?[\w.-]+$" : @"^[\w.-]+:[\w.-]+$") ||
            (byTag && code == "sameEffect")) return false;
        if (!bonuses.TryGetValue(host, out var map)) bonuses.Add(host, map = new());
        if (map.GetValueOrDefault((byTag, code, source)) == bonus)
        {
            if (map.Count == 0) bonuses.Remove(host);
            return true;
        }
        if (bonus == 0) map.Remove((byTag, code, source));
        else map[(byTag, code, source)] = bonus;
        if (map.Count == 0) bonuses.Remove(host);
        Balance(host);
        rearm();
        return true;
    }

    private void Commit(Effect effect, string reason)
    {
        Store(effect);
        Schedule.Set(effect.Wake, effect.Due);
        Balance(effect.Host, effect);
        rearm();
        if (Present(effect)) notify(new(effect.Host, reason, effect.Snapshot(clock())));
    }

    private void Dispatch(Effect effect, long now)
    {
        if (!effect.Enabled)
        {
            if (effect.Expired(now)) RemoveInstance(effect.Host, effect.Id, "expired");
            return;
        }
        effect.Timer = effect.Timer.Advance(now, out bool pulse);
        if (pulse && effect.Count > 0) effect.Run((op, ctx) => op.Pulse(ctx), error);
        // A pulse can remove the effect or despawn the host.
        if (!Present(effect) || !effect.Enabled) return;
        if (effect.Expired(now)) RemoveInstance(effect.Host, effect.Id, "expired");
        else
        {
            Store(effect);
            Schedule.Set(effect.Wake, effect.Due);
        }
    }

    private bool Present(Effect e) => active.GetValueOrDefault(e.Host)?.GetValueOrDefault(e.Id) == e;
    private Effect? Find(Entity host, string source) =>
        active.GetValueOrDefault(host)?.Values.FirstOrDefault(e => e.Source == source);
    private static string? SavedId(Entity host, string source) =>
        Rows(host)?.FirstOrDefault(pair => (pair.Value as ITreeAttribute)?.GetString("source") == source).Key;

    internal bool Apply(Entity host, Definition def, string source, int tier, bool grant,
        EffectOrigin? origin = null, StorageLink? link = null)
    {
        if (Disabled || def.IsItem || (def.Wear != null && link == null) ||
            (link?.Stack == null && def.NeedsStack)) return false;
        DiscardInvalid(host);
        if (string.IsNullOrWhiteSpace(source) || tier < 0 ||
            Root(host) is { } stored && stored.GetInt("schemaVersion") != 1) return false;
        if (grant && tier == 0)
        {
            if (SavedId(host, source) is not string id) return true;
            var existing = Rows(host)!.GetTreeAttribute(id)!;
            return existing.GetBool("grant") && existing.GetString("code") == def.Code && Remove(host, source);
        }
        if (tier == 0 || (grant && def.Lifetime != null) || !Allowed(host, def)) return false;
        var operation = def.Operations[0];
        if (!Definition.IsInstant(operation))
            return ApplyIndependent(host, def, source, tier, grant, origin, link);
        if (grant || !Passes(def, host, link?.Stack, def.PollConditions ? new() : null)) return false;
        var response = Incoming(host, def);
        if (response.Immune) return false;
        if (operation is CleanseOperation cleanse)
        {
            if (Cleanse(host, cleanse) == 0) return false;
        }
        else
        {
            var instant = (IInstantOperation)operation;
            if (!instant.CanApply(host)) return false;
            instant.ApplyOnce(host, response.Magnitude);
        }
        notify(new(host, "instant", new(Guid.NewGuid().ToString("N"), def.Code, source, tier,
            false, 0, Array.AsReadOnly(def.Tags), def.Icon) { Spec = def.Spec, Origin = origin, MagnitudeFactor = response.Magnitude }));
        return true;
    }

    internal bool Enable(Entity host, string source, bool enabled)
    {
        var effect = Find(host, source);
        if (Disabled || effect == null || !effect.Grant) return false;
        if (effect.Enabled == enabled) return true;
        if (enabled && !Allowed(host, effect.Definition)) return false;
        if (!enabled) Stop(effect);
        effect.Enabled = enabled;
        if (enabled)
        {
            WatchConditions(effect);
            effect.Timer = effect.Timer with { Next = checked(clock() + effect.Timer.Interval) };
        }
        Commit(effect, enabled ? "enabled" : "disabled");
        return true;
    }

    internal bool Remove(Entity host, string source, string reason = "removed")
    {
        var matches = active.GetValueOrDefault(host)?.Values.Where(e => e.Source == source).ToArray() ?? [];
        if (matches.Length == 0)
        {
            if (SavedId(host, source) is not string saved) return false;
            Rows(host)!.RemoveAttribute(saved);
            return true;
        }
        RemoveBatch(matches, reason);
        return true;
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
        if (map.Count == 0) active.Remove(host);
        Rows(host)?.RemoveAttribute(effect.Id);
        var snapshot = effect.Snapshot(clock());
        Bind(effect, null);
        Stop(effect);
        return new(host, reason, snapshot);
    }

    private int RemoveBatch(Effect[] effects, string reason)
    {
        var changes = effects.Where(Present).Select(e => Drop(e, reason)).ToArray();
        foreach (var host in effects.Select(e => e.Host).Distinct()) Balance(host);
        rearm();
        foreach (var change in changes) notify(change);
        return changes.Length;
    }

    internal EffectStatus[] List(Entity host, bool includeDisabled)
    {
        long now = clock();
        return active.TryGetValue(host, out var map)
            ? map.Values.Where(e => (includeDisabled || e.Count > 0) && !e.Expired(now))
                .Select(e => e.Snapshot(now)).ToArray() : [];
    }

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
        if (Disabled || active.ContainsKey(host) || Root(host) is not { } root || root.GetInt("schemaVersion") != 1 ||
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
                if (def.Code != row.GetString("code") || !Allowed(host, def) ||
                    Definition.IsInstant(def.Operations[0]) ||
                    timer.Interval <= 0 || timer.Interval.HasValue != timer.Next.HasValue ||
                    timer.Interval.HasValue != def.Interval.HasValue || timer.End.HasValue != timer.Duration.HasValue) continue;
                Add(new Effect
                {
                    Host = host, Definition = def, Id = id, Source = source, Tier = row.GetInt("tier"),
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

    internal void Detach(Entity host)
    {
        Modifiers.Sync(host, []);
        bonuses.Remove(host);
        if (propertyStates.Remove(host, out var state)) state.Resolve(host, null);
        else PropertyOverrides.ClearSaved(host);
        if (!active.Remove(host, out var map)) return;
        foreach (var effect in map.Values) { Bind(effect, null); Stop(effect); }
        rearm();
    }

    internal void Clear()
    {
        bonuses.Clear();
        foreach (var host in active.Keys.ToArray()) Detach(host);
    }
}
