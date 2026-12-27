using Vintagestory.API.Common.Entities;

namespace Aura;

// Count descriptive tags on individual applications, independently of stacking rules.
internal readonly record struct CountKey(string Key, bool ByTag)
{
    internal bool Matches(Definition def) => ByTag ? def.Tags.Contains(Key) : def.Code == Key;
}

internal sealed class CountSample
{
    private readonly Dictionary<CountKey,int> values = new();
    internal bool ScaleDirty;
    internal int Get(CountKey key) => values.GetValueOrDefault(key);

    internal bool Refresh(CountKey[] keys, HashSet<Effect> running, Effect? owner)
    {
        bool changed = false;
        foreach (var key in keys)
        {
            int n = 0;
            foreach (var effect in running)
                if (effect != owner && key.Matches(effect.Definition)) n++;
            if (values.TryGetValue(key, out int old) && old == n) continue;
            values[key] = n;
            changed = true;
        }
        return changed;
    }
}

internal sealed partial class Effects
{
    private CountSample? ReadCounts(Entity host, Definition def, Effect? owner = null)
    {
        if (!def.UsesCounts) return null;
        var counts = new CountSample();
        long now = clock();
        HashSet<Effect> running = active.TryGetValue(host, out var map)
            ? map.Values.Where(e => e.Count > 0 && !e.Expired(now)).ToHashSet() : [];
        counts.Refresh(def.CountConditions, running, owner);
        counts.Refresh(def.CountScales, running, owner);
        return counts;
    }

    // Edges point from a condition to its possible inputs. Tarjan returns dependencies
    // first. Keep suppressed instances in the graph so disabling a loop stays stable.
    private static IEnumerable<(Effect Reader, string? Cycle)> CountOrder(Effect[] all)
    {
        bool providers = all.Any(e => e.Definition.StackLimits.Length != 0 ||
            Array.Exists(e.Definition.Defenses, static op => op.Immunity));
        bool stats = all.Any(e => e.Stats != null);
        var readers = all.Where(e => e.Counts != null).ToArray();
        if (!stats && (!providers && readers.Length == 1 || readers.All(e => e.Definition.CountConditions.Length == 0)))
        {
            foreach (var e in readers) yield return (e,null);
            yield break;
        }
        var nodes = providers ? all : stats ? all.Where(e => e.Counts != null || e.Stats != null).ToArray() : readers;
        // A count-scaled stat depends on the counted effects, but the writer's
        // presence does not. Only the stat's consumers inherit those dependencies.
        var scaled = new Dictionary<Effect,List<(Effect Owner,CountKey Key)>>();
        if (stats)
            foreach (var owner in readers)
            {
                if (owner.Definition.CountScales.Length == 0) continue;
                foreach (var op in owner.Definition.Operations)
                {
                    if (op is not ModifyStat stat || stat.Scale?.Input.Counter is not {} key) continue;
                    foreach (var reader in nodes)
                    {
                        if (!reader.Definition.StatKeys.Contains(stat.Stat)) continue;
                        if (!scaled.TryGetValue(reader,out var sources)) scaled.Add(reader,sources = new());
                        sources.Add((owner,key));
                    }
                }
            }
        static bool Counts(Effect reader, Effect writer)
        {
            if (reader == writer || reader.Counts == null) return false;
            foreach (var key in reader.Definition.CountConditions)
                if (key.Matches(writer.Definition)) return true;
            return false;
        }
        bool Depends(Effect reader, Effect writer)
        {
            if (reader == writer) return false;
            if (Counts(reader,writer)) return true;
            if (scaled.TryGetValue(reader,out var sources))
                foreach (var (owner,key) in sources)
                    if (owner != writer && key.Matches(writer.Definition)) return true;
            var input = reader.Definition;
            var output = writer.Definition;
            foreach (var stat in output.StatOutputs)
                if (input.StatKeys.Contains(stat)) return true;
            foreach (var defense in output.Defenses)
                if (defense.Immunity && defense.Matches(input.Tags)) return true;
            foreach (var limit in output.StackLimits)
                if (limit.ByTag ? input.Rules.Types.Any(r => r.Tag == limit.Code) : input.Code == limit.Code) return true;
            return false;
        }
        var groups = EffectComponents.Find(nodes, Depends);
        var cycles = new Dictionary<Effect,string>();
        foreach (var group in groups)
        {
            string Describe(Effect owner) => "effect counts: " + string.Join(", ",
                group.Append(owner).Distinct().Select(e => $"{e.Definition.Code} ({e.Source})"));
            foreach (var reader in group)
            {
                if (group.Count > 1 && group.Any(other => Counts(reader,other)))
                    cycles[reader] = Describe(reader);
                if (!scaled.TryGetValue(reader,out var sources)) continue;
                foreach (var (owner,key) in sources)
                    if (group.Any(other => other != owner && key.Matches(other.Definition)))
                        cycles[owner] = Describe(owner);
            }
        }
        foreach (var group in groups)
            foreach (var reader in group)
                if (reader.Counts != null) yield return (reader,cycles.GetValueOrDefault(reader));
    }

    // Evaluate against the selected slots, before publishing any transient result.
    // A changed capacity or immunity provider needs a new selection first.
    private bool ResolveCounts(Effect[] all, HashSet<Effect> chosen)
    {
        if (!Array.Exists(all, static e => e.Counts != null)) return false;
        var running = new HashSet<Effect>(chosen);
        running.RemoveWhere(static e => !e.MeetsConditions);
        bool reselect = false;
        foreach (var (e, cycle) in CountOrder(all))
        {
            var def = e.Definition;
            bool changed = e.Counts!.Refresh(def.CountConditions, running, e);
            // A key can be shared by a gate and a scale in the same specification.
            if (changed && def.CountScales.Length != 0) e.Counts.ScaleDirty = true;
            if (!changed && e.CountCycle == cycle) continue;
            bool before = e.MeetsConditions;
            TrackTransition(e);
            if (cycle != null && cycle != e.CountCycle)
                e.Host.Api?.Logger.Warning("[Aura] Suppressing circular {0}",cycle);
            e.CountCycle = cycle;
            e.FailedConditionIndex = FailedCondition(def,e.Host,e.Link?.Stack,e.Environment,e.Stats,e.Counts);
            e.InputsReady = e.FailedConditionIndex == null && def.ScalesReady(e.Stats);
            if (e.MeetsConditions == before) continue;
            if (def.StackLimits.Length > 0 || def.Defenses.Length > 0) reselect = true;
            if (chosen.Contains(e) && e.MeetsConditions) running.Add(e);
            else running.Remove(e);
        }
        if (reselect) return true;
        // Strength follows the final active set, even when two effects scale each other.
        foreach (var e in running)
            if (e.Counts is {} counts && e.Definition.CountScales.Length != 0)
                counts.ScaleDirty |= counts.Refresh(e.Definition.CountScales, running, e);
        return false;
    }
}
