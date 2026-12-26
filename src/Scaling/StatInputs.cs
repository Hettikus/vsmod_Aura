using Vintagestory.API.Common.Entities;

namespace Aura;

// EntityStats.GetBlended(name) returns 1 for an absent category. Enumerate existing
// categories once and blend only the requested entries, preserving a real base of 1.
internal sealed class StatSample
{
    private readonly Dictionary<string, double> values = new(StringComparer.Ordinal);

    internal StatSample(Entity host, IEnumerable<string> keys)
    {
        foreach (var key in keys) values.TryAdd(key, double.NaN);
        foreach (var pair in host.Stats)
            if (values.ContainsKey(pair.Key)) values[pair.Key] = pair.Value.GetBlended();
    }

    internal static StatSample? Read(Entity host, Definition def) =>
        def.StatKeys.Length == 0 ? null : new(host, def.StatKeys);

    internal double Get(string key) => values[key];

    internal bool Changed(StatSample previous, string[] keys)
    {
        foreach (var key in keys)
            if (!Get(key).Equals(previous.Get(key))) return true;
        return false;
    }
}

internal sealed partial class Effects
{
    private readonly Dictionary<Entity, StatWatch> statWatches = new();

    private void WatchStats(Effect effect)
    {
        var host = effect.Host;
        if (!statWatches.TryGetValue(host, out var watch))
        {
            statWatches.Add(host, watch = new(this, host));
            host.WatchedAttributes.RegisterModifiedListener("stats", watch.Dirty);
        }
        watch.Members.Add(effect);
        watch.GraphDirty |= effect.Definition.StatOutputs.Length > 0;
        effect.Stats = StatSample.Read(host, effect.Definition);
    }

    private void UnwatchStats(Effect effect)
    {
        var host = effect.Host;
        var watch = statWatches[host];
        watch.Members.Remove(effect);
        watch.GraphDirty |= effect.Definition.StatOutputs.Length > 0;
        effect.Stats = null;
        effect.StatCycle = null;
        if (watch.Members.Count > 0) return;
        host.WatchedAttributes.UnregisterListener(watch.Dirty);
        Schedule.Set(watch.Callback, null);
        statWatches.Remove(host);
    }

    private void QueueStats(Action<long> flush)
    {
        if (Schedule.Contains(flush)) return;
        Schedule.Set(flush, clock() + 1000);
        rearm();
    }

    private sealed class StatWatch
    {
        private readonly Effects runtime;
        private readonly Entity host;
        internal readonly Action<long> Callback;

        internal StatWatch(Effects runtime, Entity host)
        {
            this.runtime = runtime;
            this.host = host;
            Callback = Flush;
        }

        internal readonly HashSet<Effect> Members = new();
        internal bool GraphDirty;

        internal void Dirty()
        {
            if (Members.Count != 0) runtime.QueueStats(Callback);
        }

        private void Flush(long now)
        {
            // Writes caused by this batch enqueue the next window. Never recurse
            // from inside EntityStats.Set or combine old and new inputs in one pass.
            var members = Members.Select(e => (Effect: e, Previous: e.Stats!)).ToArray();
            var sample = new StatSample(host, members.SelectMany(m => m.Effect.Definition.StatKeys));
            bool sync = false;
            foreach (var (e, previous) in members)
            {
                // An earlier reaction can remove or replace a later grant in this batch.
                if (e.Stats != previous || e.Expired(now) ||
                    !sample.Changed(previous, e.Definition.StatKeys)) continue;
                e.Stats = sample;
                bool active = e.Count > 0;
                runtime.Recheck(e);
                if (active && e.Count > 0 && e.Stats == sample && e.Definition.StatScales.Length > 0)
                    sync |= runtime.UpdateScales(e, null, null, false, sample, previous);
            }
            if (sync) runtime.SyncScaledModifiers(host);
        }

        internal static IEnumerable<List<Effect>> CyclicGroups(IEnumerable<Effect> effects)
        {
            var nodes = effects.Where(e => e.Definition.StatOutputs.Length > 0).ToArray();
            if (nodes.Length < 2) return [];
            return EffectComponents.Find(nodes, static (writer,reader) =>
                writer.Definition.StatOutputs.Any(reader.Definition.StatKeys.Contains)).Where(g => g.Count > 1);
        }

        internal void ResolveCycles(Effect[] all)
        {
            GraphDirty = false;
            // Keep conditional and temporarily suppressed members in the graph.
            // Otherwise a cycle can alternate between appearing and disappearing.
            var cycles = new Dictionary<Effect,string>();
            foreach (var group in CyclicGroups(all.Where(Members.Contains)))
            {
                string key = "stats: " + string.Join(", ", group.Select(e => $"{e.Definition.Code} ({e.Source})"));
                if (group[0].StatCycle != key) host.Api?.Logger.Warning("[Aura] Suppressing circular {0}", key);
                foreach (var e in group) cycles.Add(e,key);
            }
            foreach (var e in Members) e.StatCycle = cycles.GetValueOrDefault(e);
        }
    }
}
