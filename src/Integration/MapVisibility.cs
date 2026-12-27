using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Aura;

// The vanilla player layer uses the same tracker for drawing and hit testing,
// even when the observer has no local copy of the other player's entity.
internal static class MapVisibility
{
    private static Action<SystemRemotePlayerTracking,IServerPlayer>? send;

    internal static void Patch(Harmony harmony)
    {
        var type=typeof(SystemRemotePlayerTracking);
        var target=AccessTools.DeclaredMethod(type,"sendPlayerPacket",[typeof(IServerPlayer)])
            ?? throw new MissingMethodException(type.FullName,"sendPlayerPacket");
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(MapVisibility),nameof(BeforeSend)));
        send=target.CreateDelegate<Action<SystemRemotePlayerTracking,IServerPlayer>>();
    }

    private static bool BeforeSend(IServerPlayer __0, INetworkChannel ___channel)
    {
        var entity=__0.Entity;
        if ((HidePlayerShape.Read(entity.WatchedAttributes.GetTreeAttribute(HidePlayerShape.Key)) & HiddenParts.Map)==0)
            return true;

        // Match vanilla's spectator behavior. Keep the owner's position private
        // and evict any previous marker from all other clients, including group members.
        var channel=(IServerNetworkChannel)___channel;
        var pos=entity.Pos;
        channel.SendPacket(new PacketPlayerPosition
            { PlayerUid=__0.PlayerUID, PosX=pos.X, PosZ=pos.Z, Yaw=pos.Yaw },__0);
        channel.BroadcastPacket(new PacketPlayerPosition { PlayerUid=__0.PlayerUID, Despawn=true },__0);
        return false;
    }

    // Vanilla updates one player per turn. Refresh immediately on a mask transition
    // so a short effect also works on a busy server. Revealing uses vanilla policy.
    internal static void Refresh(EntityPlayer entity)
    {
        if (send==null || GameHooks.Patches.Failed("mapvisibility") || entity.Api is not ICoreServerAPI api ||
            !api.World.Config.GetBool("allowMap") ||
            entity.Player is not IServerPlayer { ConnectionState:EnumClientState.Playing } player ||
            player.Entity!=entity || api.ModLoader.GetModSystem<SystemRemotePlayerTracking>() is not {} tracker) return;
        send(tracker,player);
    }
}
