using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

internal static class PartialCleanseTests
{
    private sealed class Pulse : IMagnitudeOperation
    {
        public void Configure(JObject settings, bool periodic) { }
        void IAuraOperation.Pulse(EffectContext context) =>
            context.Host.Attributes.SetFloat("pulse", context.MagnitudeFactor);
    }

    internal static void Run(Action<bool,string> check)
    {
        long now=0;
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        catalog.Register<Pulse>("test:pulse");
        var changes=new List<EffectChange>();
        int arms=0;
        var runtime=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,changes.Add,()=>arms++);
        var api=new AuraSystem();
        HarmonyLib.AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api)=runtime;
        var host=new TestHost();
        var store=new EffectStorage(runtime,new TreeAttribute(),new("item","test:bottle"),()=>{},_=>{},null);
        Definition Build(string json) => catalog.Compile(EffectSpec.Parse(json));
        Definition Sample(string name) => Build(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        void Give(string source,Definition def,bool grant=false)
        {
            if (!runtime.Apply(host,def,source,1,grant)) throw new Exception(source);
        }
        EffectStatus Get(string source) => runtime.List(host,true).Single(s=>s.Source==source);
        bool Near(double n,double expected) => Math.Abs(n-expected)<.00001;
        var cure=Sample("partial-antidote");
        var toxin=Build("""
            {code:'test:toxin',tags:['poison'],duration:{type:'time',unit:'seconds',value:60},
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:-0.2}]}
            """);
        var flag=Build("""
            {code:'test:flag',tags:['poison'],duration:{type:'time',unit:'seconds',value:10},
             operations:[{type:'aura:effectImmunity',tags:['test:other']}]}
            """);
        var mild=Build("{code:'test:mild',operations:[{type:'aura:cleanse',tags:['poison'],count:1,magnitudeReduction:0.5}]}");
        Give("flag",flag);
        store.Add("mild",mild.Spec,2);
        check(!runtime.Preview(host,mild,"drink",1,false,true).CanApply &&
            !store.Apply("mild",host,"drink") && store.Get("mild")?.Charges==2,"no numeric target keeps dose");
        Give("toxin",toxin);
        string id=Get("toxin").Id;
        check(runtime.Preview(host,mild,"drink",1,false,true).CanApply && Get("toxin").MagnitudeFactor==1,
            "partial preview skips boolean and never changes recipient");
        check(store.Apply("mild",host,"drink") && store.Get("mild")?.Charges==1 &&
            Get("toxin").InstanceMagnitude==.5 && Get("flag").InstanceMagnitude==1 &&
            Near(host.Stats.GetBlended("walkspeed"),.9),"shorter boolean does not consume selection count");
        changes.Clear();
        arms=0;
        store.Add("cure",cure.Spec,2);
        check(store.Apply("cure",host,"drink") && store.Get("cure")?.Charges==1 && arms==1 &&
            Get("flag").RemainingMs==7500 && Get("toxin") is {RemainingMs:45000,InstanceMagnitude:.25f} &&
            Near(host.Stats.GetBlended("walkspeed"),.95),"combined cure edits two targets once and compounds");
        check(changes.Any(c=>c.Reason=="magnitudeChanged") && changes.Any(c=>c.Reason=="durationChanged") &&
            changes.All(c=>c.Reason!="cleansed"),"partial change emits edits only");
        check(api.PartialCleanse(host,0,0)==0 && !runtime.Apply(host,Build(
            "{code:'test:none',operations:[{type:'aura:cleanse',magnitudeReduction:0}]}"),"zero",1,false) &&
            Get("toxin").Id==id,"explicit zero never becomes full removal");
        runtime.Detach(host);
        runtime.Restore(host,false);
        check(Get("toxin") is {InstanceMagnitude:.25f,RemainingMs:45000} && Get("toxin").Id==id &&
            Get("toxin").Spec.Json==toxin.Spec.Json && Near(host.Stats.GetBlended("walkspeed"),.95),
            "weakening restores without mutating specification or ID");
        check(api.MultiplyMagnitude(host,id,2) && api.SetMagnitude(host,id,1.5) &&
            Near(host.Stats.GetBlended("walkspeed"),.7) && Get("toxin").RemainingMs==45000,
            "explicit instance editing supports strengthening");
        check(!api.SetMagnitude(host,id,-1) && !api.SetMagnitude(host,id,double.NaN) &&
            !api.MultiplyMagnitude(host,id,double.PositiveInfinity) && !api.SetMagnitude(host,"gone",0) &&
            !api.MultiplyMagnitude(host,Get("flag").Id,.5) && Get("toxin").InstanceMagnitude==1.5,
            "invalid and nonnumeric edits refused");
        Give("fresh",toxin);
        check(Get("fresh") is {InstanceMagnitude:1,RemainingMs:60000} && Get("fresh").Id==id &&
            Near(host.Stats.GetBlended("walkspeed"),.8),"refresh replaces weakness without moving the stack");
        runtime.Remove(host,"flag");
        var defense=Sample("effect-resistance");
        Give("ward",defense);
        check(api.GetEffectResistance(host,"poison")==new EffectResistanceInfo(false,.5,1.5) &&
            api.PartialCleanse(host,.5,.25,["poison"])==1 &&
            Get("fresh") is {MagnitudeFactor:.25f,BaseRemainingMs:45000,RemainingMs:30000},
            "resistance multiplies instance edit and preserves remaining base budget");
        check(api.SetMagnitude(host,Get("ward").Id,.5) &&
            api.GetEffectResistance(host,"poison")==new EffectResistanceInfo(false,.75,1.25) &&
            Get("fresh") is {MagnitudeFactor:.375f,RemainingMs:36000} &&
            Near(host.Stats.GetBlended("walkspeed"),.925),"editing a resistance refreshes graph and incoming cache");
        runtime.Remove(host,"ward");
        check(Get("fresh") is {MagnitudeFactor:.5f,RemainingMs:45000},"removing resistance keeps partial cleansing");
        runtime.Remove(host,"fresh");

        var mix=Build("""
            {code:'test:mix',duration:{type:'permanent'},dispellable:true,tags:['poison'],
             operations:[{type:'aura:effectImmunity',tags:['test:other']},{type:'aura:modifyStat',stat:'walkspeed',value:-0.2}]}
            """);
        Give("mixed",mix,true);
        store.Add("gear",mix.Spec);
        check(store.Link("gear",host,"gear") && api.PartialCleanse(host,.5,1)==1 &&
            Get("mixed").InstanceMagnitude==.5 && Get("gear").InstanceMagnitude==1 &&
            api.IsImmuneToEffect(host,"test:other"),"permanent numeric component changes while immunity and links survive");
        check(runtime.Preview(host,mix,"mixed",1,true,true).MagnitudeMultiplier==.5 &&
            api.PartialCleanse(host,1)==1 && api.PartialCleanse(host,.5)==0 &&
            api.IsImmuneToEffect(host,"test:other") && Get("mixed").InstanceMagnitude==0,
            "zero strength keeps boolean and refuses further reduction");
        runtime.Remove(host,"gear");
        runtime.Detach(host);
        runtime.Restore(host,false);
        Give("mixed",mix,true);
        check(Get("mixed").InstanceMagnitude==0 && api.IsImmuneToEffect(host,"test:other") &&
            Near(host.Stats.GetBlended("walkspeed"),1),"grant reconfirmation restores zero strength");
        runtime.Remove(host,"mixed");

        var lifecycle=Build("""
            {code:'test:life',duration:{type:'time',value:10,unit:'seconds'},
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:-0.2}],
             reactions:[{trigger:{type:'onCleanse'},operations:[
                {type:'aura:modifyWatchedAttribute',key:'counter',operation:'add',value:1}]}]}
            """);
        host.WatchedAttributes.SetFloat("counter",0);
        Give("life",lifecycle);
        check(api.PartialCleanse(host,durationReduction:.5)==1 && host.WatchedAttributes.GetFloat("counter")==0 &&
            api.PartialCleanse(host,durationReduction:1)==1 && host.WatchedAttributes.GetFloat("counter")==1 &&
            runtime.List(host,true).Length==0,"only full timed removal triggers onCleanse");
        var player=new EntityPlayer();
        var pulse=Build("""
            {code:'test:pulses',duration:{type:'time',value:20,unit:'seconds'},persistThroughDeath:true,
             trigger:{type:'interval',value:5,unit:'seconds'},operations:[{type:'test:pulse'}]}
            """);
        runtime.Apply(player,pulse,"pulse",1,false);
        now=2000;
        var partial=new CleanseOperation();
        partial.Reduce(.5,.5);
        check(runtime.Cleanse(player,partial)==1 && runtime.Schedule.First==5000,"partial cure keeps pulse phase");
        player.Alive=false;
        runtime.DispelOnDeath(player);
        now+=3000;
        player.Alive=true;
        runtime.ResumeAfterDeath(player);
        runtime.Schedule.Dispatch(now=8000);
        check(player.Attributes.GetFloat("pulse")==.5f && runtime.List(player,true).Single().RemainingMs==6000,
            "custom numeric pulse keeps weakened magnitude across death and respawn");
        runtime.Schedule.Dispatch(now=14000);
        check(runtime.List(player,true).Length==0,"shortened deadline expires normally");
        runtime.Clear();
    }
}
