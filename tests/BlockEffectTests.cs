using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal static class BlockEffectTests
{
    private sealed class Station : BlockEntity
    {
        internal int Dirty;
        public override void MarkDirty(bool redrawOnClient=false,IPlayer? skipPlayer=null) => Dirty++;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static byte Brightness(Block block,IBlockAccessor world,BlockPos? pos) => block.GetLightHsv(world,pos)[2];

    internal static void Run(Action<bool,string> check)
    {
        using var sim = new SimulatedServer();
        var system = sim.System;
        AccessTools.FieldRefAccess<AuraSystem,bool>("initialized")(system)=true;
        var runtime = sim.Runtime;
        using var patches = new GameHooks(runtime,()=>sim.Time);
        var block = new Block { Code=new("example:workstation"),BlockId=42,
            BlockEntityBehaviors=[new BlockEntityBehaviorType { Name="AuraStorage" }] };
        var entity = new Station { Block=block,Pos=new BlockPos(21,9,47,0) };
        var host = new AuraStorageBehavior(entity);
        entity.Behaviors.Add(host);
        int exchanges=0,removals=0;
        var accessor=GameProxy.Make<IBlockAccessor>((name,args) => {
            if (name=="GetBlockEntity") return entity;
            if (name=="GetBlock") return block;
            if (name=="ExchangeBlock") exchanges++;
            if (name=="RemoveBlockLight") removals++;
            return null;
        });
        var world=GameProxy.Make<IWorldAccessor>((name,_)=>name=="get_BlockAccessor"?accessor:null);
        var api=GameProxy.Make<ICoreAPI>((name,_)=>name switch { "get_World"=>world,"get_Side"=>EnumAppSide.Server,_=>null });
        void Attach(AuraStorageBehavior b)
        {
            b.Api=api;
            AccessTools.FieldRefAccess<AuraStorageBehavior,AuraSystem>("system")(b)=system;
        }
        Attach(host);
        var store = system.Storage(entity);
        var example = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","block-forge.json")));
        var spec = sim.Registry.Compile(example);
        check(spec.IsBlock && !spec.IsItem && spec.Spec.Continuous.Length==2 &&
            spec.Spec.Continuous.All(l=>l.Block),"block appearance and particles are independent of item operations");
        var target=new TestHost { Code=new("test:target") };
        check(system.PreviewDirect(target,example,"p").Failure==ApplicationFailure.InvalidTarget &&
            !system.ApplyDirect(target,example,"p") && !system.Storage(target,[]).TryAdd("p",example) &&
            !system.Storage(new ItemStack(new Item {Code=new("example:tool")})).TryAdd("p",example),
            "block effects cannot run on recipients or stacks");
        var passive=EffectSpec.Parse("{code:'test:door',operations:[{type:'aura:modifyHealth',value:1}]}");
        store.Add("dose",passive,charges:2);
        var light=EffectSpec.Parse("""
            {code:'test:light',target:'block',duration:{type:'permanent'},operations:[{type:'aura:emitLight'}]}
            """);
        var boost=EffectSpec.Parse("""
            {code:'test:boost',target:'block',duration:{type:'time',unit:'seconds',value:5},
             operations:[{type:'aura:emitLight',operation:'add',value:4}]}
            """);
        check(!GameHooks.Patches.Failed("blocklighting"),GameHooks.Patches.Describe("blocklighting"));
        var preview=store.PreviewApplication(light);
        check(preview.CanApply,"preview block light "+preview.Prediction.Result.Failure);
        var added=store.TryAdd("lit",light);
        check(added,"add block light "+added.Failure);
        check(store.IsActive("lit"),"block light active");
        check(runtime.Schedule.Count==0 && exchanges==1,"permanent light updates once without a timer");
        check(Brightness(block,accessor,entity.Pos)==10 &&
            Brightness(block,accessor,null)==0,"block lighting works through patched getter and leaves inventory light unchanged");
        check(!store.Link("lit",target,"p") && !store.Apply("lit",target,"p") &&
            !store.TryAdd("charged",light,1),"self-applied block entries cannot grant, link or consume doses");
        store.Add("boost",boost);
        check(runtime.Schedule.First==5000 && host.Lamps.Single().V==14 && removals==1 && exchanges==2,
            "block HSV mix and relight on change");
        var visual = EffectSpec.Parse("""
            {code:'test:light',target:'block',duration:{type:'time',value:2,unit:'seconds'},
             presentation:{whileActive:[{type:'aura:blockAppearance',glow:190}]}}
            """);
        store.Add("paint",visual);
        check(runtime.Schedule.Count==1 && runtime.Schedule.First==2000 && store.IsSuppressed("lit") &&
            host.Lamps.Length==0,"one host deadline and a newer visual suppresses light");
        store.AddDuration("paint",1000);
        check(runtime.Schedule.First==3000,"block duration edits rearm the same deadline");
        sim.Time=3000;
        runtime.Schedule.Dispatch(sim.Time);
        check(store.Get("paint")==null && store.IsActive("lit") && host.Lamps.Single().V==14 &&
            runtime.Schedule.First==5000,"expiry resumes suppressed block layers");
        var saved=new TreeAttribute();
        host.ToTreeAttributes(saved);
        host.OnBlockUnloaded();
        check(runtime.Schedule.Count==0,"block unload detaches callback");
        sim.Time=8000;
        var reopened=new AuraStorageBehavior(entity);
        reopened.FromTreeAttributes(TreeAttribute.CreateFromBytes(saved.ToBytes()),world);
        entity.Behaviors[0]=reopened;
        Attach(reopened);
        runtime.RefreshBlock(reopened);
        var again=system.Storage(entity);
        check(reopened.Lamps.Single().V==10 && again.Get("boost")==null && again.Get("dose")?.Charges==2,
            "reload drops expired layers without spending passive doses");
        var entry=again.Get("lit")!;
        again.Set(entry with {Enabled=false});
        check(reopened.Lamps.Length==0 && !again.IsActive("lit"),"disable removes block light");
        again.Set(entry);
        reopened.properties = new JsonObject(new JObject { ["onPlaced"] = new JObject { ["boost"] = boost.ToJson() } });
        reopened.OnBlockPlaced();
        check(runtime.Schedule.First==13000 && reopened.Lamps.Single().V==14,"placement preset starts its own deadline");
        block.LightHsv = new byte[] {4,6,16};
        check(Brightness(block,accessor,entity.Pos)==16,"brighter vanilla light survives a block modifier");
        reopened.OnBlockBroken();
        check(reopened.Lamps.Length==0 && Brightness(block,accessor,entity.Pos)==16,"breaking clears Aura light before the cell disappears");
        reopened.OnBlockRemoved();
        check(runtime.Schedule.Count==0 && !reopened.OnTesselation(null!,null!),"removed host releases deadline and falls back to original mesh");
        Attach(reopened);
        runtime.RefreshBlock(reopened);
        runtime.Uninstall([]);
        check(runtime.Schedule.Count==0 && reopened.Lamps.Length==0 && entity.Dirty>0,"uninstall clears loaded block lights and timers");

        var tip=new ShapeElement {Name="panel",From=[16,16,0],To=[32,32,16],
            FacesResolved=Enumerable.Range(0,6).Select(_=>new ShapeElementFace {Texture="metal",Uv=[0,0,16,16]}).ToArray()};
        var shape=new Shape {Elements=[new ShapeElement {Name="body",From=[0,0,0],To=[0,0,0],Children=[tip]}]};
        var model=new BlockModel(shape,new CompositeShape {rotateY=90},JObject.Parse("{core:{element:'body/panel'}}"),_=>{});
        var anchor=model.Find("core")!;
        var tool=example.Continuous[1].Tool!;
        var weights=anchor.Prepare(tool,model.Rotation);
        check(anchor.Sample(tool,weights,model.Rotation,new Random(4),out var pos,out _) &&
            Math.Abs(pos.Y-2)<.0001 && pos.Z<0 && pos.Z>=-1,"rotated block particle samples the requested world surface");
        var lamp=BlockLighting.Mix(spec.Operations.OfType<EmitLight>(),model.Find,model.Rotation).Single();
        check(lamp is {X:0,Y:1,Z:-1,V:10} && !BlockLighting.Owns(block,new Block(),lamp) &&
            BlockLighting.Owns(block,new BlockMultiblock {OffsetInv=new Vec3i(0,-1,1)},lamp),
            "rotated lamp only updates a member of its own multiblock");
        var variant=AppearanceShape.Build(shape,[(ItemAppearance)example.Continuous[0].Visual],model.Find,_=>new("test:metal"))!;
        check(variant.Elements[0].Children![0].FacesResolved![0].Glow==180 && tip.FacesResolved![0].Glow==0,
            "nested block anchor changes the copy and preserves shared shape");
    }
}
