using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

internal static class AnimationTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var spec=EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","animation-rage.json")));
        var plan=catalog.Compile(spec).Spec.Visuals!;
        var roll=plan.Roll(new Random(34));
        var packet=roll(plan.Self);
        var anim=(AnimationLayer)VisualLayer.Read(JArray.Parse(packet)).Single();
        var cue=anim.Sounds.Single();
        check(packet==roll(plan.ObserverMask(100,50)) && cue.Frame==5 && cue.Sound.Variants.Length==1 &&
            cue.Sound.Pitch.Min==cue.Sound.Pitch.Max && cue.Sound.Position=="head" && anim.SkipWhileBusy,
            "a single resolved animation and sound for every audience");
        var zero=CastVisuals.Read(JObject.Parse("{onCast:[{type:'aura:animation',animation:'cough',chance:0},{type:'aura:tint'}]}"))!;
        check(VisualLayer.Read(JArray.Parse(zero.Roll(new Random(1))(3))).Single() is ScreenLayer,
            "failed animation roll skips the entire layer without losing its neighbors");
        var raw=JObject.Parse("{type:'aura:animation',animation:'mod-cough',rangeMultiplier:0.6,sounds:["+
            "{sound:'mod:sounds/cough',frame:6},{sound:'mod:sounds/breath',frame:0,position:'body'}]}");
        var layer=(AnimationLayer)VisualLayer.Parse(raw);
        check(layer.Sounds[0].Frame==0 && layer.Sounds[1].Sound.RangeMultiplier==.6f &&
            layer.Sounds[0].Sound.Position=="center","frame order, torso and inherited attenuation");
        var frames=new AnimationCues(layer.Sounds);
        var calls=new List<string>();
        void Advance(int cycle,float frame)
        {
            foreach (var c in frames.Advance(cycle,frame)) calls.Add(c.Sound.Variants.Single());
        }
        Advance(0,1.2f);
        Advance(0,8);
        Advance(0,8);
        Advance(0,4);
        check(calls.SequenceEqual(["mod:sounds/breath","mod:sounds/cough"]),"crossed frames fire once even across view changes");
        Advance(1,2);
        check(calls.Count==3 && calls.Last()=="mod:sounds/breath","loop restarts cues");
        var source=new AnimationMetaData{Code="mod-cough",Animation="cough",AnimationSpeed=2,AnimationSounds=[new AnimationSound()]};
        var clone=OwnedClip.Copy(source,anim);
        check(source.AnimationSpeed==2 && clone.AnimationSpeed==2.4f && clone.ClientSide &&
            source.AnimationSounds.Length==1 && clone.AnimationSounds==null &&
            OwnedClip.Copy(source,anim with {Sounds=[]}).AnimationSounds.Length==1,
            "each play has its own speed and soundtrack while preserving native metadata");
        var manager=new EntityPlayer().TpAnimManager;
        manager.ActiveAnimationsByAnimCode["cough"]=clone;
        var owned=new OwnedClip(manager,clone);
        check(owned.Owned,"custom metadata alias owns the underlying clip");
        manager.ActiveAnimationsByAnimCode["cough"]=source;
        owned.Stop();
        check(!owned.Owned && manager.ActiveAnimationsByAnimCode["cough"]==source,"never stop a replacement from another source");
        manager.ActiveAnimationsByAnimCode["cough"]=clone;
        owned.Stop();
        check(!manager.ActiveAnimationsByAnimCode.ContainsKey("cough"),"stop Aura’s own copy");
        check(StatusHud.CompatibleClip(layer,EnumEntityAnimationEndHandling.EaseOut) &&
            !StatusHud.CompatibleClip(layer,EnumEntityAnimationEndHandling.Repeat) &&
            StatusHud.CompatibleClip(layer with {Mode="continuous"},EnumEntityAnimationEndHandling.Hold),
            "one-shot playback cannot leave a permanent loop behind");

        var pose=new RunningAnimation {Animation=new Animation{OnAnimationEnd=EnumEntityAnimationEndHandling.EaseOut}};
        var animator=SurvivalTests.Stub.Create<IAnimator>((name,args)=>name=="GetAnimationState" &&
            args![0] is "cough" ? pose : null);
        var clips=new Dictionary<string,AnimationMetaData>();
        var fake=SurvivalTests.Stub.Create<IAnimationManager>((name,args)=>{
            if (name=="get_ActiveAnimationsByAnimCode") return clips;
            if (name=="get_Animator") return animator;
            if (name=="StartAnimation" && args![0] is AnimationMetaData metadata)
            {
                clips[metadata.Animation]=metadata;
                return true;
            }
            throw new InvalidOperationException(name);
        });
        var started=StatusHud.StartClip(fake,source,layer);
        check(started?.Owned==true && clips["cough"].Code=="mod-cough" &&
            StatusHud.StartClip(fake,source,layer)==null,"start by alias and skip an already owned shape clip");
        started!.Stop();
        pose.Running=true;
        check(StatusHud.StartClip(fake,source,layer)==null && clips.Count==0,"respect clips still easing out");

        long now=0;
        var runtime=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var host=new SurvivalTests.Subject();
        var hp=host.Attach(new EntityBehaviorHealth(host));
        host.WatchedAttributes.GetOrAddTreeAttribute("health");
        hp.MaxHealth=40;
        hp.Health=20;
        var data=spec.ToJson();
        data["conditions"]=JArray.Parse("[{source:'healthPercent',max:50}]");
        var layers=(JArray)data["presentation"]!["whileActive"]!;
        layers.Add(JObject.Parse("{type:'aura:animation',animation:'shiver',mode:'continuous',sounds:[{sound:['mod:sounds/a','mod:sounds/b']}]}"));
        layers.Add(JObject.Parse("{type:'aura:animation',animation:'secret',audience:'self'}"));
        var sent=new List<string>();
        runtime.PlayPeriodic=(_,v)=>sent.Add(v.Roll(new Random(1))(v.Self));
        string? Public()=>host.WatchedAttributes.GetString(ActiveLayer.Key);
        check(runtime.Apply(host,catalog.Compile(new(data)),"a",1,false) &&
            Public()!.Contains("shiver") && !Public()!.Contains("secret") && !Public()!.Contains("cough") &&
            runtime.Schedule.First==5000,"only public loops replicate and first attempt waits an interval");
        var parsed=(AnimationLayer)ActiveLayer.ReadOne(JArray.Parse(Public()!)[0]).Visual;
        check(parsed.Sounds[0].Sound.Variants.Length==1,"continuous audio variant resolved before replication");
        runtime.Schedule.Dispatch(now=11000);
        check(sent.Count==1 && ((AnimationLayer)VisualLayer.Read(JArray.Parse(sent.Single())).Single()).Mode=="once" &&
            runtime.Schedule.First==15000,"missed periodic playbacks skip and retain phase");
        hp.Health=21;
        check(Public()=="[]" && runtime.Schedule.First==20000,"suppression stops loops and cancels animation timers");
        hp.Health=20;
        check(runtime.Schedule.First==16000,"resume schedules a new interval");
        runtime.Schedule.Dispatch(now=16000);
        runtime.Schedule.Dispatch(now=21000);
        check(sent.Count==2 && runtime.Schedule.Count==0 && Public()=="[]","no playback past expiry or leaked timer");
        runtime.Apply(host,catalog.Compile(spec),"again",1,false);
        runtime.Detach(host);
        check(runtime.Schedule.Count==0,"unload clears all pending attempts");
    }
}
