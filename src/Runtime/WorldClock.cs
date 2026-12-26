using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Aura;

public sealed partial class AuraSystem
{
    private Func<long>? unpaused;
    private double tickMs;
    private long offset;
    private long? tickListener, callback, armedFor;
    private bool dispatching;

    private Calendar GetCalendar()
    {
        var c = server.World.Calendar;
        return new(c.SpeedOfTime * c.CalendarSpeedMul, c.HoursPerDay, c.DaysPerMonth, c.DaysPerYear);
    }

    private void StartClock()
    {
        if (initialized) return;
        // Bind the optional public 1.23 API once. 1.22 advances from server simulation ticks.
        unpaused = typeof(IServerWorldAccessor).GetMethod("GetTotalUnpausedTimeMs", Type.EmptyTypes)
            ?.CreateDelegate<Func<long>>(server.World);
        try { offset = SaveFormat.Load(server.WorldManager.SaveGame, runtime) - (unpaused?.Invoke() ?? 0); }
        catch
        {
            // Unhook lifecycle callbacks before the engine can load or checkpoint incompatible data.
            Dispose();
            throw;
        }
        if (unpaused == null)
            tickListener = server.Event.RegisterGameTickListener(dt => tickMs += dt * 1000d, 50);
        initialized = true;
        StartBlockEffects();
        if (pendingWatchSettings is {} settings)
        {
            pendingWatchSettings = null;
            ConfigureWatched(settings);
        }
        areas?.Enable(!runtime.Disabled && areaPolling);
    }

    private long Now() => offset + (unpaused?.Invoke() ?? (long)tickMs);

    private void SaveMode() => SaveFormat.SaveMode(server.WorldManager.SaveGame, runtime);

    private void Checkpoint()
    {
        if (!initialized) return;
        SaveMode();
        long now = Now();
        server.WorldManager.SaveGame.StoreData("aura:elapsedMs", now);
        foreach (var player in online) Stamp(player, now);
    }

    private static void Stamp(EntityPlayer player, long now)
    {
        if (player.Attributes.GetTreeAttribute("aura") is {} root && SaveFormat.Readable(root))
            root.SetLong("checkpoint", now);
        player.Attributes.GetTreeAttribute(EffectStorage.Key)?.SetLong("checkpoint", now);
    }

    private void Arm()
    {
        if (disposed || dispatching) return;
        long? due = runtime.Schedule.First;
        if (armedFor == due) return;
        if (callback is long old) server.Event.UnregisterCallback(old);
        armedFor = due;
        callback = due is long time
            ? server.Event.RegisterCallback(Wake, (int)Math.Clamp(time - Now(), 1, int.MaxValue / 2))
            : null;
    }

    private void Wake(float dt)
    {
        callback = armedFor = null;
        dispatching = true;
        try { runtime.Schedule.Dispatch(Now()); }
        finally { dispatching = false; Arm(); }
    }
}
