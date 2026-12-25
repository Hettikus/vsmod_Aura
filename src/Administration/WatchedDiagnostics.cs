using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

// Match server trees by identity. The Harmony hook is process-wide in single player.
internal sealed class WatchedDiagnostics : IDisposable
{
    internal const string Owner = "aura.watcheddiagnostics";
    private static volatile WatchedDiagnostics? active;
    private readonly Harmony harmony = new(Owner);
    private readonly Effects runtime;
    private readonly Action<string> log;
    private readonly Action arm;
    private readonly Dictionary<SyncedTreeAttribute, Dictionary<string,Counter>?> tracked =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string,Summary> totals = new(StringComparer.Ordinal);
    private long started;
    private int threshold, seconds;
    private bool includeEntities;

    private sealed class Summary
    {
        internal long Events;
        internal int Entities, Peak;
    }

    private sealed class Counter(Summary summary)
    {
        internal readonly Summary Summary = summary;
        internal long Second;
        internal int Count;
    }

    internal WatchedDiagnostics(Effects runtime, Action arm, Action<string> log)
    {
        this.runtime = runtime;
        this.log = log;
        this.arm = arm;
        if (active != null) throw new InvalidOperationException("Watched diagnostics already installed");
        var target = AccessTools.DeclaredMethod(typeof(SyncedTreeAttribute), nameof(SyncedTreeAttribute.MarkPathDirty), [typeof(string)])
            ?? throw new MissingMethodException("SyncedTreeAttribute.MarkPathDirty");
        try
        {
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(WatchedDiagnostics), nameof(BeforeDirty)));
            active = this;
        }
        catch
        {
            harmony.UnpatchAll(Owner);
            throw;
        }
    }

    internal void Configure(ServerSettings settings, IEnumerable<Entity> loaded)
    {
        bool scopeChanged = includeEntities != settings.WatchedAttributeIncludeNonPlayers;
        if (!scopeChanged && threshold == settings.WatchedAttributeThreshold &&
            seconds == settings.WatchedAttributeReportInterval) return;
        threshold = settings.WatchedAttributeThreshold;
        seconds = settings.WatchedAttributeReportInterval;
        includeEntities = settings.WatchedAttributeIncludeNonPlayers;
        lock (tracked)
        {
            if (scopeChanged) tracked.Clear();
            foreach (var host in loaded) Track(host);
        }
        Reset();
    }

    internal void Track(Entity host)
    {
        if (includeEntities || host is EntityPlayer)
            lock (tracked) tracked.TryAdd(host.WatchedAttributes, null);
    }

    internal void Untrack(Entity host)
    {
        lock (tracked) tracked.Remove(host.WatchedAttributes);
    }

    private static void BeforeDirty(SyncedTreeAttribute __instance, string __0) =>
        active?.Record(__instance, __0);

    private void Record(SyncedTreeAttribute tree, string path)
    {
        if (string.IsNullOrEmpty(path)) return;
        lock (tracked)
        {
            if (!tracked.TryGetValue(tree, out var roots)) return;
            int end = path.AsSpan().IndexOfAny('/', '.');
            if (end == 0) return;
            string root = end < 0 ? path : path[..end];
            roots ??= tracked[tree] = new(StringComparer.Ordinal);
            if (!roots.TryGetValue(root, out var counter))
            {
                if (!totals.TryGetValue(root, out var summary)) totals[root] = summary = new();
                summary.Entities++;
                roots[root] = counter = new(summary);
            }
            long second = (runtime.Time - started) / 1000;
            if (counter.Second != second)
            {
                counter.Second = second;
                counter.Count = 0;
            }
            counter.Summary.Events++;
            counter.Summary.Peak = Math.Max(counter.Summary.Peak, ++counter.Count);
        }
    }

    private void Restart(long now)
    {
        started = now;
        totals.Clear();
        foreach (var roots in tracked.Values) roots?.Clear();
        runtime.Schedule.Set(Report, now + seconds * 1000L);
    }

    internal void Reset()
    {
        lock (tracked) Restart(runtime.Time);
        arm();
    }

    internal string Inspect()
    {
        lock (tracked) return Format(runtime.Time, false) ?? "No watched notifications since reset.";
    }

    private string? Format(long now, bool warningsOnly)
    {
        double elapsed = Math.Max(0, now - started) / 1000d;
        var rows = new List<string>();
        foreach (var (root, summary) in totals.OrderByDescending(x => x.Value.Peak).ThenBy(x => x.Key, StringComparer.Ordinal))
        {
            if (warningsOnly && summary.Peak <= threshold) continue;
            string average = elapsed == 0 ? "-" : (summary.Events / elapsed / summary.Entities).ToString("0.###");
            string deferred = root == "stats" ? "n/a" : runtime.DefersWatchedRoot(root) ? "1s" : "no";
            var name = root.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ');
            rows.Add($"{name} | {summary.Entities} | {average} | {summary.Peak} | {deferred}");
        }
        if (rows.Count == 0) return null;
        return $"Watched notifications over {elapsed:0.###}s (log threshold > {threshold}/s per entity)\n" +
            "Root | Entities | Avg/s | Peak/s | Deferred\n" + string.Join("\n", rows);
    }

    private void Report(long now)
    {
        string? report;
        lock (tracked)
        {
            report = Format(now, true);
            Restart(now);
        }
        if (report != null) log("[Aura] " + report);
    }

    public void Dispose()
    {
        if (active != this) return;
        active = null;
        runtime.Schedule.Set(Report, null);
        lock (tracked) { tracked.Clear(); totals.Clear(); }
        arm();
        harmony.UnpatchAll(Owner);
    }
}

internal sealed partial class Effects
{
    internal bool DefersWatchedRoot(string root) => deferredRoots.Contains(root);
}

public sealed partial class AuraSystem
{
    private WatchedDiagnostics? watchedDiagnostics;
    private ServerSettings? pendingWatchSettings;

    private void ConfigureWatched(ServerSettings settings)
    {
        // Save time and the loaded entity index become available in StartClock.
        if (!initialized) { pendingWatchSettings = settings; return; }
        if (!settings.EnableWatchedAttributeDiagnostics)
        {
            watchedDiagnostics?.Dispose();
            watchedDiagnostics = null;
            return;
        }
        try
        {
            watchedDiagnostics ??= new(runtime, Arm, text => server.Logger.Notification("{0}", text));
            watchedDiagnostics.Configure(settings, server.World.LoadedEntities.Values.Concat(online));
        }
        catch (Exception e)
        {
            watchedDiagnostics?.Dispose();
            watchedDiagnostics = null;
            server.Logger.Error("[Aura] Watched diagnostics unavailable: {0}", e);
        }
    }
}
