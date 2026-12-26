using Aura;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

internal static class ShaderTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now=0;
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var effects=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var player=new EntityPlayer();
        var spec=EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","screen-shaders.json")));
        var def=catalog.Compile(spec);
        var plan=def.Spec.Visuals!;
        var frost=(ShaderLayer)VisualLayer.Read(JArray.Parse(plan.Roll(new Random(5))(plan.Self))).Single();
        check(plan.Self==1 && plan.MaxMultiplier==0 && plan.ObserverMask(0,50)==0 &&
            frost.Name=="game:frost" && frost.Native,"shader cast stays private");
        check(effects.Apply(player,def,"shader",1,false) &&
            player.WatchedAttributes.GetString(ActiveLayer.Key) is null or "[]" &&
            effects.Schedule.Count==1,"shader uses ordinary effect deadline without per-frame server work");
        var snapshot=Serializer.DeepClone(effects.ClientSnapshot(player));
        var active=ActiveLayer.ReadOne(JObject.Parse(snapshot.Active.Single()));
        check(active.Visual is ShaderLayer {Name:"auratestprovider:ripple"} layer &&
            layer.Parameters["waveSpeed"]==3 && layer.Parameters["distortion"]==.008f,"numeric shader inputs survive private snapshot");
        var timeline=new ShaderTimeline();
        timeline.SetActive([active],0);
        timeline.Cast(frost,0);
        timeline.Collect(250,true,true);
        check(timeline.Native.Frost==.35f && timeline.Custom.Single().Strength==.175f,"native and provider fade-ins are independent");
        timeline.SetActive([active],500);
        timeline.Collect(3000,true,true);
        check(timeline.Custom.Single().Time==3 && timeline.Native.Frost==.35f,"refresh keeps phase and cast fades out");
        timeline.Collect(3500,true,true);
        check(!timeline.Native.Any && timeline.Custom.Count==1,"one-shot ends before persistent layer");
        timeline.Collect(4000,true,false);
        check(!timeline.Native.Any && timeline.Custom.Count==0,"continuous switch hides provider effect");
        timeline.Cast(frost,4000);
        timeline.Collect(4250,false,true);
        timeline.Collect(4300,true,true);
        check(!timeline.Native.Any && timeline.Custom.Count==1,"screen switch drops pending cast and restores active layer");
        for (int i=0;i<6;i++) timeline.Cast((ShaderLayer)active.Visual with {Name="demo:layer"+i},5000);
        timeline.Collect(6500,true,true);
        check(timeline.Custom.Count==4 && timeline.Custom[0].Layer.Name=="auratestprovider:ripple" &&
            timeline.Custom[3].Layer.Name=="demo:layer2","active layers precede casts within the pass limit");
        effects.Schedule.Dispatch(now=10000);
        timeline.SetActive([],now);
        timeline.Collect(now,true,true);
        check(effects.ClientSnapshot(player).Active.Length==0 && timeline.Custom.Count==0,"expiry clears the private shader");
        var controls=new WorldUniforms();
        var u=new DefaultShaderUniforms {FrostVignetting=.3f,GlitchStrength=.9f,NightVisionStrength=.75f,
            PerceptionEffectId=4,PerceptionEffectIntensity=.8f};
        NativeStrengths n=default;
        foreach (var name in new[]{"frost","psychedelic","glitch","glitchWaviness","nightVision","drunk"})
        {
            var v=(ShaderLayer)VisualLayer.Parse(new JObject {["type"]="aura:shader",["shader"]="game:"+name});
            n.Add(v,.6f);
            n.Add(v,.2f);
        }
        controls.Apply(u,n);
        check(u.FrostVignetting==.6f && u.PsychedelicStrength==.6f && u.GlitchStrength==.9f &&
            u.GlitchWaviness==.6f && u.NightVisionStrength==.75f && u.PerceptionEffectId==2 &&
            u.PerceptionEffectIntensity==.6f,"strongest control wins without lowering goggles or temporal storms");
        u.GlitchWaviness=.95f;
        controls.Restore();
        check(u.FrostVignetting==.3f && u.PsychedelicStrength==0 && u.GlitchWaviness==.95f &&
            u.PerceptionEffectId==4 && u.PerceptionEffectIntensity==.8f,"restore native inputs and keep later external writes");
        var perception=(ShaderLayer)VisualLayer.Parse(JObject.Parse("{type:'aura:shader',shader:'game:perception',parameters:{id:4}}"));
        n.Add(perception,.6f);
        controls.Apply(u,n);
        check(u.PerceptionEffectId==4 && u.PerceptionEffectIntensity==.8f,"same perception id keeps the larger input");
        controls.Restore();
        timeline.Clear();
        check(!timeline.Native.Any && timeline.Custom.Count==0,"shader state clears on world exit");
    }
}
