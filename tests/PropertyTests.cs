using Aura;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

internal static class PropertyTests
{
    private sealed class Host : Entity
    {
        public Host(EntityProperties properties) { Properties = properties; }
    }

    internal static void Run(Action<bool,string> check)
    {
        JObject Read(string path) => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,path)));
        var toggle = ImmTests.Settings("server").Single(t => (string?)t["Map"] == nameof(ServerSettings.EnableEntityPropertyEffects));
        var labels = Read("assets/aura/lang/en.json");
        check((string?)toggle["Map"] == nameof(ServerSettings.EnableEntityPropertyEffects) &&
            (string?)toggle["Type"] == "Boolean" && labels["properties"] != null && labels["properties-help"] != null &&
            !new ServerSettings().EnableEntityPropertyEffects &&
            JsonConvert.DeserializeObject<ServerSettings>("{EnableEntityPropertyEffects:true}")!.EnableEntityPropertyEffects,
            "server IMM properties opt in");
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var shared = new EntityProperties { Weight=100, KnockbackResistance=.25f, ClimbTouchDistance=2, EyeHeight=1.6 };
        var host = new Host(shared);
        var sibling = new Host(shared);
        var client = new Host(shared);
        using var sync = new PropertyClient(null);
        void Send()
        {
            // Serialize through the game's partial-update path, including an empty reset.
            var wire = new SyncedTreeAttribute();
            wire.MarkClean();
            wire.SetAttribute(PropertyOverrides.Key,host.WatchedAttributes.GetTreeAttribute(PropertyOverrides.Key)!);
            wire.GetDirtyPathData(out var paths, out var payloads);
            client.WatchedAttributes.PartialUpdate(paths.Single(),payloads.Single());
        }
        bool Apply(JObject data, string source, bool grant = true, int tier = 1) =>
            effects.Apply(host,catalog.Compile(new(data)),source,tier,grant);
        JObject Spec(string code, string ops) => new()
        {
            ["code"]="test:"+code, ["duration"]=JObject.Parse("{type:'permanent'}"),
            ["operations"]=JArray.Parse("[" + ops + "]")
        };
        var climb = Read("specs/sure-footed.json");
        int writes = 0;
        host.WatchedAttributes.RegisterModifiedListener(PropertyOverrides.Key, () => writes++);
        check(Apply(climb,"boots") && effects.List(host,false).Length == 0 && !host.Properties.CanClimb &&
            writes == 0, "properties default off");
        effects.SetEntityProperties(true);
        check(host.Properties.CanClimb && host.Properties.CanClimbAnywhere && host.Properties.KnockbackResistance == .5f &&
            !sibling.Properties.CanClimb && shared.KnockbackResistance == .25f && writes == 1, "isolated property overrides and one snapshot");
        Send();
        sync.Attach(client);
        sync.Attach(client);
        check(client.Properties.CanClimb && client.Properties.KnockbackResistance == .5f, "late client reads override");
        var opposite = Spec("opposite","""
            {type:'aura:modifyEntityProperty',property:'canClimb',value:false},
            {type:'aura:modifyEntityProperty',property:'fallDamage',value:false}
            """);
        var vote = Spec("vote","""
            {type:'aura:modifyEntityProperty',property:'canClimb',value:true},
            {type:'aura:modifyEntityProperty',property:'fallDamage',value:true}
            """);
        check(Apply(opposite,"cold") && !host.Properties.CanClimb && !host.Properties.FallDamage,"false baseline wins conflict");
        Send();
        check(!client.Properties.CanClimb && client.Properties.CanClimbAnywhere && client.Properties.FallDamage,
            "client restores removed field and leaves server fall policy local");
        int before = writes;
        check(Apply(vote,"vote") && !host.Properties.CanClimb && host.Properties.FallDamage && writes == before,
            "both default values win regardless of vote count, unchanged snapshot skipped");
        effects.Remove(host,"cold");
        check(host.Properties.CanClimb && host.Properties.FallDamage,"remaining boolean requests active");
        effects.Remove(host,"vote");
        var mixed = Spec("mixed","""
            {type:'aura:modifyStat',stat:'walkspeed',value:1},
            {type:'aura:modifyEntityProperty',property:'weight',operation:'multiply',value:2},
            {type:'aura:modifyEntityProperty',property:'weight',value:10},
            {type:'aura:modifyEntityProperty',property:'fallDamageMultiplier',value:-0.5},
            {type:'aura:modifyEntityProperty',property:'eyeHeight',value:0.1},
            {type:'aura:modifyEntityProperty',property:'swimmingEyeHeight',value:0.25},
            {type:'aura:modifyEntityProperty',property:'rotateModelOnClimb',value:true},
            {type:'aura:modifyEntityProperty',property:'idleSoundChance',operation:'multiply',value:0}
            """);
        check(Apply(mixed,"mix") && host.Properties.Weight == 220 && host.Properties.FallDamageMultiplier == .5 &&
            Math.Abs(host.Properties.EyeHeight-1.7)<1e-8 && host.Properties.SwimmingEyeHeight == .25 &&
            host.Properties.RotateModelOnClimb && host.Properties.IdleSoundChance == 0, "property arithmetic add before multiply");
        effects.SetEntityProperties(false);
        Send();
        check(!host.Properties.CanClimb && host.Properties.Weight == 100 && !client.Properties.CanClimbAnywhere &&
            host.Stats.GetBlended("walkspeed")==2 && effects.List(host,false).Length==1, "toggle restores properties and preserves mixed effect");
        effects.SetEntityProperties(true);
        check(host.Properties.Weight==220 && host.Stats.GetBlended("walkspeed")==2, "live reenable without duplicate contributions");
        effects.Remove(host,"mix");
        effects.Remove(host,"boots");
        var scaled = Spec("scaled","""
            {type:'aura:modifyEntityProperty',property:'weight',operation:'multiply',valueByTier:{'1':2,'2':3},
                scaling:{source:'watchedAttribute',key:'power',zeroEffectAt:1,fullEffectAt:0}}
            """);
        host.WatchedAttributes.SetFloat("power",.5f);
        check(Apply(scaled,"skill") && host.Properties.Weight==150, "scaled multiplier interpolates from one");
        host.WatchedAttributes.SetFloat("power",0);
        check(host.Properties.Weight==200 && Apply(scaled,"skill",true,2) && host.Properties.Weight==300, "reverse scale and grant tier update");
        effects.Remove(host,"skill");
        var blocks = SurvivalTests.Stub.Create<IBlockAccessor>(m => m=="get_MapSizeY" ? 201 : null);
        host.World = SurvivalTests.Stub.Create<IWorldAccessor>(m => m switch {
            "get_SeaLevel" => 100, "get_BlockAccessor" => blocks, _ => null });
        host.Pos.Y = 150;
        scaled["operations"]![0]!["scaling"] = JObject.Parse("{source:'altitude'}");
        check(Apply(scaled,"high") && host.Properties.Weight==150 && effects.Schedule.First==2000, "altitude scaling scheduled");
        host.Pos.Y = 175;
        effects.Schedule.Dispatch(now=2000);
        check(host.Properties.Weight==175,"altitude motion updates property");
        effects.SetPolling(false);
        check(host.Properties.Weight==100 && effects.Schedule.First==null, "poll switch removes property scaling");
        effects.SetPolling(true);
        check(host.Properties.Weight==175,"poll switch restores sampled property");
        effects.SetEntityProperties(false);
        check(host.Properties.Weight==100 && effects.Schedule.First==null, "property switch removes polling");
        effects.SetEntityProperties(true);
        effects.Remove(host,"high");
        var stack = new ItemStack(new Item { Code=new("example:gear"), Durability=100 });
        stack.Collectible.SetDurability(stack,50);
        var storage = new EffectStorage(effects,stack.Attributes,new("item","example:gear"),()=>{},_=>{},null,stack);
        storage.Add("climb",new(Read("specs/climbing-reach.json")));
        check(storage.Apply("climb",host,"dose") && host.Properties.ClimbTouchDistance==2.5, "durability snapshot uses neutral multiplier");
        effects.Detach(host);
        check(host.Properties.ClimbTouchDistance==2, "server detach restores baseline");
        effects.Restore(host,false);
        check(host.Properties.ClimbTouchDistance==2.5,"timed property restored once");
        Send();
        check(client.Properties.ClimbTouchDistance==2.5,"client receives live change");
        sync.Detach(client,null!);
        check(client.Properties.ClimbTouchDistance==2,"client unload cleanup");
        effects.Schedule.Dispatch(now+=30000);
        check(host.Properties.ClimbTouchDistance==2 && effects.Schedule.First==null, "expiry restores property");
        var gated = Spec("gated","{type:'aura:modifyEntityProperty',property:'canClimb',value:true}");
        gated["conditions"] = JArray.Parse("[{source:'altitude',min:0.6}]");
        gated["duration"] = JObject.Parse("{type:'time',unit:'seconds',value:5}");
        effects.SetEntityProperties(false);
        check(Apply(gated,"disabled",false) && !host.Properties.CanClimb && effects.Schedule.First == now+5000,
            "disabled property-only condition leaves only expiry");
        effects.SetEntityProperties(true);
        check(host.Properties.CanClimb && effects.Schedule.First==now+2000,"toggle starts live altitude condition");
        effects.SetEntityProperties(false);
        effects.Schedule.Dispatch(now+=5000);
        effects.SetEntityProperties(true);
        check(!host.Properties.CanClimb && effects.Schedule.First==null, "suspended deadline expires and releases condition");
        var stale = new TreeAttribute();
        stale.SetDouble("weight",500);
        host.WatchedAttributes.SetAttribute(PropertyOverrides.Key,stale);
        effects.Restore(host,false);
        check(!host.WatchedAttributes.GetTreeAttribute(PropertyOverrides.Key)!.Any() && host.Properties.Weight==100,
            "saved overrides without live effects cleared");
        check(Apply(climb,"boots"), "property grant before uninstall");
        effects.Uninstall([host]);
        check(!host.Properties.CanClimb && host.Properties.KnockbackResistance==.25f, "uninstall restores properties");
        foreach (var fields in new[]{"property:'weight',value:true","property:'canClimb',value:1",
            "property:'canClimb',value:true,scaling:{source:'altitude'}","property:'code',value:1",
            "property:'weight',value:1,operation:'set'","property:'fallDamage',value:false,operation:'multiply'"})
        {
            bool refused = false;
            try { catalog.Compile(new(Spec("bad","{type:'aura:modifyEntityProperty',"+fields+"}"))); }
            catch (ArgumentException) { refused = true; }
            check(refused,"reject property "+fields);
        }
    }
}
