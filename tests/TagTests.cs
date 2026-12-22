using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

internal static class TagTests
{
    internal static void Run(Catalog catalog, Action<bool,string> check)
    {
        long now = 100;
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new TestHost();
        void Reset()
        {
            runtime.Detach(host);
            host = new TestHost();
        }
        bool Dose(string id, int bonus=0, int same=0, int seconds=30, int rating=1,
            string policy="replaceOldest", float amount=.1f, bool extra=false, bool plain=false)
        {
            var data = JObject.Parse("""
            {duration:{type:'time',unit:'seconds'}, tags:['buff','shared'],
             operations:[{type:'aura:modifyStat',stat:'walkspeed'}]}
            """);
            data["code"]="test:"+id;
            data["duration"]!["value"]=seconds;
            data["operations"]![0]!["value"]=amount;
            data["overflow"]=policy;
            data["comparisonValue"]=rating;
            var stacking = new JObject { ["sameEffect"]=same };
            if (!plain) stacking["shared"]=bonus;
            if (extra) stacking["other"]=0;
            data["stacking"]=stacking;
            return runtime.Apply(host,catalog.Compile(new(data)),id,1,false);
        }
        EffectStatus[] Live() => runtime.List(host,false);
        check(Dose("a") && Dose("b") && Live().Single().Code=="test:b","ordinary doses replace");
        Reset();
        check(Dose("a",1) && Dose("b",1) && runtime.TagLimit(host,"shared")==2,"bonuses take maximum");
        Reset();
        check(Dose("a",same:1) && Dose("a") && runtime.Count(host,"test:a")==2 &&
            runtime.TagCount(host,"shared")==1,"two instances occupy one type slot");
        check(Dose("b") && Live().Single().Code=="test:b","replace all participating copies");
        Reset();
        Dose("a",1,1,15,amount:.3f);
        now+=1000;
        Dose("a"); Dose("b");
        check(Live().Length==3 && Live().Select(e=>e.Id).Distinct().Count()==3 &&
            Math.Abs(host.Stats.GetBlended("walkspeed")-1.5)<.0001,"independent values and IDs");
        host.Attributes.GetTreeAttribute("aura")!.SetLong("checkpoint",now);
        runtime.Detach(host);
        now+=900000;
        runtime.Restore(host,true);
        check(Live().Min(e=>e.RemainingMs)==14000 && runtime.TagLimit(host,"shared")==2 &&
            runtime.Limit(host,"test:a")==2,"permissions survive offline restore");
        runtime.Schedule.Dispatch(now+=14000);
        check(Live().Single().Code=="test:a" && runtime.List(host,true).Length==2,"expiry suppresses excess");
        runtime.SetModifier(host,"shared","skill",1,true);
        check(Live().Single(e=>e.Code=="test:b").RemainingMs==16000,"resume without refresh");
        runtime.SetModifier(host,"shared","skill",0,true);
        runtime.Schedule.Dispatch(now+=16000);
        check(Live().Length==0 && runtime.Schedule.First==null,"suppressed instances expire");
        Reset();
        Dose("a",same:1); Dose("a");
        check(runtime.RemoveInstance(host,Live()[1].Id) && Live().Length==1,"remove one instance");
        var first = Live().Single();
        now+=100;
        Dose("a",same:1);
        now+=100;
        Dose("a",same:1,policy:"refresh");
        check(Live().Length==2 && Live().Single(e=>e.Id==first.Id).RemainingMs==30000,"refresh shortest instance");
        check(runtime.Remove(host,"a") && Live().Length==0,"remove by source");
        foreach (var (policy, expected) in new[]{("replaceNewest","test:a"),("replaceOldest","test:b"),
            ("replaceShortest","test:a"),("replaceWeakest","test:a")})
        {
            Reset();
            runtime.SetModifier(host,"shared","skill",1,true);
            Dose("a",rating:4); Dose("b",seconds:15,rating:2);
            check(Dose("c",policy:policy,extra:true) && Live().Length==2 && Live().Any(e=>e.Code==expected),policy);
            var ids = Live().Select(e=>e.Id).ToHashSet();
            check(!Dose("d",policy:"reject",extra:true) && ids.SetEquals(Live().Select(e=>e.Id)),"overlap rejection "+policy);
        }
        Reset();
        runtime.SetModifier(host,"shared","skill",1,true);
        Dose("a",1); Dose("b"); Dose("c"); Dose("plain",plain:true);
        check(runtime.TagCount(host,"shared")==3 && Live().Length==4,"descriptive tags do not participate");
        check(Dose("e") && runtime.TagLimit(host,"shared")==2 && Live().Length==3 &&
            Live().All(e=>e.Code is "test:c" or "test:e" or "test:plain"),"replacement recalculates lost capacity");
        Reset();
        Dose("a"); Dose("b",policy:"suppress");
        check(Live().Length==1 && runtime.List(host,true).Length==2,"suppress overflow");
        runtime.Remove(host,"a");
        check(Live().Single().Code=="test:b","queued application resumes");
    }
}
