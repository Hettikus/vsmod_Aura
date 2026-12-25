using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

internal static class NumericInputTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        long now = 0;
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new SurvivalTests.Subject();
        var watched = host.WatchedAttributes;
        var hunger = watched.GetOrAddTreeAttribute("hunger");
        var health = watched.GetOrAddTreeAttribute("health");
        JObject Sample(string name) => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        bool Apply(JObject data) => effects.Apply(host,catalog.Compile(new(data)),"input",1,false);
        bool Near(string stat,double n) => Math.Abs(host.Stats.GetBlended(stat)-n)<.00001;
        const string melee = "meleeWeaponsDamage", speed = "walkspeed";
        int listeners = watched.OnModified.Count;
        var curve = JObject.Parse("{source:'durability',zeroEffectAt:10,fullEffectAt:30}");
        check(Scaling.Read(curve)!.Normalize(15)==0.25,"omitted exponent remains linear");
        foreach (var (power,expected) in new[]{(0.5,0.5),(1d,0.25),(2d,0.0625),(3d,0.015625),(4d,1d/256)})
        {
            curve["exponent"]=power;
            var forward = Scaling.Read(curve)!;
            var reverse = Scaling.Read(new JObject(curve) {["zeroEffectAt"]=30,["fullEffectAt"]=10})!;
            check(forward.Normalize(15)==expected && reverse.Normalize(25)==expected &&
                forward.Normalize(10)==0 && forward.Normalize(30)==1 && reverse.Normalize(30)==0 && reverse.Normalize(10)==1 &&
                forward.Normalize(0)==0 && forward.Normalize(40)==1 && reverse.Normalize(0)==1 && reverse.Normalize(40)==0 &&
                reverse.Normalize(double.NaN)==0 && reverse.Normalize(double.NegativeInfinity)==0,
                "power after normalization, reversal and clamping "+power);
        }
        foreach (var bad in new JToken[]{0,-1,"2",true,JValue.CreateNull(),double.NaN,double.PositiveInfinity})
        {
            curve["exponent"]=bad;
            bool rejected=false;
            try { Scaling.Read(curve); } catch (ArgumentException) { rejected=true; }
            check(rejected,"reject invalid scaling exponent "+bad);
        }
        var fury=Sample("low-health-fury");
        health.SetFloat("currenthealth",10);
        health.SetFloat("maxhealth",20);
        var preview=effects.Preview(host,catalog.Compile(new(fury)),"input",1,false,false);
        check(preview.Values.Single().Value==0.125 && Apply(fury) && Near(melee,1.125) &&
            watched.OnModified.Count==listeners+1 && effects.Schedule.First==null,"quadratic health preview matches live bonus without polling");
        health.SetFloat("currenthealth",5);
        watched.MarkPathDirty("health");
        check(Near(melee,1.28125),"quadratic health update");
        effects.Detach(host);
        effects.Restore(host,false);
        check(Near(melee,1.28125),"power survives save and restore");
        effects.Remove(host,"input");
        hunger.SetFloat("proteinLevel",750);
        hunger.SetFloat("maxsaturation",1500);
        check(Apply(Sample("protein-strength")) && Near(melee,1.15) && effects.Schedule.First == null &&
            watched.OnModified.Count == listeners+1,"same-root ratio uses one listener and no polling");
        hunger.SetFloat("maxsaturation",1000);
        watched.MarkPathDirty("hunger");
        effects.Schedule.Dispatch(now = 999);
        check(Near(melee,1.15) && effects.Schedule.First == 1000,"nutrition scaling waits for one second");
        effects.Schedule.Dispatch(now = 1000);
        check(Near(melee,1.225) && effects.Schedule.Count == 0,"changed nutrition maximum rescales once");
        hunger.SetFloat("proteinLevel",1000);
        watched.MarkPathDirty("hunger/proteinLevel");
        effects.Schedule.Dispatch(now += 1000);
        check(Near(melee,1.3),"nested dirty path rescales");
        watched.MarkPathDirty("hunger");
        effects.Detach(host);
        check(effects.Schedule.Count == 0,"detach cancels last pending scale");
        check(watched.OnModified.Count == listeners && Near(melee,1),"ratio listeners detached");
        effects.Restore(host,false);
        check(Near(melee,1.3) && watched.OnModified.Count == listeners+1,"restore rebinds paths");
        effects.Remove(host,"input");
        health.SetFloat("currenthealth",5);
        health.SetFloat("maxhealth",20);
        check(Apply(Sample("last-stand")) && Near(speed,1),"missing nested condition suspends");
        hunger.SetFloat("grainLevel",500);
        watched.MarkPathDirty("hunger");
        check(Near(speed,1.15),"normalized condition boundary and reverse health scaling");
        foreach (var invalid in new[]{0d,-1,double.NaN,double.PositiveInfinity})
        {
            health.SetDouble("maxhealth",invalid);
            watched.MarkPathDirty("health");
            check(Near(speed,1),"invalid divisor neutral for reverse curve "+invalid);
        }
        health.SetString("maxhealth","20");
        watched.MarkPathDirty("health");
        check(Near(speed,1),"string divisor is not numeric");
        health.SetLong("maxhealth",10);
        watched.MarkPathDirty("health");
        check(Near(speed,1.1),"valid denominator restores reverse scaling");
        hunger.SetFloat("maxsaturation",0);
        watched.MarkPathDirty("hunger");
        check(Near(speed,1) && effects.List(host,true).Single().IsSuppressed,"zero condition divisor fails closed");
        effects.Remove(host,"input");

        var data = Sample("protein-strength");
        var scale = (JObject)data["operations"]![0]!["scaling"]!;
        scale["key"]="mod:pool.nested.amount";
        scale["relativeTo"]="limits.maximum";
        var limits = watched.GetOrAddTreeAttribute("limits");
        limits.SetInt("maximum",8);
        var pool = watched.GetOrAddTreeAttribute("mod:pool").GetOrAddTreeAttribute("nested");
        pool.SetInt("amount",2);
        data["conditions"]=new JArray(new JObject(scale) { ["min"]=0.25 });
        check(Apply(data) && Near(melee,1.075),"two-root nested condition and scaling");
        limits.SetInt("maximum",16);
        watched.MarkPathDirty("limits");
        check(Near(melee,1),"second watched root suspends");
        pool.SetLong("amount",8);
        watched.MarkPathDirty("mod:pool");
        check(Near(melee,1.15),"first watched root resumes");
        limits.SetInt("maximum",8);
        watched.MarkPathDirty("limits");
        check(Near(melee,1.3),"denominator-only change updates while active");
        watched.SetInt("mod:pool",4);
        check(Near(melee,1),"non-tree ancestor safely invalidates");
        effects.Remove(host,"input");
        check(watched.OnModified.Count==listeners,"both roots released");

        scale["source"]="entityAttribute";
        data["conditions"]=new JArray(new JObject(scale) { ["max"]=0.5 });
        var meter = host.Attributes.GetOrAddTreeAttribute("mod:pool").GetOrAddTreeAttribute("nested");
        meter.SetDouble("amount",1);
        var max = host.Attributes.GetOrAddTreeAttribute("limits");
        max.SetInt("maximum",4);
        check(Apply(data) && Near(melee,1.075),"private entity ratio");
        meter.SetInt("amount",2);
        effects.RefreshEntity(host,"mod:pool.nested");
        check(Near(melee,1.15),"notify intermediate parent");
        max.SetFloat("maximum",2);
        effects.RefreshEntity(host,"limits.maximum");
        check(Near(melee,1),"notify denominator leaf suspends");
        max.SetFloat("maximum",8);
        effects.RefreshEntity(host,"limits");
        check(Near(melee,1.075),"notify root resumes");
        effects.Remove(host,"input");

        scale["source"]="stackAttribute";
        data["conditions"]=new JArray(new JObject(scale) { ["min"]=0.5 });
        var stack = new ItemStack(new Item { Code=new("example:tool") });
        var storage = new EffectStorage(effects,stack.Attributes,new("item","example:tool"),()=>{},_=>{},null,stack);
        stack.Attributes.GetOrAddTreeAttribute("mod:pool").GetOrAddTreeAttribute("nested").SetInt("amount",4);
        var cap = stack.Attributes.GetOrAddTreeAttribute("limits");
        cap.SetInt("maximum",8);
        storage.Add("holder",new(data));
        check(storage.Link("holder",host,"input") && Near(melee,1.15),"linked nested item ratio");
        cap.SetInt("maximum",16);
        effects.RefreshItem(stack);
        check(Near(melee,1) && storage.Apply("holder",host,"dose",details:true) is {Failure:ApplicationFailure.ConditionsFailed,Details.FailedConditionIndex:0},"item denominator gates link and dose");
        effects.Remove(host,"input");
        cap.SetInt("maximum",4);
        check(storage.Apply("holder",host,"input") && Near(melee,1.3),"snapshot samples ratio");
        cap.SetInt("maximum",16);
        effects.RefreshItem(stack);
        check(Near(melee,1.3),"snapshot remains independent");
        effects.Remove(host,"input");
        var craft = Sample("craftsmanship");
        craft["operations"]![0]!["scaling"]=scale.DeepClone();
        craft["conditions"]=data["conditions"]!.DeepClone();
        storage.Add("craft",new(craft));
        double Attack() => ItemModifiers.Value(stack,"attackPower",5,0,0);
        check(Attack()==5,"pure item gate fails below threshold");
        cap.SetInt("maximum",8);
        check(Attack()==7,"pure item gate and scaling use nested ratio");
        var modifier = new ModifyItemStat();
        modifier.Configure(JObject.Parse("""
            {type:'aura:modifyItemStat',stat:'attackPower',operation:'multiply',value:0.5,
             scaling:{source:'stackAttribute',key:'mod:pool.nested.amount',fullEffectAt:8,exponent:2}}
            """),false);
        check(modifier.Apply(stack,8)==7,"power scales item multiplier around one");
        scale.Remove("relativeTo");
        scale["fullEffectAt"]=8;
        check(Scaling.Read(scale)!.Factor(stack,null)==0.5,"absolute nested key uses raw units");

        foreach (var invalid in new[]{"source:'entityAttribute',key:'a..b'","source:'watchedAttribute',key:'a',relativeTo:3",
            "source:'stackAttribute',key:'a',relativeTo:'a.'","source:'durability',relativeTo:'limit'",
            "source:'watchedAttribute',key:'stats.foo'","source:'watchedAttribute',key:'x',relativeTo:'stats.max'"})
        {
            bool refused = false;
            try { Scaling.Read(JObject.Parse("{"+invalid+"}")); } catch (ArgumentException) { refused = true; }
            check(refused,"invalid scaling "+invalid);
            refused = false;
            try { Condition.Read(JArray.Parse("[{"+invalid+",min:1}]"),[new ModifyStat()]); }
            catch (ArgumentException) { refused = true; }
            check(refused,"invalid condition "+invalid);
        }
    }
}
