using Aura;
using Vintagestory.API.Datastructures;

internal static class DurationTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var catalog = new Catalog();
        catalog.Register<Probe>("test:count");
        var changes = new List<EffectChange>();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, changes.Add, () => {});
        var host = new TestHost();
        var api = new AuraSystem();
        HarmonyLib.AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api) = runtime;
        var spec = EffectSpec.Parse("""
        {code:'test:duration',dispellable:false,stacking:{sameEffect:2},trigger:{type:'interval',value:2,unit:'seconds'},
        duration:{type:'permanent'},operations:[{type:'test:count'}]}
        """);
        var def = catalog.Compile(spec);
        runtime.Apply(host,def,"first",1,false);
        runtime.Apply(host,def,"second",1,false);
        var ids = api.GetRetainedEffects(host).Select(e=>e.Id).ToArray();
        string id = ids[0];
        check(!api.AddDuration(host,id,10) && api.SetDuration(host,id,5000),"set timer on permanent effect");
        now += 1000;
        check(api.AddDuration(host,id,-1000) && api.MultiplyDuration(host,id,1.5)
            && api.GetEffect(host,id)?.RemainingMs == 4500 && changes.Last().Reason == "durationChanged"
            && ids.SequenceEqual(api.GetRetainedEffects(host).Select(e=>e.Id)),"edit remaining time in place");
        check(!api.MultiplyDuration(host,id,-1) && !api.MultiplyDuration(host,id,double.NaN)
            && !api.AddDuration(host,id,long.MaxValue) && !api.SetDuration(host,"missing",100),"invalid edits rejected");
        int pulses = Probe.Count;
        runtime.Schedule.Dispatch(now += 1000);
        check(Probe.Count == pulses+2,"preserve pulse phase");
        host.Attributes.GetTreeAttribute("aura").SetLong("checkpoint",now);
        runtime.Detach(host);
        now += 50000;
        runtime.Restore(host,true);
        check(api.GetEffect(host,id)?.RemainingMs == 3500,"edited timer freezes offline");
        check(api.SetExpiration(host,id,now+10) && runtime.Schedule.First == now+10,"move ahead of pulse");
        runtime.Schedule.Dispatch(now += 10);
        check(api.GetEffect(host,id)==null && Probe.Count==pulses+2,"expire without pulse");
        check(api.SetDuration(host,ids[1],0) && runtime.Schedule.First==null,"expire immediately");
        runtime.Apply(host,def,"grant",1,true);
        id=api.GetRetainedEffects(host).Single().Id;
        api.SetDuration(host,id,3000);
        runtime.Detach(host);
        runtime.Restore(host,false);
        runtime.Apply(host,def,"grant",2,true);
        runtime.Apply(host,def,"grant",3,true);
        check(api.GetEffect(host,id)?.RemainingMs==3000,"grant timer survives provider restoration and updates");
        runtime.Enable(host,"grant",false);
        runtime.Schedule.Dispatch(now+=3000);
        check(runtime.Schedule.First==null && api.GetEffect(host,id)==null,"disabled grant expires");
        var other=new TestHost();
        int dirty=0;
        var store=new EffectStorage(runtime,new TreeAttribute(),new("item","test:sword"),()=>dirty++,_=>{},null);
        store.Add("oil",spec,2);
        check(store.Link("oil",host,"a") && store.Link("oil",other,"b"),"shared storage links");
        id=api.GetRetainedEffects(host).Single().Id;
        dirty=0;
        check(api.SetDuration(host,id,1000) && dirty==1 && store.Get("oil")?.ExpiresAtMs==now+1000
            && api.GetRetainedEffects(other).Single().RemainingMs==1000,"edit shared deadline");
        check(store.AddDuration("oil",500) && store.MultiplyDuration("oil",2) && store.Get("oil")?.Charges==2
            && api.GetEffect(host,id)?.RemainingMs==3000,"storage edits preserve charges");
        check(store.SetExpiration("oil",null) && api.GetEffect(host,id) is {RemainingMs:null},"clear deadline");
        check(store.SetDuration("oil",0) && store.Get("oil")==null && runtime.Schedule.First==null
            && api.GetRetainedEffects(other).Length==0,"expire storage and all linked instances");
    }
}
