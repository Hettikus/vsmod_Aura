namespace Aura;

// Per-item immutable values. Call only for matching operations after a successful transfer.
public readonly record struct StackValues(double Value, long? ExpiresAtMs, double? Charges)
{
    public StackValues Merge(StackValues source, int destinationCount, int movedCount, long nowMs)
    {
        if (destinationCount < 1 || movedCount < 1 || nowMs < 0 ||
            ExpiresAtMs.HasValue != source.ExpiresAtMs.HasValue ||
            Charges.HasValue != source.Charges.HasValue || ExpiresAtMs <= nowMs || source.ExpiresAtMs <= nowMs)
            throw new ArgumentException("Incompatible or expired stack values");

        double Mean(double a, double b) => (a * destinationCount + b * movedCount) / ((long)destinationCount + movedCount);
        long? end = null;
        if (ExpiresAtMs is long left && source.ExpiresAtMs is long right)
        {
            decimal remaining = ((decimal)(left - nowMs) * destinationCount + (decimal)(right - nowMs) * movedCount)
                / ((long)destinationCount + movedCount);
            end = checked(nowMs + (long)Math.Round(remaining));
        }
        return new(Mean(Value, source.Value), end,
            Charges is double charges ? Mean(charges, source.Charges!.Value) : null);
    }
}
