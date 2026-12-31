using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

internal static class AreaTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        long now = 0;
        int rearms = 0;
        Action<EffectChange> observe = _ => {};
        var runtime = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,c=>observe(c),()=>rearms++);
        var player = new EntityPlayer();
        var animal = new EntityAgent();
        var item = new TestHost();
        int reads=0, scans=0;
        Room room = new() { Location=new Cuboidi(31,11,8,33,11,8), PosInRoom=[5], ExitCount=1 };
        var tracker = new AreaTracker(runtime,()=>now,()=>{},a=>{reads++;return room;},
            a=>{scans++;return new Entity[]{player,animal,item};},e=>throw e);
        JObject Data(string name) => (JObject)JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "areas",name+".json")))["entityBehaviors"]![0]!["properties"]!;
        AreaEmitter Load(string name,int x=31) => AreaEmitter.Parse(Data(name),new BlockPos(x,10,8,0),"test:block",256,catalog);
        void Tick(int ms) => runtime.Schedule.Dispatch(now+=ms);
        bool Bonus(Entity host,double bonus=0.1) => Math.Abs(host.Stats.GetBlended("walkspeed")-1-bonus)<0.00001;
        player.Pos.SetPos(35.9,12.9,8);
        animal.Pos.SetPos(31,255,8);
        tracker.Join(player);
        check(runtime.Schedule.Count==0,"no position polling without player emitters");
        var cube=Load("cuboid");
        tracker.Add(cube);
        check(Bonus(player) && runtime.List(player,true).Single().Origin?.HostType=="block" &&
            player.Attributes.GetTreeAttribute("aura")?.GetTreeAttribute("instances")==null,"stationary player at cuboid edge gets transient grant");
        player.Pos.X=36; Tick(250);
        check(Bonus(player,0),"leave cuboid within same chunk");
        player.Pos.X=31; Tick(250);
        var second=Load("cuboid",32);
        tracker.Add(second);
        check(Bonus(player) && runtime.List(player,true).Length==2,"overlapping emitters respect ordinary stacking");
        tracker.Remove(second);
        check(Bonus(player) && runtime.List(player,true).Length==1,"one source unloaded preserves other");
        player.Pos.Dimension=1; Tick(250);
        check(Bonus(player,0),"area excludes other dimensions");
        player.Pos.Dimension=0; Tick(250);
        check(Bonus(player),"reenter on dimension switch");
        player.Pos.X=200; Tick(250);
        check(Bonus(player,0) && scans==0,"teleport to empty chunk and no creature queries");
        player.Pos.SetPos(31,11,8);
        var placed = Load("cuboid",33);
        tracker.Add(placed);
        check(Bonus(player),"new emitter sees current feet between movement samples");
        player.Pos.X=200; Tick(250);
        check(Bonus(player,0),"return to previous block before next sample still revokes grant");
        tracker.Remove(placed);
        player.Pos.SetPos(31,11,8);
        tracker.Remove(cube);
        var dynamicData=Data("cuboid");
        dynamicData["targets"]=new JArray("players","creatures");
        dynamicData["conditions"]=JArray.Parse("[{source:'watchedAttribute',key:'test.mark',equals:true}]");
        var marked=AreaEmitter.Parse(dynamicData,new BlockPos(31,10,8,0),"test:block",256,catalog);
        animal.Pos.SetPos(31,11,8);
        tracker.Add(marked);
        check(marked.Members.Count==0,"missing mark grants nothing");
        player.WatchedAttributes.GetOrAddTreeAttribute("test").SetBool("mark",true);
        animal.WatchedAttributes.GetOrAddTreeAttribute("test").SetBool("mark",true);
        Tick(250);
        check(Bonus(player) && !Bonus(animal),"stationary player enters on next position sample");
        Tick(750);
        check(Bonus(animal) && runtime.List(player,true).Length==1,"creature enters on next creature scan without duplicate grants");
        player.WatchedAttributes.GetOrAddTreeAttribute("test").SetBool("mark",false);
        animal.WatchedAttributes.RemoveAttribute("test");
        Tick(250);
        check(!Bonus(player) && Bonus(animal),"stationary player loses the grant when eligibility changes");
        Tick(750);
        check(marked.Members.Count==0 && !Bonus(animal),"creature loses grant when watched parent disappears");
        player.Pos.X=200; Tick(250);
        player.WatchedAttributes.GetOrAddTreeAttribute("test").SetBool("mark",true);
        Tick(250);
        check(!Bonus(player),"attribute change outside the area does not grant");
        player.Pos.X=31; Tick(250);
        check(Bonus(player),"reentering an area tests the latest value");
        tracker.Remove(marked);
        check(!Bonus(player) && runtime.Positions.Count==0,"dynamic area removal releases player tracking");
        animal.Pos.SetPos(31,255,8);
        var column=Load("column");
        tracker.Add(column);
        Tick(1000);
        check(Bonus(animal) && !runtime.List(player,true).Any() && !runtime.List(item,true).Any()
            && runtime.Positions.Count==0,"full height column only affects creatures");
        animal.Pos.X=100; Tick(1000);
        check(Bonus(animal,0),"creature leaves previous area");
        animal.Pos.SetPos(31,11,8);
        Tick(1000);
        tracker.Exit(animal);
        check(Bonus(animal,0),"creature despawn releases membership");
        tracker.Remove(column);
        var filtered=Data("column");
        filtered["targets"]=new JArray("players","creatures");
        filtered["spawnGroups"]=new JArray("unknown");
        filtered["codes"]=new JArray("test:hare-*");
        filtered["excludedCodes"]=new JArray("*:hare-baby");
        filtered["maxGeneration"]=0;
        var ward=AreaEmitter.Parse(filtered,new BlockPos(31,10,8,0),"test:block",256,catalog);
        animal.Code=new("test:hare-baby");
        tracker.Add(ward);
        Tick(1000);
        check(!ward.Members.Any(),"an emitter filters players and creatures and exclusions win");
        animal.Code=new("test:hare-adult");
        Tick(1000);
        check(Bonus(animal) && ward.Members.SetEquals([animal]),"eligible wild creature gains an area grant");
        animal.WatchedAttributes.SetInt("generation",1);
        Tick(1000);
        check(Bonus(animal,0) && ward.Members.Count==0,"creature losing eligibility exits on the regular area scan");
        tracker.Remove(ward);
        var house=Load("room");
        MissingSystems(check,house);
        tracker.Add(house);
        tracker.Invalidate(1,0); tracker.Invalidate(0,0);
        Tick(500);
        check(reads==1 && Bonus(player) && tracker.WatchesRoom(1,0) && !tracker.WatchesRoom(3,3),
            "open room included with batched cross-chunk invalidation");
        player.Pos.X=32; Tick(500);
        check(Bonus(player,0) && Bonus(animal),"room mask excludes gap and grants to creature");
        room.PosInRoom=[7]; tracker.Invalidate(0,0); Tick(500);
        check(Bonus(player),"stationary player gains rebuilt room");
        room.AnyChunkUnloaded=1; tracker.Invalidate(1,0); Tick(500);
        check(Bonus(player,0) && Bonus(animal,0),"incomplete room revokes stationary recipients");
        room.AnyChunkUnloaded=0; tracker.Invalidate(1,0); Tick(500);
        check(Bonus(player),"reload reconstructs membership");
        tracker.Exit(player);
        check(Bonus(player,0),"player logout releases source");
        tracker.Join(player);
        check(Bonus(player),"rejoin grants already registered area");
        tracker.Enable(false);
        check(Bonus(player,0) && runtime.Schedule.Count==0,"disabled tracking cancels all area work");
        tracker.Enable(true); Tick(500);
        check(Bonus(player),"restart rebuilds rooms");
        var strict=Load("room");
        strict.EnclosedOnly=true;
        tracker.Add(strict); tracker.Remove(house); Tick(500);
        check(Bonus(player,0),"replacement ignores stale unload and honors enclosed-only flag");
        room.ExitCount=0; tracker.Invalidate(1,0); Tick(500);
        check(Bonus(player),"closed room restored after rebuild");
        tracker.Remove(strict);
        check(Bonus(player,0) && Bonus(animal,0) && runtime.Schedule.Count==0 && !tracker.WatchesRoom(1,0),
            "final unload clears grants, index and schedules");
        // Equal block codes at adjacent positions must retain distinct grant ownership.
        var data = Data("cuboid");
        var specs = (JArray)data["effects"]!;
        for (int i=1;i<5;i++)
        {
            var copy = (JObject)specs[0]!.DeepClone();
            copy["code"] = $"test:bonus{i}";
            copy["operations"]![0]!["stat"] = $"teststat{i}";
            specs.Add(copy);
        }
        AreaEmitter Multi(int x) => AreaEmitter.Parse(data,new BlockPos(x,10,8,0),"test:block",256,catalog);
        var left = Multi(31);
        var right = Multi(32);
        var unrelated = catalog.Compile(EffectSpec.Parse("""
            {code:'test:outside',duration:{type:'permanent'},
             operations:[{type:'aura:modifyStat',stat:'outside',value:0.25}]}
            """));
        check(runtime.Apply(player,unrelated,"outside",1,true,left.Origin),"unrelated persistent grant shares origin");
        player.Pos.SetPos(31,11,8);
        tracker.Add(left);
        tracker.Add(right);
        check(runtime.Inspect(player).Length==11 && runtime.List(player,false).Length==6 &&
            left.Origin==right.Origin && !ReferenceEquals(left.Origin,right.Origin),
            "overlapping five-grant emitters keep active and suppressed instances");
        var removed = new List<string>();
        bool sawPartial = false;
        observe = change =>
        {
            if (change.Reason!="removed") return;
            removed.Add(change.Status.Source);
            sawPartial |= runtime.Inspect(player).Any(left.OwnsGrant);
        };
        rearms=0;
        tracker.Remove(left);
        observe = _ => {};
        check(rearms==1 && !sawPartial && removed.Order().SequenceEqual(Enumerable.Range(0,5).Select(left.Key)),
            "multi-grant withdrawal rearms once and publishes each removal after the batch");
        check(runtime.Inspect(player).Count(right.OwnsGrant)==5 && runtime.List(player,false).Length==6 &&
            Bonus(player) && Math.Abs(player.Stats.GetBlended("outside")-1.25)<.00001,
            "other emitter and unrelated grant survive withdrawal");
        runtime.Remove(player,right.Key(2));
        runtime.Enable(player,right.Key(3),false);
        rearms=0;
        player.Pos.X=100;
        Tick(250);
        check(rearms==1 && !right.Members.Contains(player) && runtime.List(player,true).Single().Source=="outside" &&
            Bonus(player,0),"movement withdrawal handles missing and disabled grants");
        tracker.Remove(right);
        runtime.Remove(player,"outside");
        check(runtime.Schedule.Count==0 && runtime.List(player,true).Length==0,"multi-grant cleanup releases final membership");

        void Reject(Action<JObject> change)
        {
            var data=Data("cuboid"); change(data);
            try { AreaEmitter.Parse(data,new BlockPos(0,0,0,0),"test:block",256,catalog); }
            catch (ArgumentException) {check(true,"invalid emitter rejected");return;}
            throw new Exception("Accepted invalid emitter");
        }
        Reject(d=>d["targets"]=new JArray());
        Reject(d=>d["spawnGroups"]=new JArray("aggressive"));
        Reject(d=>d["excludedCodes"]=new JArray("missingdomain"));
        Reject(d=>d["minGeneration"]=-1);
        Reject(d=>d["area"]!["shape"]="sphere");
        Reject(d=>d["area"]!["radius"]![1]=-1);
        Reject(d=>d["effects"]![0]!["duration"]=JObject.Parse("{type:'time',value:1,unit:'seconds'}"));
    }

    private sealed class Station : BlockEntity { }

    private static void MissingSystems(Action<bool,string> check,AreaEmitter area)
    {
        var loader=GameProxy.Make<IModLoader>((_,_)=>null);
        var errors=new List<string>();
        var logger=GameProxy.Make<ILogger>((name,args)=>{
            if(name=="Error") errors.Add((string)args![0]!);
            return null;
        });
        var chunk=GameProxy.Make<IWorldChunk>((_,_)=>null);
        var blocks=GameProxy.Make<IBlockAccessor>((name,_)=>name=="GetChunkAtBlockPos"?chunk:null);
        var world=GameProxy.Make<IServerWorldAccessor>((name,_)=>name=="get_BlockAccessor"?blocks:null);
        var server=GameProxy.Make<ICoreServerAPI>((name,_)=>name switch {
            "get_Side"=>EnumAppSide.Server, "get_ModLoader"=>loader, "get_World"=>world, "get_Logger"=>logger, _=>null });
        var behavior=new AuraEmitterBehavior(new Station { Pos=area.Source });
        behavior.Initialize(server,JsonObject.FromJson("{}"));
        behavior.OnBlockUnloaded();
        check(errors.Count==1 && errors[0].Contains("AuraSystem"),"missing Aura system skips emitter registration and permits unload");

        var system=new AuraSystem();
        AccessTools.FieldRefAccess<AuraSystem,ICoreServerAPI>("server")(system)=server;
        var findRoom=AccessTools.Method(typeof(AuraSystem),"FindRoom").CreateDelegate<System.Func<AreaEmitter,Room?>>(system);
        check(findRoom(area)==null,"missing room registry leaves a loaded room unavailable");
    }
}
