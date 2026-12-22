using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed partial class Effects
{
    private Effect[] Participants(Entity host, bool includeSuppressed = false)
    {
        if (!active.TryGetValue(host, out var map)) return [];
        long now = clock();
        return map.Values.Where(e => e.Enabled && !e.Expired(now)
            && (includeSuppressed || e.Reserved)).OrderBy(e => e.Order).ToArray();
    }

    private static bool Member(Effect effect, string key, StackRule rule) =>
        rule.Tag == null ? effect.Definition.Code == key :
        effect.Definition.Rules.Types.Any(r => r.Tag == key);

    private static int OriginBonus(Effect effect, StackRule rule) =>
        rule.Tag == null ? effect.Definition.Rules.Same.Bonus :
        effect.Definition.Rules.Types.First(r => r.Tag == rule.Tag).Bonus;

    private int Capacity(Entity host, string key, StackRule rule, IEnumerable<Effect> candidates, IEnumerable<Effect>? contributors = null)
    {
        int highest = 0;
        foreach (var e in candidates)
            if (Member(e, key, rule)) highest = Math.Max(highest, OriginBonus(e, rule));
        return (int)Math.Clamp(1L + highest + Bonus(host, key, rule.Tag != null, contributors), 1, int.MaxValue);
    }

    private static StackRule TagRule(string tag) => new(tag, 0, "replaceOldest");

    internal int? TagLimit(Entity host, string tag) => Capacity(host, tag, TagRule(tag), Participants(host));

    internal int TagCount(Entity host, string tag) =>
        Participants(host).Where(e => Member(e, tag, TagRule(tag))).Select(e => e.Definition.Code).Distinct().Count();

    private static int Usage(IEnumerable<Effect> entries, StackRule rule) => rule.Tag == null
        ? entries.Count() : entries.Select(e => e.Definition.Code).Distinct().Count();

    private static Effect Choose(IEnumerable<Effect> entries, string policy) => policy switch
    {
        "replaceOldest" => entries.MinBy(e => e.Order)!,
        "replaceShortest" or "refresh" =>
            entries.OrderBy(e => e.Timer.End ?? long.MaxValue).ThenBy(e => e.Order).First(),
        "replaceWeakest" => entries.OrderBy(e => e.Definition.Rules.Comparison)
            .ThenBy(e => e.Order).First(),
        _ => entries.MaxBy(e => e.Order)!
    };

    private static IEnumerable<StackRule> RulesFor(Definition def) => def.Rules.Types.Prepend(def.Rules.Same);

    // Check every applicable rule before touching live effects. Type replacement must
    // release a distinct code, so every retained instance of the chosen code goes.
    private bool Plan(Effect incoming, HashSet<Effect> discard, out Effect? refresh)
    {
        refresh = null;
        var host = incoming.Host;
        var existing = Participants(host);
        var all = Participants(host, true);
        foreach (var rule in RulesFor(incoming.Definition))
        {
            string key = rule.Tag ?? incoming.Definition.Code;
            var members = existing.Where(e => Member(e, key, rule) && !discard.Contains(e)).ToList();
            if (rule.Tag != null && members.Any(e => e.Definition.Code == incoming.Definition.Code)) continue;
            while (Usage(members, rule) >= Capacity(host, key, rule, members.Append(incoming)))
            {
                if (rule.Overflow == "reject") return false;
                if (rule.Overflow == "suppress") break;
                var victim = Choose(members, rule.Overflow);
                if (rule.Overflow == "refresh")
                {
                    if (victim.Timer.End == null)
                    {
                        discard.Add(victim);
                        members.Remove(victim);
                        continue;
                    }
                    if (victim.Grant) return false;
                    refresh = victim;
                    break;
                }
                if (rule.Tag == null) discard.Add(victim);
                else discard.UnionWith(all.Where(e => !e.Response.Immune && e.Definition.Code == victim.Definition.Code && Member(e, key, rule)));
                // Replacing a capacity provider may require releasing another slot.
                members.RemoveAll(discard.Contains);
            }
        }
        return true;
    }

    private bool ApplyIndependent(Entity host, Definition def, string source, int tier, bool grant, EffectOrigin? origin, StorageLink? link)
    {
        var previous = Find(host, source);
        if (previous != null && (previous.Definition.Code != def.Code || previous.Grant != grant)) return false;
        if (grant && previous != null)
        {
            if (previous.Tier == tier && previous.Definition.Spec.Json == def.Spec.Json && ReferenceEquals(previous.Link?.Owner, link?.Owner)
                && previous.Link?.Id == link?.Id && previous.Link?.End == link?.End && ReferenceEquals(previous.Link?.Stack, link?.Stack))
            {
                previous.Link = link;
                return true;
            }
            long? nextInterval = def.Interval?.Resolve(calendar());
            bool keepTimer = previous.Link == null && link == null;
            var timer = new TimerState(keepTimer ? previous.Timer.Duration : null,
                keepTimer ? previous.Timer.End : link?.End, nextInterval,
                nextInterval == previous.Timer.Interval ? previous.Timer.Next : checked(clock() + nextInterval));
            Stop(previous);
            if (def.Operations.Any(op => op is ModifyMaxHealthPercent))
                previous.MaxHealthSnapshot ??= host.GetBehavior<Vintagestory.GameContent.EntityBehaviorHealth>()!.MaxHealth;
            previous.Tier = tier;
            previous.Timer = timer;
            if (!keepTimer) { previous.Rate = 1; previous.Rounding = 0; }
            previous.Definition = def;
            Bind(previous, link);
            previous.Origin = origin;
            WatchConditions(previous);
            Commit(previous, "updated");
            return true;
        }

        string? saved = previous == null ? SavedId(host, source) : null;
        var row = saved == null ? null : Rows(host)?.GetTreeAttribute(saved);
        if (row != null && (!grant || !row.GetBool("grant") || row.GetString("code") != def.Code)) return false;
        long now = clock();
        var settings = def.Lifetime != null || def.Interval != null ? calendar() : default;
        long? lifetime = def.Lifetime?.Resolve(settings);
        long? end = link?.End ?? checked(now + lifetime);
        if (grant && link == null && row != null && !row.GetBool("linked"))
        {
            lifetime = row.TryGetLong("duration");
            end = row.TryGetLong("end");
        }
        bool sameSchedule = row != null && def.Spec.Json == row.GetString("spec");
        long? interval = (sameSchedule ? row?.TryGetLong("interval") : null) ?? def.Interval?.Resolve(settings);
        var incoming = new Effect
        {
            Host = host, Definition = def, Source = source, Tier = tier, Grant = grant, Origin = origin,
            MaxHealthSnapshot = row?.HasAttribute("maxHp") == true ? row.GetFloat("maxHp") : null,
            Rate = link == null ? row?.GetDouble("durationRate", 1) ?? 1 : 1,
            Rounding = link == null ? row?.GetDouble("rounding") ?? 0 : 0,
            Link = link, PausedAt = row?.TryGetLong("pausedAt"), Displaced = row?.GetLong("displaced") ?? 0,
            Order = row?.TryGetLong("order") ?? ++sequence, Id = saved ?? Guid.NewGuid().ToString("N"),
            Enabled = row?.GetBool("enabled", true) ?? true, Wake = null!,
            Timer = new(lifetime, end, interval, (sameSchedule ? row?.TryGetLong("next") : null) ?? checked(now + interval))
        };
        var discard = new HashSet<Effect>();
        Effect? refresh = null;
        bool blocked = Incoming(host, def, incoming).Immune;
        if (blocked && !grant && end != null) return false;
        if (!blocked && incoming.Enabled && saved == null && !Plan(incoming, discard, out refresh)) return false;
        bool stacked = Count(host, def.Code) > 0;
        if (refresh != null)
        {
            // Keep the interval phase. The new origin
            // owns this dose, so a refresh cannot inherit another item's permissions.
            if (incoming.Timer.Interval == refresh.Timer.Interval)
                incoming.Timer = incoming.Timer with { Next = refresh.Timer.Next };
            incoming.MaxHealthSnapshot = refresh.MaxHealthSnapshot;
            incoming.CommandId = refresh.CommandId;
            incoming.Id = refresh.Id;
            incoming.Order = refresh.Order;
            Drop(refresh, "refreshed");
        }
        foreach (var permanent in discard.Where(e => e.Timer.End == null).ToArray())
        {
            discard.Remove(permanent);
            permanent.Displaced = ++sequence;
            Store(permanent);
        }
        var removed = discard.Where(Present).Select(e => Drop(e, "replaced")).ToArray();
        Add(incoming);
        Commit(incoming, refresh != null ? "refreshed" : saved != null ? "restored" : stacked ? "stacked" : "applied");
        foreach (var change in removed) notify(change);
        return true;
    }

    private IEnumerable<(string Key, StackRule Rule)> Constraints(Effect[] all)
    {
        foreach (var def in all.Select(e => e.Definition).DistinctBy(d => d.Code))
            yield return (def.Code, def.Rules.Same);
        foreach (var tag in all.SelectMany(e => e.Definition.Rules.Types).Select(r => r.Tag!)
            .Distinct().Order(StringComparer.Ordinal))
            yield return (tag, TagRule(tag));
    }

    private readonly HashSet<Entity> balancing = new();
    private readonly HashSet<Entity> pendingConditions = new();

    private void Balance(Entity host, Effect? primary = null, bool silent = false)
    {
        if (!balancing.Add(host))
        {
            pendingConditions.Add(host);
            return;
        }
        try
        {
            // Bound feedback from provider operations which toggle their own inputs.
            int remaining = (active.GetValueOrDefault(host)?.Count ?? 0) + 1;
            do
            {
                BalanceOnce(host, primary, silent);
                if (!pendingConditions.Remove(host)) return;
            } while (--remaining > 0);
            error(new InvalidOperationException("Aura conditions did not stabilize"));
        }
        finally
        {
            pendingConditions.Remove(host);
            balancing.Remove(host);
        }
    }

    private HashSet<Effect> SelectStacks(Entity host, Effect[] all)
    {
        var chosen = new HashSet<Effect>(all);
        var constraints = Constraints(all).ToArray();
        bool changed;
        do
        {
            changed = false;
            foreach (var (key, rule) in constraints)
            {
                var members = chosen.Where(e => Member(e, key, rule)).OrderBy(e => e.Order).ToArray();
                if (Usage(members, rule) <= Capacity(host, key, rule, members, chosen)) continue;
                var victim = members.Any(e => e.Displaced > 0)
                    ? members.Where(e => e.Displaced > 0).MinBy(e => e.Displaced)!
                    : members[^1];
                foreach (var e in members)
                {
                    if (rule.Tag == null ? e != victim : e.Definition.Code != victim.Definition.Code) continue;
                    chosen.Remove(e);
                }
                changed = true;
            }
        } while (changed);

        // A second rule may have released a previously occupied slot.
        foreach (var e in all.OrderBy(e => e.Displaced != 0).ThenByDescending(e => e.Displaced))
        {
            if (chosen.Contains(e)) continue;
            chosen.Add(e);
            if (RulesFor(e.Definition).Any(r =>
            {
                string key = r.Tag ?? e.Definition.Code;
                return Usage(chosen.Where(x => Member(x, key, r)), r) > Capacity(host, key, r, chosen, chosen);
            })) chosen.Remove(e);
        }

        return chosen;
    }

    // Removing a capacity provider can invalidate a previously satisfied rule.
    // Every pass removes at least one candidate, and no suppressed origin funds capacity.
    private void BalanceOnce(Entity host, Effect? primary, bool silent)
    {
        if (clearing) return;
        var all = Participants(host, true);
        var providers = all.Where(e => e.MeetsConditions && e.Definition.Defenses.Length > 0).ToArray();
        DefenseGraph? graph = null;
        HashSet<Effect> chosen;
        if (providers.Length == 0) chosen = SelectStacks(host, all);
        else
        {
            // Exclude stack losers from the graph. Retain immune candidates so
            // reciprocal immunity is evaluated as a single component.
            var eligible = providers;
            int attempts = providers.Length + 1;
            while (true)
            {
                graph = new DefenseGraph(eligible);
                chosen = SelectStacks(host, all.Where(e => !graph.For(e).Immune).ToArray());
                var next = providers.Where(e => chosen.Contains(e) || graph.For(e).Immune).ToArray();
                if (eligible.SequenceEqual(next)) break;
                if (--attempts == 0)
                {
                    host.Api?.Logger.Warning("[Aura] Stack and immunity rules conflict. Ignoring unstable sources.");
                    graph = new DefenseGraph(eligible.Intersect(next));
                    chosen = SelectStacks(host, all.Where(e => !graph.For(e).Immune).ToArray());
                    break;
                }
                eligible = next;
            }
        }
        var changes = new List<EffectChange>();
        long now = clock();
        // Disabled grants can still have explicit deadlines. They do not
        // supply defenses or reserve slots, but their own clock still runs.
        if (active.TryGetValue(host, out var map) && all.Length < map.Count)
        {
            foreach (var e in map.Values)
            {
                if (e.Enabled || e.Expired(now)) continue;
                var dormant = graph?.For(e) ?? Response.Normal;
                if (e.SetRate(dormant.Rate, now))
                {
                    Store(e);
                    Schedule.Set(e.Wake, e.Due);
                    if (e != primary) changes.Add(new(host, "resistanceChanged", e.Snapshot(now)));
                }
            }
        }
        foreach (var e in all)
        {
            if (!Present(e)) continue;
            var response = graph?.For(e) ?? Response.Normal;
            if (response.Immune && !e.Grant && e.Timer.End.HasValue)
            {
                if (e.Definition.Defenses.Length > 0) pendingConditions.Add(host);
                changes.Add(Drop(e, "immune"));
                continue;
            }
            bool rateChanged = e.SetRate(response.Rate, now);
            if (rateChanged)
            {
                Store(e);
                Schedule.Set(e.Wake, e.Due);
            }
            bool adjusted = e.Response != response || rateChanged;
            e.Reserved = chosen.Contains(e);
            int count = e.Reserved && e.MeetsConditions ? 1 : 0;
            // Keep the rank when a provider reconnects before its competitor.
            // Reconfirmation order must not decide which permanent effect wins.
            int limit = Capacity(host, e.Definition.Code, e.Definition.Rules.Same, chosen, chosen);
            if (count == e.Count && limit == e.Limit && !adjusted) continue;
            if (count != e.Count || (count > 0 && response.Magnitude != e.Response.Magnitude))
            {
                if (count > 0 && e.Count == 0 && e.Limit != null && e.PausedAt == null && e.Timer.Next <= now)
                {
                    e.Timer = e.Timer.Advance(now, out _);
                    Store(e);
                }
                Deactivate(e);
                e.Response = response;
                e.Count = count;
                e.Limit = limit;
                Schedule.Set(e.Wake, e.Due);
                if (count > 0)
                {
                    e.Run((op, ctx) =>
                    {
                        if (pollingEnabled || op is not ModifyStat { Scale.Source: "altitude" }) op.Activate(ctx);
                    }, error);
                    Watch(e);
                }
            }
            e.Limit = limit;
            e.Response = response;
            if (e != primary) changes.Add(new(host, adjusted ? "resistanceChanged" : "stacksChanged", e.Snapshot(now)));
        }
        SyncProperties(host);
        Modifiers.Sync(host, all.Where(e => e.Count > 0 && Present(e)));
        if (!silent) foreach (var change in changes) notify(change);
    }
}
