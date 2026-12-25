using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

internal static class WatchedAttributeTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var changes=new List<EffectChange>();
        var runtime=new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,changes.Add,()=>{});
        var host=new TestHost();
        var root=host.WatchedAttributes;
        var sample=EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","protein-dose.json")));
        Definition Build(string key,string operation, JToken value)
        {
            var json=sample.ToJson();
            var op=json["operations"]![0]!;
            op["key"]=key;
            op["operation"]=operation;
            op["value"]=value;
            json["tags"]=new JArray("test");
            return catalog.Compile(new(json));
        }
        bool Apply(Definition def)=>runtime.Apply(host,def,"test:dose",1,false);
        bool Write(string key,string op,JToken value)=>Apply(Build(key,op,value));
        void Reject(Action f)
        {
            try { f(); } catch(ArgumentException) {check(true,"invalid watched write rejected");return;}
            throw new Exception("Invalid watched write accepted");
        }
        foreach(var key in new[]{"","hunger..proteinLevel","stats.walkspeed","aura:smithingSpeed"})
            Reject(()=>Build(key,"add",1));
        Reject(()=>Build("k","multiply",true));
        Reject(()=>Build("k","set","100"));
        Reject(()=>Build("k","subtract",2));
        foreach(bool interval in new[]{true,false})
        {
            var json=sample.ToJson();
            json["duration"]=JObject.Parse("{type:'permanent'}");
            if (interval) json["trigger"]=JObject.Parse("{type:'interval',value:1,unit:'seconds'}");
            Reject(()=>catalog.Compile(new(json)));
        }

        var storage=new EffectStorage(runtime,new TreeAttribute(),new("item","example:bottle"),()=>{},_=>{},null);
        storage.Add("dose",sample,charges:2);
        check(!storage.Apply("dose",host,"dose") && storage.Get("dose")!.Charges==2 &&
            !root.HasAttribute("hunger") && changes.Count==0,"missing watched parent leaves charges and tree unchanged");
        var hunger=root.GetOrAddTreeAttribute("hunger");
        hunger.SetFloat("proteinLevel",75);
        check(!storage.Apply("dose",host,"dose") && storage.Get("dose")!.Charges==2,"missing capacity rejects dose");
        hunger.SetFloat("maxsaturation",1500);
        hunger.SetInt("other",55);
        int notifications=0;
        root.RegisterModifiedListener("hunger",()=>notifications++);
        check(storage.Apply("dose",host,"dose") && storage.Get("dose")!.Charges==1 && notifications==1 &&
            hunger.GetFloat("proteinLevel")==175 && hunger.GetInt("other")==55 && changes.Single().Reason=="instant" &&
            runtime.Schedule.Count==0 && runtime.List(host,true).Length==0,"one nested notification, one charge and no retained operation");
        check(!Write("hunger.proteinlevel","set",1) && !Write("hunger.other.x","set",1) &&
            !Write("hunger.proteinLevel","set",175) && !Write("hunger","set",10) && notifications==1,
            "wrong case, scalar parent, unchanged value and subtree rejected");
        hunger.SetFloat("maxsaturation",200);
        check(storage.Apply("dose",host,"dose") && hunger.GetFloat("proteinLevel")==200 && notifications==2,
            "same stored dose uses changed capacity");
        storage.Add("full",sample,charges:1);
        check(!storage.Apply("full",host,"dose") && storage.Get("full")!.Charges==1 && notifications==2,
            "capped no-op preserves charge and skips notification");
        hunger.SetFloat("maxsaturation",float.NaN);
        check(!Write("hunger.proteinLevel","add",10),"invalid capacity rejected");
        hunger.SetFloat("maxsaturation",1500);
        hunger.SetFloat("proteinLevel",175);
        foreach (var key in new[]{"currentsaturation","fruitLevel","vegetableLevel","grainLevel","dairyLevel"})
        {
            hunger.SetFloat(key,1);
            check(Write("hunger."+key,"set",2000) && hunger.GetFloat(key)==1500,"nutrition and hunger caps");
        }
        foreach (var key in new[]{"health","oxygen"})
        {
            var tree=root.GetOrAddTreeAttribute(key);
            tree.SetFloat("max"+key,45);
            tree.SetFloat("current"+key,10);
            check(Write(key+".current"+key,"multiply",5) && tree.GetFloat("current"+key)==45,"live capacity");
        }
        foreach (var (key,max) in new[]{("intoxication",1.1f),("psychedelic",2f),("wetness",1f),("freezingEffectStrength",1f)})
        {
            root.SetFloat(key,.1f);
            check(Write(key,"add",-1) && root.GetFloat(key)==0 && Write(key,"set",3) &&
                root.GetFloat(key)==max && !Write(key,"add",1),"fixed vanilla bounds");
        }
        root.SetDouble("temporalStability",.9);
        check(Write("temporalStability","add",1) && root.GetDouble("temporalStability")==1 &&
            Write("temporalStability","multiply",-1) && root.GetDouble("temporalStability")==0,"double stability bounds");
        hunger.SetFloat("intoxication",1);
        check(Write("hunger.intoxication","add",3) && hunger.GetFloat("intoxication")==4,"only exact paths are bounded");
        root.SetLong("id",9007199254740993L);
        int idChanges=0;
        root.RegisterModifiedListener("id",()=>idChanges++);
        check(Write("id","add",1) && root.GetLong("id")==9007199254740994L && idChanges==1 &&
            Write("id","set",long.MaxValue) && !Write("id","add",1) && root.GetLong("id")==long.MaxValue && idChanges==2,
            "full 64-bit precision, top-level sync and overflow rejection");
        root.SetInt("n",-5);
        check(Write("n","multiply",1.5) && root.GetInt("n")==-8 && !Write("n","set",long.MaxValue),"integer delta rounding and bounds");
        root.SetDouble("ratio",.4);
        root.SetBool("flag",false);
        root.SetString("text","unchanged");
        check(Write("ratio","multiply",2) && root.GetDouble("ratio")==.8 &&
            Write("flag","set",true) && root.GetBool("flag") && !Write("flag","set",0) &&
            !Write("text","add",1) && !Write("ratio","set",true),"typed numeric and boolean writes");
        root.SetFloat("huge",float.MaxValue);
        check(!Write("huge","multiply",2) && root.GetFloat("huge")==float.MaxValue,"nonfinite float result rejected");
        var gate=catalog.Compile(EffectSpec.Parse("""
        {code:'test:gate',duration:{type:'permanent'},conditions:[{source:'watchedAttribute',key:'hunger.proteinLevel',min:200}],
        operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.25}]}
        """));
        var ward=catalog.Compile(EffectSpec.Parse("""
        {code:'test:ward',duration:{type:'permanent'},operations:[{type:'aura:effectResistance',tags:['test'],magnitude:0.5}]}
        """));
        runtime.Apply(host,gate,"gate",1,false);
        runtime.Apply(host,ward,"ward",1,false);
        check(host.Stats.GetBlended("walkspeed")==1 && Write("hunger.proteinLevel","add",100) &&
            hunger.GetFloat("proteinLevel")==225 && host.Stats.GetBlended("walkspeed")==1.25f,
            "resisted nested write wakes dependent conditions");
        check(Write("hunger.proteinLevel","set",175) && hunger.GetFloat("proteinLevel")==200 &&
            Write("hunger.proteinLevel","multiply",.5) && hunger.GetFloat("proteinLevel")==150,
            "resistance scales the change for set and multiply");
        root.SetFloat("intoxication",.1f);
        check(Write("intoxication","add",-.3) && root.GetFloat("intoxication")==0,"clamp after resistance");
        runtime.Detach(host);
        runtime.Restore(host,false);
        check(hunger.GetFloat("proteinLevel")==150 && runtime.Uninstall([host])>=0 && hunger.GetFloat("proteinLevel")==150,
            "watched write never replayed or reverted on restore or uninstall");
    }
}
