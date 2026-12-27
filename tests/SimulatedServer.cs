using Aura;
using HarmonyLib;
using ProtoBuf;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Server;

// Only engine interfaces are substituted. The queue, snapshot creation, cast grouping and
// lifecycle callbacks run through the same AuraSystem methods as a real server.
public class GameProxy : DispatchProxy
{
    private global::System.Func<string,object?[]?,object?> handler = null!;
    internal static T Make<T>(global::System.Func<string,object?[]?,object?> handler) where T:class
    {
        var proxy = Create<T,GameProxy>();
        ((GameProxy)(object)proxy).handler=handler;
        return proxy;
    }
    protected override object? Invoke(MethodInfo? method,object?[]? args) => handler(method!.Name,args);
}

internal sealed class SimulatedServer : IDisposable
{
    internal readonly AuraSystem System = new();
    internal readonly Effects Runtime;
    internal readonly Catalog Registry;
    internal readonly EntityPlayer Player;
    internal long Time;
    internal int Calls, Deliveries, HudCalls, CastCalls;
    internal long Bytes;
    internal readonly Queue<Action> Tasks = new();
    private readonly Action<Entity> unload;
    private readonly MemoryStream buffer = new();
    internal SimulatedServer(int observers=0, EntityPlayer? player=null)
    {
        Player = player ?? new();
        Registry = AccessTools.FieldRefAccess<AuraSystem,Catalog>("catalog")(System);
        Registry.RegisterBuiltins();
        var publish=AccessTools.Method(typeof(AuraSystem),"Publish").CreateDelegate<Action<EffectChange>>(System);
        unload=AccessTools.Method(typeof(AuraSystem),"Unload").CreateDelegate<Action<Entity>>(System);
        Runtime=new(Registry,()=>Time,()=>new(30,24,30,360),e=>throw e,publish,()=>{});
        var events=GameProxy.Make<IServerEventAPI>((name,args)=>{
            if (name=="EnqueueMainThreadTask") Tasks.Enqueue((Action)args![0]!);
            return null;
        });
        static IServerPlayer Recipient(EntityPlayer p) => SimulatedPlayer.Create(p);
        var self=Recipient(Player);
        var others=Enumerable.Range(0,observers).Select(_=>Recipient(new EntityPlayer())).ToArray();
        var world=GameProxy.Make<IServerWorldAccessor>((name,_)=>name switch {
            "get_Side"=>EnumAppSide.Server, "PlayerByUid"=>self, "GetPlayersAround"=>others, _=>null });
        Player.World=world;
        var server=GameProxy.Make<ICoreServerAPI>((name,_)=>name switch {
            "get_Event"=>events, "get_World"=>world, _=>null });
        var channel=GameProxy.Make<IServerNetworkChannel>((name,args)=>{
            if (name!="SendPacket") throw new Exception(name);
            buffer.SetLength(0);
            switch (args![0])
            {
                case HudSnapshot hud: Serializer.Serialize(buffer,hud); HudCalls++; break;
                case CastPacket cast: Serializer.Serialize(buffer,cast); CastCalls++; break;
                default: throw new Exception("Unexpected packet");
            }
            int count=((IServerPlayer[])args[1]!).Length;
            Calls++; Deliveries+=count; Bytes+=buffer.Length*count;
            return null;
        });
        AccessTools.FieldRefAccess<AuraSystem,ICoreServerAPI>("server")(System)=server;
        AccessTools.FieldRefAccess<AuraSystem,IServerNetworkChannel>("hudChannel")(System)=channel;
        AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(System)=Runtime;
        AccessTools.FieldRefAccess<AuraSystem,HashSet<EntityPlayer>>("online")(System).Add(Player);
    }

    internal void Flush() { while (Tasks.TryDequeue(out var task)) task(); }
    internal void Reset() { Calls=Deliveries=HudCalls=CastCalls=0; Bytes=0; }
    internal void Disconnect() => unload(Player);
    public void Dispose() { System.Dispose(); Flush(); buffer.Dispose(); }
}

internal sealed class SimulatedArmorSlot() : ItemSlotCharacter(EnumCharacterDressType.ArmorBody,null!)
{
    public override void MarkDirty() { }
}
