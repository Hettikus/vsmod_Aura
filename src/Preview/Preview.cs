using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;
using static Aura.EffectApplicationResult;

namespace Aura;

public sealed record OperationPreview(string Type, string Parameter, double Value);
public sealed record HitPreview(double Chance, long CooldownMs, int? RemainingCharges, long CooldownRemainingMs);
public sealed record EffectApplicationPreview(EffectApplicationResult Result)
{
    public bool CanApply => Result.Success;
    public ApplicationOutcome Outcome => Result.Outcome;
    public ApplicationFailure Failure => Result.Failure;
    public string? CustomReason => Result.CustomReason;
    public bool Suppressed => Result.Suppressed;
    public int ReplacedCount => Result.ReplacedCount;
    public int SuppressedCount => Result.SuppressedCount;
    public ApplicationDetails? Details => Result.Details;
    public bool IsComplete { get; internal init; } = true;
    public double MagnitudeMultiplier { get; internal init; } = 1;
    public double DurationRate { get; internal init; } = 1;
    public long? BaseDurationMs { get; internal init; }
    public long? EffectiveDurationMs { get; internal init; }
    public int StackCount { get; internal init; }
    public int StackLimit { get; internal init; }
    public int ResultingStackCount { get; internal init; }
    public HitPreview? Hit { get; internal init; }
    public IReadOnlyList<OperationPreview> Values { get; internal init; } = [];
}

public readonly record struct OperationPrediction(bool CanApply, double? Value = null,
    string? Reason = null, string Parameter = "value", bool IsComplete = true);

/// Optional provider contract. Read inputs only. Never roll, consume, register or mutate.
public interface IPreviewableOperation : IAuraOperation
{
    OperationPrediction Preview(Entity target, int tier, float magnitudeMultiplier);
}

public sealed partial class AuraSystem
{
    public EffectApplicationPreview PreviewDirect(Entity target, EffectSpec spec, string source,
        int tier = 1, bool details = false) => runtime.Preview(target, catalog.Compile(spec), source, tier, false, details);

    public EffectApplicationPreview PreviewGrant(Entity target, EffectSpec spec, string source,
        int tier = 1, bool details = false) => runtime.Preview(target, catalog.Compile(spec), source, tier, true, details);
}

internal sealed partial class Effects
{
    internal EffectApplicationPreview Preview(Entity host, Definition def, string source, int tier,
        bool grant, bool details, StorageLink? link = null)
    {
        details |= DetailedReports;
        int count = Count(host, def.Code);
        var preview = new EffectApplicationPreview(default)
        {
            StackCount = count, ResultingStackCount = count, StackLimit = Limit(host, def.Code)
        };
        EffectApplicationPreview Fail(ApplicationFailure reason, int? index = null, string? tag = null, string? custom = null)
            => preview with { Result = Reject(reason, custom, details, index, tag) };
        if (Disabled) return Fail(ApplicationFailure.Disabled);
        if (def.StoredModifier) return Fail(ApplicationFailure.InvalidTarget);
        if ((def.Wear != null && link == null) || (link?.Stack == null && def.NeedsStack))
            return Fail(ApplicationFailure.InvalidHost);
        if (string.IsNullOrWhiteSpace(source)) return Fail(ApplicationFailure.InvalidSource);
        if (tier < 0 || (!grant && tier == 0)) return Fail(ApplicationFailure.InvalidTier);
        var root = Root(host);
        if (root != null && !SaveFormat.Readable(root)) return Fail(ApplicationFailure.InvalidStorage);
        bool current = root != null && root.GetLong("generation") == Generation;
        var now = clock();
        var previous = Find(host, source);
        var saved = current ? SavedId(host, source) : null;
        var row = saved == null ? null : Rows(host)?.GetTreeAttribute(saved);
        if (tier == 0)
        {
            if (row == null) return preview with { Result = Accept(ApplicationOutcome.Unchanged) };
            if (!row.GetBool("grant") || row.GetString("code") != def.Code) return Fail(ApplicationFailure.SourceConflict);
            return preview with { Result = Accept(ApplicationOutcome.Removed, saved),
                ResultingStackCount = count - (previous?.Count ?? 0), IsComplete = Participants(host,true).Length <= 1 };
        }
        if (def.PatchFailure != null)
        {
            if (!current || !RestoringGrant(host, def, source, tier, grant)) return Fail(ApplicationFailure.Unavailable);
            return preview with { Result = Accept(previous == null ? ApplicationOutcome.Restored : ApplicationOutcome.Unchanged, saved)
                with { Suppressed = row!.GetBool("enabled",true) } };
        }
        bool instant = Definition.IsInstant(def.Operations[0]);
        if (grant && def.Lifetime != null) return Fail(ApplicationFailure.InvalidGrant);
        if (!SupportsTarget(host, def)) return Fail(ApplicationFailure.InvalidTarget);
        if (TargetExcluded(host, def)) return Fail(ApplicationFailure.TargetExcluded);
        if (grant && instant) return Fail(ApplicationFailure.InvalidGrant);
        if (!instant && (previous != null && (previous.Definition.Code != def.Code || previous.Grant != grant || previous.Transient)
            || previous == null && row != null && (!grant || !row.GetBool("grant") || row.GetString("code") != def.Code)))
            return Fail(ApplicationFailure.SourceConflict);

        var response = IncomingTags(host, def.Tags);
        if (grant)
        {
            float instance = previous?.InstanceMagnitude ?? Effect.SavedMagnitude(row);
            response = response with { Magnitude = Response.Scale(response.Magnitude, instance) };
        }
        long? duration = link != null ? link.End - now : def.Lifetime?.Resolve(calendar());
        if (grant && link == null && previous?.Link == null && row?.GetBool("linked") != true)
            duration = previous?.BaseRemaining(now) is double left ? Effect.CeilMs(left) :
                row?.TryGetLong("end") is long end ? end - now : null;
        double rate = link == null ? response.Rate : 1;
        preview = preview with { IsComplete = def.Defenses.Length == 0, MagnitudeMultiplier = response.Magnitude, DurationRate = rate,
            BaseDurationMs = duration, EffectiveDurationMs = duration is long ms ? Effect.CeilMs(ms / rate) : null };
        var sample = new EnvironmentSample();
        if (def.ExternalKeys.Length > 0)
        {
            sample.External = new(catalog, host, error);
            sample.External.Acquire(def.ExternalKeys, false);
        }
        var stats = StatSample.Read(host, def);
        var counts = ReadCounts(host, def);
        int? failed = FailedCondition(def, host, link?.Stack, instant || pollingEnabled ? sample : null, stats, counts);
        if (instant && failed != null) return Fail(ApplicationFailure.ConditionsFailed, failed);
        if (response.Immune && (instant || !grant && duration.HasValue)) return Fail(ApplicationFailure.Immune);

        var values = new List<OperationPreview>();
        bool complete = true;
        if (instant)
        {
            var op = def.Operations[0];
            if (op is CleanseOperation cleanse && !CanCleanse(host, cleanse))
                return Fail(ApplicationFailure.NoApplicableEffect);
            if (op is DropAggro aggro && !aggro.CanApply(host)) return Fail(ApplicationFailure.NoApplicableEffect);
            if (op is Teleport teleport)
            {
                if (!teleport.Preview(host, out complete)) return Fail(ApplicationFailure.DestinationUnavailable);
            }
            if (op is ModifyWatchedAttribute write)
            {
                if (!write.Evaluate(host, response.Magnitude, false, out var next))
                    return Fail(ApplicationFailure.OperationRejected);
                if (next.HasValue) values.Add(new("aura:modifyWatchedAttribute", "result", next.Value));
            }
            if (op is IInstantOperation builtIn && op.GetType().Assembly == typeof(Effects).Assembly && !builtIn.CanApply(host))
                return Fail(ApplicationFailure.OperationRejected);
            var custom = PreviewValues(def, host, tier, null, sample, stats, response.Magnitude, null, values, ref complete);
            if (custom.HasValue) return Fail(ApplicationFailure.OperationRejected, custom: custom.Value.Reason);
            return preview with { Result = Accept(ApplicationOutcome.Executed), Values = values, IsComplete = complete };
        }

        bool update = grant && previous != null;
        bool unchanged = update && SameGrant(previous!, def, tier, link);
        var budget = HitBudget.Load(def, grant ? row : null, link, calendar);
        var candidate = new Effect
        {
            Host = host, Definition = def, Source = source, Tier = tier, Grant = grant, Link = link,
            Id = saved ?? "", Order = grant ? previous?.Order ?? row?.TryGetLong("order") ?? long.MaxValue : long.MaxValue,
            Enabled = !grant || (previous?.Enabled ?? row?.GetBool("enabled",true) ?? true),
            Counts = counts, Stats = stats, Environment = pollingEnabled ? sample : null,
            InputsReady = failed == null && OperationsEnabled(def) && def.ScalesReady(stats), Wake = _ => {},
            Timer = new(duration, duration == null ? null : checked(now + duration), null, null)
        };
        var discard = new HashSet<Effect>();
        Effect? refresh = null;
        if (!response.Immune && !update && !(grant && row != null) &&
            !Plan(candidate, discard, out refresh, out var tag))
            return Fail(ApplicationFailure.StackLimitReached, tag: tag);
        var prior = grant ? previous : refresh;
        if (def.RuleCount > 0 && budget != null)
        {
            var hit = def.Rule(0);
            var old = prior?.Budget;
            int? remaining = hit.Charges - (old?.Spent ?? budget.Spent);
            long interval = old != null && prior!.Definition.Rule(0).Cooldown == hit.Cooldown ? old.Interval : budget.Interval;
            preview = preview with { Hit = new(hit.Chance, interval, remaining,
                Math.Max(0, (old?.Until ?? budget.Until) - (prior?.PausedAt ?? now))) };
            if (remaining <= 0 && !unchanged) return Fail(ApplicationFailure.NoCharges);
        }
        var snapshot = prior?.MaxHealthSnapshot ?? (grant && row?.HasAttribute("maxHp") == true ? row.GetFloat("maxHp") : null);
        var all = Participants(host, true);
        var displaced = discard.Where(e => e.Timer.End == null || e.Link?.Wearer == true).ToHashSet();
        discard.ExceptWith(displaced);
        candidate.Order = prior?.Order ?? candidate.Order;
        candidate.Displaced = grant ? previous?.Displaced ?? row?.GetLong("displaced") ?? 0 : 0;
        var eligible = all.Where(e => e != prior && !discard.Contains(e) && !e.Response.Immune);
        if (candidate.Enabled && !response.Immune) eligible = eligible.Append(candidate);
        var chosen = SelectStacks(host, eligible.OrderBy(e => e.Order).ToArray(), displaced);
        HashSet<Effect>? cycles = null;
        if (def.StatOutputs.Length > 0 || statWatches.ContainsKey(host))
        {
            var members = all.Where(e => e != prior && !discard.Contains(e) && e.Stats != null);
            if (candidate.Enabled && OperationsEnabled(def)) members = members.Append(candidate);
            cycles = StatWatch.CyclicGroups(members).SelectMany(group => group).ToHashSet();
            // The preview does not replay stat writes or dependent capacity changes.
            if (cycles.Count > 0 || all.Any(e => e.StatCycle != null)) complete = false;
        }
        var running = chosen.Where(e => e.InputsReady && cycles?.Contains(e) != true).ToHashSet();
        if (counts != null || all.Any(e => e.Counts != null))
        {
            var prospective = all.Where(e => e != prior && !discard.Contains(e));
            if (candidate.Enabled) prospective = prospective.Append(candidate);
            foreach (var (reader,cycle) in CountOrder(prospective.ToArray()))
            {
                var input = reader == candidate ? counts! : new CountSample();
                input.Refresh(reader.Definition.CountConditions,running,reader);
                var env = reader == candidate ? candidate.Environment :
                    pollingEnabled ? new EnvironmentSample { External = reader.Environment?.External } : null;
                var index = FailedCondition(reader.Definition,host,reader.Link?.Stack,env,reader.Stats,input);
                if (reader == candidate) failed = index;
                if (cycle != null) complete = false;
                if (chosen.Contains(reader) && cycle == null && index == null && cycles?.Contains(reader) != true &&
                    OperationsEnabled(reader.Definition) && reader.Definition.ScalesReady(reader.Stats)) running.Add(reader);
                else running.Remove(reader);
            }
            counts?.Refresh(def.CountScales,running,candidate);
        }
        bool Active(Effect e) => running.Contains(e);
        var rejection = PreviewValues(def, host, tier, link?.Stack, sample, stats, response.Magnitude, snapshot, values, ref complete, counts);
        if (rejection.HasValue) return Fail(ApplicationFailure.OperationRejected, custom: rejection.Value.Reason);
        var hidden = all.Where(e => e != prior && !discard.Contains(e) && e.Count > 0 && !Active(e)).ToArray();
        var resumed = all.Where(e => e != prior && e.Count == 0 && Active(e)).ToArray();
        static bool Provider(Definition d) => d.Defenses.Length != 0 || d.Operations.Any(o => o is ModifyStackLimit);
        if (Provider(def) || prior != null && Provider(prior.Definition) ||
            discard.Concat(hidden).Concat(resumed).Any(e => Provider(e.Definition))) complete = false;
        var outcome = unchanged ? ApplicationOutcome.Unchanged : update ? ApplicationOutcome.Updated :
            grant && row != null ? ApplicationOutcome.Restored : refresh != null ? ApplicationOutcome.Refreshed :
            all.Any(e => e.Count > 0 && e.Definition.Code == def.Code && !discard.Contains(e))
                ? ApplicationOutcome.Stacked : ApplicationOutcome.Applied;
        var result = Accept(outcome, prior?.Id ?? (grant ? saved : null)) with
        {
            Suppressed = candidate.Enabled && !Active(candidate), ReplacedCount = discard.Count,
            SuppressedCount = hidden.Length, Details = details ? new(discard.Select(e => e.Id).ToArray(),
                hidden.Select(e => e.Id).ToArray(), resumed.Select(e => e.Id).ToArray(), failed) : null
        };
        return preview with { Result = result, Values = values, IsComplete = complete,
            ResultingStackCount = chosen.Count(e => Active(e) && e.Definition.Code == def.Code) };
    }
}
