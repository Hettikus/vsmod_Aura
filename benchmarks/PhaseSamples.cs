#if AURA_PROFILE
using System.Diagnostics;

internal static partial class Bench
{
    private sealed class PhaseSamples(int capacity)
    {
        private readonly PhaseProbe.Counter[,] samples = new PhaseProbe.Counter[PhaseProbe.Totals.Length, capacity];

        public void Record(int index)
        {
            for (int i = 0; i < PhaseProbe.Totals.Length; i++)
                samples[i,index] = PhaseProbe.Totals[i];
        }

        public object Summary(int count)
        {
            var result = new Dictionary<string, object>();
            foreach (var phase in Enum.GetValues<Phase>())
            {
                var values = Enumerable.Range(0,count).Select(i => samples[(int)phase,i]).ToArray();
                var ms = values.Select(x => x.Ticks * 1000d / Stopwatch.Frequency).Order().ToArray();
                Require(values.All(x => x.Ticks >= 0 && x.Bytes >= 0 && x.Calls == values[0].Calls));
                if (phase == Phase.Graph) Require(values[0].Calls == 0); // Providers stay stable throughout the measured batch.
                else if (phase != Phase.Lookup) Require(values[0].Calls > 0);
                result.Add(phase.ToString(), new {
                    calls = values[0].Calls, allocated = values.Average(x => x.Bytes),
                    mean = ms.Average(), median = ms[(count-1)/2], p95 = ms[(int)Math.Ceiling(count*.95)-1]
                });
            }
            return result;
        }
    }
}
#endif
