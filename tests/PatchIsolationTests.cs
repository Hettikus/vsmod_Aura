using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;

internal static class PatchIsolationTests
{
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Target() => 3;
    private static void Increment(ref int __result) => __result++;
    private static IEnumerable<CodeInstruction> Broken(IEnumerable<CodeInstruction> instructions) =>
        throw new InvalidOperationException("test pattern not found");

    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var api = new AuraSystem();
        var catalog = (Catalog)AccessTools.Field(typeof(AuraSystem),"catalog").GetValue(api)!;
        catalog.RegisterBuiltins();
        var runtime = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api)=runtime;
        AccessTools.FieldRefAccess<AuraSystem,bool>("initialized")(api)=true;
        var host = new TestHost();
        var timed = EffectSpec.Parse("""
            {code:'test:lamp', duration:{type:'time',value:1000,unit:'milliseconds'},stacking:{brew:0},
             operations:[{type:'aura:emitLight'},{type:'aura:modifyStat',stat:'walkspeed',value:0.25}]}
            """);
        var permanent = timed.ToJson();
        permanent["code"]="test:permanent";
        permanent.Remove("stacking");
        permanent["duration"]=JObject.Parse("{type:'permanent'}");
        var grant = new EffectSpec(permanent);
        var oil = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","flexibility.json")));
        var stack = new ItemStack(new Item {Code=new("test:armor"), Durability=100});
        var storage = api.Storage(stack);
        storage.Add("oil",oil);
        storage.Add("dose",timed,2);
        api.ApplyDirect(host,timed,"dose");
        api.UpsertGrant(host,grant,"gift");
        runtime.Detach(host);
        var expiring = new TestHost();
        var brief = timed.ToJson();
        brief["duration"]!["value"]=200;
        api.ApplyDirect(expiring,new EffectSpec(brief),"short");
        runtime.Detach(expiring);
        var messages = new List<string>();
        var groups = new PatchGroups(messages.Add);
        var target = AccessTools.DeclaredMethod(typeof(PatchIsolationTests),nameof(Target));
        var increment = new HarmonyMethod(typeof(PatchIsolationTests),nameof(Increment));
        groups.Install("lighting", h =>
        {
            h.Patch(target, postfix:increment);
            if (Target()!=4) throw new Exception("fixture failed");
            throw new MissingMethodException("test lighting target");
        });
        check(Target()==3 && groups.Describe("lighting").Contains("MissingMethodException"),
            "partial installation rolls back earlier patches");
        groups.Install("lighting", h => throw new Exception("unexpected retry"));
        groups.Install("smithing", h => h.Patch(target,transpiler:new HarmonyMethod(typeof(PatchIsolationTests),nameof(Broken))));
        groups.Install("wearablestats", _=>throw new MissingMethodException("test wearable target"));
        groups.Install("inventory", _=>throw new MissingMethodException("test inventory target"));
        groups.Install("mapvisibility", _=>throw new MissingMethodException("test map tracker"));
        groups.Install("tooltips", _=>throw new MissingMethodException("test tooltip target"));
        using (var hooks = new GameHooks(runtime,()=>now,groups))
        {
            check(messages.Count==6 && groups.Failed("smithing") && groups.Describe("").Contains("Installed: 18, failed: 6"),
                "patch failures logged once, independent groups continue and no retries");
            int successes=0;
            groups.LogInstalled(_=>successes++);
            groups.LogInstalled(_=>successes++);
            check(successes==18 && groups.Describe("aura.durability").Contains("DamageItem"),"patch diagnostics list targets once");
            using (var client = new GameHooks(null,()=>now))
                check(ReferenceEquals(GameHooks.Patches,groups),"single player shares patch groups");
            check(ReferenceEquals(GameHooks.Patches,groups) && api.IsOperationAvailable("aura:stepHeight") &&
                !api.IsOperationAvailable("aura:actionSpeed"),"client disposal preserves server patch statuses");
            var hiddenMap=JObject.Parse("{type:'aura:hidePlayerShape',parts:['map','tag']}");
            var hiddenTag=JObject.Parse("{type:'aura:hidePlayerShape',parts:['tag']}");
            check(api.GetOperationCapability("aura:hidePlayerShape").State==OperationState.PartiallyAvailable &&
                !api.IsOperationAvailable(hiddenMap) && api.IsOperationAvailable(hiddenTag) &&
                groups.Blocker(new JObject { ["operations"]=new JArray(hiddenMap) })!=null &&
                groups.Blocker(new JObject { ["operations"]=new JArray(hiddenTag) })==null,
                "tracking hook failure affects only operations requesting map concealment");
            var walk = (JObject)oil.ToJson()["operations"]![0]!;
            var loss = (JObject)oil.ToJson()["operations"]![1]!;
            check(api.GetOperationCapability("aura:modifyItemStat").State==OperationState.PartiallyAvailable &&
                !api.IsOperationAvailable(walk) && api.IsOperationAvailable(loss),"precise item capability distinguishes wearable and wear hooks");
            check(storage.TryAdd("blocked",oil).Failure==ApplicationFailure.Unavailable &&
                storage.PreviewApplication(oil).Prediction.Failure==ApplicationFailure.Unavailable &&
                storage.IsSuppressed("oil") && storage.Get("oil")!=null &&
                ItemModifiers.Value(stack,"durabilityLoss",1,now,0)==1,"item retains unavailable coat without partial benefit or penalty");
            storage.RecordLoss(1);
            check(storage.Get("oil")?.RemainingWear==9,"available wear tracking continues during suppression");
            runtime.Restore(host,false);
            var retained = runtime.List(host,true).Single();
            check(retained.IsSuppressed && retained.PatchFailure!=null && runtime.TagCount(host,"brew")==0 &&
                runtime.Schedule.First==1100 && host.Stats.GetBlended("walkspeed")==1,"technical suppression releases slots and retains timer");
            check(api.UpsertGrant(host,grant,"gift") is {Success:true, Suppressed:true} &&
                api.UpsertGrant(host,grant,"new").Failure==ApplicationFailure.Unavailable,
                "saved grants restore suppressed and new grants fail");
            check(api.PreviewDirect(host,timed,"try").Failure==ApplicationFailure.Unavailable &&
                api.ApplyDirect(host,timed,"try").Failure==ApplicationFailure.Unavailable &&
                storage.PreviewApply("dose",host,"try").Failure==ApplicationFailure.Unavailable &&
                storage.Apply("dose",host,"try").Failure==ApplicationFailure.Unavailable && storage.Get("dose")!.Charges==2,
                "unavailable mixed effect rejects before charge consumption");
            var replacement=EffectSpec.Parse("""
                {code:'test:alternative',duration:{type:'permanent'},stacking:{brew:0},overflow:'reject',
                 operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.125}]}
                """);
            check(api.ApplyDirect(host,replacement,"other") && runtime.List(host,true).Length==3,
                "unavailable entries cannot displace or block usable alternatives");
            runtime.Remove(host,"other");
            runtime.Restore(expiring,false);
            check(runtime.List(expiring,true).Single().IsSuppressed,"brief unavailable effect restored dormant");
            runtime.Schedule.Dispatch(now+=400);
            check(runtime.List(expiring,true).Length==0 && runtime.Schedule.First==1100,
                "technically suppressed effect expires during outage");
            runtime.Detach(expiring);
            runtime.Detach(host);
        }
        using (var recovered = new GameHooks(runtime,()=>now))
        {
            check(GameHooks.Patches.Describe("").Contains("Installed: 24, failed: 0") &&
                api.IsOperationAvailable("aura:emitLight"),"clean reinstall restores all groups");
            bool supportsKnockback = typeof(CollectibleObject).GetMethod("GetKnockbackStrength",[typeof(ItemStack)]) != null;
            var knockback=JObject.Parse("{type:'aura:modifyItemStat',stat:'knockbackStrength',value:1}");
            check(api.IsOperationAvailable(knockback)==supportsKnockback &&
                api.IsOperationAvailable("aura:modifyItemStat")==supportsKnockback &&
                api.IsOperationAvailable((JObject)oil.ToJson()["operations"]![0]!),
                "item availability reflects vanilla knockback getter, present="+supportsKnockback);
            runtime.Restore(host,false);
            check(runtime.List(host,false).Single().RemainingMs==600 &&
                api.UpsertGrant(host,grant,"gift").Outcome==ApplicationOutcome.Restored &&
                storage.IsActive("oil") && storage.Get("oil")?.RemainingWear==9 &&
                host.Stats.GetBlended("walkspeed")==1.5f,"recovery restores saved grant, timed contribution and remaining wear");
            runtime.Schedule.Dispatch(now+=600);
            check(runtime.List(host,true).Length==1,"recovered effect expires on original deadline");
            runtime.Detach(host);
        }
        var damage = AccessTools.DeclaredMethod(typeof(CollectibleObject),nameof(CollectibleObject.DamageItem));
        foreach (var missing in new[]{"deflection","durability"})
        {
            var subset=new PatchGroups();
            subset.Install(missing,_=>throw new MissingMethodException());
            using var hooks=new GameHooks(runtime,()=>now,subset);
            var owners=Harmony.GetPatchInfo(damage)!.Owners;
            check(!owners.Contains("aura."+missing) && owners.Contains(missing=="deflection"?"aura.durability":"aura.deflection"),
                "armor hit identification and wear remain independent after loss of "+missing);
        }
        check(Harmony.GetPatchInfo(damage)?.Owners.Any(id=>id.StartsWith("aura."))!=true,"last side removes all Aura owners");
    }
}
