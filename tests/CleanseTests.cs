using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

internal static class CleanseTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        int arms = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var changes = new List<EffectChange>();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e,
            changes.Add, () => arms++);
        var host = new TestHost();
        var api = new AuraSystem();
        HarmonyLib.AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api) = runtime;
        var store = new EffectStorage(runtime, new TreeAttribute(), new("item","example:bottle"), () => {}, _ => {}, null);
        var antidote = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","antidote.json")));
        var all = catalog.Compile(EffectSpec.Parse("{code:'test:all',operations:[{type:'aura:cleanse'}]}"));
        EffectSpec Status(string code, int seconds, string[] tags, bool? dispellable = null, bool suspended = false)
        {
            var json = JObject.Parse("""
            {code:'test:effect',stacking:{sameEffect:5},duration:{type:'permanent'},
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}
            """);
            json["code"]="test:"+code;
            json["tags"]=new JArray(tags);
            if (seconds>0) json["duration"]=new JObject { ["type"]="time",["value"]=seconds,["unit"]="seconds" };
            if (dispellable is bool flag) json["dispellable"]=flag;
            if (suspended) json["conditions"]=JArray.Parse("[{source:'watchedAttribute',key:'locked',min:1}]");
            return new(json);
        }
        void Add(string id, EffectSpec spec, bool grant=false)
        {
            if (!runtime.Apply(host,catalog.Compile(spec),id,1,grant)) throw new Exception("Failed to apply "+id);
        }
        bool Has(string id) => runtime.List(host,true).Any(s=>s.Source==id);
        store.Add("dose",antidote,2);
        Add("beneficial",Status("good",1,["buff","poison"]));
        Add("protected",Status("immune",2,["poison"],false));
        Add("innate",Status("innate",0,["poison"]));
        check(!store.Apply("dose",host,"drink") && store.Get("dose")?.Charges==2,"no eligible poison preserves charge");
        Add("long",Status("toxin",30,["poison"]));
        Add("first",Status("toxin",10,["poison"]));
        Add("second",Status("toxin",10,["poison"]));
        Add("third",Status("toxin",10,["poison"]));
        Add("short",Status("toxin",5,["poison"]));
        Add("permanent",Status("curse",0,["poison"],true));
        Add("asleep",Status("asleep",3,["poison"],suspended:true));
        arms=0;
        changes.Clear();
        check(store.Apply("dose",host,"drink") && store.Get("dose")?.Charges==1,"one charge for multiple dispels");
        check(arms==1 && changes.Where(c=>c.Reason=="cleansed").Select(c=>c.Status.Source)
            .SequenceEqual(["short","first","second"]) && changes.Last().Reason=="instant",
            "one batch, shortest active stacks first, encounter order on ties");
        check(Has("beneficial") && Has("protected") && Has("long") && Has("third") && Has("asleep"),
            "exclusions and protected statuses do not spend the limit");
        check(api.Cleanse(host,["disease","poison","-buff"],2)==2 && Has("permanent") && Has("asleep"),
            "positive tags match any and permanent follows timed within active tier");
        check(store.Apply("dose",host,"drink") && !Has("asleep") && !Has("permanent") &&
            store.Get("dose")==null,"partial dose clears suppressed and permanent instances");
        Add("plain",Status("plain",30,[]));
        check(api.Cleanse(host,["-buff"])==1 && !Has("plain") && Has("beneficial"),"exclusion-only includes untagged");
        Add("talent",Status("grant",0,[]),true);
        Add("optional",Status("optional",0,[],true),true);
        store.Add("boots",Status("feet",0,["poison"]));
        store.Add("ring",Status("finger",0,["poison"],true));
        check(store.Link("boots",host,"feet") && store.Link("ring",host,"finger"),"linked cleanse fixtures");
        check(runtime.Apply(host,all,"all",1,false) && Has("talent") && Has("feet") && Has("protected") &&
            !Has("optional") && !Has("finger") && !Has("beneficial") && store.Get("ring")!=null,
            "cleanse all honors defaults and explicit overrides without consuming linked storage");
        check(Has("innate"),"default permanent status survives filtered and unfiltered cleansing");
        check(!runtime.Apply(host,all,"all",1,false) && api.Cleanse(host)==0,"direct no-op returns false or zero");
        var other = new TestHost();
        runtime.Apply(other,catalog.Compile(Status("elsewhere",10,[])),"remote",1,false);
        Add("expired",Status("expired",1,[]));
        now=1001;
        check(api.Cleanse(host)==0 && runtime.List(other,true).Length==1,"skip expired and other recipients");
        runtime.Detach(host);
        runtime.Restore(host,false);
        check(Has("innate") && Has("protected") && api.Cleanse(host)==0,"protected effect survives restore without dispelled copies");
        foreach (var invalid in new[] {"count:0","count:-1","count:1.5","count:null","tags:[]","tags:['-']",
            "tags:['--buff']","tags:'poison'","tags:[null]","amount:2"})
        {
            bool refused=false;
            try { catalog.Compile(EffectSpec.Parse("{code:'test:x',operations:[{type:'aura:cleanse',"+invalid+"}]}")); }
            catch (ArgumentException) { refused=true; }
            check(refused,"reject invalid cleanse "+invalid);
        }
        var invalidFlag=Status("invalid",0,[]).ToJson();
        invalidFlag["dispellable"]="true";
        try { catalog.Compile(new(invalidFlag)); throw new Exception("invalid dispellable accepted"); }
        catch (ArgumentException) { check(true,"dispellable requires boolean"); }
    }
}
