using Vintagestory.API.Common.Entities;

namespace Aura;

public sealed record EffectStatus(string Id, string Code, string Source, int Tier, bool Enabled,
    long? RemainingMs, IReadOnlyList<string> Tags, string? Icon)
{
    public int? RemainingCharges { get; init; }
    public long CooldownRemainingMs { get; init; }
    public required EffectSpec Spec { get; init; }
    public float InstanceMagnitude { get; init; } = 1;
    public float MagnitudeFactor { get; init; } = 1;
    public double DurationRate { get; init; } = 1;
    public long? BaseRemainingMs { get; init; }
    public string? PatchFailure { get; init; }
    public bool IsImmuneSuppressed { get; init; }
    public bool IsPaused { get; init; }
    public bool IsSuppressed => Enabled && StackCount == 0 && RemainingMs != 0;
    public bool IsGrant { get; init; }
    public EffectOrigin? Origin { get; init; }
    public int StackCount { get; init; }
    public int? StackLimit { get; init; }
}
public sealed record EffectChange(Entity Host, string Reason, EffectStatus Status);
