using Vintagestory.API.Common.Entities;

using static Aura.EffectApplicationResult;

namespace Aura;

internal sealed partial class Effects
{
    private Effect[] Participants(Entity host, bool includeSuppressed = false)
    {
        if (!active.TryGetValue(host, out var map)) return [];
        long now = clock();
        return map.Values.Where(e => e.Enabled && e.Definition.PatchFailure == null && !e.Expired(now)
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
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Capacity);
#endif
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
    private bool Plan(Effect incoming, HashSet<Effect> discard, out Effect? refresh, out string? blockingTag)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Plan);
#endif
        refresh = null;
        blockingTag = null;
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
                if (rule.Overflow == "reject") { blockingTag = rule.Tag; return false; }
                if (rule.Overflow == "suppress") break;
                var victim = Choose(members, rule.Overflow);
                if (rule.Overflow == "refresh")
                {
                    if (victim.Timer.End == null || victim.Link?.Wearer == true)
                    {
                        discard.Add(victim);
                        members.Remove(victim);
                        continue;
                    }
                    if (victim.Grant) { blockingTag = rule.Tag; return false; }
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

    private static bool SameGrant(Effect previous, Definition def, int tier, StorageLink? link) =>
        previous.Tier == tier && previous.Definition.Spec.Json == def.Spec.Json && ReferenceEquals(previous.Link?.Owner, link?.Owner)
                && previous.Link?.Application == link?.Application && previous.Link?.Id == link?.Id && previous.Link?.End == link?.End && ReferenceEquals(previous.Link?.Stack, link?.Stack);

    private EffectApplicationResult ApplyIndependent(Entity host, Definition def, string source, int tier, bool grant, EffectOrigin? origin, StorageLink? link, bool transient = false, bool details = false)
    {
        var previous = Find(host, source);
        if (previous != null && (previous.Definition.Code != def.Code || previous.Grant != grant || previous.Transient != transient)) return Reject(ApplicationFailure.SourceConflict);
        if (grant && previous != null)
        {
            if (SameGrant(previous, def, tier, link))
            {
                previous.Link = link;
                return Report(previous, ApplicationOutcome.Unchanged, details);
            }
            var budget = HitBudget.Load(def, null, link, calendar);
            if (previous.Budget is {} old && budget != null && link?.Wearer != true)
            {
                budget.Carry(old,previous.Definition,def);
            }
            if (budget?.Spent >= def.Charges) return Reject(ApplicationFailure.NoCharges);
            previous.Budget = budget;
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
            bool wasProvider = previous.Definition.StackLimits.Length != 0;
            previous.Definition = def;
            previous.ProviderWire = null;
            previous.ResponseVersion = null;
            if (wasProvider && def.StackLimits.Length == 0) UntrackStackProvider(previous);
            if (!wasProvider && def.StackLimits.Length != 0) TrackStackProvider(previous);
            Bind(previous, link);
            previous.Origin = origin;
            WatchConditions(previous);
            return Report(previous, ApplicationOutcome.Updated, details, Commit(previous, "updated", details));
        }

        string? saved = previous == null ? SavedId(host, source) : null;
        var row = saved == null ? null : Rows(host)?.GetTreeAttribute(saved);
        if (row != null && (!grant || !row.GetBool("grant") || row.GetString("code") != def.Code)) return Reject(ApplicationFailure.SourceConflict);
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
            Budget = HitBudget.Load(def, row, link, calendar),
            Host = host, Definition = def, Source = source, Tier = tier, Grant = grant, Origin = origin, Transient = transient,
            InstanceMagnitude = Effect.SavedMagnitude(row),
            MaxHealthSnapshot = row?.HasAttribute("maxHp") == true ? row.GetFloat("maxHp") : null,
            Rate = link == null ? row?.GetDouble("durationRate", 1) ?? 1 : 1,
            Rounding = link == null ? row?.GetDouble("rounding") ?? 0 : 0,
            Link = link, PausedAt = row?.TryGetLong("pausedAt"), Displaced = row?.GetLong("displaced") ?? 0,
            Order = row?.TryGetLong("order") ?? ++sequence, Id = saved ?? Guid.NewGuid().ToString("N"),
            Enabled = row?.GetBool("enabled", true) ?? true, Wake = null!,
            Timer = new(lifetime, end, interval, (sameSchedule ? row?.TryGetLong("next") : null) ?? checked(now + interval))
        };
        if (incoming.ChargesLeft <= 0) return Reject(ApplicationFailure.NoCharges);
        var discard = new HashSet<Effect>();
        Effect? refresh = null;
        bool blocked = Incoming(host, def, incoming).Immune;
        if (blocked && !grant && end != null) return Reject(ApplicationFailure.Immune);
        if (!blocked && incoming.Enabled && saved == null && !Plan(incoming, discard, out refresh, out var tag))
            return Reject(ApplicationFailure.StackLimitReached, details: details, tag: tag);
        if (refresh != null)
        {
            // Keep the interval phase. The new origin
            // owns this dose, so a refresh cannot inherit another item's permissions.
            if (incoming.Timer.Interval == refresh.Timer.Interval)
                incoming.Timer = incoming.Timer with { Next = refresh.Timer.Next };
            if (refresh.Budget is {} old && incoming.Budget is {} next)
            {
                next.Carry(old,refresh.Definition,def);
                if (incoming.ChargesLeft <= 0) return Reject(ApplicationFailure.NoCharges);
            }
            incoming.MaxHealthSnapshot = refresh.MaxHealthSnapshot;
            incoming.CommandId = refresh.CommandId;
            incoming.PresentationStart = refresh.PresentationStart;
            incoming.Id = refresh.Id;
            incoming.Order = refresh.Order;
            Drop(refresh, "refreshed");
        }
        foreach (var permanent in discard.Where(e => e.Timer.End == null || e.Link?.Wearer == true).ToArray())
        {
            discard.Remove(permanent);
            permanent.Displaced = ++sequence;
            Store(permanent);
        }
        var replaced = discard.Count == 0 ? [] : discard.Where(e => Present(e) && e.Count > 0 && e.Definition.Reactions.Length > 0).ToArray();
        var removed = discard.Count == 0 ? [] : discard.Where(Present).Select(e => Drop(e, "replaced")).ToArray();
        bool stacked = Count(host, def.Code) > 0;
        Add(incoming);
        var (outcome, reason) = refresh != null ? (ApplicationOutcome.Refreshed, "refreshed")
            : saved != null ? (ApplicationOutcome.Restored, "restored")
            : stacked ? (ApplicationOutcome.Stacked, "stacked")
            : (ApplicationOutcome.Applied, "applied");
        var result = Report(incoming, outcome, details, Commit(incoming, reason, details), removed);
        foreach (var change in removed) notify(change);
        foreach (var old in replaced) Lifecycle(old,"replaced",true);
        if (saved == null && refresh == null && incoming.Count > 0 && link == null)
            Lifecycle(incoming,"onApply");
        return result;
    }

    // Participants and previews are already in application order. Only allocate a
    // member list when a second effect competes for the same code or stacking tag.
    private sealed class StackIndex
    {
        private readonly Dictionary<(string Key, bool Tag), (Effect First, List<Effect>? Members)> groups;
        private bool hasDuplicates;
        internal readonly List<(string Key, StackRule Rule, List<Effect> Members)> Conflicts = new();

        internal StackIndex(Effect[] all)
        {
            groups = new(all.Length);
            foreach (var e in all)
            {
                Add(e.Definition.Code, false, e);
                foreach (var rule in e.Definition.Rules.Types) Add(rule.Tag!, true, e);
            }
            if (!hasDuplicates) return;
            // Keep the original constraint priority: first appearance of each code,
            // then ordinal tag order, even when duplicates arrived in another order.
            foreach (var e in all)
            {
                var code = e.Definition.Code;
                var group = groups[(code, false)];
                if (group.First == e && group.Members != null)
                    Conflicts.Add((code, e.Definition.Rules.Same, group.Members));
            }
            foreach (var pair in groups.Where(p => p.Key.Tag && p.Value.Members != null)
                         .OrderBy(p => p.Key.Key, StringComparer.Ordinal))
                Conflicts.Add((pair.Key.Key, TagRule(pair.Key.Key), pair.Value.Members!));
        }

        private void Add(string key, bool tag, Effect effect)
        {
            if (groups.TryAdd((key,tag), (effect,null))) return;
            var group = groups[(key,tag)];
            if (group.Members == null)
            {
                group.Members = [group.First];
                groups[(key,tag)] = group;
                hasDuplicates = true;
            }
            group.Members.Add(effect);
        }

        internal List<Effect>? Members(string key, StackRule rule) => groups[(key, rule.Tag != null)].Members;
    }

    private readonly HashSet<Entity> balancing = new();
    private readonly HashSet<Entity> pendingConditions = new();

    private ApplicationChanges Balance(Entity host, Effect? primary = null, bool silent = false, bool detailed = false)
    {
        var report = new ApplicationChanges(detailed);
        if (!balancing.Add(host))
        {
            pendingConditions.Add(host);
            return report;
        }
        try
        {
            // Bound feedback from provider operations which toggle their own inputs.
            int remaining = (active.GetValueOrDefault(host)?.Count ?? 0) + 1;
            do
            {
                BalanceOnce(host, primary, silent, ref report);
                if (!pendingConditions.Remove(host)) return report;
            } while (--remaining > 0);
            error(new InvalidOperationException("Aura conditions did not stabilize"));
            return report;
        }
        finally
        {
            pendingConditions.Remove(host);
            balancing.Remove(host);
            if (silent) transitions.Remove(host);
            else FlushTransitions(host);
        }
    }

    private HashSet<Effect> SelectStacks(Entity host, Effect[] all, HashSet<Effect>? displaced = null)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.SelectStacks);
#endif
        long Rank(Effect e) => displaced?.Contains(e) == true ? long.MaxValue : e.Displaced;
        var chosen = new HashSet<Effect>(all);
        var index = new StackIndex(all);
        if (index.Conflicts.Count == 0) return chosen;
        bool changed;
        do
        {
            changed = false;
            foreach (var (key, rule, group) in index.Conflicts)
            {
                var members = group.Where(chosen.Contains).ToArray();
                if (members.Length < 2) continue;
                if (Usage(members, rule) <= Capacity(host, key, rule, members, chosen)) continue;
                var victim = members.Any(e => Rank(e) > 0)
                    ? members.Where(e => Rank(e) > 0).MinBy(Rank)!
                    : members[^1];
                foreach (var e in members)
                {
                    if (rule.Tag == null ? e != victim : e.Definition.Code != victim.Definition.Code) continue;
                    chosen.Remove(e);
                }
                changed = true;
            }
        } while (changed);

        if (chosen.Count == all.Length) return chosen;
        // A second rule may have released a previously occupied slot.
        foreach (var e in all.OrderBy(e => Rank(e) != 0).ThenByDescending(Rank))
        {
            if (chosen.Contains(e)) continue;
            chosen.Add(e);
            if (RulesFor(e.Definition).Any(r =>
            {
                string key = r.Tag ?? e.Definition.Code;
                var group = index.Members(key, r);
                if (group == null) return false;
                var members = group.Where(chosen.Contains);
                return Usage(members, r) > Capacity(host, key, r, members, chosen);
            })) chosen.Remove(e);
        }

        return chosen;
    }

    // Removing a capacity provider can invalidate a previously satisfied rule.
    // Every pass removes at least one candidate, and no suppressed origin funds capacity.
    private void BalanceOnce(Entity host, Effect? primary, bool silent, ref ApplicationChanges report)
    {
        if (clearing) return;
        var all = Participants(host, true);
        if (statWatches.TryGetValue(host, out var watch) && watch.GraphDirty)
            watch.ResolveCycles(all);
        var providers = all.Where(e => e.MeetsConditions && e.Definition.Defenses.Length > 0).ToArray();
        DefenseGraph? graph = null;
        HashSet<Effect> chosen;
        if (providers.Length == 0)
        {
            defenseGraphs.Remove(host);
            chosen = SelectStacks(host, all);
        }
        else
        {
            // Exclude stack losers from the graph. Retain immune candidates so
            // reciprocal immunity is evaluated as a single component.
            var eligible = providers;
            int attempts = providers.Length + 1;
            while (true)
            {
                graph = GraphFor(host, eligible);
                chosen = SelectStacks(host, all.Where(e => !graph.For(e).Immune).ToArray());
                var next = providers.Where(e => chosen.Contains(e) || graph.For(e).Immune).ToArray();
                if (eligible.SequenceEqual(next)) break;
                if (--attempts == 0)
                {
                    host.Api?.Logger.Warning("[Aura] Stack and immunity rules conflict. Ignoring unstable sources.");
                    graph = GraphFor(host, eligible.Intersect(next).ToArray());
                    chosen = SelectStacks(host, all.Where(e => !graph.For(e).Immune).ToArray());
                    break;
                }
                eligible = next;
            }
        }
        if (ResolveCounts(all, chosen))
        {
            pendingConditions.Add(host);
            return;
        }
        var changes = new List<EffectChange>();
        long now = clock();
        // Disabled grants and technically suppressed effects can still have deadlines. They do not
        // supply defenses or reserve slots, but their own clock still runs.
        if (active.TryGetValue(host, out var map) && all.Length < map.Count)
        {
            foreach (var e in map.Values)
            {
                if ((e.Enabled && e.Definition.PatchFailure == null) || e.Expired(now)) continue;
                var dormant = e.WithMagnitude(graph?.For(e) ?? Response.Normal);
                bool rateChanged = e.SetRate(dormant.Rate, now);
                if (rateChanged)
                {
                    Store(e);
                    Schedule.Set(e.Wake, e.Due);
                }
                e.Response = dormant;
                if ((rateChanged || e.MagnitudeDirty) && e != primary)
                    changes.Add(new(host, e.MagnitudeDirty ? "magnitudeChanged" : "resistanceChanged", e.Snapshot(now)));
                e.MagnitudeDirty = false;
            }
        }
        foreach (var e in all)
        {
            if (!Present(e)) continue;
            var response = e.WithMagnitude(graph?.For(e) ?? Response.Normal);
            if (response.Immune && !e.Grant && e.Timer.End.HasValue)
            {
                if (e.Definition.Defenses.Length > 0 || e.StatCycle != null || e.Counts != null || e.CountCycle != null)
                    pendingConditions.Add(host);
                changes.Add(Drop(e, "immune"));
                continue;
            }
            bool rateChanged = e.SetRate(response.Rate, now);
            if (rateChanged)
            {
                Store(e);
                Schedule.Set(e.Wake, e.Due);
            }
            bool adjusted = e.Response != response || rateChanged || e.MagnitudeDirty;
            if (e.Reserved != chosen.Contains(e)) TrackTransition(e);
            e.Reserved = chosen.Contains(e);
            int count = e.Reserved && e.MeetsConditions ? 1 : 0;
            if (count > 0 && e.Count > 0 && response.Magnitude == e.Response.Magnitude && e.Counts is { ScaleDirty:true } counts)
            {
                counts.ScaleDirty = false;
                UpdateScales(e, null, null, false, counts:counts);
            }
            // Keep the rank when a provider reconnects before its competitor.
            // Reconfirmation order must not decide which permanent effect wins.
            int limit = Capacity(host, e.Definition.Code, e.Definition.Rules.Same, chosen, chosen);
            if (count == e.Count && limit == e.Limit && !adjusted) continue;
            if (primary != null && primary != e && count != e.Count) report.Transition(e.Id, count > 0);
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
                if (count==0)
                {
                    e.PresentationStart = null;
                    e.ProviderWire = null;
                    StopAnimations(e);
                }
                else if (e.Definition.Spec.Continuous.Length>0)
                {
                    e.PresentationStart ??= now;
                    StartAnimations(e,now);
                }
                e.Limit = limit;
                Schedule.Set(e.Wake, e.Due);
                if (count > 0)
                {
                    e.Run((op, ctx) =>
                    {
                        if (op is ModifyStat { Scale.Sampled: true }) return;
                        if (pollingEnabled || op is not ModifyStat { Scale.Source: "altitude" }) op.Activate(ctx);
                    }, error);
                    Watch(e);
                }
            }
            e.Limit = limit;
            e.Response = response;
            if (e != primary) changes.Add(new(host, e.MagnitudeDirty ? "magnitudeChanged" :
                adjusted ? "resistanceChanged" : "stacksChanged", e.Snapshot(now)));
            e.MagnitudeDirty = false;
        }
        SyncHits(host, all);
        SyncEvents(host, all);
        SyncScaledModifiers(host);
        SyncWalls(host);
        var running = all.Where(e => e.Count > 0 && Present(e));
        Modifiers.Sync(host, running);
        ActiveLayer.Publish(host, running);
        if (!silent) foreach (var change in changes) notify(change);
    }
}
