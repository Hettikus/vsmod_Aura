using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

internal static class AttributeTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var effects=new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var host=new TestHost();
        var tree=host.Attributes;
        var watched=host.WatchedAttributes;
        var stack=new ItemStack(new Item { Code=new("example:blade"), Attributes=JsonObject.FromJson("""
            {"example:smithing":{"material":"steel","quality":4,"maximum":8,"enabled":true},
             "flags":["a","b"],"mixed":["a",2]}
            """) });
        var storage=new EffectStorage(effects,stack.Attributes,new("item","example:blade"),()=>{},_=>{},null,stack);
        EffectSpec Sample(string name)=>EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        Condition Read(string expression,string source="entityAttribute") =>
            Condition.Read(JArray.Parse("[{source:'"+source+"',"+expression+"}]"),[new ModifyStat()]).Single();
        bool Match(string expression,string source="entityAttribute")=>Read(expression,source).Test(host,stack);
        tree.SetBool("flag",false);
        tree.SetInt("number",1);
        tree.SetDouble("invalid",double.NaN);
        tree.SetLong("id",9007199254740993L);
        tree.SetString("text","Scout");
        tree.SetStringArray("traits",["a","b","a"]);
        tree["nums"]=new IntArrayAttribute(new int[] {1,2,3});
        tree["flags"]=new BoolArrayAttribute([true,false]);
        check(Match("key:'flag',equals:false") && Match("key:'flag',exists:true"),"false attribute is present");
        check(!Match("key:'number',equals:true,negate:true") && !Match("key:'flag',equals:0"),"strict boolean handling");
        check(!Match("key:'text',equals:'scout'") && Match("key:'text',oneOf:['Scout','Guard']"),"ordinal string comparison");
        check(Match("key:'number',oneOf:[1.0,2]") && !Match("key:'number',equals:'1',negate:true"),"numeric comparison without string coercion");
        check(Match("key:'id',equals:9007199254740993") && !Match("key:'id',equals:9007199254740992"),"preserve long integer identity");
        check(!Match("key:'invalid',equals:42,negate:true") && !Match("key:'invalid',min:0,negate:true"),"nonfinite values fail closed");
        check(Match("key:'number',min:2,max:4,negate:true") && !Match("key:'missing',max:2,negate:true"),"negated inclusive range");
        check(!Match("key:'missing',equals:false,negate:true") && Match("key:'missing.child',exists:false")
            && !Match("key:'text.child',exists:false"),"unavailable and malformed paths");
        check(Match("key:'traits',contains:'a'") && Match("key:'traits',containsAny:['c','b']")
            && Match("key:'traits',containsAll:['b','a','a']") && !Match("key:'traits',containsAll:['a','c']"),"array membership ignores duplicates");
        check(Match("key:'nums',containsAll:[1,3.0]") && Match("key:'flags',contains:false")
            && Match("key:'traits',contains:'A',negate:true"),"typed arrays and case-sensitive negation");
        check(!Match("key:'text',contains:'c',negate:true") && !Match("key:'traits',contains:2,negate:true"),"wrong array type fails under negation");
        const string src="collectibleAttribute";
        check(Match("key:'example:smithing.enabled',equals:true",src) && Match("key:'flags',contains:'a'",src)
            && !Match("key:'mixed',contains:'z',negate:true",src),"static JSON scalar and array types");
        check(Match("key:'example:smithing.quality',relativeTo:'example:smithing.maximum',min:0.5,max:0.5",src)
            && Scaling.Read(JObject.Parse("{source:'collectibleAttribute',key:'example:smithing.quality',fullEffectAt:8}"))!.Factor(stack,null)==0.5,
            "static numeric ratio and scaling");
        int listeners=watched.OnModified.Count;
        var scout=catalog.Compile(Sample("scout-stride"));
        bool Active()=>effects.Count(host,scout.Code)==1;
        check(effects.Apply(host,scout,"scout",1,false) && !Active(),"typed condition initially dormant");
        watched.GetOrAddTreeAttribute("example:skills").SetBool("scouting",true);
        watched.MarkPathDirty("example:skills");
        watched.SetStringArray("extraTraits",["example:tracker"]);
        watched.MarkPathDirty("extraTraits");
        tree.SetString("example:stance","scout");
        effects.RefreshEntity(host,"example:stance");
        check(Active() && effects.Schedule.First==null,"entity notification enables typed conditions without polling");
        watched.SetStringArray("extraTraits",["other"]);
        watched.MarkPathDirty("extraTraits");
        check(!Active(),"watched array change suspends");
        effects.Detach(host);
        check(watched.OnModified.Count==listeners,"typed listener teardown");
        effects.Restore(host,false);
        watched.SetStringArray("extraTraits",["fleetfooted"]);
        watched.MarkPathDirty("extraTraits");
        check(Active(),"typed conditions restore after reload");
        effects.Remove(host,"scout");

        stack.Attributes["example:marks"]=new StringArrayAttribute(["forged","tempered"]);
        storage.Add("forge",Sample("tempered-blade"));
        double Attack()=>ItemModifiers.Value(stack,"attackPower",5,0,0);
        check(Attack()==7,"stack and collectible conditions combine");
        stack.Attributes.SetBool("example:cracked",false);
        check(Attack()==5,"exists checks presence even for false");
        var linked=EffectSpec.Parse("""
        {code:'test:linked',duration:{type:'permanent'},conditions:[{all:[
          {source:'collectibleAttribute',key:'example:smithing.material',equals:'steel'},
          {any:[{source:'stackAttribute',key:'example:marks',contains:'tempered'},
                {source:'entityAttribute',key:'stance',equals:'guard'}]}]}],
          operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}
        """);
        storage.Add("link",linked);
        check(storage.Link("link",host,"hand") && effects.Count(host,linked.Code)==1,"typed live equipment link");
        stack.Attributes["example:marks"]=new StringArrayAttribute(["forged"]);
        effects.RefreshItem(stack);
        check(effects.Count(host,linked.Code)==0,"typed link reevaluates on item notification");
        effects.Unlink(host,"hand");
        check(storage.Apply("link",host,"dose") && effects.Count(host,linked.Code)==0,"partial item snapshot retains entity branch");
        stack.Attributes["example:marks"]=new StringArrayAttribute(["tempered"]);
        effects.RefreshItem(stack);
        check(effects.Count(host,linked.Code)==0,"snapshot ignores later stack changes");
        tree.SetString("stance","guard");
        effects.RefreshEntity(host,"stance");
        check(effects.Count(host,linked.Code)==1,"remaining entity branch resumes");
        foreach (var invalid in new[]{"equals:null","equals:[]","oneOf:[]","oneOf:[true]","oneOf:['1',1]",
            "containsAny:[]","containsAll:[]","contains:['x']","exists:1","equals:1,negate:1","equals:1,min:0",
            "exists:true,equals:false","containsAll:['a',true]","equals:1,relativeTo:'y'","unknown:1"})
        {
            bool refused=false;
            try { Read("key:'x',"+invalid); } catch(ArgumentException) { refused=true; }
            check(refused,"invalid attribute condition "+invalid);
        }
    }
}
