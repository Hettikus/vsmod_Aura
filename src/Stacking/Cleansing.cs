using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

// Both interfaces use the same validated request. Never retain a host or runtime in a spec.
internal sealed class CleanseOperation : IAuraOperation
{
    internal TagFilter? Filter { get; private set; }
    internal int? Count { get; private set; }

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "tags" or "count")))
            throw new ArgumentException("cleanse accepts only tags and count on an instant operation");
        int? count = null;
        if (settings["count"] is {} token)
        {
            if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out int n))
                throw new ArgumentException("Expected a positive integer count");
            count = n;
        }
        Configure(settings["tags"] == null ? null : Definition.TagsOf(settings["tags"]), count);
    }

    internal void Configure(string[]? tags, int? count)
    {
        if (count <= 0) throw new ArgumentException("Expected a positive integer count");
        if (tags != null && (tags.Length == 0 || tags.Any(t => string.IsNullOrEmpty(t) || t == "-" ||
            t.StartsWith("--", StringComparison.Ordinal) || !Definition.ValidTag(t))))
            throw new ArgumentException("Expected a nonempty tag filter");
        Filter = tags == null ? null : new TagFilter(tags, allowExclusionsOnly: true);
        Count = count;
    }
}

public sealed partial class AuraSystem
{
    /// Removes eligible applied instances from one recipient, returning the number removed.
    public int Cleanse(Entity target, string[]? tags = null, int? count = null)
    {
        var request = new CleanseOperation();
        request.Configure(tags, count);
        EnsureOnline(target);
        return runtime.Cleanse(target, request);
    }
}

internal sealed partial class Effects
{
    internal int Cleanse(Entity host, CleanseOperation request)
    {
        var victims = CleanseCandidates(host, request);
        return victims.Length == 0 ? 0 : RemoveBatch(victims, "cleansed");
    }

    private Effect[] CleanseCandidates(Entity host, CleanseOperation request)
    {
        if (Disabled || !active.TryGetValue(host, out var map)) return [];
        long now = clock();
        var candidates = map.Values.Where(e => e.Enabled && !e.Expired(now) &&
            (e.Definition.Spec.Dispellable ?? (!e.Grant && e.Timer.End.HasValue)) &&
            (request.Filter == null || request.Filter.Matches(e.Definition.Tags)));
        // Stable ordering leaves equal timers in encounter order. Select once before
        // removal so releasing a slot cannot change the rest of this dose.
        if (request.Count is int count)
            candidates = candidates.OrderBy(e => e.Count == 0)
                .ThenBy(e => e.Remaining(now) ?? long.MaxValue).Take(count);
        return candidates.ToArray();
    }
}
