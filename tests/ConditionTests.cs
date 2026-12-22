using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static class ConditionTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new SurvivalTests.Subject();
        var watched = host.WatchedAttributes;
        var hp = host.Attach(new EntityBehaviorHealth(host));
        watched.GetOrAddTreeAttribute("health");
        hp.MaxHealth = 40;
        hp.Health = 20;
        JObject Sample(string name) => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        bool Apply(JObject data, string source = "a", bool grant = false, int tier = 1) =>
            effects.Apply(host,catalog.Compile(new(data)),source,tier,grant);
        void Tick(long time) => effects.Schedule.Dispatch(now = time);
        float Extra() => host.Stats.GetBlended("maxhealthExtraPoints") - 1;
        var recovery = Sample("recovery");
        check(Apply(recovery) && host.Hits == 0 && effects.Schedule.First == 2000, "first pulse after interval");
        Tick(2000);
        check(host.Last == (EnumDamageType.Heal,2f), "inclusive health boundary");
        hp.Health = 21;
        check(effects.List(host,true).Single().IsSuppressed && effects.Schedule.First == 20000, "failed gate keeps expiry only");
        recovery["overflow"] = "reject";
        check(!Apply(recovery,"b"), "inactive condition reserves identity");
        Tick(7500);
        hp.MaxHealth = 60;
        check(effects.Schedule.First == 8000 && host.Hits == 1, "resume on original phase without replay");
        Tick(8000);
        check(host.Last == (EnumDamageType.Heal,3f) && host.Hits == 2, "percentage pulses use current maximum");
        hp.Health = 40;
        Tick(20000);
        check(host.Hits == 2 && effects.List(host,true).Length == 0, "inactive expires without final pulse");
        check(Apply(Sample("bleeding")), "flat periodic accepted");
        Tick(29500);
        check(host.Hits == 3 && host.Last == (EnumDamageType.Injury,2f), "missed flat pulses skipped");
        Tick(30000);

        var vitality = Sample("vitality");
        check(Apply(vitality,"grant",true) && Extra() == 16 && hp.MaxHealth == 60, "flat plus snapshot bonus without forced recalculation");
        hp.MaxHealth = 76;
        check(Apply(vitality,"grant",true,2) && Extra() == 16, "grant update preserves snapshot");
        effects.Detach(host);
        effects.Restore(host,false);
        check(Apply(vitality,"grant",true,2) && Extra() == 16, "reconfirmed grant preserves snapshot");
        effects.Remove(host,"grant");
        hp.MaxHealth = 40;
        vitality["duration"] = JObject.Parse("{type:'time',value:1,unit:'minutes'}");
        check(Apply(vitality) && Extra() == 12, "timed HP bonus");
        hp.MaxHealth = 50;
        check(Apply(vitality,"refresh") && Extra() == 12, "refresh does not compound");
        effects.Detach(host);
        effects.Restore(host,false);
        check(Extra() == 12, "restore snapshot");
        vitality["stacking"] = JObject.Parse("{sameEffect:1}");
        check(Apply(vitality,"independent") && Extra() == 26, "independent HP snapshots");
        effects.Remove(host,"independent");
        effects.Remove(host,"refresh");
        check(Extra() == 0, "independent HP cleanup");

        var flat = Sample("flat-health");
        flat["conditions"] = JArray.Parse("[{source:'watchedAttribute',key:'mana',min:5,max:5}]");
        var stack = new ItemStack(new Item { Code = new("example:gear"), Durability = 100 });
        var store = new EffectStorage(effects, stack.Attributes, new("item","example:gear"), () => {}, _ => {}, null, stack);
        store.Add("dose",new(flat),2);
        check(!store.Apply("dose",host,"dose") && store.Get("dose")?.Charges == 2, "missing attribute rejects instant without spending");
        watched.SetInt("mana",5);
        check(store.Apply("dose",host,"dose") && store.Get("dose")?.Charges == 1, "exact numeric match");
        var gate = JObject.Parse("""
            {code:'test:gate',duration:{type:'permanent'},stacking:{brew:0},overflow:'reject',
             operations:[{type:'aura:modifyStat',stat:'walkspeed',value:1}],
             conditions:[{source:'entityAttribute',key:'level',min:1},{source:'temporalStability',min:0.5},
               {source:'bodyTemperature',min:35},{source:'saturationPercent',max:50}]}
            """);
        var hunger = watched.GetOrAddTreeAttribute("hunger");
        hunger.SetFloat("currentsaturation",500);
        hunger.SetFloat("maxsaturation",1000);
        watched.GetOrAddTreeAttribute("bodyTemp").SetFloat("bodytemp",36);
        watched.SetDouble("temporalStability",0.5);
        float Speed() => host.Stats.GetBlended("walkspeed");
        check(Apply(gate,"gate",true) && Speed() == 1, "missing condition suspends");
        gate["code"] = "test:other";
        check(!Apply(gate,"other",true), "conditional effect reserves tag");
        host.Attributes.SetInt("level",1);
        effects.RefreshEntity(host,"level");
        check(Speed() == 2, "all conditions pass");
        watched.SetDouble("temporalStability",0.2);
        check(Speed() == 1, "stability change suspends");
        effects.Remove(host,"gate");
        int light = 5;
        var blocks = SurvivalTests.Stub.Create<IBlockAccessor>(m => m switch {
            "get_MapSizeY" => 256, "GetLightLevel" => light, "GetClimateAt" => new ClimateCondition { Temperature = 3 }, _ => null });
        var calendar = SurvivalTests.Stub.Create<IGameCalendar>(m => m switch {
            "get_HourOfDay" => (object)12f, "get_Month" => 4, "get_DayOfYear" => 100, _ => null });
        host.World = SurvivalTests.Stub.Create<IWorldAccessor>(m => m switch {
            "get_SeaLevel" => 110, "get_BlockAccessor" => blocks, "get_Calendar" => calendar, _ => null });
        host.Pos.Y = 110;
        gate["conditions"] = JArray.Parse("""
            [{source:'light',max:5},{source:'temperature',max:4},{source:'altitude',min:0},
             {source:'hourOfDay',min:12},{source:'month',min:4},{source:'dayOfYear',max:100}]
            """);
        check(Apply(gate,"weather",true) && Speed() == 2 && effects.Schedule.First == 32000, "climate and calendar gate");
        light = 6;
        Tick(32000);
        check(Speed() == 1 && effects.Schedule.First == 34000, "stationary light check");
        light = 5;
        Tick(34000);
        check(Speed() == 2, "environment wakes suspended effect");
        effects.SetPolling(false);
        check(Speed() == 1 && effects.Schedule.First == null, "poll switch suspends environment gate");
        effects.SetPolling(true);
        check(Speed() == 2, "poll switch resamples");
        effects.Remove(host,"weather");
        check(effects.Schedule.First == null, "environment cleanup");

        var water = new Block { MatterState=EnumMatterState.Liquid, LiquidCode="saltwater", LiquidLevel=7 };
        int reads = 0;
        var envBlocks = SurvivalTests.Stub.Create<IBlockAccessor>((method,args) =>
        {
            if (method=="GetBlock") return water;
            if (method!="GetLightLevel") return null;
            reads++;
            return (EnumLightLevelType)args![1]! switch {
                EnumLightLevelType.OnlySunLight => 4, EnumLightLevelType.TimeOfDaySunLight => 2,
                EnumLightLevelType.MaxTimeOfDayLight => light, EnumLightLevelType.OnlyBlockLight => 3,
                EnumLightLevelType.MaxLight => 12, _ => -1 };
        });
        host.World = SurvivalTests.Stub.Create<IWorldAccessor>(m => m=="get_BlockAccessor" ? envBlocks : null);
        var diver = Sample("cave-diver");
        light = 9;
        check(Apply(diver,"diver",true) && Speed()>1 && reads==0, "submerged OR short circuits light");
        water.LiquidLevel=2;
        Tick(now+2000);
        check(Speed()==1, "partial liquid below eyes");
        light=5;
        Tick(now+2000);
        check(Speed()>1, "nested all uses combined light and raw skylight");
        water.LiquidCode="lava";
        water.LiquidLevel=7;
        light=9;
        Tick(now+2000);
        check(Speed()==1, "water filter excludes other liquids");
        effects.Remove(host,"diver");
        gate["conditions"] = JArray.Parse("""
            [{any:[{source:'watchedAttribute',key:'mana',min:10},
                   {all:[{source:'daylight',max:2},{source:'blockLight',min:3},{source:'maxLight',min:12}]}]}]
            """);
        check(Apply(gate,"mixed",true) && Speed()==2, "independent lighting channels");
        var second = (JObject)gate.DeepClone();
        second.Remove("stacking");
        second["code"]="test:shared";
        check(Apply(second,"shared",true),"second environmental effect");
        reads=0;
        Tick(now+2000);
        check(reads==3 && Speed()==3,"each light channel read once per recipient per poll");
        watched.SetInt("mana",6);
        check(reads==3, "watched updates reuse light samples");
        effects.SetPolling(false);
        check(Speed()==1 && effects.Schedule.First==null, "polling off rejects only environmental branches");
        watched.SetInt("mana",10);
        check(Speed()==3 && reads==3, "watched alternative stays live without polling");
        effects.Remove(host,"shared");
        effects.Remove(host,"mixed");
        flat["conditions"]=JArray.Parse("[{any:[{source:'light',min:8},{source:'underwater',value:true}]}]");
        check(Apply(flat,"instant"),"instant environment check while polling disabled");
        effects.SetPolling(true);

        var player = new EntityPlayer();
        var characters = new CharacterSystem();
        characters.characterClassesByCode["hunter"] = new CharacterClass { Traits=["bowyer"] };
        characters.characterClassesByCode["commoner"] = new CharacterClass { Traits=[] };
        var loader = SurvivalTests.Stub.Create<IModLoader>(m => m=="GetModSystem" ? characters : null);
        player.Api = SurvivalTests.Stub.Create<ICoreAPI>(m => m=="get_ModLoader" ? loader : null);
        gate["conditions"] = JArray.Parse("""
            [{source:'characterClass',key:['hunter','commoner'],value:true},
             {source:'trait',key:['bowyer','other'],value:true},
             {source:'trait',key:'frail',value:false}]
            """);
        bool Active() => effects.List(player,false).Length==1;
        check(effects.Apply(player,catalog.Compile(new(gate)),"class",1,true) && !Active(),"unset class fails closed");
        player.WatchedAttributes.SetString("characterClass","hunter");
        check(Active(),"class provides trait");
        player.WatchedAttributes.SetString("characterClass","commoner");
        check(!Active(),"class change removes implicit trait");
        player.WatchedAttributes.SetStringArray("extraTraits",["other"]);
        player.WatchedAttributes.MarkPathDirty("extraTraits");
        check(Active(),"additional trait matches alternative");
        player.WatchedAttributes.SetStringArray("extraTraits",["other","frail"]);
        player.WatchedAttributes.MarkPathDirty("extraTraits");
        check(!Active() && effects.Schedule.First==null,"excluded trait without polling");
        effects.Remove(player,"class");

        gate["conditions"]=JArray.Parse("""
            [{any:[{source:'stackAttribute',key:'quality',min:2},{source:'entityAttribute',key:'rank',min:1}]}]
            """);
        store.Add("sample",new(gate));
        check(store.Apply("sample",host,"sample") && Speed()==1, "false item branch leaves live alternative");
        stack.Attributes.SetInt("quality",3);
        effects.RefreshItem(stack);
        check(Speed()==1, "consumed item condition remains sampled");
        host.Attributes.SetInt("rank",1);
        effects.RefreshEntity(host,"rank");
        check(Speed()==2, "nested private attribute notification");
        effects.Remove(host,"sample");
        host.Attributes.SetInt("rank",0);
        check(store.Apply("sample",host,"sample") && Speed()==2, "true item branch folds entire OR");
        effects.Remove(host,"sample");
        stack.Attributes.RemoveAttribute("quality");

        gate["conditions"] = JArray.Parse("[{source:'stackAttribute',key:'quality',min:2},{source:'durability',min:0.5}]");
        store.Add("gear",new(gate));
        check(store.Link("gear",host,"gear") && Speed() == 1, "linked item starts inactive");
        stack.Attributes.SetInt("quality",2);
        effects.RefreshItem(stack);
        check(Speed() == 2, "stack notification activates");
        stack.Collectible.SetDurability(stack,49);
        effects.RefreshItem(stack);
        check(Speed() == 1, "durability change suspends");
        effects.Remove(host,"gear");
        var craft = Sample("craftsmanship");
        craft["conditions"] = gate["conditions"];
        stack.Attributes.SetInt("craftsmanship",100);
        store.Add("craft",new(craft));
        double Attack() => ItemModifiers.Value(stack,"attackPower",5,now,0);
        check(Attack() == 5, "conditional item stat asleep");
        stack.Collectible.SetDurability(stack,50);
        check(Attack() == 9, "conditional item stat resumes from cache");
        foreach (var invalid in new[] {"{any:[]}", "{all:[]}", "{all:[{source:'light',min:0}],any:[]}",
            "{source:'trait',key:[],value:true}", "{source:'underwater',value:1}",
            "{source:'characterClass',value:false}", "{source:'unknown',min:1}", "{source:'healthPercent'}",
            "{source:'light',min:2,max:1}", "{source:'entityAttribute',max:1}", "{source:'light',min:'0'}"})
        {
            gate["conditions"] = new JArray(JObject.Parse(invalid));
            bool refused = false;
            try { catalog.Compile(new(gate)); } catch (ArgumentException) { refused = true; }
            check(refused,"invalid condition " + invalid);
        }
    }
}
