using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

namespace Aura;

// Both interfaces use the same validated request. Never retain a host or runtime in a spec.
internal sealed class CleanseOperation : IAuraOperation
{
    internal TagFilter? Filter { get; private set; }
    internal int? Count { get; private set; }

    internal bool Partial { get; private set; }
    internal double MagnitudeReduction { get; private set; }
    internal double DurationReduction { get; private set; }

    internal void Reduce(double magnitude, double duration)
    {
        if (!double.IsFinite(magnitude) || magnitude is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(magnitude));
        if (!double.IsFinite(duration) || duration is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(duration));
        Partial = true;
        MagnitudeReduction = magnitude;
        DurationReduction = duration;
    }

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "tags" or "count" or "magnitudeReduction" or "durationReduction")))
            throw new ArgumentException("Expected an instant cleanse with optional tags, count and reductions");
        double Fraction(string field)
        {
            if (settings[field] is not {} token) return 0;
            if (token.Type is not (JTokenType.Integer or JTokenType.Float) ||
                !double.IsFinite((double)token) || (double)token is < 0 or > 1)
                throw AuraValidationException.At(token, "A reduction from 0 to 1");
            return (double)token;
        }
        // Explicit zero must never turn a partial dose into a full dispel.
        if (settings["magnitudeReduction"] != null || settings["durationReduction"] != null)
            Reduce(Fraction("magnitudeReduction"), Fraction("durationReduction"));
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
    /// Reduce eligible independent statuses and return the number changed or fully cleansed.
    public int PartialCleanse(Entity target, double magnitudeReduction = 0, double durationReduction = 0,
        string[]? tags = null, int? count = null)
    {
        var request = new CleanseOperation();
        request.Configure(tags, count);
        request.Reduce(magnitudeReduction, durationReduction);
        EnsureOnline(target);
        return runtime.Cleanse(target, request);
    }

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
    private readonly record struct CleanseTarget(Effect Effect, float Magnitude, long? End, double Rounding, bool Remove)
    {
        internal bool ChangesMagnitude => Magnitude != Effect.InstanceMagnitude;
        internal bool ChangesDuration => End != Effect.Timer.End || Rounding != Effect.Rounding;
    }

    private IEnumerable<Effect> EligibleForCleanse(Entity host, CleanseOperation request, long now)
    {
        if (Disabled || !active.TryGetValue(host, out var map)) return [];
        var candidates = map.Values.Where(e => e.Enabled && !e.Expired(now) &&
            (!request.Partial || e.Link == null) &&
            (e.Definition.Spec.Dispellable ?? (!e.Grant && e.Timer.End.HasValue)) &&
            (request.Filter == null || request.Filter.Matches(e.Definition.Tags)));
        // Stable ordering leaves equal timers in encounter order.
        if (request.Count == null) return candidates;
        return candidates.OrderBy(e => e.Count == 0).ThenBy(e => e.Remaining(now) ?? long.MaxValue);
    }

    private bool CanCleanse(Entity host, CleanseOperation request)
    {
        long now = clock();
        var candidates = EligibleForCleanse(host, request, now);
        return request.Partial ? PartialTargets(candidates, request, now).Any() : candidates.Any();
    }

    internal int Cleanse(Entity host, CleanseOperation request)
    {
        long now = clock();
        var candidates = EligibleForCleanse(host, request, now);
        if (!request.Partial)
        {
            var victims = (request.Count is int count ? candidates.Take(count) : candidates).ToArray();
            return victims.Length == 0 ? 0 : RemoveBatch(victims, "cleansed");
        }
        var targets = PartialTargets(candidates, request, now).ToArray();
        if (targets.Length == 0) return 0;

        // Stage every edit before balancing. Weakening one resistance provider
        // must not change the remaining budget used by another selected target.
        List<Effect>? removed = null, timers = null;
        bool rebalance = false;
        foreach (var target in targets)
        {
            var effect = target.Effect;
            if (target.Remove)
            {
                (removed ??= new()).Add(effect);
                continue;
            }
            if (target.ChangesMagnitude)
            {
                ChangeMagnitude(effect, target.Magnitude);
                rebalance = true;
            }
            else (timers ??= new()).Add(effect);
            if (target.ChangesDuration)
            {
                effect.Rounding = target.Rounding;
                effect.Timer = effect.Timer with { Duration = target.End - (effect.PausedAt ?? now), End = target.End };
                Schedule.Set(effect.Wake, effect.Due);
            }
            Store(effect);
        }
        if (removed != null) RemoveBatch(removed.ToArray(), "cleansed");
        else
        {
            if (rebalance) Balance(host);
            rearm();
        }
        if (timers != null)
            foreach (var effect in timers)
                if (Present(effect)) notify(new(host, "durationChanged", effect.Snapshot(now)));
        return targets.Length;
    }

    private static IEnumerable<CleanseTarget> PartialTargets(IEnumerable<Effect> candidates, CleanseOperation request, long now)
    {
        CleanseTarget Plan(Effect e)
        {
            long? end = e.Timer.End;
            double rounding = e.Rounding;
            bool remove = request.DurationReduction == 1 && end.HasValue;
            float magnitude = e.InstanceMagnitude;
            if (!remove)
            {
                if (request.MagnitudeReduction > 0 && magnitude > 0 && e.HasMagnitude())
                    magnitude = (float)(magnitude * (1 - request.MagnitudeReduction));
                if (request.DurationReduction > 0 && end.HasValue &&
                    ResolveDuration(e, new(Factor: 1 - request.DurationReduction), now, out var shorter, out var fraction)
                    && shorter > (e.PausedAt ?? now) && shorter <= end)
                {
                    end = shorter;
                    rounding = fraction;
                }
            }
            return new(e, magnitude, end, rounding, remove);
        }
        var changes = candidates.Select(Plan).Where(t => t.Remove || t.ChangesMagnitude || t.ChangesDuration);
        return request.Count is int count ? changes.Take(count) : changes;
    }
}
