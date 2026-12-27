using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

internal static class SpecTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 5000;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        catalog.Register<HealingProbe>("example:restoreHealth");
        catalog.Register<ExampleMod.ToolYield>("example:toolYield");
        catalog.Register<ExampleMod.StationSpeed>("example:stationSpeed");
        catalog.Register<CombatApiTests.ReactionProbe>("example:credit");
        catalog.Presentations.Register("example:signal",PresentationHost.Entity,null);
        catalog.Presentations.Register("example:wardAnimation",PresentationHost.Block,null);
        catalog.CloseRegistration();
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"specs"),"*.json"))
            catalog.Compile(EffectSpec.Parse(File.ReadAllText(file)));
        check(true,"all editor examples compile with the example provider");
        var invalid = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"invalid-effects.json")));
        foreach (var entry in invalid.Properties())
        {
            try { catalog.Compile(new EffectSpec((JObject)entry.Value.DeepClone())); }
            catch (AuraValidationException) { check(true,"shared invalid example rejected: "+entry.Name); continue; }
            throw new Exception("Runtime accepted invalid example "+entry.Name);
        }
        Effects Make() => new(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var runtime = Make();
        var host = new TestHost();
        int dirty = 0;
        EffectStorage View(ITreeAttribute owner) =>
            new(runtime, owner, new("item","example:bottle"), () => dirty++, _ => {}, ["glass"]);
        var stack = new ItemStack(new Item { Code = new AssetLocation("example:bottle") }, 2);
        var storage = View(stack.Attributes);
        EffectSpec Sample(string name) => EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "specs", name+".json")));
        var brew = Sample("brew");
        var boots = Sample("boots");
        var talent = Sample("talent");
        var heal = Sample("heal");
        EffectSpec Edit(EffectSpec spec, Action<JObject> edit)
        {
            var j = spec.ToJson();
            edit(j);
            return new(j);
        }
        bool Apply(EffectSpec spec, string source, bool grant=false, int tier=1) =>
            runtime.Apply(host, catalog.Compile(spec), source, tier, grant);
        EffectStatus[] Live() => runtime.List(host,false);
        EffectStatus[] All() => runtime.List(host,true);
        bool Near(float n) => Math.Abs(host.Stats.GetBlended("walkspeed")-n)<.00001;
        // A grant can change its operations without changing its identity.
        {
            var target = new TestHost();
            var plain = Edit(talent, j => j["operations"] = JArray.Parse(
                "[{type:'aura:modifyStat',stat:'walkspeed',value:0.01}]"));
            var multi = Edit(talent, j =>
            {
                j["tags"] = new JArray("talent");
                ((JArray)j["operations"]!).Add(JObject.Parse(
                    "{type:'aura:modifyStackLimit',effect:'example:dose',value:3}"));
            });
            bool Grant(EffectSpec spec, int tier=1) =>
                runtime.Apply(target,catalog.Compile(spec),"skill",tier,true);
            int Limit() => runtime.TagLimit(target,"brew") ?? 0;
            check(runtime.SetModifier(target,"brew","external",2,true) && Grant(plain) && Limit()==3,
                "external capacity without a provider");
            check(Grant(multi) && Limit()==4 && runtime.Limit(target,"example:dose")==4 &&
                runtime.TagLimit(host,"brew")==1,"grant gains two scoped limits on one host");
            check(Grant(multi,2) && Limit()==5 && runtime.Limit(target,"example:dose")==4,
                "tier update counts provider once");
            check(runtime.Enable(target,"skill",false) && Limit()==3 &&
                runtime.Enable(target,"skill",true) && Limit()==5,"disabled provider retains registration");
            var immunity = catalog.Compile(EffectSpec.Parse("""
                {code:'example:blockskill',duration:{type:'permanent'},
                 operations:[{type:'aura:effectImmunity',tags:['talent']}]}
                """));
            check(runtime.Apply(target,immunity,"ward",1,true) && Limit()==3 &&
                runtime.Limit(target,"example:dose")==1,"immune provider contributes no limits");
            runtime.Remove(target,"ward");
            check(Limit()==5 && Grant(plain) && Limit()==3 && runtime.Limit(target,"example:dose")==1,
                "unsuppressed grant can lose provider status");
            check(Grant(multi) && Limit()==4,"grant regains provider status once");
            runtime.Remove(target,"skill");
            check(Limit()==3 && runtime.Limit(target,"example:dose")==1,"removing last provider keeps external limit");
            check(runtime.Apply(target,catalog.Compile(multi),"standalone",1,false) && Limit()==4,
                "standalone provider applies");
            runtime.Detach(target);
            check(Limit()==1,"detaching releases provider and external limits");
            runtime.Restore(target,false);
            check(Limit()==2 && runtime.Limit(target,"example:dose")==4,"restore indexes each provider once");
            runtime.Detach(target);
        }
        void Invalid(Action a, string message)
        {
            try { a(); } catch(ArgumentException) { check(true,message); return; }
            throw new Exception(message);
        }
        var original = JObject.Parse("""
            {code:'example:dose', tags:['speed','buff'], stacking:{brew:1},
             duration:{type:'time',unit:'seconds',value:60.0},
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.2},
                         {type:'aura:modifyStat',stat:'sample',value:10.0}]}
            """);
        var dose = new EffectSpec(original);
        var equivalent = EffectSpec.Parse("""
            {operations:[{value:0.20,stat:'walkspeed',type:'aura:modifyStat'},
                         {value:10,stat:'sample',type:'aura:modifyStat'}],
             duration:{value:60,unit:'seconds',type:'time'}, stacking:{brew:1},
             tags:['buff','speed'],code:'example:dose'}
            """);
        check(dose.Json == equivalent.Json && (string?)original["tags"]![0] == "speed" &&
            original["operations"]![1]!["value"]!.Type == JTokenType.Float, "canonical JSON preserves provider input");
        var bottle = new Item { Code = new("example:bottle"), MaxStackSize = 16 };
        var world = SurvivalTests.Stub.Create<IWorldAccessor>(_ => null);
        HarmonyLib.AccessTools.FieldRefAccess<CollectibleObject, ICoreAPI>("api")(bottle) =
            SurvivalTests.Stub.Create<ICoreAPI>(method => method == "get_World" ? world : null);
        ItemStack Bottle(EffectSpec spec, int charges = 1)
        {
            var result = new ItemStack(bottle, 1);
            View(result.Attributes).Add("dose", spec, charges);
            return result;
        }
        var first = Bottle(dose);
        bool Merges(ItemStack candidate) => bottle.GetMergableQuantity(first, candidate, EnumMergePriority.AutoMerge) == 1;
        check(Merges(Bottle(equivalent)), "vanilla merges equivalent stored doses");
        check(!Merges(Bottle(Edit(dose, j => j["stacking"]!["brew"] = 0))) &&
            !Merges(Bottle(Edit(dose, j => j["duration"]!["value"] = 61))) &&
            !Merges(Bottle(Edit(dose, j => j["operations"]![1]!["value"] = 10.00001))) &&
            !Merges(Bottle(dose, 2)), "vanilla separates different stacking, duration, strength and charges");
        var reversed = Bottle(Edit(dose, j => j["operations"] = new JArray(j["operations"]!.Children().Reverse())));
        var restoredDose = View(reversed.Clone().Attributes).Get("dose")!.Spec;
        check(!Merges(reversed) && (string?)restoredDose.ToJson()["operations"]![0]!["stat"] == "sample",
            "operation order survives storage and affects merging");
        var testStore = View(new TreeAttribute());
        var denied = Edit(heal, j => j["operations"]![0]!["amount"] = 0);
        check(testStore.TryAdd("deny", denied, 1).Outcome == ApplicationOutcome.Stored &&
            testStore.TryAdd("deny", denied).Failure == ApplicationFailure.SourceConflict, "passive storage and duplicate result");
        var refusal = testStore.Apply("deny", host, "first");
        check(!refusal && refusal.Failure == ApplicationFailure.OperationRejected && refusal.Details == null &&
            refusal.CustomReason == "example:empty" && testStore.Get("deny")!.Charges == 1, "custom reason without debug and refund");
        var gated = Edit(heal, j => j["conditions"] = JArray.Parse("[{source:'entityAttribute',key:'level',min:5}]"));
        testStore.TrySet(new("deny", gated, Charges:1));
        runtime.DetailedReports = true;
        var gate = testStore.Apply("deny", host, "gate");
        check(gate.Failure == ApplicationFailure.ConditionsFailed && gate.Details?.FailedConditionIndex == 0 &&
            testStore.Get("deny")!.Charges == 1, "server details include condition index and refund");
        runtime.DetailedReports = false;
        check(testStore.Link("missing", host, "missing").Failure == ApplicationFailure.EffectMissing,
            "missing link result");
        Invalid(() => testStore.TryAdd("invalid",Edit(heal,j=>j["operations"]![0]!["type"]="example:missing")),
            "invalid specifications still throw from TryAdd");
        dirty = 0;
        var recall = Sample("recall-spawn");
        check(!Apply(recall, "spawn") && !Apply(Sample("recall-last-death"), "death"),
            "recall requires a server player");
        Invalid(() => catalog.Compile(Edit(recall, j => j["operations"]![0]!["destination"]="other")),
            "reject unknown teleport destination");
        Invalid(() => catalog.Compile(Edit(recall, j => j["duration"]=new JObject { ["type"]="permanent" })),
            "teleport is instant only");
        check(Teleport.NormalWorld(0, new(10, 120, 10)) && !Teleport.NormalWorld(2, new(10, 120, 10)) &&
              !Teleport.NormalWorld(0, new(10, 2 * Vintagestory.API.MathTools.BlockPos.DimensionBoundary + 120, 10)),
            "block recall both from and to other dimensions");
        Invalid(() => catalog.Compile(Edit(brew, j => j["inheritFrom"]="example:base")), "reject inherited definitions");
        Invalid(() => catalog.Compile(Edit(brew, j => j["effects"]=j["operations"])), "reject obsolete operation field");
        Invalid(() => catalog.Compile(Edit(brew, j => j["stacking"]!["sameEffect"]=JObject.Parse("{limit:2}"))),
            "reject nested stacking rules");
        Invalid(() => catalog.Register<HealingProbe>("example:late"), "operation registration closes after startup");
        var incomplete = new TestHost();
        var root = incomplete.Attributes.GetOrAddTreeAttribute("aura");
        root.SetInt("schemaVersion",1);
        var rows = root.GetOrAddTreeAttribute("instances");
        var record = rows.GetOrAddTreeAttribute("incomplete");
        record.SetString("code",brew.Code);
        record.SetString("source","old");
        runtime.Restore(incomplete,false);
        check(!rows.HasAttribute("incomplete") && runtime.List(incomplete,true).Length==0,
            "code alone cannot resurrect an effect");
        storage.Add("drink",heal,2);
        check(dirty==1 && runtime.Schedule.First==null && Live().Length==0 && HealingProbe.Total==0,"storage is passive");
        var split = View(stack.Clone().Attributes);
        check(storage.Apply("drink",host,"dose").Outcome == ApplicationOutcome.Executed && HealingProbe.Total==7 && storage.Get("drink")!.Charges==1 &&
            split.Get("drink")!.Charges==2, "independent attribute copies on split");
        var stronger = Edit(heal, j => j["operations"]![0]!["amount"]=10);
        storage.Set(storage.Get("drink")! with { Spec=stronger });
        check(storage.Apply("drink",host,"dose") && HealingProbe.Total==17 && storage.Get("drink")==null &&
            All().Length==0 && runtime.Schedule.First==null, "same operation with distinct potion values leaves no state");
        storage.Add("short",brew,lifetime:1,unit:"seconds");
        now+=1000;
        check(runtime.Schedule.First==null && !storage.Apply("short",host,"short") && storage.List().Length==0,"lazy storage expiry");
        storage.Add("drink",brew,1);
        check(storage.Apply("drink",host,"brew") && storage.List().Length==0 && Near(1.2f) &&
            Live().Single().Spec!.Json==brew.Json, "snapshot survives item consumption");
        var ordinary = Edit(brew,j=>{j["code"]="example:other";j["stacking"]!["brew"]=0;});
        check(Apply(ordinary,"other") && runtime.TagCount(host,"brew")==2 && Near(1.4f),"inline tag bonus first");
        runtime.Detach(host);
        runtime=Make();
        storage=View(stack.Attributes);
        runtime.Restore(host,false);
        check(Live().Length==2 && Near(1.4f) && runtime.TagLimit(host,"brew")==2, "recompile snapshots without definitions");
        runtime.Remove(host,"brew");
        check(Apply(brew,"brew") && Live().Length==2,"inline tag bonus second");
        var weak = Edit(brew,j=>{j["stacking"]!["brew"]=0;j["operations"]![0]!["value"]=.05;});
        check(Apply(weak,"brew") && Live().Single().Code==ordinary.Code && All().Length==2,"refresh loses former permissions");
        check(Apply(talent,"skill",true) && Live().Length==3 && Near(1.25f),"inline talent enables waiting instance");
        check(Apply(talent,"skill",true,2) && runtime.TagLimit(host,"brew")==3 && All().Length==3,"inline tier change");
        check(Apply(talent,"skill",true,0) && Live().Length==1 && All().Length==2,"inline tier reset");
        var rejected = Edit(ordinary,j=>{j["code"]="example:third";j["overflow"]="reject";});
        storage.Add("rejected",rejected,1);
        var failed = storage.Apply("rejected",host,"third",details:true);
        check(!failed && failed.Failure == ApplicationFailure.StackLimitReached && failed.Details?.BlockingStackTag == "brew"
            && storage.Get("rejected")!.Charges==1,"rejection explains tag and refunds charge");
        runtime.Remove(host,"other");
        runtime.Remove(host,"brew");
        var repeat = Edit(brew,j=>j["stacking"]!["sameEffect"]=1);
        check(Apply(repeat,"same") && runtime.Apply(host,catalog.Compile(repeat),"same",1,false).Outcome == ApplicationOutcome.Stacked && Live().Length==2 &&
            runtime.TagCount(host,"brew")==1 && runtime.Limit(host,brew.Code)==2,"implicit identity counted separately");
        runtime.Remove(host,"same");
        storage.Add("feet",boots);
        var amulet = Edit(boots,j=>j["code"]="example:amulet");
        check(storage.Link("feet",host,"slot") && storage.Link("feet",host,"slot").Outcome == ApplicationOutcome.Unchanged && Near(1.1f) &&
            All().Length==1,"linked provider idempotence");
        var old = Live().Single().Id;
        storage.Set(storage.Get("feet")! with { Spec=Edit(boots,j=>j["operations"]![0]!["value"]=.03) });
        check(Near(1.03f) && Live().Single().Id==old,"storage changes update links in place");
        check(Apply(amulet,"amulet",true) && Live().Single().Code==amulet.Code &&
            All().Single(e=>e.Id==old).IsSuppressed && Near(1.1f),"permanent displacement suppresses");
        runtime.Detach(host);
        runtime.Restore(host,true);
        check(All().Length==0 && storage.Link("feet",host,"slot") && Apply(amulet,"amulet",true) &&
            Live().Single().Code==amulet.Code,"reconfirm providers after restore");
        runtime.Remove(host,"amulet");
        check(Live().Single().Id==old && Near(1.03f), "suppressed equipment restored");
        check(runtime.Unlink(host,"slot") && Near(1) && storage.Get("feet")!=null,"unlink preserves storage");
        storage.Link("feet",host,"slot");
        storage.Remove("feet");
        check(All().Length==0 && Near(1),"remove stored effect unlinks");
        storage.Add("expiry",boots,lifetime:10);
        storage.Link("expiry",host,"slot");
        now+=10;
        runtime.Schedule.Dispatch(now);
        check(Near(1) && All().Length==0 && storage.Get("expiry")==null,"linked storage lifetime");
        Invalid(()=>storage.Add("bad",Edit(heal,j=>j["excludedHostTags"]=new JArray("glass"))),"host exclusion");
        Invalid(()=>catalog.Compile(Edit(brew,j=>j["stacking"]!["brew"]=-1)),"no negative instance permissions");
        Invalid(()=>catalog.Compile(Edit(brew,j=>j["operations"]![0]!["type"]="foo:missing")),"unknown operation");
        var block = new AuraStorageBehavior(null!);
        View(block.Attributes).Add("altar", boots);
        var tree = new TreeAttribute();
        block.ToTreeAttributes(tree);
        var restored = new AuraStorageBehavior(null!);
        restored.FromTreeAttributes(tree,null!);
        check(View(restored.Attributes).Get("altar")!.Spec.Json==boots.Json,"block behavior round trip");
        check(runtime.SetModifier(host,"arbitrary","source",2,true) && runtime.TagLimit(host,"arbitrary")==3,"unregistered target bonus");
        var playerStorage = View(host.Attributes);
        playerStorage.Add("reserved",brew,lifetime:100);
        host.Attributes.GetTreeAttribute(EffectStorage.Key)!.SetLong("checkpoint",now);
        runtime.Detach(host);
        now += 9000;
        runtime.Restore(host,true);
        check(playerStorage.Get("reserved")!.ExpiresAtMs == now+100,"passive player deadline freezes offline");
        runtime.Uninstall([host]);
        runtime.Resume();
        check(storage.List().Length==0, "generation invalidates stored effects");
    }

    private sealed class HealingProbe : IInstantRejectionReason
    {
        public static float Total;
        private int amount;
        public void Configure(JObject settings,bool periodic) => amount=(int)settings["amount"]!;
        public bool CanApply(Entity host) => amount>0;
        public string GetRejectionReason(Entity host) => "example:empty";
        public void ApplyOnce(Entity host, float magnitudeFactor) => Total+=amount*magnitudeFactor;
    }
}
