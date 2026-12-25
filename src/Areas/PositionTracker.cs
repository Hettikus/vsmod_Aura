using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;

namespace Aura;

[Flags]
internal enum PositionChange
{
    None = 0, Horizontal = 1, Vertical = 2, Chunk = 4, Dimension = 8
}

internal readonly record struct BlockPosition(int X, int Y, int Z, int Dimension)
{
    internal static BlockPosition Read(Entity host)
    {
        var p = host.Pos;
        return new((int)Math.Floor(p.X), (int)Math.Floor(p.Y), (int)Math.Floor(p.Z), p.Dimension);
    }

    internal PositionChange Since(BlockPosition old)
    {
        var changes = PositionChange.None;
        if (X != old.X || Z != old.Z) changes |= PositionChange.Horizontal;
        if (Y != old.Y) changes |= PositionChange.Vertical;
        if (Dimension != old.Dimension) changes |= PositionChange.Dimension;
        // Chunk size is a power of two. Masking also floors negative coordinates.
        if ((((X ^ old.X) | (Y ^ old.Y) | (Z ^ old.Z)) & ~(GlobalConstants.ChunkSize - 1)) != 0)
            changes |= PositionChange.Chunk;
        return changes;
    }
}

// Server thread only. One scheduled callback per entity, even with multiple cadences.
// Owners arm the runtime after changes, just as for other Schedule entries.
internal sealed class PositionTracker(Schedule schedule)
{
    private readonly Dictionary<Entity, Track> tracks = new();
    internal int Count => tracks.Count;

    internal sealed class Subscription : IDisposable
    {
        internal required Action<Subscription> Remove;
        internal required Action<long, BlockPosition, PositionChange> Notify;
        internal required PositionChange Interests;
        internal required int Interval;
        internal long Due;
        internal BlockPosition Last;
        internal bool EverySample, Invalidated, Removed;

        public void Dispose()
        {
            if (Removed) return;
            Removed = true;
            Remove(this);
        }
    }

    private sealed class Track
    {
        internal required Action<long> Wake;
        // Replace on subscription changes so callbacks can unsubscribe during dispatch.
        internal Subscription[] Listeners = [];
    }

    internal Subscription Subscribe(Entity host, long now, int interval, PositionChange interests,
        Action<long, BlockPosition, PositionChange> notify)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(interval);
        if (!tracks.TryGetValue(host, out var track))
        {
            track = new() { Wake = time => Sample(host, time) };
            tracks.Add(host, track);
        }
        var listener = new Subscription
        {
            Remove = s => Remove(host, track, s), Notify = notify, Interests = interests,
            Interval = interval, Due = now + interval, Last = BlockPosition.Read(host)
        };
        track.Listeners = [..track.Listeners, listener];
        Arm(track);
        return listener;
    }

    private void Remove(Entity host, Track track, Subscription listener)
    {
        track.Listeners = Array.FindAll(track.Listeners, s => s != listener);
        if (track.Listeners.Length == 0) tracks.Remove(host);
        Arm(track);
    }

    private void Arm(Track track)
    {
        long? due = null;
        foreach (var listener in track.Listeners)
            if (due == null || listener.Due < due) due = listener.Due;
        schedule.Set(track.Wake, due);
    }

    private void Sample(Entity host, long now)
    {
        var track = tracks[host];
        var timing = schedule.Timing;
        long start = timing == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var position = BlockPosition.Read(host);
            foreach (var listener in track.Listeners)
            {
                if (listener.Removed || listener.Due > now) continue;
                listener.Due = now + listener.Interval;
                var changes = position.Since(listener.Last);
                listener.Last = position;
                if (listener.Invalidated) changes |= listener.Interests;
                listener.Invalidated = false;
                if (listener.EverySample || (changes & listener.Interests) != 0)
                    listener.Notify(now, position, changes);
            }
        }
        finally
        {
            Arm(track);
            timing?.Polling.Record(System.Diagnostics.Stopwatch.GetTimestamp() - start);
        }
    }
}
