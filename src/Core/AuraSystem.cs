using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

namespace Aura;

public sealed partial class AuraSystem : ModSystem
{
    private PropertyClient? propertyClient;
    private PlayerVisibilityClient? visibilityClient;
    private readonly Catalog catalog = new();
    private readonly HashSet<EntityPlayer> online = new();
    private ICoreServerAPI server = null!;
    private Effects runtime = null!;
    private GameHooks? gameHooks;
    private bool initialized, disposed;

    public event Action<EffectChange>? Changed;
    public void RegisterEffectType<T>(string code) where T : IAuraOperation, new() => catalog.Register<T>(code);

    public override void StartPre(ICoreAPI api)
    {
        catalog.RegisterBuiltins();
        api.RegisterBlockEntityBehaviorClass("AuraEmitter", typeof(AuraEmitterBehavior));
        api.RegisterBlockEntityBehaviorClass("AuraStorage", typeof(AuraStorageBehavior));
    }

    public override void AssetsLoaded(ICoreAPI api)
    {
        catalog.Presentations.Closed = true;
        if (api.Side != EnumAppSide.Server) return;
        catalog.CloseRegistration();
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        server = api;
        StartHudServer(api);
        runtime = new(catalog, Now, GetCalendar, LogError, Publish, Arm);
        runtime.PlayPeriodic=(host,plan)=>SendPresentation(host,plan,true);
        areas = new(runtime,Now,Arm,FindRoom,FindCreatures,LogError);
        try { gameHooks = new(runtime, Now, new(message => api.Logger.Error(message))); }
        catch (Exception ex)
        {
            // Only unsafe rollback or shared initialization errors reach this point.
            startupPatchFailure = $"Server patch rollback failed ({ex.GetType().Name})";
            throw;
        }
        var events = api.Event;
        ReadServerSettings();
        events.RegisterEventBusListener(OnServerSettings, filterByEventName: "imm.aura");
        events.SaveGameLoaded += StartClock;
        events.SaveGameCreated += StartClock;
        events.GameWorldSave += Checkpoint;
        events.OnEntityLoaded += Load;
        events.OnEntitySpawn += Spawn;
        events.OnEntityDespawn += Despawn;
        events.AfterActiveSlotChanged += SelectionChanged;
        events.PlayerReady += Ready;
        events.PlayerDisconnect += Disconnect;
        events.PlayerDeath += PlayerDied;
        events.PlayerRespawn += PlayerRespawned;
        events.OnEntityDeath += AreaDeath;
        events.ChunkDirty += AreaDirty;
        events.ChunkColumnLoaded += AreaLoaded;
        events.ChunkColumnUnloaded += AreaUnloaded;
        Commands();
    }

    private void Spawn(Entity entity)
    {
        Load(entity);
        // OnEntityLoaded also runs for new entities. Apply the launch bonus only here.
        if (entity is IProjectile projectile) runtime.ApplyArrowBreakage(projectile);
    }

    private void Load(Entity entity)
    {
        watchedDiagnostics?.Track(entity);
        runtime.ClearStaleProperties(entity);
        if (entity is EntityPlayer player) HidePlayerShape.Publish(player, HiddenParts.None, null);
        if (entity.WatchedAttributes.HasAttribute(ActiveLayer.Key)) ActiveLayer.Publish(entity, []);
        if (entity.Attributes.HasAttribute("aura") && (entity is not EntityPlayer || runtime.Disabled))
            runtime.Restore(entity, false);
    }

    private void EnsureOnline(Entity host)
    {
        if (host is EntityPlayer player && online.Add(player))
        {
            watchedDiagnostics?.Track(player);
            runtime.Restore(player, true);
            TrackGear(player);
        }
    }
    private void PlayerDied(IServerPlayer player, DamageSource cause)
    {
        if (player.Entity is {} entity)
        {
            runtime.CombatDeath(entity,cause);
            if (equipment.TryGetValue(entity, out var gear)) gear.Suspend(true);
            areas?.Exit(entity);
            runtime.DispelOnDeath(entity);
        }
    }

    private void PlayerRespawned(IServerPlayer player)
    {
        if (player.Entity is {} entity)
        {
            runtime.ResumeAfterDeath(entity);
            TrackGear(entity);
            areas?.Join(entity);
            if (equipment.TryGetValue(entity, out var gear)) gear.Suspend(false);
        }
    }

    private void Disconnect(IServerPlayer player)
    {
        if (player.Entity != null) Unload(player.Entity);
    }
    private void Despawn(Entity entity, EntityDespawnData reason) => Unload(entity);
    private void Unload(Entity host)
    {
        catalog.Combat.Forget(host);
        catalog.Kills.Forget(host);
        watchedDiagnostics?.Untrack(host);
        areas?.Exit(host);
        if (host is EntityPlayer player && online.Remove(player))
        {
            pendingHud.Remove(player);
            sentSpawnGroups.Remove(player);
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
            if (change.Reason != "instant" && (change.Reason is not ("attempted" or "triggered") ||
                change.Status.RemainingCharges != null || change.Status.CooldownRemainingMs > 0)) QueueHud(player);
        }
        if (debugTargets.Contains(change.Host))
            server.Logger.Notification("[Aura] Entity {0} {1} {2} ({3}) source {4}, remaining {5} ms, magnitude {6}, rate {7}",
                change.Host.EntityId, change.Reason, change.Status.Code, change.Status.Id, change.Status.Source,
                change.Status.RemainingMs, change.Status.MagnitudeFactor, change.Status.DurationRate);
        if ((change.Reason == "triggered" ? change.Status.Spec.TriggerVisuals : change.Status.Spec.Visuals) is {} visuals)
        {
            try { SendCast(change, visuals); }
            catch (Exception ex) { LogError(ex); }
        }
        if (Changed == null) return;
        foreach (Action<EffectChange> listener in Changed.GetInvocationList())
        {
            try { listener(change); }
            catch (Exception ex) { LogError(ex); }
        }
    }

    public override void Dispose()
    {
        if (disposed) return;
        disposed = true;
        catalog.Combat.Clear();
        catalog.Kills.Clear();
        watchedDiagnostics?.Dispose();
        watchedDiagnostics = null;
        foreach (var gear in equipment.Values) gear.Dispose();
        equipment.Clear();
        propertyClient?.Dispose();
        visibilityClient?.Dispose();
        gameHooks?.Dispose();
        vision?.Dispose();
        vision = null;
        hud?.Dispose();
        hud = null;
        pendingHud.Clear();
        sentSpawnGroups.Clear();
        spawnGroups = null;
        pendingBlocks.Clear();
        blockModels.Clear();
        if (server == null) return;
        var events = server.Event;
        if (callback is long id) events.UnregisterCallback(id);
        if (tickListener is long tick) events.UnregisterGameTickListener(tick);
        events.UnregisterEventBusListener(OnServerSettings);
        events.SaveGameLoaded -= StartClock;
        events.SaveGameCreated -= StartClock;
        events.GameWorldSave -= Checkpoint;
        events.OnEntityLoaded -= Load;
        events.OnEntitySpawn -= Spawn;
        events.OnEntityDespawn -= Despawn;
        events.AfterActiveSlotChanged -= SelectionChanged;
        events.PlayerReady -= Ready;
        events.PlayerNowPlaying -= Ready;
        events.PlayerDisconnect -= Disconnect;
        events.PlayerDeath -= PlayerDied;
        events.PlayerRespawn -= PlayerRespawned;
        events.OnEntityDeath -= AreaDeath;
        events.ChunkDirty -= AreaDirty;
        events.ChunkColumnLoaded -= AreaLoaded;
        events.ChunkColumnUnloaded -= AreaUnloaded;
        areas?.Enable(false);
        areas = null;
        runtime.Clear();
        debugTargets.Clear();
        online.Clear();
        Changed = null;
    }
}
