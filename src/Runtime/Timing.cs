namespace Aura;

internal readonly record struct Calendar(double Speed, double HoursPerDay, double DaysPerMonth, double DaysPerYear);

internal readonly record struct Period(double Value, string Unit)
{
    internal long Resolve(Calendar calendar)
    {
        double hours = Unit switch
        {
            "gameHours" => 1,
            "gameDays" => calendar.HoursPerDay,
            "gameMonths" => calendar.HoursPerDay * calendar.DaysPerMonth,
            "gameYears" => calendar.HoursPerDay * calendar.DaysPerYear,
            _ => 0
        };
        double factor = Unit switch
        {
            "milliseconds" => 1,
            "seconds" => 1000,
            "minutes" => 60000,
            "hours" => 3600000,
            _ when hours > 0 && double.IsFinite(calendar.Speed) && calendar.Speed > 0
                => hours * 3600000 / calendar.Speed,
            _ => throw new ArgumentException($"Invalid time unit or calendar speed for {Unit}")
        };
        long ms = checked((long)Math.Ceiling(Value * factor));
        return ms > 0 ? ms : throw new ArgumentException("Expected a positive duration");
    }
}

// One entry per running timer. Removing a host releases all queue references immediately.
internal sealed class Schedule
{
    private readonly SortedDictionary<long, HashSet<Action<long>>> queue = new();
    private readonly Dictionary<Action<long>, long> deadlines = new();
    internal CommandTiming? Timing { get; set; }
    internal int Count => deadlines.Count;
    internal int DistinctTimes => queue.Count;
    internal bool Contains(Action<long> action) => deadlines.ContainsKey(action);
    public long? First => queue.Count == 0 ? null : queue.First().Key;

    public void Set(Action<long> action, long? due)
    {
        if (deadlines.Remove(action, out var old))
        {
            queue[old].Remove(action);
            if (queue[old].Count == 0) queue.Remove(old);
        }
        if (due is not long time) return;
        deadlines.Add(action, time);
        if (!queue.TryGetValue(time, out var actions)) queue.Add(time, actions = new());
        actions.Add(action);
    }

    public void Dispatch(long now)
    {
        if (Timing is not {} timing) { Drain(now); return; }
        long polls = timing.Polling.Total;
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try { Drain(now); }
        finally
        {
            long elapsed = System.Diagnostics.Stopwatch.GetTimestamp() - start;
            timing.Deadlines.Record(elapsed - (timing.Polling.Total - polls));
        }
    }

    private void Drain(long now)
    {
        while (First is long due && due <= now)
        {
            var action = queue[due].First();
            Set(action, null);
            action(now);
        }
    }
}

internal sealed record TimerState(long? Duration, long? End, long? Interval, long? Next)
{
    internal long? Due => End is long end && Next is long next ? Math.Min(end, next) : End ?? Next;
    internal TimerState Shift(long offset) => this with { End = checked(End + offset), Next = checked(Next + offset) };

    internal TimerState Advance(long now, out bool pulse)
    {
        pulse = Next <= now && !(End < now);
        if (!pulse || Interval is not long step || Next is not long next) return this;
        // Skip missed occurrences without shifting the original interval boundaries.
        long delay = step - (now - next) % step;
        return this with { Next = now > long.MaxValue - delay ? null : now + delay };
    }
}
