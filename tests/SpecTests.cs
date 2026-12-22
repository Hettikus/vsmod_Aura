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
        catalog.CloseRegistration();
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
        void Invalid(Action a, string message)
        {
            try { a(); } catch(ArgumentException) { check(true,message); return; }
            throw new Exception(message);
        }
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
        check(storage.Apply("drink",host,"dose") && HealingProbe.Total==7 && storage.Get("drink")!.Charges==1 &&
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
        check(!storage.Apply("rejected",host,"third") && storage.Get("rejected")!.Charges==1,"rejection refunds charge");
        runtime.Remove(host,"other");
        runtime.Remove(host,"brew");
        var repeat = Edit(brew,j=>j["stacking"]!["sameEffect"]=1);
        check(Apply(repeat,"same") && Apply(repeat,"same") && Live().Length==2 &&
            runtime.TagCount(host,"brew")==1 && runtime.Limit(host,brew.Code)==2,"implicit identity counted separately");
        runtime.Remove(host,"same");
        storage.Add("feet",boots);
        var amulet = Edit(boots,j=>j["code"]="example:amulet");
        check(storage.Link("feet",host,"slot") && storage.Link("feet",host,"slot") && Near(1.1f) &&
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

    private sealed class HealingProbe : IInstantOperation
    {
        public static float Total;
        private int amount;
        public void Configure(JObject settings,bool periodic) => amount=(int)settings["amount"]!;
        public bool CanApply(Entity host) => amount>0;
        public void ApplyOnce(Entity host, float magnitudeFactor) => Total+=amount*magnitudeFactor;
    }
}
