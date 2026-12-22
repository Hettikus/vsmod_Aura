using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace Aura;

public sealed partial class AuraSystem : ModSystem
{
    private PropertyClient? propertyClient;
    private readonly Catalog catalog = new();
    private readonly HashSet<EntityPlayer> online = new();
    private ICoreServerAPI server = null!;
    private Effects runtime = null!;
    private Func<long>? unpaused;
    private double tickMs;
    private long offset;
    private long? tickListener, callback, armedFor;
    private bool initialized, disposed, dispatching;

    public event Action<EffectChange>? Changed;
    public void RegisterEffectType<T>(string code) where T : IAuraOperation, new() => catalog.Register<T>(code);

    public override void StartPre(ICoreAPI api)
    {
        catalog.RegisterBuiltins();
        api.RegisterBlockEntityBehaviorClass("AuraStorage", typeof(AuraStorageBehavior));
    }

    public override void AssetsLoaded(ICoreAPI api)
    {
        if (api.Side != EnumAppSide.Server) return;
        catalog.CloseRegistration();
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        server = api;
        StartHudServer(api);
        runtime = new(catalog, Now, GetCalendar, LogError, Publish, Arm);
        itemHooks = new(runtime, Now);
        var events = api.Event;
        ReadServerSettings();
        events.RegisterEventBusListener(OnServerSettings, filterByEventName: "imm.aura");
        events.SaveGameLoaded += StartClock;
        events.SaveGameCreated += StartClock;
        events.GameWorldSave += Checkpoint;
        events.OnEntityLoaded += Load;
        events.OnEntitySpawn += Load;
        events.OnEntityDespawn += Despawn;
        events.PlayerReady += Ready;
        events.PlayerDisconnect += Disconnect;
        events.PlayerDeath += PlayerDied;
        events.PlayerRespawn += PlayerRespawned;
        Commands();
    }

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
        var save = server.WorldManager.SaveGame;
        runtime.InitializeWorld(save.GetData<long>("aura:generation"), save.GetData<bool>("aura:disabled"));
        offset = server.WorldManager.SaveGame.GetData<long>("aura:elapsedMs") - (unpaused?.Invoke() ?? 0);
        if (unpaused == null)
            tickListener = server.Event.RegisterGameTickListener(dt => tickMs += dt * 1000d, 50);
        initialized = true;
    }

    private long Now() => offset + (unpaused?.Invoke() ?? (long)tickMs);

    private void SaveMode()
    {
        var save = server.WorldManager.SaveGame;
        save.StoreData("aura:generation", runtime.Generation);
        save.StoreData("aura:disabled", runtime.Disabled);
    }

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
        player.Attributes.GetTreeAttribute("aura")?.SetLong("checkpoint", now);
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

    private void Load(Entity entity)
    {
        runtime.ClearStaleProperties(entity);
        if (entity.Attributes.HasAttribute("aura") && (entity is not EntityPlayer || runtime.Disabled))
            runtime.Restore(entity, false);
    }

    private void EnsureOnline(Entity host)
    {
        if (host is EntityPlayer player && online.Add(player)) { runtime.Restore(player, true); TrackGear(player); }
    }
    private void PlayerDied(IServerPlayer player, DamageSource cause)
    {
        if (player.Entity is {} entity) runtime.DispelOnDeath(entity);
    }

    private void PlayerRespawned(IServerPlayer player)
    {
        if (player.Entity is {} entity) runtime.ResumeAfterDeath(entity);
    }

    private void Disconnect(IServerPlayer player)
    {
        if (player.Entity != null) Unload(player.Entity);
    }
    private void Despawn(Entity entity, EntityDespawnData reason) => Unload(entity);
    private void Unload(Entity host)
    {
        if (host is EntityPlayer player && online.Remove(player))
        {
            pendingHud.Remove(player);
            if (equipment.Remove(player, out var gear)) gear.Dispose();
            Stamp(player, Now());
        }
        debugTargets.Remove(host);
        runtime.Detach(host);
    }

    private void LogError(Exception ex) => server.Logger.Error("[Aura] " + ex);
    private void Publish(EffectChange change)
    {
        if (change.Host is EntityPlayer player)
        {
            Stamp(player, Now());
            if (change.Reason != "instant") QueueHud(player);
        }
        if (debugTargets.Contains(change.Host))
            server.Logger.Notification("[Aura] Entity {0} {1} {2} ({3}) source {4}, remaining {5} ms, magnitude {6}, rate {7}",
                change.Host.EntityId, change.Reason, change.Status.Code, change.Status.Id, change.Status.Source,
                change.Status.RemainingMs, change.Status.MagnitudeFactor, change.Status.DurationRate);
        if (Changed == null) return;
        foreach (Action<EffectChange> listener in Changed.GetInvocationList())
        {
            try { listener(change); }
            catch (Exception ex) { LogError(ex); }
        }
    }

    public bool SetTagLimitModifier(Entity host, string tag, string source, int bonus)
    {
        EnsureOnline(host);
        return runtime.SetModifier(host, tag, source, bonus, byTag: true);
    }
    public int? GetTagLimit(Entity host, string tag) => runtime.TagLimit(host, tag);
    public int GetTagCount(Entity host, string tag) => runtime.TagCount(host, tag);
    public bool RemoveInstance(Entity host, string id) => runtime.RemoveInstance(host, id);
    public EffectStatus[] GetRetainedEffects(Entity host) => runtime.List(host, true);

    /// Set an absolute, source-specific bonus. Zero withdraws this provider's bonus.
    public bool SetStackLimitModifier(Entity host, string code, string source, int bonus)
    {
        EnsureOnline(host);
        return runtime.SetModifier(host, code, source, bonus);
    }
    public int? GetStackLimit(Entity host, string code) => runtime.Limit(host, code);
    public int GetStackCount(Entity host, string code) => runtime.Count(host, code);

    public bool SetEnabled(Entity host, string source, bool enabled) => runtime.Enable(host, source, enabled);
    public bool Remove(Entity host, string source) => runtime.Remove(host, source);
    public EffectStatus[] GetActiveEffects(Entity host) => runtime.List(host, false);
    public EffectStatus? GetEffect(Entity host, string id) => runtime.List(host, true).FirstOrDefault(e => e.Id == id);
    public bool HasEffect(Entity host, string code) => GetActiveEffects(host).Any(e => e.Code == code);
    public EffectStatus[] GetEffectsByTag(Entity host, string tag) =>
        GetActiveEffects(host).Where(e => e.Tags.Contains(tag)).ToArray();

    private void Commands()
    {
        server.Permissions.RegisterPrivilege(AdminPrivilege, "Manage Aura effects and diagnostics");
        var commands = server.ChatCommands;
        var root = commands.Create("aura").WithDescription("Inspect and manage Aura effects")
            .RequiresPrivilege(Privilege.chat);
        root.BeginSubCommand("uninstall").WithDescription("Invalidate all Aura effects and block new applications")
            .RequiresPrivilege(Privilege.controlserver)
            .WithArgs(commands.Parsers.OptionalWord("confirmation")).HandleWith(args =>
            {
                if (!initialized) return TextCommandResult.Error("Wait until the world is loaded.");
                if ((string?)args[0] != "confirm")
                    return TextCommandResult.Success("Aura is " + (runtime.Disabled ? "disabled" : "enabled") +
                        ". Back up the world. /aura uninstall confirm permanently clears all Aura effects, including offline ones.");
                int count = runtime.Uninstall(server.World.LoadedEntities.Values.Concat(online));
                foreach (var gear in equipment.Values) gear.Invalidate();
                foreach (var player in online) QueueHud(player);
                SaveMode();
                string message = $"Aura disabled. Cleared {count} loaded hosts and invalidated unloaded records. Save and stop the server before removing Aura.";
                server.Logger.Notification("[Aura] " + message);
                return TextCommandResult.Success(message);
            }).EndSubCommand();
        root.BeginSubCommand("resume").WithDescription("Allow new effects after uninstall cleanup")
            .RequiresPrivilege(Privilege.controlserver).HandleWith(_ =>
            {
                if (!initialized || !runtime.Resume()) return TextCommandResult.Error("Aura is not ready.");
                SaveMode();
                return TextCommandResult.Success("Aura enabled. Cleared effects stay removed. Providers may issue new grants.");
            }).EndSubCommand();
        foreach (var (name, usage) in CommandUsage)
        {
            root.BeginSubCommand(name).WithDescription("/aura " + name + " " + usage)
                .WithArgs(commands.Parsers.OptionalAll("arguments"))
                .HandleWith(args => RunCommand(args.Caller, name, (string?)args[0] ?? ""))
                .EndSubCommand();
        }
    }

    public override void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var gear in equipment.Values) gear.Dispose();
        equipment.Clear();
        propertyClient?.Dispose();
        itemHooks?.Dispose();
        vision?.Dispose();
        vision = null;
        hud?.Dispose();
        hud = null;
        pendingHud.Clear();
        if (server == null) return;
        var events = server.Event;
        if (callback is long id) events.UnregisterCallback(id);
        if (tickListener is long tick) events.UnregisterGameTickListener(tick);
        events.UnregisterEventBusListener(OnServerSettings);
        events.SaveGameLoaded -= StartClock;
        events.SaveGameCreated -= StartClock;
        events.GameWorldSave -= Checkpoint;
        events.OnEntityLoaded -= Load;
        events.OnEntitySpawn -= Load;
        events.OnEntityDespawn -= Despawn;
        events.PlayerReady -= Ready;
        events.PlayerNowPlaying -= Ready;
        events.PlayerDisconnect -= Disconnect;
        events.PlayerDeath -= PlayerDied;
        events.PlayerRespawn -= PlayerRespawned;
        runtime.Clear();
        debugTargets.Clear();
        online.Clear();
        Changed = null;
    }
}
