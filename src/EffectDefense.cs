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
                throw new ArgumentException("Effect resistance cannot exceed 1");
            return (double)value;
        }
        Magnitude = Read(settings["magnitude"]);
        Duration = Read(settings["duration"]);
        if (Magnitude == null && Duration == null) throw new ArgumentException("Specify magnitude or duration");
    }

    internal bool Matches(string[] tags) =>
        !tags.Contains(Immunity ? "ignoresImmunity" : "ignoresResistance") &&
        Tags.Any(tags.Contains) && !exclusions.Any(tags.Contains);
}

internal readonly record struct Response(bool Immune, float Magnitude, double Rate)
{
    internal static readonly Response Normal = new(false, 1, 1);
    internal static float Multiply(double value, float magnitude) =>
        (float)Math.Clamp(1 + (value - 1) * magnitude, 0, float.MaxValue);
    internal static float Scale(double value, float magnitude) =>
        (float)Math.Clamp(value * magnitude, -float.MaxValue, float.MaxValue);
}

// Edges run from a contributor to the effects it can change. Only providers
// can participate in cycles. Resolve their components before ordinary targets.
internal sealed class DefenseGraph
{
    private readonly Dictionary<Effect, Response> resolved = new();
    private readonly List<(float Strength, EffectDefense Op)> sources = new();

    internal DefenseGraph(IEnumerable<Effect> candidates, bool warn = true)
    {
        var nodes = candidates.Where(e => e.MeetsConditions && e.Definition.Defenses.Length != 0).ToArray();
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
            foreach (var e in groups[i]) resolved[e] = Resolve(e.Definition.Tags);
            foreach (var e in groups[i])
                if (!resolved[e].Immune)
                    foreach (var op in e.Definition.Defenses) sources.Add((resolved[e].Magnitude, op));
        }
    }

    internal Response For(Effect e) => resolved.TryGetValue(e, out var r) ? r : Resolve(e.Definition.Tags);

    private Response Resolve(string[] tags) => Resolve(tags, sources);

    // Applying a dose cannot create an edge back to its providers. Use their
    // already resolved factors instead of rebuilding a graph for each dose.
    internal static Response Live(string[] tags, IEnumerable<Effect> providers)
    {
        IEnumerable<(float, EffectDefense)> Contributions()
        {
            foreach (var e in providers)
                foreach (var op in e.Definition.Defenses)
                    yield return (e.Response.Magnitude, op);
        }
        return Resolve(tags, Contributions());
    }

    private static Response Resolve(string[] tags, IEnumerable<(float, EffectDefense)> contributions)
    {
        if (tags.Length == 0) return Response.Normal;
        Dictionary<string,double>? magnitude = null, duration = null;
        static void Combine(ref Dictionary<string,double>? channel, string tag, double resistance)
        {
            channel ??= new();
            double factor = Math.Max(0, 1 - resistance);
            channel[tag] = Math.Min(float.MaxValue, channel.GetValueOrDefault(tag, 1d) * factor);
        }
        foreach (var (strength, op) in contributions)
        {
            if (!op.Matches(tags)) continue;
            if (op.Immunity) return Response.Normal with { Immune = true };
            foreach (var tag in op.Tags)
            {
                if (!tags.Contains(tag)) continue;
                if (op.Magnitude is double m) Combine(ref magnitude, tag, m * strength);
                if (op.Duration is double d) Combine(ref duration, tag, d * strength);
            }
        }
        return new(false, (float)(magnitude?.Values.Min() ?? 1),
            Math.Max(0.1, 2 - (duration?.Values.Min() ?? 1)));
    }
}

internal sealed partial class Effects
{
    private Response Incoming(Entity host, Definition def, Effect? incoming = null)
    {
        if (def.Tags.Length == 0 || !active.TryGetValue(host, out var map)) return Response.Normal;
        long now = clock();
        var providers = map.Values.Where(e => e.Enabled && e.Definition.Defenses.Length > 0 && !e.Expired(now));
        if (incoming != null && def.Defenses.Length > 0)
            return new DefenseGraph(providers.Where(e => e.Count > 0 || e.Response.Immune).Append(incoming), false).For(incoming);
        return DefenseGraph.Live(def.Tags, providers.Where(e => e.Count > 0));
    }
}
