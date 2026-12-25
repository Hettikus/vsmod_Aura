using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed class EffectDefense : IAuraOperation
{
    internal bool Immunity;
    internal double? Magnitude, Duration;
    internal string[] Tags = [];
    private string[] exclusions = [];

    public void Configure(JObject settings, bool periodic)
    {
        Immunity = (string?)settings["type"] == "aura:effectImmunity";
        var filter = Definition.TagsOf(settings["tags"]);
        Tags = filter.Where(t => !t.StartsWith('-')).ToArray();
        exclusions = filter.Where(t => t.StartsWith('-')).Select(t => t[1..]).ToArray();
        if (periodic || Tags.Length == 0 || exclusions.Any(t => !Definition.ValidTag(t) || t.StartsWith('-')) ||
            settings.Properties().Any(p => p.Name is not ("type" or "tags") &&
                (Immunity || p.Name is not ("magnitude" or "duration"))))
            throw new ArgumentException("Expected continuous effect defense with positive tags and optional exclusions");
        if (Immunity) return;
        static double? Read(JToken? value)
        {
            if (value == null) return null;
            if (Definition.Number(value) > 1 || (double)value > 1)
                throw AuraValidationException.At(value, "Effect resistance at most 1");
            return (double)value;
        }
        Magnitude = Read(settings["magnitude"]);
        Duration = Read(settings["duration"]);
        if (Magnitude == null && Duration == null) throw new ArgumentException("Specify magnitude or duration");
    }

    internal bool Conditional => exclusions.Length != 0;
    internal bool Excluded(string[] tags)
    {
        foreach (var exclusion in exclusions) if (tags.Contains(exclusion)) return true;
        return false;
    }

    internal bool Matches(string[] tags)
    {
        if (tags.Contains(Immunity ? "ignoresImmunity" : "ignoresResistance")) return false;
        foreach (var tag in Tags) if (tags.Contains(tag)) return !Excluded(tags);
        return false;
    }
}

internal readonly record struct Response(bool Immune, float Magnitude, double Rate)
{
    internal static readonly Response Normal = new(false, 1, 1);
    internal static float Multiply(double value, float magnitude) =>
        (float)Math.Clamp(1 + (value - 1) * magnitude, 0, float.MaxValue);
    internal static float Scale(double value, float magnitude)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Magnitude);
#endif
        return (float)Math.Clamp(value * magnitude, -float.MaxValue, float.MaxValue);
    }
}

// A tag has a precomputed prefix. After the first conditional operation keep
// contributions in source order so exclusions and clamping preserve exact results.
internal sealed class DefenseProfile
{
    private struct Factors
    {
        internal bool Immune;
        internal double? Magnitude, Duration;
        internal void Add(float strength, EffectDefense op)
        {
            static double Combine(double? current, double value) =>
                Math.Min(float.MaxValue, (current ?? 1) * Math.Max(0, 1 - value));
            if (op.Immunity) Immune = true;
            if (op.Magnitude is double m) Magnitude = Combine(Magnitude, m * strength);
            if (op.Duration is double d) Duration = Combine(Duration, d * strength);
        }
    }

    private sealed class Entry
    {
        internal Factors Prefix;
        internal List<(float Strength, EffectDefense Op)>? Tail;
    }

    private readonly Dictionary<string,Entry> byTag = new(StringComparer.Ordinal);

    internal void Add(float strength, EffectDefense op)
    {
        foreach (string tag in op.Tags)
        {
            if (!byTag.TryGetValue(tag, out var entry)) byTag.Add(tag, entry = new());
            if (!op.Conditional && entry.Tail == null) entry.Prefix.Add(strength, op);
            else (entry.Tail ??= new()).Add((strength, op));
        }
    }

    internal Response Resolve(string[] tags)
    {
        bool bypassImmunity = tags.Contains("ignoresImmunity");
        bool bypassResistance = tags.Contains("ignoresResistance");
        double? magnitude = null, duration = null;
        foreach (string tag in tags)
        {
            if (tag == null || !byTag.TryGetValue(tag, out var entry)) continue;
            var factors = entry.Prefix;
            if (entry.Tail != null)
                foreach (var (strength, op) in entry.Tail)
                    if (!op.Excluded(tags)) factors.Add(strength, op);
            if (!bypassImmunity && factors.Immune) return Response.Normal with { Immune = true };
            if (bypassResistance) continue;
            if (factors.Magnitude is double m) magnitude = Math.Min(magnitude ?? m, m);
            if (factors.Duration is double d) duration = Math.Min(duration ?? d, d);
        }
        return new(false, (float)(magnitude ?? 1), Math.Max(0.1, 2 - (duration ?? 1)));
    }
}

// Edges run from a contributor to the effects it can change. Only providers
// can participate in cycles. Resolve their components before ordinary targets.
internal sealed class DefenseGraph
{
    private readonly Dictionary<Effect, Response> resolved = new();
    private readonly DefenseProfile profile = new();
    private readonly (Effect Effect, Definition Definition, int Tier)[] snapshot;
    // A token lets inactive effects remember a version without retaining old graphs.
    private readonly object version = new();

    internal bool Matches(Effect[] eligible)
    {
        if (eligible.Length != snapshot.Length) return false;
        for (int i = 0; i < eligible.Length; i++)
        {
            var (effect, definition, tier) = snapshot[i];
            if (effect != eligible[i] || !ReferenceEquals(definition, effect.Definition) || tier != effect.Tier)
                return false;
        }
        return true;
    }

    internal DefenseGraph(IEnumerable<Effect> candidates, bool warn = true)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Graph);
#endif
        var nodes = candidates.Where(e => e.MeetsConditions && e.Definition.Defenses.Length != 0).ToArray();
        snapshot = nodes.Select(e => (e, e.Definition, e.Tier)).ToArray();
        var assigned = new HashSet<Effect>();
        var index = new Dictionary<Effect,int>();
        var low = new Dictionary<Effect,int>();
        var stack = new Stack<Effect>();
        var groups = new List<List<Effect>>();
        void Visit(Effect v)
        {
            index[v] = low[v] = index.Count;
            stack.Push(v);
            foreach (var w in nodes)
            {
                if (!v.Definition.Defenses.Any(op => op.Matches(w.Definition.Tags))) continue;
                if (!index.ContainsKey(w))
                {
                    Visit(w);
                    low[v] = Math.Min(low[v], low[w]);
                }
                else if (!assigned.Contains(w)) low[v] = Math.Min(low[v], index[w]);
            }
            if (low[v] != index[v]) return;
            var group = new List<Effect>();
            Effect member;
            do
            {
                member = stack.Pop();
                assigned.Add(member);
                group.Add(member);
            } while (member != v);
            groups.Add(group);
            if (warn && (group.Count > 1 || v.Definition.Defenses.Any(op => op.Matches(v.Definition.Tags))))
            {
                string key = string.Join(", ", group.Select(e => $"{e.Definition.Code} ({e.Source})"));
                if (v.Cycle != key) v.Host.Api?.Logger.Warning("[Aura] Ignoring circular effect interactions within {0}", key);
                v.Cycle = key;
            }
            else if (warn) v.Cycle = null;
        }
        foreach (var node in nodes) if (!index.ContainsKey(node)) Visit(node);
        // Tarjan emits sinks first. Publish a group's contributions only after
        // evaluating every member, so no internal edge is ever applied.
        for (int i = groups.Count - 1; i >= 0; i--)
        {
            foreach (var e in groups[i]) resolved[e] = profile.Resolve(e.Definition.Tags);
            foreach (var e in groups[i])
                if (!resolved[e].Immune)
                    foreach (var op in e.Definition.Defenses) profile.Add(resolved[e].Magnitude, op);
        }
    }

    internal Response For(Effect e)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Lookup);
#endif
        if (resolved.TryGetValue(e, out var response)) return response;
        if (ReferenceEquals(e.ResponseVersion, version)) return e.CachedResponse;
        e.CachedResponse = profile.Resolve(e.Definition.Tags);
        e.ResponseVersion = version;
        return e.CachedResponse;
    }

    // Incoming doses use active providers in host order, unlike the dependency
    // order used inside Tarjan. Preserve that order for floating point products.
    private DefenseProfile? live;
    internal Response Incoming(string[] tags, IEnumerable<Effect> effects, long now)
    {
        foreach (var (e, definition, tier) in snapshot)
            if (e.Expired(now) || !e.Enabled || !e.MeetsConditions ||
                !ReferenceEquals(definition, e.Definition) || tier != e.Tier)
                return Live(effects, now).Resolve(tags);
        return (live ??= Live(effects, now)).Resolve(tags);
    }

    internal static DefenseProfile Live(IEnumerable<Effect> effects, long now)
    {
        var result = new DefenseProfile();
        foreach (var e in effects)
            if (e.Count > 0 && e.Enabled && !e.Expired(now))
                foreach (var op in e.Definition.Defenses) result.Add(e.Response.Magnitude, op);
        return result;
    }
}

internal sealed partial class Effects
{
    private readonly Dictionary<Entity, DefenseGraph> defenseGraphs = new();

    private DefenseGraph GraphFor(Entity host, Effect[] eligible)
    {
        if (defenseGraphs.TryGetValue(host, out var graph) && graph.Matches(eligible)) return graph;
        return defenseGraphs[host] = new DefenseGraph(eligible);
    }

    private Response Incoming(Entity host, Definition def, Effect? incoming = null)
    {
        if (incoming == null || def.Defenses.Length == 0) return IncomingTags(host, def.Tags);
        if (def.Tags.Length == 0 || !active.TryGetValue(host, out var map)) return Response.Normal;
        long now = clock();
        var providers = map.Values.Where(e => e.Enabled && e.Definition.Defenses.Length > 0 &&
            !e.Expired(now) && (e.Count > 0 || e.Response.Immune));
        return new DefenseGraph(providers.Append(incoming), false).For(incoming);
    }
}
