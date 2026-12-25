using Aura;
using Newtonsoft.Json.Linq;

internal static class SoundTests
{
    internal static void Run(Action<bool,string> check)
    {
        var spec = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","splash-cast.json")));
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var plan = catalog.Compile(spec).Spec.Visuals!;
        var roll = plan.Roll(new Random(34));
        check(plan.Self==3 && plan.MaxMultiplier==1.5f && plan.ObserverMask(25*25,50)==3 &&
            plan.ObserverMask(26*26,50)==2 && plan.ObserverMask(75*75,50)==2 && plan.ObserverMask(76*76,50)==0 &&
            plan.ObserverMask(26*26,100)==3,"one baseline scales each layer at inclusive radial boundaries");
        var self = JArray.Parse(roll(plan.Self));
        check(JToken.DeepEquals(self[0],JArray.Parse(roll(1))[0]) && !roll(2).Contains("sounds/"),
            "server resolves sound once across listener groups and excludes distant sounds");
        var sound = (SoundLayer)VisualLayer.Read(self)[0];
        check(sound.Variants.Length==1 && sound.Volume.Min==sound.Volume.Max && sound.Volume.Min is >=.7f and <=.9f &&
            sound.Pitch.Min==sound.Pitch.Max && sound.Pitch.Min is >=.95f and <=1.05f &&
            sound.RangeMultiplier==.5f && sound.Delay==.1f && sound.Y(new(){Y=5,Height=2})==6.8,
            "resolved sound path, ranges, head position and delay");
        check(sound.Gain(0)==0 && sound.Gain(50)==sound.Volume.Min*.5f && sound.Gain(200)==sound.Volume.Min,
            "local volume scales server gain");
        var solo = CastVisuals.Read(JObject.Parse("{onCast:[{type:'aura:sound',sound:'demo:sounds/a',audience:'self'}]}"))!;
        var single = (SoundLayer)VisualLayer.Read(JArray.Parse(solo.Roll(new Random(1))(solo.Self)))[0];
        check(solo.MaxMultiplier==0 && single.Variants.Single()=="demo:sounds/a" && single.Delay==0 &&
            single.Pitch.Min==1 && single.Gain(100)==1 && single.RangeMultiplier==1,"private sound requires no nearby lookup or server asset");
        var setting=ImmTests.Settings("server").Single(t=>(string?)t["Map"]=="NearbyRange");
        check((string?)setting["Type"]=="Slider" && new ServerSettings().NearbyRange==50 && new HudConfig().SoundVolume==100,
            "IMM nearby range and client sound defaults");
        foreach(string invalid in new[]{"sound:[]","sound:'demo:sounds/../bad'","volume:2","pitch:[1,0.5]","rangeMultiplier:0",
            "sound:'mod:sounds/foo.mp3'","delay:-1","position:'body'","range:30","color:'#AACCFF'"})
        {
            var obj = JObject.Parse("{type:'aura:sound',sound:'demo:sounds/a',"+invalid+"}");
            try { VisualLayer.Read(new JArray(obj)); throw new Exception("Invalid sound accepted "+invalid); }
            catch (ArgumentException) { check(true,"invalid sound rejected "+invalid); }
        }
    }
}
