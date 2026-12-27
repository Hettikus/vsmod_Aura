using Vintagestory.API.Common.Entities;

namespace Aura;

internal sealed partial class Effect
{
    internal required Definition Definition;
    internal required string Id;
    internal bool Transient;
    internal required string Source;
    internal required int Tier;
    internal required bool Enabled;
    internal required bool Grant;
    internal EffectOrigin? Origin;
    internal float? MaxHealthSnapshot;
    internal bool Reserved;
    internal int? FailedConditionIndex;
    internal string? Cycle;
    internal Response Response = Response.Normal;
    internal object? ResponseVersion;
    internal Response CachedResponse;
    internal double Rate = 1;
    // Fraction of the final rounded-up millisecond that is outside the budget.
    internal double Rounding;
    internal double? BaseRemaining(long now) => Remaining(now) is long left ? Math.Max(0, (left - Rounding) * Rate) : null;
    internal static long CeilMs(double ms)
    {
        // Undo floating point noise when a rate change round-trips an integer.
        if (ms >= long.MaxValue) return long.MaxValue;
        double nearest = Math.Round(ms);
        return (long)(nearest > 0 && Math.Abs(nearest - ms) < 1e-8 ? nearest : Math.Ceiling(ms));
    }
    internal bool SetRate(double rate, long now)
    {
#if AURA_PROFILE
        using var phaseProbe = new PhaseProbe.Scope(Phase.Rate);
#endif
        if (Link != null) rate = 1;
        if (Rate == rate) return false;
        long anchor = PausedAt ?? now;
        if (Timer.End.HasValue && Link == null)
        {
            double ms = BaseRemaining(now)!.Value / rate;
            long actual = Math.Min(long.MaxValue - anchor, CeilMs(ms));
            Rounding = Math.Max(0, actual - ms);
            Timer = Timer with { End = anchor + actual };
        }
        Rate = rate;
        return true;
    }
    internal EnvironmentSample? Environment;
    internal StatSample? Stats;
    internal CountSample? Counts;
    internal string? CountCycle;
    internal string? StatCycle;
    internal bool InputsReady = true;
    internal bool MeetsConditions => InputsReady && StatCycle == null && CountCycle == null;
    internal List<Action>? ConditionListeners;
    internal int Count;
    internal int? Limit;
    internal long CommandId;
    internal long Order;
    internal long Displaced;
    internal StorageLink? Link;
    internal List<Action>? Listeners;
    internal Dictionary<MovementModifier,double>? MovementValues;
    internal Dictionary<ScaledMultiplier,double>? MultiplierValues;
    internal Dictionary<ModifyEntityProperty,double>? PropertyValues;
    internal Dictionary<string,float>? ScaledValues;
    internal required TimerState Timer;
    internal required Entity Host;
    internal required Action<long> Wake;
    internal AnimationPresentation? Presentation;
    internal long? PresentationStart;
    internal string?[]? ProviderWire;
    internal HitBudget? Budget;
    internal int? ChargesLeft => Definition.Charges - Budget?.Spent;
    internal int? RemainingUses => Definition.ConsumesHost ? Link?.Stack?.StackSize ?? 0 : ChargesLeft;
    internal long CooldownLeft(long now) => Math.Max(0, (Budget?.Until ?? 0) - (PausedAt ?? now));
    internal long? PausedAt;
    internal bool Expired(long now) => Timer.End <= (PausedAt ?? now);
    internal long? Remaining(long now) => Timer.End is long end ? Math.Max(0, end - (PausedAt ?? now)) : null;
    internal long? Due => PausedAt != null ? null : !Enabled || Count == 0 ? Timer.End : Timer.Due;

    internal EffectStatus Snapshot(long now) => new(Id, Definition.Code, Source, Tier, Enabled,
        Remaining(now), Array.AsReadOnly(Definition.Tags), Definition.Icon)
        { RemainingCharges = RemainingUses, CooldownRemainingMs = CooldownLeft(now),
            PatchFailure = Definition.PatchFailure, InstanceMagnitude = InstanceMagnitude, MagnitudeFactor = Response.Magnitude, DurationRate = Rate, IsImmuneSuppressed = Response.Immune,
            BaseRemainingMs = Rate == 1 && Rounding == 0 ? Remaining(now) : BaseRemaining(now) is double ms ? CeilMs(ms) : null,
            Spec = Definition.Spec, IsPaused = PausedAt != null, IsGrant = Grant, Origin = Origin, StackCount = Count, StackLimit = Limit };

    internal void Run(Action<IAuraOperation, EffectContext> step, Action<Exception> error)
    {
        for (int i = 0; i < Definition.Operations.Length; i++)
        {
            try { step(Definition.Operations[i], new(Host, $"aura-{Id}-{i}", Tier) {
                MagnitudeFactor = Response.Magnitude, Equipment = Link?.Wearer == true, Stack = Link?.Stack, MaxHealthSnapshot = MaxHealthSnapshot,
                ScaledValues = Definition.Operations[i] is ModifyStat { Scale: not null } ? ScaledValues ??= new() : null,
                Origin = Origin, StackCount = Count, StackLimit = Limit }); }
            catch (Exception ex) { error(ex); }
        }
    }
}
