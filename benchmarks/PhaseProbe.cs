#if AURA_PROFILE
namespace Aura;

// Only used by the single-threaded Profile build. Subtract nested work so
// Capacity calls inside Plan and SelectStacks are never charged twice.
internal enum Phase { Plan, SelectStacks, Capacity, Graph, Incoming, Lookup, Rate, Magnitude }

internal static class PhaseProbe
{
    internal struct Counter
    {
        internal long Ticks, Bytes, Calls;
    }
    internal static readonly Counter[] Totals = new Counter[Enum.GetValues<Phase>().Length];
    private static int current = -1;

    internal readonly struct Scope : IDisposable
    {
        private readonly int parent;
        private readonly long start, bytes;
        internal Scope(Phase phase)
        {
            parent = current;
            current = (int)phase;
            bytes = GC.GetAllocatedBytesForCurrentThread();
            start = System.Diagnostics.Stopwatch.GetTimestamp();
        }
        public void Dispose()
        {
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            ref var counter = ref Totals[current];
            counter.Calls++;
            counter.Ticks += elapsed;
            counter.Bytes += allocated;
            current = parent;
            if (parent < 0) return;
            Totals[parent].Ticks -= elapsed;
            Totals[parent].Bytes -= allocated;
        }
    }
}
#endif
