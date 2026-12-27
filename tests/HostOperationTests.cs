using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal static class HostOperationTests
{
    private static readonly List<string> Events = [];
    private sealed class ItemProbe : IAuraItemOperation
    {
        private double plus;
        public void Configure(JObject settings,bool periodic) => plus = (double?)settings["plus"] ?? 1;
        public void Activate(ItemEffectContext c) => Events.Add($"+{c.Id}/{c.OperationIndex}");
        public void Deactivate(ItemEffectContext c) => Events.Add($"-{c.Id}/{c.OperationIndex}");
        public double Evaluate(ItemEffectContext c,double value) => value * 2 + plus;
    }

    private sealed class BlockProbe : IAuraBlockOperation
    {
        public void Configure(JObject settings,bool periodic) { }
        public void Activate(BlockEffectContext c) => Events.Add($"+{c.Code}/{c.OperationIndex}");
        public void Deactivate(BlockEffectContext c) => Events.Add($"-{c.Code}/{c.OperationIndex}");
        public double Evaluate(BlockEffectContext c,double value) => value + c.Host.Pos.Y;
    }

    private sealed class Ambiguous : IAuraItemOperation, IAuraBlockOperation
    {
        public void Configure(JObject settings,bool periodic) { }
    }

    private sealed class Station : BlockEntity
    {
        public override void MarkDirty(bool redrawOnClient=false,IPlayer? skipPlayer=null) { }
    }

    internal static void Run(Action<bool,string> check)
    {
        Events.Clear();
        using var sim = new SimulatedServer();
        var aura = sim.System;
        ExampleMod.HostOperations.Register(aura,"example");
        aura.RegisterEffectType<ItemProbe>("test:edge");
        aura.RegisterEffectType<BlockProbe>("test:station");
        bool Rejected(Action action)
        {
            try { action(); return false; }
            catch (ArgumentException) { return true; }
        }
        check(Rejected(()=>aura.RegisterEffectType<Ambiguous>("test:ambiguous")) &&
            !aura.IsOperationRegistered("test:ambiguous"),"provider types must have exactly one host role");
        sim.Registry.CloseRegistration();
        EffectSpec Sample(string name) => EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        var item = Sample("tool-yield");
        var station = Sample("station-speed");
        foreach (var invalid in new[]{
            "{code:'a',operations:[{type:'test:edge'}]}",
            "{code:'a',duration:{type:'permanent'},operations:[{type:'test:station'}]}",
            "{code:'a',target:'block',duration:{type:'permanent'},operations:[{type:'test:edge'}]}",
            "{code:'a',duration:{type:'permanent'},operations:[{type:'test:edge'},{type:'aura:modifyStat',stat:'x',value:1}]}",
            "{code:'a',duration:{type:'permanent'},trigger:{type:'interval',unit:'seconds',value:1},operations:[{type:'test:edge'}]}",
            "{code:'a',duration:{type:'permanent'},operations:[{type:'example:toolYield',bonus:-1}]}"
        }) check(Rejected(()=>aura.Validate(EffectSpec.Parse(invalid))),"invalid host configuration rejected "+invalid);

        var stack = new ItemStack(new Item { Code=new("test:tool"), Durability=100 });
        var store = aura.Storage(stack);
        check(!store.TryAdd("wrong",station) && !store.TryAdd("charges",item,charges:1),
            "item rejects block operations and provider modifier charges");
        store.Add("a",item);
        stack.Attributes.SetInt("example:quality",3);
        check(store.Evaluate("example:toolYield",5)==11 && store.Evaluate("example:toolYield",5)==11 &&
            store.Evaluate("other:toolYield",5)==5,"exact type and fresh inputs see current stack data");
        check(ItemModifiers.Value(stack,"attackPower",5,0,0)==6 &&
            ItemModifiers.Value(stack,"attackPower",5,0,0,sim.Registry)==6,
            "mixed native stats survive server and client reads");
        using (var absent = new SimulatedServer())
        {
            var other = absent.System.Storage(stack);
            check(!other.IsActive("a") && other.Get("a") != null && other.Evaluate("example:toolYield",5)==5 &&
                ItemModifiers.Value(stack,"attackPower",5,0,0,absent.Registry)==5 &&
                store.Evaluate("example:toolYield",5)==11,"missing provider skips the row without corrupting it or sharing registries");
        }
        var edge = EffectSpec.Parse("""
            {code:'test:edge',duration:{type:'permanent'},conditions:[{source:'stackAttribute',key:'test:charge',min:1}],
             operations:[{type:'test:edge'},{type:'test:edge',plus:3}]}
            """);
        var boost = EffectSpec.Parse("""
            {code:'test:edge',duration:{type:'time',unit:'seconds',value:2},operations:[{type:'test:edge',plus:10}]}
            """);
        stack.Attributes.SetInt("test:charge",1);
        var preview = store.PreviewApplication(edge);
        check(preview.CanApply && !preview.Prediction.IsComplete && Events.Count==0,"preview does not run providers");
        store.Add("original",edge);
        check(store.Evaluate("test:edge",1)==9 && Events.SequenceEqual(["+original/0","+original/1"]),
            "host callbacks fire once and evaluation follows declaration order");
        stack.Attributes.SetInt("test:charge",0);
        sim.Runtime.RefreshItem(stack);
        check(store.Evaluate("test:edge",1)==1 && Events.TakeLast(2).SequenceEqual(["-original/1","-original/0"]),
            "item gate suspends in reverse order");
        stack.Attributes.SetInt("test:charge",1);
        check(store.Evaluate("test:edge",1)==9,"on-demand gate resumes on next query");
        store.Add("boost",boost);
        check(store.IsSuppressed("original") && store.Evaluate("test:edge",1)==12 &&
            Events.TakeLast(3).SequenceEqual(["-original/1","-original/0","+boost/0"]),"suppression swaps item callbacks");
        int count = Events.Count;
        check(store.AddDuration("boost",1000) && count == Events.Count,"timer edits retain the same provider");
        sim.Time=3000;
        check(store.Evaluate("test:edge",1)==9 && Events.TakeLast(3).SequenceEqual(["-boost/0","+original/0","+original/1"]),
            "untouched item resumes the previous modifier lazily after expiry");
        store.Set(store.Get("original")! with { Enabled=false });
        check(store.Evaluate("test:edge",1)==1,"disabled item provider no longer contributes");
        store.Remove("original");
        store.Add("wear",EffectSpec.Parse("""
            {code:'test:wear',duration:{type:'durability',value:2},operations:[{type:'test:edge'}]}
            """));
        store.RecordLoss(2);
        check(Events[^1]=="-wear/0" && store.Get("wear")==null,"wear budget removes item provider");
        Events.Clear();
        AccessTools.FieldRefAccess<AuraSystem,bool>("initialized")(aura)=true;
        var entity = new Station { Block=new Block { Code=new("example:station") },Pos=new BlockPos(1,9,2,0) };
        var host = new AuraStorageBehavior(entity);
        entity.Behaviors.Add(host);
        AccessTools.FieldRefAccess<AuraStorageBehavior,AuraSystem>("system")(host)=aura;
        var block = aura.Storage(entity);
        check(!block.TryAdd("wrong",item) && block.PreviewApplication(station).CanApply,"block storage enforces its target");
        var timed = station.ToJson();
        ((JArray)timed["operations"]!).Add(new JObject {["type"]="test:station"});
        block.Add("boost",new(timed));
        check(block.Evaluate("example:stationSpeed",10)==15 && block.Evaluate("test:station",1)==10 &&
            Events.SequenceEqual(["+example:overdrive/1"]) && sim.Runtime.Schedule.Count==1,
            "block provider sees the actual block and shares one expiry deadline");
        var saved=new TreeAttribute();
        host.ToTreeAttributes(saved);
        host.OnBlockUnloaded();
        check(Events[^1]=="-example:overdrive/1" && block.Evaluate("test:station",1)==1 &&
            sim.Runtime.Schedule.Count==0,"unload ends the callback and stale views cannot reactivate it");
        var loaded = new AuraStorageBehavior(entity);
        entity.Behaviors[0]=loaded;
        loaded.FromTreeAttributes(TreeAttribute.CreateFromBytes(saved.ToBytes()),null!);
        AccessTools.FieldRefAccess<AuraStorageBehavior,AuraSystem>("system")(loaded)=aura;
        sim.Runtime.RefreshBlock(loaded);
        var again = aura.Storage(entity);
        check(again.Evaluate("test:station",1)==10 && Events.Count==3,"block provider reconfigures on reload");
        sim.Time+=60000;
        sim.Runtime.Schedule.Dispatch(sim.Time);
        check(Events.Count==4 && Events[^1]=="-example:overdrive/1" && again.Evaluate("test:station",1)==1 &&
            again.Get("boost")==null,"block expiry deactivates providers even without a query");
    }
}
