using Aura;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using Vintagestory.API.Common;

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
        var bands=snapshot.Active.Select(s=>(HighlightLayer)ActiveLayer.ReadOne(JObject.Parse(s)).Visual).ToArray();
        check(bands.Length==3 && bands.All(h=>h.Audience=="self" && h.Tags.SequenceEqual(["animal"]) &&
            !h.IncludeMount && !h.IncludePlayers && h.Life=="alive"),"hunter filters survive private sync");
        var animal=new EntityAgent();
        check(bands.All(h=>h.Generation?.Matches(animal)==true),"wild animals with a missing generation are zero");
        animal.WatchedAttributes.SetInt("generation",1);
        check(bands.All(h=>h.Generation?.Matches(animal)==false),"bred animals excluded from hunting presets");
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
        check(custom.MatchesCode("demo:hare-adult") && !custom.MatchesCode("game:hare-baby") &&
            !custom.MatchesCode("game:fox") && custom.Ignore("game:leaf",EnumBlockMaterial.Leaves) &&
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
}
