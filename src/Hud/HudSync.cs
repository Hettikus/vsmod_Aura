using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Aura;

public sealed partial class AuraSystem
{
    private const string Channel = "aura-status";
    private IServerNetworkChannel? hudChannel;
    private readonly HashSet<EntityPlayer> pendingHud = new();
    private readonly HashSet<EntityPlayer> sentSpawnGroups = new();
    private Dictionary<string,string>? spawnGroups;
    private StatusHud? hud;
    private VisionRenderer? vision;

    private void StartHudServer(ICoreServerAPI api)
    {
        hudChannel = api.Network.RegisterChannel(Channel).RegisterMessageType<HudSnapshot>().RegisterMessageType<CastPacket>();
        api.Event.PlayerNowPlaying += Ready;
    }

    private void Ready(IServerPlayer player)
    {
        EnsureOnline(player.Entity);
        TrackGear(player.Entity);
        areas?.Join(player.Entity);
        QueueHud(player.Entity);
    }

    // One private, complete snapshot per changed player after the current transaction.
    // Replacements and cascades of stack changes cannot expose intermediate states.
    private void QueueHud(EntityPlayer player)
    {
        if (disposed || !online.Contains(player) || !pendingHud.Add(player)) return;
        server.Event.EnqueueMainThreadTask(() =>
        {
            if (!pendingHud.Remove(player) || disposed || !online.Contains(player) ||
                server.World.PlayerByUid(player.PlayerUID) is not IServerPlayer recipient ||
                recipient.Entity != player) return;
            var snapshot = runtime.ClientSnapshot(player);
            snapshot.NearbyRange = nearbyRange;
            if (snapshot.NeedsSpawnGroups && !sentSpawnGroups.Contains(player))
                snapshot.SpawnGroups = spawnGroups ??= EntityFilter.GroupTable(server.World.EntityTypes);
            hudChannel!.SendPacket(snapshot, recipient);
            if (snapshot.SpawnGroups!=null) sentSpawnGroups.Add(player);
        }, "aura-send-status");
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        propertyClient = new PropertyClient(api);
        hud = new StatusHud(api,catalog.Presentations);
        long offset = 0;
        gameHooks = new(null, () => offset + (hud?.Elapsed ?? 0), new(message => api.Logger.Error(message))) { Hud = hud, TooltipSettings = () => hud?.Config };
        visibilityClient = new PlayerVisibilityClient(api);
        vision = new VisionRenderer(api);
        api.Network.RegisterChannel(Channel).RegisterMessageType<HudSnapshot>().RegisterMessageType<CastPacket>()
            .SetMessageHandler<CastPacket>(packet => api.Event.EnqueueMainThreadTask(() => hud?.Receive(packet), "aura-cast"))
            .SetMessageHandler<HudSnapshot>(packet =>
                api.Event.EnqueueMainThreadTask(() => {
                    if (disposed || hud == null || gameHooks == null) return;
                    offset = packet.WorldMs - hud.Elapsed;
                    gameHooks.ClientGeneration = packet.Generation;
                    vision?.Receive(packet);
                    hud.Receive(packet);
                }, "aura-receive-status"));
    }
}
