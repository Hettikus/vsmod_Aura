using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Aura;

public sealed partial class AuraSystem
{
    private const string Channel = "aura-status";
    private IServerNetworkChannel? hudChannel;
    private readonly HashSet<EntityPlayer> pendingHud = new();
    private StatusHud? hud;
    private VisionRenderer? vision;

    private void StartHudServer(ICoreServerAPI api)
    {
        hudChannel = api.Network.RegisterChannel(Channel).RegisterMessageType<HudSnapshot>();
        api.Event.PlayerNowPlaying += Ready;
    }

    private void Ready(IServerPlayer player)
    {
        EnsureOnline(player.Entity);
        TrackGear(player.Entity);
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
            hudChannel!.SendPacket(runtime.ClientSnapshot(player), recipient);
        }, "aura-send-status");
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        propertyClient = new PropertyClient(api);
        hud = new StatusHud(api);
        long offset = 0;
        itemHooks = new(null, () => offset + (hud?.Elapsed ?? 0)) { TooltipSettings = () => hud?.Config };
        vision = new VisionRenderer(api);
        api.Network.RegisterChannel(Channel).RegisterMessageType<HudSnapshot>()
            .SetMessageHandler<HudSnapshot>(packet =>
                api.Event.EnqueueMainThreadTask(() => {
                    if (disposed || hud == null || itemHooks == null) return;
                    offset = packet.WorldMs - hud.Elapsed;
                    itemHooks.ClientGeneration = packet.Generation;
                    vision?.Receive(packet);
                    hud.Receive(packet);
                }, "aura-receive-status"));
    }
}
