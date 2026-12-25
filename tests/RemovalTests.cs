using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;

internal static class RemovalTests
{
    internal static void Run(Action<bool,string> check)
    {
        var api = new AuraSystem();
        var catalog = (Catalog)AccessTools.Field(typeof(AuraSystem),"catalog").GetValue(api)!;
        catalog.RegisterBuiltins();
        var changes = new List<EffectChange>();
        int arms = 0;
        var runtime = new Effects(catalog,()=>100,()=>new(30,24,30,360),e=>throw e,changes.Add,()=>arms++);
        AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api)=runtime;
        AccessTools.FieldRefAccess<AuraSystem,bool>("initialized")(api)=true;
        var host = new TestHost();
        var other = new TestHost();
        EffectSpec Grant(string code, bool gated=false)
        {
            var json = JObject.Parse("""
                {duration:{type:'permanent'},tags:['ward'],dispellable:false,persistThroughDeath:true,
                 operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.25}]}
                """);
            json["code"]=code;
            if (gated) json["conditions"]=JArray.Parse("[{source:'entityAttribute',key:'ready',min:1}]");
            return new(json);
        }
        var dose = EffectSpec.Parse("""
            {code:'test:stride',duration:{type:'time',unit:'seconds',value:10},stacking:{sameEffect:2},
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.125}]}
            """);
        var talent=Grant("testing:talent");
        api.UpsertGrant(host,talent,"test:provider");
        api.UpsertGrant(other,talent,"test:provider");
        api.ApplyDirect(host,dose,"first");
        api.ApplyDirect(host,dose,"first");
        api.ApplyDirect(host,dose,"second");
        changes.Clear();
        arms=0;
        check(api.RemoveBySource(host,"first")==2 && api.RemoveBySource(host,"first")==0 &&
            changes.Count(c=>c.Reason=="removed")==2 && arms==1 && api.GetStackCount(host,dose.Code)==1,
            "source removal counts stacked copies and rearms once");
        api.ApplyDirect(host,dose,"third");
        check(api.RemoveByCode(host,"stride")==0 && api.RemoveByCode(host,"test:stride")==2 &&
            api.GetActiveEffects(host).Single().Code==talent.Code && runtime.Schedule.First==null,
            "qualified code removes all sources and clears their deadlines");
        api.UpsertGrant(host,Grant("test:gated",true),"gated");
        api.UpsertGrant(host,Grant("test:disabled"),"disabled");
        check(api.SetEnabled(host,"disabled",false) && api.GetRetainedEffects(host).Any(e=>e.IsSuppressed)
            && api.RemoveByDomain(host,"test")==2 && api.GetRetainedEffects(host).Single().Code==talent.Code,
            "domain removes disabled and suppressed grants and respects namespace boundary");
        api.UpsertGrant(host,Grant("another:ward"),"another");
        api.ApplyDirect(host,dose,"survivor");
        check(api.RemoveByTag(host,"war")==0 && api.RemoveByTag(host,"ward")==2 &&
            api.GetRetainedEffects(host).Single().Code==dose.Code && api.GetActiveEffects(other).Length==1,
            "tag removal bypasses dispel protection and stays on one recipient");
        var storage = api.Storage(new ItemStack(new Item {Code=new("test:ring")}));
        storage.Add("gift",talent);
        storage.Add("dose",dose,2);
        check(storage.Link("gift",host,"ring") && api.RemoveAll(host)==2 && api.RemoveAll(host)==0 &&
            storage.Get("gift")!=null && storage.Get("dose")?.Charges==2 && host.Stats.GetBlended("walkspeed")==1,
            "remove all ends links without deleting storage or spending charges");
        runtime.Detach(host);
        runtime.Restore(host,false);
        check(api.GetRetainedEffects(host).Length==0,"removed records stay removed after reload");
        runtime.Detach(other);
        runtime.Restore(other,false);
        check(api.RemoveBySource(other,"test:provider")==1 && api.RemoveBySource(other,"test:provider")==0 &&
            api.UpsertGrant(other,talent,"test:provider").Outcome!=ApplicationOutcome.Restored,
            "source withdrawal clears saved grant awaiting confirmation");
    }
}
