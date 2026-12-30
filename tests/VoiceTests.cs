using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Util;
using Stub=SurvivalTests.Stub;

internal static class VoiceTests
{
    internal static void Run(Action<bool,string> check)
    {
        static VoiceLayer Parse(string fields) =>
            (VoiceLayer)VisualLayer.Parse(JObject.Parse("{type:'aura:voice',"+fields+"}"));
        static bool Near(float a,float b)=>Math.Abs(a-b)<.0001f;
        var layer=Parse("delay:0.2,pitch:1.5,volume:0.5,speed:2,notes:["+
            "{duration:0.5,pitch:[1.5,0.5],volume:[1,0.2]},"+
            "{duration:0.5,pitch:1,vibrato:{amplitude:0.1}},{start:0.3,duration:0.2},{duration:1}]");
        var sequence=layer.Sequence(4,.8f,.8f,1);
        var middle=sequence[0].Sample(.125f);
        check(Near(middle.Pitch,1.2f) && Near(middle.Volume,.24f) && sequence[0].Duration==.25f,
            "voice interpolation multiplies layer and character settings without reversing glides");
        check(sequence[1].Start==.25f && Near(sequence[2].Start,.15f) && sequence[3].Start==.25f &&
            Near(sequence[1].Sample(.05f).Pitch,1.3f),"implicit note starts, explicit overlaps, vibrato in hertz");
        check(layer.Notes[0].Duration==.5f && layer.Notes[0].FromPitch==1.5f,"voice plans leave source notes untouched");
        var vary=layer with {Variation=.25f};
        check(vary.Sequence(6,1,1,1).SequenceEqual(vary.Sequence(6,1,1,1)) &&
              !vary.Sequence(6,1,1,1).SequenceEqual(vary.Sequence(7,1,1,1)),"server seed synchronizes note variation");
        foreach (var response in Enum.GetValues<EnumTalkType>())
        {
            var preset=Parse($"response:'{response}'");
            var phrase=preset.Sequence(7,1.2f,.8f,1.1f,.2f);
            check(phrase.Length is >=1 and <=32 && phrase.All(n=>n.Duration>0 && n.Start>=0) &&
                phrase.SequenceEqual(preset.Sequence(7,1.2f,.8f,1.1f,.2f)),"deterministic voice response "+response);
        }
        check(Parse("response:'Laugh'").Sequence(7,1,1,1).Length is >=4 and <=7 &&
            Near(Parse("response:'Shrug'").Sequence(2,.8f,1,1).Single().ToPitch,1.2f),
            "vanilla laughter and raised shrug pitch");
        var trigger=CastVisuals.Read(JObject.Parse("{onTrigger:[{type:'aura:voice',response:'Hurt',audience:'others',rangeMultiplier:0.5}]}"),"onTrigger")!;
        check(trigger.Self==0 && trigger.VoiceMask==1 && trigger.ObserverMask(101,20)==0 &&
            trigger.ObserverMask(100,20)==1,"voice trigger audience and range");
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        long now=0;
        var runtime=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var spec=EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","voice-laugh.json")));
        var host=new EntityPlayer();
        var sent=new List<string>();
        runtime.PlayPeriodic=(_,v)=>sent.Add(v.Roll(new Random(5))(v.Self));
        check(runtime.Apply(host,catalog.Compile(spec),"voice",1,false) &&
              runtime.Schedule.First==10000 && string.IsNullOrEmpty(host.WatchedAttributes.GetString(ActiveLayer.Key)),
              "scheduled voice stays out of replicated loops");
        runtime.Schedule.Dispatch(now=21000);
        check(sent.Count==1 && VisualLayer.Read(JArray.Parse(sent.Single())).Single() is VoiceLayer {Response:EnumTalkType.IdleShort} &&
            runtime.Schedule.First==25000,"skip missed voice attempts and keep effect expiry");
        runtime.Detach(host);
        check(runtime.Schedule.Count==0,"unload clears scheduled voice");
        Playback(check,host,layer);
    }

    private static void Playback(Action<bool,string> check,EntityPlayer host,VoiceLayer layer)
    {
        var client=FixedReply.Factory<IClientPlayer,EntityPlayer>("get_Entity")(host);
        host.talkUtil=new EntityTalkUtil(null!,host,false) {soundName=new AssetLocation("sounds/voice/altoflute"),
            pitchModifier=.8f,volumneModifier=.8f,chordDelayMul=1.1f};
        var starts=new List<SoundParams>();
        int disposed=0;
        bool present=true;
        var world=Stub.Create<IClientWorldAccessor>((name,args)=>{
            if (name=="get_Player") return client;
            if (name=="GetEntityById") return present?host:null;
            if (name!="LoadSound") throw new InvalidOperationException(name);
            var param=(SoundParams)args![0]!;
            return Stub.Create<ILoadedSound>(key=>{
                if (key=="Start") starts.Add(param);
                if (key=="Dispose") disposed++;
                if (key is "get_HasStopped" or "get_IsDisposed") return false;
                return null;
            });
        });
        var api=Stub.Create<ICoreClientAPI>(key=>key=="get_World"?world:throw new InvalidOperationException(key));
        var player=new VoicePlayback();
        var packet=new CastPacket {NearbyRange=24, VoiceSeed=9};
        player.Queue(host,layer,packet,0);
        player.Update(api,199,50,true);
        check(starts.Count==0,"voice delay");
        player.Update(api,200,50,true);
        var start=starts.Single();
        check(start.Location.Path=="sounds/voice/altoflute" && start.Range==24 && Math.Abs(start.Pitch-1.8f)<.001f &&
            Math.Abs(start.Volume-.2f)<.001f && host.talkUtil.pitchModifier==.8f,"speaker instrument, gain and untouched speech");
        player.Update(api,375,50,true);
        check(starts.Count==2 && disposed==0,"overlapping voice sounds");
        present=false;
        player.Update(api,400,50,true);
        check(player.Count==0 && disposed==2,"speaker unload releases playing notes and pending ones");
        present=true;
        player.Queue(host,layer,packet,500);
        player.Update(api,2000,50,true);
        check(player.Count==0 && starts.Count==2,"late frames skip missed notes");
        packet.Periodic=true;
        player.Queue(host,layer,packet,2000);
        player.Update(api,2200,100,false);
        check(player.Count==0 && starts.Count==2,"periodic voices respect the continuous setting");
        for (int i=0;i<100;i++) player.Queue(host,layer,packet,3000);
        player.Update(api,3200,50,true);
        check(player.Count==VoicePlayback.Limit && starts.Count==2+VoicePlayback.Limit,"bounded client voice queue");
        player.Clear();
        check(player.Count==0 && disposed==starts.Count,"voice disposal releases all sounds");
    }
}
