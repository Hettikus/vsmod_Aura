using System.Diagnostics;

namespace Aura;

// All calls run on the server thread. The scheduler also executes polls, so
// subtract those nested intervals before recording the dispatch measurement.
internal sealed class CommandTiming
{
    internal sealed class Samples
    {
        internal long Count, Last, Total, Peak;
        internal void Record(long ticks)
        {
            Count++;
            Total += Last = ticks;
            Peak = Math.Max(Peak, ticks);
        }

        public override string ToString()
        {
            if (Count == 0) return "no samples";
            double unit = 1000d / Stopwatch.Frequency;
            return $"{Count} samples, last {Last*unit:F4} ms, mean {Total*unit/Count:F4} ms, peak {Peak*unit:F4} ms, total {Total*unit:F4} ms";
        }
    }

    internal Samples Deadlines { get; } = new();
    internal Samples Polling { get; } = new();
    public override string ToString() => $"Deadline batches excluding polls — {Deadlines}\nRecipient polls — {Polling}";
}
