using Aura;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

internal static class HighlightTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now=0;
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var effects=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var player=new EntityPlayer();
        EffectSpec Sample(string name)=>EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        var spec=Sample("hunter-vision");
        var def=catalog.Compile(spec);
        check(effects.Apply(player,def,"hunter",1,false) && effects.Schedule.Count==1 &&
            player.WatchedAttributes.GetString(ActiveLayer.Key) is null or "[]",
            "visual-only effect uses one deadline and no public presentation");
        var snapshot=Serializer.DeepClone(effects.ClientSnapshot(player));
        MissingPartitions(check, player, ActiveLayer.ReadOne(JObject.Parse(snapshot.Active.First())));
        var bands=snapshot.Active.Select(s=>(HighlightLayer)ActiveLayer.ReadOne(JObject.Parse(s)).Visual).ToArray();
        check(bands.Length==3 && bands.All(h=>h.Audience=="self" && h.Filter?.Tags.SequenceEqual(["animal"])==true &&
            !h.IncludeMount && !h.IncludePlayers && h.Life=="alive"),"hunter filters survive private sync");
        var animal=new EntityAgent();
        check(bands.All(h=>h.Filter?.Generation?.Matches(animal)==true),"wild animals with a missing generation are zero");
        animal.WatchedAttributes.SetInt("generation",1);
        check(bands.All(h=>h.Filter?.Generation?.Matches(animal)==false),"bred animals excluded from hunting presets");
        var viewer=new EntityPlayer();
        check(!effects.ClientSnapshot(player).NeedsSpawnGroups &&
            effects.Apply(viewer,catalog.Compile(Sample("hunter-groups")),"groups",1,false),"only filtered layers request groups");
        var privateView=effects.ClientSnapshot(viewer);
        check(privateView.NeedsSpawnGroups && privateView.Items.Length==1 && privateView.Active.Length==3,
            "three group layers share one status and request the type table");
        check(HudLayout.Arrange(new HudConfig(),privateView.Items,1200,936,1).Count==1,
            "three layers show one buff icon on the default HUD");
        EntityProperties Type(string code,string group)=>new()
        {
            Code=new(code), Server=new([],new()){SpawnConditions=new(){Runtime=new(){Group=group}}}
        };
        privateView.SpawnGroups=EntityFilter.GroupTable([Type("game:wolf","hostile"),Type("game:goat","neutral"),
            Type("game:fish","passive"),Type("test:other","custom"),new EntityProperties{Code=new("test:missing")}]);
        var received=Serializer.DeepClone(privateView);
        var groups=received.SpawnGroups!.ToDictionary(pair=>new AssetLocation(pair.Key),pair=>pair.Value);
        var layers=received.Active.Select(json=>((HighlightLayer)ActiveLayer.ReadOne(JObject.Parse(json)).Visual).Filter!).ToArray();
        var wounded=HighlightLayer.Read(JObject.Parse("""
            {conditions:[{source:'healthPercent',max:50},
              {any:[{source:'watchedAttribute',key:'tracking.mark',equals:true},
                    {all:[{source:'generation',min:1},{source:'watchedAttribute',key:'tracking.state',oneOf:['hurt','lost']}]}]}]}
            """));
        var entry=new HighlightTargets.Entry(wounded,"",0);
        var first=new EntityAgent { Code=new("game:hare") };
        var second=new EntityAgent { Code=first.Code };
        var health=first.WatchedAttributes.GetOrAddTreeAttribute("health");
        health.SetFloat("currenthealth",5);
        health.SetFloat("maxhealth",10);
        check(!entry.Matches(viewer,first,groups),"all top-level target conditions are required");
        first.WatchedAttributes.GetOrAddTreeAttribute("tracking").SetBool("mark",true);
        check(!entry.Matches(viewer,first,groups),"cache rejected targets until next scan");
        entry.BeginScan();
        check(entry.Matches(viewer,first,groups) && !entry.Matches(viewer,second,groups),
            "inclusive health boundary works per individual, even with identical codes and IDs");
        health.SetFloat("currenthealth",6);
        check(entry.Matches(viewer,first,groups),"cache accepted targets until next scan");
        entry.BeginScan();
        check(!entry.Matches(viewer,first,groups),"recovering creature leaves the layer on next scan");
        health.SetFloat("currenthealth",4);
        first.WatchedAttributes.RemoveAttribute("tracking");
        first.WatchedAttributes.GetOrAddTreeAttribute("tracking").SetString("state","hurt");
        first.WatchedAttributes.SetInt("generation",1);
        check(wounded.Filter!.Matches(first),"nested group reads the candidate's generation and watched string");
        var ratio=EntityFilter.Read(JObject.Parse("""
            {conditions:[{source:'watchedAttribute',key:'health.currenthealth',relativeTo:'health.maxhealth',max:0.4},
                         {source:'watchedAttribute',key:'tracking.mark',exists:false}]}
            """))!;
        check(ratio.Matches(first),"raw watched ratios use fractions and can combine with missing-path tests");
        health.SetFloat("maxhealth",0);
        check(!ratio.Matches(first) && !wounded.Filter.Matches(first),"invalid health denominator fails closed");
        var absent=EntityFilter.Read(JObject.Parse("{conditions:[{source:'watchedAttribute',key:'hidden',equals:true,negate:true}]}"))!;
        first.Attributes.SetBool("hidden",false);
        check(!absent.Matches(first) && !absent.Matches(null),"negation never exposes server-only attributes or matches a missing participant");
        var example=Sample("wounded-animals").ToJson();
        example["conditions"]=JArray.Parse("[{source:'watchedAttribute',key:'hunting',equals:true}]");
        var hunter=new EntityPlayer();
        check(effects.Apply(hunter,catalog.Compile(new(example)),"tracking",1,false) &&
              effects.ClientSnapshot(hunter).Active.Length==0,"viewer condition can suspend an independently filtered layer");
        hunter.WatchedAttributes.SetBool("hunting",true);
        hunter.WatchedAttributes.MarkPathDirty("hunting");
        var visual=effects.ClientSnapshot(hunter).Active.Single();
        check(visual.Contains("healthPercent") && !visual.Contains("hunting"),"private layer keeps candidate criteria separate from viewer conditions");
        effects.Detach(hunter);
        check(groups.Count==3,"only known spawn groups cross the wire");
        foreach (var (code,index) in new[]{("game:wolf",0),("game:goat",1),("game:fish",2)})
        {
            animal.Code=new(code);
            check(layers.Single(layer=>layer.Matches(animal,groups))==layers[index],"matched client group "+code);
        }
        animal.Code=new("test:missing");
        check(layers.All(layer=>!layer.Matches(animal,groups)) &&
            EntityFilter.Read(JObject.Parse("{spawnGroups:['unknown']}"))!.Matches(animal,groups) &&
            !EntityFilter.Read(JObject.Parse("{spawnGroups:['unknown'],excludedSpawnGroups:['unknown']}"))!.Matches(animal,groups),
            "unclassified creatures require an explicit unknown match and exclusions veto");
        effects.Detach(viewer);
        var generation=NumericInput.Read(JObject.Parse("{source:'generation'}"),true);
        check(!generation.Polled && generation.WatchKeys.SequenceEqual(["generation"]) && generation.Value(animal,null)==1 &&
            generation.Value(player,null)==0,"host generation listens for updates and defaults to zero");
        foreach (var (distance,expected) in new (double,string?)[]{(0,"always"),(9.999,"always"),
            (10,"vegetation"),(29.999,"vegetation"),(30,"visible"),(49.99,"visible"),(50,null)})
            check(bands.SingleOrDefault(h=>h.Gain(0,distance)>0)?.Occlusion==expected,"exclusive outer radius "+distance);
        check(bands[1].Ignore("game:tallgrass-medium",EnumBlockMaterial.Snow) &&
            !bands[1].Ignore("game:stone",EnumBlockMaterial.Stone),"ignore grass by code even in snow");
        check(Math.Abs(bands[2].Gain(0,47.5)-.45)<.00001,"fade from fraction of band width");
        var custom=HighlightLayer.Read(JObject.Parse("{occlusion:'vegetation',ignoreBlocks:[],ignoreMaterials:['Leaves'],"+
            "codes:['*:hare-*'],excludedCodes:['game:hare-baby'],color:'#FA502080',opacity:0.5}"));
        HighlightSightTests.Run(custom,check);
        check(custom.Filter!.MatchesCode("demo:hare-adult") && !custom.Filter!.MatchesCode("game:hare-baby") &&
            !custom.Filter!.MatchesCode("game:fox") && custom.Ignore("game:leaf",EnumBlockMaterial.Leaves) &&
            !custom.Ignore("game:tallgrass-medium",EnumBlockMaterial.Plant),"wildcards, exclusions and material override");
        check((custom.Rgba&255)==250 && Math.Abs(custom.Gain(0,0)-64f/255)<.00001,"RGB order and alpha");
        var pulse=(HighlightLayer)Sample("hunter-pulse").Continuous.Single().Visual;
        check(pulse.Gain(999,20)==0 && pulse.Gain(1000,20)==.6f && pulse.Gain(3750,20)==.3f &&
            pulse.Gain(4000,20)==0 && pulse.Gain(9000,20)==.6f,"travel delay, fade, gap and next pulse");
        foreach (string input in new[]{"{minGeneration:5,maxGeneration:4}","{minRange:5,maxRange:5}","{minRange:6,maxRange:4}","{pulse:{duration:3,interval:2}}"})
        {
            try { HighlightLayer.Read(JObject.Parse(input)); throw new Exception("accepted invalid highlight "+input); }
            catch (ArgumentException) { check(true,"reject invalid highlight "+input); }
        }
        var config=new HudConfig();
        check(config.ShowEntityHighlights && config.MaxHighlightedEntities==24,"highlight defaults");
        config.MaxHighlightedEntities=999;
        check(config.MaxHighlightedEntities==64,"global mask limit");
        config.MaxHighlightedEntities=0;
        check(config.MaxHighlightedEntities==1,"minimum highlight budget");
        effects.Schedule.Dispatch(now=60000);
        check(effects.ClientSnapshot(player).Active.Length==0,"timed vision disappears on expiry");
        var permanent=spec.ToJson();
        permanent["duration"]=new JObject {["type"]="permanent"};
        permanent["conditions"]=JArray.Parse("[{source:'generation',max:0}]");
        check(effects.Apply(player,catalog.Compile(new(permanent)),"hunter",1,false) &&
            effects.ClientSnapshot(player).Active.Length==3 && effects.Schedule.Count==0,"permanent visual-only effect has no deadlines");
        player.WatchedAttributes.SetInt("generation",1);
        check(effects.ClientSnapshot(player).Active.Length==0,"host generation can suppress vision");
        player.WatchedAttributes.SetInt("generation",0);
        check(effects.ClientSnapshot(player).Active.Length==3,"host generation can restore vision");
    }

    private static void MissingPartitions(Action<bool,string> check, EntityPlayer player, ActiveLayer layer)
    {
        int lookups=0;
        var loader=GameProxy.Make<IModLoader>((name,_)=>{ if(name=="GetModSystem") lookups++; return null; });
        var client=FixedReply.Factory<IClientPlayer,EntityPlayer>("get_Entity")(player);
        var world=GameProxy.Make<IClientWorldAccessor>((name,_)=>name=="get_Player"?client:null);
        var api=GameProxy.Make<ICoreClientAPI>((name,_)=>name switch {
            "get_World"=>world, "get_ModLoader"=>loader, _=>null });
        var targets=new HighlightTargets(api);
        targets.SetActive([layer],0,null);
        targets.Collect(0,8);
        targets.Collect(249,8);
        check(lookups==1 && targets.Selected.Count==0,"missing entity partitions skip highlights without a per-frame retry");
        targets.Collect(250,8);
        check(lookups==2 && targets.Active,"missing entity partitions retry at the next scan");
    }
}
