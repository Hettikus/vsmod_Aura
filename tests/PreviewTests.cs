using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

internal static class PreviewTests
{
    private class UnsafeInstant : IInstantOperation
    {
        public void Configure(JObject settings, bool periodic) {}
        public bool CanApply(Entity host) => throw new Exception("Preview called CanApply");
        public void ApplyOnce(Entity host, float magnitudeFactor) => throw new Exception("Preview called ApplyOnce");
    }
    private sealed class SafeInstant : UnsafeInstant, IPreviewableOperation
    {
        public OperationPrediction Preview(Entity target, int tier, float magnitudeMultiplier) =>
            tier == 1 ? new(false, Reason:"example:blocked") : new(true, 5 * tier * magnitudeMultiplier);
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var api = new AuraSystem();
        var catalog = (Catalog)AccessTools.Field(typeof(AuraSystem),"catalog").GetValue(api)!;
        catalog.RegisterBuiltins();
        catalog.Register<UnsafeInstant>("example:unknown");
        catalog.Register<SafeInstant>("example:safe");
        int writes = 0;
        var runtime = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>writes++,()=>writes++);
        AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api) = runtime;
        var host = new TestHost();
        EffectSpec Sample(string name) => EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        var brew = Sample("brew");
        var boots = Sample("boots");
        var first = api.PreviewDirect(host,brew,"first");
        check(first is {CanApply:true,IsComplete:true,Outcome:ApplicationOutcome.Applied,StackCount:0,
            ResultingStackCount:1,BaseDurationMs:60000,EffectiveDurationMs:60000}
            && writes==0 && runtime.Schedule.First==null && !host.Attributes.HasAttribute("aura"),"preview creates no recipient or deadline");
        var applied = api.ApplyDirect(host,brew,"first");
        now += 10;
        int before = writes;
        var refresh = api.PreviewDirect(host,brew,"again");
        check(refresh.Outcome==ApplicationOutcome.Refreshed && refresh.Result.InstanceId==applied.InstanceId &&
            refresh.ResultingStackCount==1 && runtime.Schedule.First==60100 && writes==before,"preview refresh preserves live deadline");
        var other = brew.ToJson();
        other["stacking"]!["sameEffect"]=1;
        var extra = api.PreviewDirect(host,new(other),"second");
        check(extra.Outcome==ApplicationOutcome.Stacked && extra.ResultingStackCount==2 && api.GetStackCount(host,brew.Code)==1,
            "preview considers incoming stacking permission");
        other["stacking"]!["sameEffect"]=0;
        other["overflow"]="replaceOldest";
        var replace = api.PreviewDirect(host,new(other),"second",details:true);
        check(replace.ReplacedCount==1 && replace.Details!.ReplacedIds.Single()==applied.InstanceId &&
            api.GetEffect(host,applied.InstanceId!)!=null,"replacement preview keeps victim");
        var unsupported = EffectSpec.Parse("{code:'example:one',operations:[{type:'example:unknown'}]}");
        var safe = EffectSpec.Parse("{code:'example:two',operations:[{type:'example:safe'}]}");
        check(api.PreviewDirect(host,unsupported,"test") is {CanApply:true,IsComplete:false} &&
            api.PreviewDirect(host,safe,"test") is {CanApply:false,CustomReason:"example:blocked"} &&
            api.PreviewDirect(host,safe,"test",2).Values.Single().Value==10,"custom preview opt-in skips unsafe checks");
        host.WatchedAttributes.SetFloat("wetness",.9f);
        var write = EffectSpec.Parse("{code:'example:wet',operations:[{type:'aura:modifyWatchedAttribute',key:'wetness',operation:'add',value:1}]}");
        check(api.PreviewDirect(host,write,"test").Values.Single().Value==1 &&
            host.WatchedAttributes.GetFloat("wetness")==.9f,"preview clamps without writing watched attributes");
        var clean = EffectSpec.Parse("{code:'example:clear',operations:[{type:'aura:cleanse'}]}");
        check(api.PreviewDirect(host,clean,"test").CanApply && api.GetStackCount(host,brew.Code)==1 &&
            writes==before,"cleanse preview never removes or notifies");
        check(api.PreviewGrant(host,boots,"gift").Outcome==ApplicationOutcome.Applied &&
            api.UpsertGrant(host,boots,"gift") && api.PreviewGrant(host,boots,"gift").Outcome==ApplicationOutcome.Unchanged &&
            api.PreviewGrant(host,boots,"gift",2).Outcome==ApplicationOutcome.Updated &&
            api.PreviewGrant(host,boots,"gift",0).Outcome==ApplicationOutcome.Removed && api.GetStackCount(host,boots.Code)==1,
            "grant preview handles idempotence, update and removal");
        var rival = boots.ToJson();
        rival["code"]="example:rival";
        var rivalSpec = new EffectSpec(rival);
        var forecast = api.PreviewGrant(host,rivalSpec,"rival",details:true);
        var actual = api.UpsertGrant(host,rivalSpec,"rival",details:true);
        check(forecast.SuppressedCount==1 && forecast.Details!.SuppressedIds.SequenceEqual(actual.Details!.SuppressedIds)
            && !actual.Suppressed,"permanent displacement forecast matches application");
        var gate = boots.ToJson();
        gate["conditions"] = JArray.Parse("[{source:'entityAttribute',key:'gate',min:1}]");
        var gated = api.PreviewGrant(host,new(gate),"another",details:true);
        check(gated.Suppressed && gated.Details?.FailedConditionIndex==0,"condition preview includes failed index");
        var defense = api.PreviewGrant(host,Sample("effect-resistance"),"defense");
        check(defense.CanApply && !defense.IsComplete,"defense provider prediction marked incomplete");
        var owner = new TreeAttribute();
        var storage = new EffectStorage(runtime,owner,new("item","example:bottle"),()=>writes++,
            _=>throw new Exception("preview called ready"),null);
        storage.Add("brew",brew,2,lifetime:10);
        storage.Add("boots",boots,lifetime:500);
        before = writes;
        check(storage.PreviewApply("brew",host,"dose").Outcome==ApplicationOutcome.Refreshed &&
            storage.Get("brew")!.Charges==2 && storage.PreviewLink("boots",host,"item") is
            {CanApply:true,EffectiveDurationMs:500,DurationRate:1} &&
            AuraSystem.HeldPreview(storage,host,false).Contains("brew") && writes==before,"stored previews preserve charges and skip ready");
        now+=11;
        check(storage.PreviewApply("brew",host,"dose").Failure==ApplicationFailure.EffectMissing &&
            owner.GetTreeAttribute("aura:stored")!.GetTreeAttribute("effects")!.HasAttribute("brew") && writes==before,
            "preview ignores expired storage without lazy cleanup");
    }
}
