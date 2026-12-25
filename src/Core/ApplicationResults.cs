using Vintagestory.API.Common.Entities;

namespace Aura;

public enum ApplicationOutcome
{
    None, Applied, Executed, Refreshed, Stacked, Updated, Unchanged, Removed, Restored, Stored
}

public enum ApplicationFailure
{
    None, Immune, ConditionsFailed, StackLimitReached, InvalidTarget, InvalidHost, HostExcluded,
    TargetExcluded, InvalidSource, SourceConflict, InvalidTier, Disabled, Unavailable, NoCharges,
    EffectMissing, EffectDisabled, NoApplicableEffect, DestinationUnavailable, OperationRejected,
    InvalidStorage, InvalidGrant
}

public sealed record ApplicationDetails(
    IReadOnlyList<string> ReplacedIds, IReadOnlyList<string> SuppressedIds,
    IReadOnlyList<string> ReactivatedIds, int? FailedConditionIndex = null, string? BlockingStackTag = null);

public readonly record struct EffectApplicationResult
{
    public bool Success => Outcome != ApplicationOutcome.None;
    public ApplicationOutcome Outcome { get; internal init; }
    public ApplicationFailure Failure { get; internal init; }
    public string? CustomReason { get; internal init; }
    public string? InstanceId { get; internal init; }
    public bool Suppressed { get; internal init; }
    public int ReplacedCount { get; internal init; }
    public int SuppressedCount { get; internal init; }
    public ApplicationDetails? Details { get; internal init; }

    public static implicit operator bool(EffectApplicationResult result) => result.Success;

    internal static EffectApplicationResult Reject(ApplicationFailure failure, string? custom = null,
        bool details = false, int? condition = null, string? tag = null) =>
        new() { Failure = failure, CustomReason = custom,
            Details = details ? new([], [], [], condition, tag) : null };

    internal static EffectApplicationResult Accept(ApplicationOutcome outcome, string? id = null) =>
        new() { Outcome = outcome, InstanceId = id };
}

/// Optional extension. Called only after CanApply returns false. Return a provider-qualified code.
public interface IInstantRejectionReason : IInstantOperation
{
    string? GetRejectionReason(Entity host);
}

internal sealed partial class Effects
{
    internal bool DetailedReports;

    // Capture transitions during the existing balance pass without another recipient scan.
    private struct ApplicationChanges(bool detailed)
    {
        internal int Suppressed;
        internal List<string>? Hidden, Resumed;
        internal void Transition(string id, bool active)
        {
            if (!active) Suppressed++;
            if (!detailed) return;
            if (active) (Resumed ??= []).Add(id);
            else (Hidden ??= []).Add(id);
        }
    }

    private static EffectApplicationResult Report(Effect effect, ApplicationOutcome outcome, bool details,
        ApplicationChanges changes = default, EffectChange[]? removed = null) =>
        EffectApplicationResult.Accept(outcome, effect.Id) with
        {
            Suppressed = effect.Enabled && effect.Count == 0,
            ReplacedCount = removed?.Length ?? 0,
            SuppressedCount = changes.Suppressed,
            Details = details ? new(removed?.Select(c => c.Status.Id).ToArray() ?? [],
                changes.Hidden ?? [], changes.Resumed ?? [], effect.FailedConditionIndex) : null
        };
}
