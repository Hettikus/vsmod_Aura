using Aura;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static class SurvivalTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        catalog.CloseRegistration();
        long now = 0;
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        using var hooks = new ItemHooks(runtime, () => now);
        var host = new Subject();
        Definition Sample(string name, float? percent = null)
        {
            var json = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "specs", name+".json"))).ToJson();
            if (percent.HasValue) json["operations"]![0]!["percent"] = percent.Value;
            return catalog.Compile(new(json));
        }
        bool Dose(string name, float? percent = null) =>
            runtime.Apply(host,Sample(name,percent),"dose",1,false);
        const string health="health-percent", stability="stability-percent";
        check(!Dose(health) && !Dose(stability) && !Dose("water-breathing") && !Dose("prevent-freezing") && !Dose("oxygen-deprivation"),
            "unsupported targets reject survival effects");
        var selection = Sample("character-selection");
        var player = new EntityPlayer();
        var bottle = new EffectStorage(runtime, new TreeAttribute(), new("item","example:bottle"), () => {}, _ => {}, null);
        bottle.Add("selection", selection.Spec, 2);
        check(!bottle.Apply("selection", host, "dose") && bottle.Get("selection")?.Charges == 2,
            "only players can receive character selection");
        check(bottle.Apply("selection", player, "dose") && player.WatchedAttributes.GetBool("allowcharselonce") &&
            runtime.List(player,true).Length == 0 && runtime.Schedule.First == null,
            "character selection sets vanilla flag without a timer");
        check(!bottle.Apply("selection", player, "dose") && bottle.Get("selection")?.Charges == 1,
            "duplicate selection preserves charge");
        player.WatchedAttributes.RemoveAttribute("allowcharselonce");
        check(bottle.Apply("selection", player, "dose") && bottle.Get("selection") == null,
            "selection can be granted again after vanilla confirmation");
        var invalid = selection.Spec.ToJson();
        invalid["operations"]![0]!["value"] = 2;
        bool rejected = false;
        try { catalog.Compile(new(invalid)); } catch (ArgumentException) { rejected = true; }
        check(rejected, "selection rejects counts");
        var hp = host.Attach(new EntityBehaviorHealth(host));
        host.WatchedAttributes.GetOrAddTreeAttribute("health");
        hp.MaxHealth=32;
        hp.Health=12;
        check(Dose(health) && host.Last==(EnumDamageType.Heal,8f),"healing uses maximum HP");
        check(Dose(health,-50) && host.Last==(EnumDamageType.Injury,16f),"negative percent uses internal injury");
        check(Dose("flat-health") && host.Last==(EnumDamageType.Heal,7f),"flat healing ignores maximum HP");
        var damage=Sample("flat-health").Spec.ToJson();
        damage["operations"]![0]!["value"]=-2.5;
        check(runtime.Apply(host,catalog.Compile(new(damage)),"injury",1,false) &&
            host.Last==(EnumDamageType.Injury,2.5f),"flat injury accepts fractional HP");
        int hits=host.Hits;
        check(Dose("mixed-damage") && host.Last==(EnumDamageType.Fire,10f) && host.Hits==hits+1,
            "equal resistance uses first type once");
        var single=Sample("mixed-damage").Spec.ToJson();
        single["operations"]![0]!["damageTypes"]=new Newtonsoft.Json.Linq.JArray("Frost");
        check(runtime.Apply(host,catalog.Compile(new(single)),"cold",1,false) &&
            host.Last==(EnumDamageType.Frost,10f),"single explicit damage type");
        single["operations"]![0]!["value"]=10;
        bool healingRejected=false;
        try { catalog.Compile(new(single)); } catch (ArgumentException) { healingRejected=true; }
        check(healingRejected,"healing rejects damage types");
        hits=host.Hits;
        var periodic=catalog.Compile(EffectSpec.Parse("""
        {code:'test:typed',trigger:{type:'interval',value:1,unit:'seconds'},
        duration:{type:'time',value:2,unit:'seconds'},
        operations:[{type:'aura:modifyHealthPercent',percent:-25,damageTypes:['Fire','Poison']}]}
        """));
        runtime.Apply(host,periodic,"typed",1,false);
        runtime.Apply(host,Sample("damage-resistance"),"shield",1,false);
        runtime.Schedule.Dispatch(now+=1000);
        check(host.Last==(EnumDamageType.Poison,8f) && host.Hits==hits+1,"pulse picks weaker resistance");
        runtime.Remove(host,"shield");
        hp.MaxHealth=40;
        runtime.Schedule.Dispatch(now+=1000);
        check(host.Last==(EnumDamageType.Fire,10f) && host.Hits==hits+2,"pulse rechecks resistance and max HP");
        hp.MaxHealth=32;
        foreach (var names in new[]{"[]","['Heal']","['poison']","[1]","['Fire','Heal']","null"})
        {
            bool refused=false;
            try { catalog.Compile(EffectSpec.Parse("{code:'test:bad',operations:[{type:'aura:modifyHealth',value:-1,damageTypes:"+names+"}]}")); }
            catch (ArgumentException) { refused=true; }
            check(refused,"invalid injury type "+names);
        }
        hp.Health=32;
        check(!Dose(health),"full health rejects healing");
        var config = new TreeAttribute();
        var fluid = new Block { MatterState=EnumMatterState.Liquid, BlockMaterial=EnumBlockMaterial.Water,
            LiquidLevel=7, Attributes=JsonObject.FromJson("{asphyxiating:false}") };
        var blocks = Stub.Create<IBlockAccessor>(method=>method is "GetBlock" or "GetBlockRaw" ? fluid : null);
        var calendar = Stub.Create<IGameCalendar>(method=>method=="get_TotalHours" ? 0d : null);
        var api = Stub.Create<ICoreAPI>(method=>method=="get_World" ? host.World : null);
        host.World=Stub.Create<IWorldAccessor>(method=>method switch {
            "get_Config"=>config, "get_Api"=>api, "get_Rand"=>new Random(1),
            "get_Side"=>EnumAppSide.Server, "get_BlockAccessor"=>blocks, "get_Calendar"=>calendar, _=>null });
        var meter = host.Attach(new EntityBehaviorTemporalStabilityAffected(host));
        meter.OwnStability=.6;
        check(Dose(stability) && Math.Abs(meter.OwnStability-.5)<.00001,"percentage points of temporal stability");
        check(Dose(stability,75) && meter.OwnStability==1 && !Dose(stability,10),"stability cap");
        check(Dose(stability,-100) && meter.OwnStability==0 && !Dose(stability,-10),"stability floor");
        config.SetBool("temporalStability",false);
        check(!Dose(stability,10) && meter.OwnStability==0,"world setting respected");
        check(runtime.List(host,true).Length==0 && runtime.Schedule.First==null,"no retained instant effects");
        foreach(float amount in new[]{0,101,-101})
        {
            bool refused=false;
            try { Sample(health,amount); } catch(ArgumentException) { refused=true; }
            check(refused,"invalid percent "+amount);
        }
        var breath=host.Attach(new EntityBehaviorBreathe(host));
        breath.Initialize(host.Properties,JsonObject.FromJson("{}"));
        breath.HasAir=false;
        check(Dose("water-breathing") && breath.HasAir,"already submerged");
        fluid.BlockMaterial=EnumBlockMaterial.Stone;
        fluid.MatterState=EnumMatterState.Solid;
        breath.HasAir=false;
        check(!breath.HasAir,"solid obstruction still suffocates");
        fluid.MatterState=EnumMatterState.Liquid;
        fluid.BlockMaterial=EnumBlockMaterial.Water;
        breath.HasAir=true;
        breath.HasAir=false;
        check(breath.HasAir,"water re-entry");
        runtime.Schedule.Dispatch(now+=90000);
        check(!breath.HasAir && runtime.List(host,true).Length==0,"expiry restores vanilla underwater breathing check");
        fluid.MatterState=EnumMatterState.Solid;
        fluid.BlockMaterial=EnumBlockMaterial.Stone;
        breath.Check();
        breath.Oxygen=5000;
        runtime.SetPolling(false);
        check(breath.HasAir && Dose("oxygen-deprivation") && !breath.HasAir && breath.Oxygen==5000,
            "deprivation cuts air only, independent of polling");
        breath.Check();
        check(!breath.HasAir,"deprivation survives vanilla air check");
        breath.OnGameTick(.2f);
        check(Math.Abs(breath.Oxygen-4800)<1,"deprivation uses vanilla depletion");
        check(runtime.Apply(host,Sample("water-breathing"),"mask",1,false) && breath.HasAir,
            "water breathing counters deprivation on land");
        runtime.Remove(host,"mask");
        check(!breath.HasAir,"active deprivation resumes on mask removal");
        fluid.MatterState=EnumMatterState.Liquid;
        fluid.BlockMaterial=EnumBlockMaterial.Water;
        runtime.Apply(host,Sample("water-breathing"),"mask",1,false);
        check(breath.HasAir,"water breathing counters existing deprivation underwater");
        runtime.Remove(host,"dose");
        check(breath.HasAir && Dose("oxygen-deprivation") && breath.HasAir,
            "water breathing also counters later deprivation");
        runtime.Remove(host,"mask");
        check(!breath.HasAir,"deprivation continues underwater");
        runtime.Schedule.Dispatch(now+=60000);
        check(!breath.HasAir,"expiry underwater does not grant air");
        fluid.MatterState=EnumMatterState.Solid;
        breath.Check();
        check(breath.HasAir && Dose("oxygen-deprivation"),"normal breathing returns on surfacing");
        runtime.Detach(host);
        check(breath.HasAir,"detach clears deprivation");
        runtime.Restore(host,false);
        check(!breath.HasAir,"deprivation restored");
        runtime.Schedule.Dispatch(now+=60000);
        check(breath.HasAir && breath.Oxygen<breath.MaxOxygen,"expiry allows natural recovery without refilling");
        runtime.SetPolling(true);
        var temp=host.Attach(new EntityBehaviorBodyTemperature(host));
        temp.Initialize(host.Properties,JsonObject.FromJson("{}"));
        temp.CurBodyTemperature=31;
        var protection=Sample("prevent-freezing");
        check(runtime.Apply(host,protection,"equipment",1,true) && temp.CurBodyTemperature==temp.NormalBodyTemperature,
            "warm an already freezing entity");
        temp.CurBodyTemperature=42;
        check(temp.CurBodyTemperature==42,"heat unaffected");
        temp.CurBodyTemperature=32;
        check(temp.CurBodyTemperature==temp.NormalBodyTemperature,"cold floor");
        check(PreventFreezing.FilterCold(2,new DamageSource{Source=EnumDamageSource.Weather,Type=EnumDamageType.Frost})==0 &&
            PreventFreezing.FilterCold(2,new DamageSource{Source=EnumDamageSource.Internal,Type=EnumDamageType.Frost})==2,
            "only weather frost damage filtered");
        runtime.SetModifier(host,protection.Code,"talent",1);
        runtime.Apply(host,protection,"second",1,true);
        runtime.Enable(host,"equipment",false);
        temp.CurBodyTemperature=31;
        check(temp.CurBodyTemperature==temp.NormalBodyTemperature,"second protection still holds");
        runtime.Remove(host,"second");
        temp.CurBodyTemperature=31;
        check(temp.CurBodyTemperature==31,"disable and removal release protection");
        runtime.Enable(host,"equipment",true);
        runtime.Detach(host);
        temp.CurBodyTemperature=32;
        check(temp.CurBodyTemperature==32,"detach releases listener");
    }

    internal sealed class Subject : Entity
    {
        public Subject() { Properties = new EntityProperties { EyeHeight=1.5 }; }
        private readonly Dictionary<Type,EntityBehavior> behaviors=new();
        public T Attach<T>(T behavior) where T:EntityBehavior { behaviors[typeof(T)]=behavior; return behavior; }
        public override T GetBehavior<T>() => (T)behaviors.GetValueOrDefault(typeof(T))!;
        public (EnumDamageType,float) Last;
        public int Hits;
        public override bool ReceiveDamage(DamageSource source,float damage)
        {
            Hits++;
            Last=(source.Type,damage);
            return true;
        }
    }

    public class Stub : DispatchProxy
    {
        private System.Func<string,object?[]?,object?> handler=null!;
        internal static T Create<T>(System.Func<string,object?> handler) where T:class =>
            Create<T>((name,_)=>handler(name));
        internal static T Create<T>(System.Func<string,object?[]?,object?> handler) where T:class
        {
            T stub=Create<T,Stub>();
            ((Stub)(object)stub).handler=handler;
            return stub;
        }
        protected override object? Invoke(MethodInfo? method,object?[]? args) => handler(method!.Name,args);
    }
}
