using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static class MemoryLeakTests
{
    private sealed class Host : Entity
    {
        internal Gauge? Meter;
        public override EntityBehavior? GetBehavior(string name) => name=="bench" ? Meter : null;
    }
    private sealed class Gauge(Entity entity) : EntityBehavior(entity)
    {
        public override string PropertyName() => "bench";
        public double Level => 0.5;
    }
    private static readonly global::System.Func<Effects,Entity,string,Effect?> Find =
        AccessTools.Method(typeof(Effects),"Find").CreateDelegate<global::System.Func<Effects,Entity,string,Effect?>>();

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Cycle(Effects runtime, AreaTracker tracker, Definition linked, Definition defense,
        JObject block, Catalog registry, List<(string,WeakReference)> refs)
    {
        void Watch(object target) => refs.Add((target.GetType().Name,new(target)));
        var host=new Host();
        host.Meter=new(host);
        Watch(host);
        int listeners=host.WatchedAttributes.OnModified.Count;
        var item=new ItemStack(new Item { Code=new("test:amulet") });
        var storage=new EffectStorage(runtime,item.Attributes,new("item","test:amulet"),()=>{},_=>{},null,item);
        storage.Add("gift",linked.Spec);
        if (!storage.Link("gift",host,"one") || !runtime.Apply(host,defense,"two",1,true)) throw new Exception("Leak setup");
        Watch(item);
        Watch(Find(runtime,host,"one")!);
        Watch(Find(runtime,host,"two")!);
        if (host.WatchedAttributes.OnModified.Count<=listeners || runtime.Schedule.Count==0)
            throw new Exception("No live subscriptions");
        storage.Remove("gift");
        runtime.Detach(host);
        if (host.WatchedAttributes.OnModified.Count!=listeners) throw new Exception("Orphaned watched listener");
        var player=new EntityPlayer();
        // Keep the runtime alive while verifying the worn stack index and inventory handler.
        storage.Add("worn",EffectSpec.Parse("""
            {code:'test:charm',duration:{type:'time',unit:'hours',value:1},wearerEffects:[
              {code:'test:bonus',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}]}
            """));
        var slot=new SimulatedArmorSlot{Itemstack=item};
        Action<int>? modified=null;
        var inventory=GameProxy.Make<IInventory>((name,args)=>{
            switch(name)
            {
                case "get_Count":return 1;
                case "get_Item":return slot;
                case "add_SlotModified":modified+=(Action<int>)args![0]!;break;
                case "remove_SlotModified":modified-=(Action<int>)args![0]!;break;
            }
            return null;
        });
        using(var gear=new GearTimers(inventory,runtime,player))
        {
            Watch(gear);
            if(modified==null || runtime.List(player,false).Length!=1 || runtime.Schedule.Count==0)
                throw new Exception("Equipment lifecycle setup");
        }
        if(modified!=null || runtime.List(player,true).Length!=0 || runtime.Schedule.Count!=0)
            throw new Exception("Orphaned equipment handler, link or wakeup");
        player.Pos.SetPos(31,11,8);
        var area=AreaEmitter.Parse(block,new BlockPos(31,10,8,0),"test:block",256,registry);
        tracker.Join(player);
        tracker.Add(area);
        if (area.Members.Count!=1) throw new Exception("Area membership setup");
        Watch(player); Watch(area);
        tracker.Exit(player);
        tracker.Remove(area);
        runtime.Detach(player);
        if (area.Members.Count!=0 || runtime.Positions.Count!=0 || runtime.Schedule.Count!=0 ||
            runtime.Schedule.DistinctTimes!=0) throw new Exception("Area or timer cleanup");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Session()
    {
        using var sim=new SimulatedServer();
        var hooks=new ItemHooks(sim.Runtime,()=>sim.Time);
        AccessTools.FieldRefAccess<AuraSystem,ItemHooks>("itemHooks")(sim.System)=hooks;
        var spec=EffectSpec.Parse("""
            {code:'test:mass',tags:['buff'],duration:{type:'time',unit:'seconds',value:1},stacking:{sameEffect:99},
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.01}]}
            """);
        var def=sim.Registry.Compile(spec);
        for(int i=0;i<100;i++)
            if (!sim.Runtime.Apply(sim.Player,def,"mass",1,false)) throw new Exception("HUD setup");
        if (sim.Tasks.Count!=1 || sim.Runtime.Schedule.Count!=100) throw new Exception("HUD not coalesced");
        sim.Flush(); sim.Reset();
        sim.Runtime.Schedule.Dispatch(sim.Time=1000);
        sim.Flush();
        if (sim.HudCalls!=1 || sim.Deliveries!=1 || sim.Runtime.List(sim.Player,true).Length!=0)
            throw new Exception("Mass expiration must send one clearing snapshot");
        sim.Runtime.Apply(sim.Player,def,"disconnect",1,false);
        sim.Disconnect();
        sim.Flush();
        if (sim.Calls!=1 || sim.Runtime.Schedule.Count!=0 ||
            AccessTools.FieldRefAccess<AuraSystem,HashSet<EntityPlayer>>("pendingHud")(sim.System).Count!=0)
            throw new Exception("Pending HUD or timer survived disconnect");
        return new(sim.System);
    }

    internal static void Run(Action<bool,string> check)
    {
        var registry=new Catalog();
        registry.RegisterBuiltins();
        Action? signal=null;
        int subscribed=0, released=0;
        registry.RegisterNumericNotifications("bench:Level",(_,dirty)=>{
            signal+=dirty; subscribed++;
            return ()=>{signal-=dirty; released++;};
        });
        var runtime=new Effects(registry,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var tracker=new AreaTracker(runtime,()=>0,()=>{},_=>null,_=>[],e=>throw e);
        var linked=registry.Compile(EffectSpec.Parse("""
            {code:'test:linked',tags:['ward'],duration:{type:'permanent'},operations:[
              {type:'aura:modifyStat',stat:'walkspeed',value:0.1,scaling:{source:'external',key:'bench:Level'}},
              {type:'aura:modifyStat',stat:'miningSpeedMul',value:0.1,scaling:{source:'watchedAttribute',key:'meter'}}]}
            """));
        var defense=registry.Compile(EffectSpec.Parse("""
            {code:'test:defense',duration:{type:'permanent'},operations:[{type:'aura:effectResistance',tags:['ward'],magnitude:0.5}]}
            """));
        var block=(JObject)JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"areas","cuboid.json")))["entityBehaviors"]![0]!["properties"]!;
        var refs=new List<(string Kind,WeakReference Ref)>();
        for(int i=0;i<120;i++) Cycle(runtime,tracker,linked,defense,block,registry,refs);
        check(signal==null && subscribed>=120 && released==subscribed,$"120 listener, membership and deadline teardown cycles ({subscribed} subscriptions, {released} releases)");
        for(int i=0;i<3;i++) refs.Add(("server session",Session()));
        check(!Harmony.GetAllPatchedMethods().Any(m=>Harmony.GetPatchInfo(m)?.Owners.Any(id=>id.StartsWith("aura."))==true),
            "repeated server disposal removes Harmony owners and pending HUD work");
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        string[] survivors=refs.Where(p=>p.Ref.IsAlive).GroupBy(p=>p.Kind).Select(g=>$"{g.Key} x {g.Count()}").ToArray();
        check(survivors.Length==0,survivors.Length==0 ? $"all {refs.Count} released objects collected across cycles and sessions" : "Retained "+string.Join(", ",survivors));
        GC.KeepAlive(tracker);
        GC.KeepAlive(runtime);
    }
}
