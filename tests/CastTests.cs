using Aura;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

internal static class CastTests
{
    internal static void Run(Action<bool,string> check)
    {
        var spec = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","frost-cast.json")));
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var changes = new List<EffectChange>();
        var runtime = new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,changes.Add,()=>{});
        var host = new TestHost();
        bool Cast(EffectChange e) => CastVisuals.Trigger(e.Reason,e.Status);
        var def = catalog.Compile(spec);
        check(runtime.Apply(host,def,"demo",1,false) && changes.Count(Cast)==1,"one cast for a timed application");
        check(runtime.Apply(host,def,"demo",1,false) && changes.Count(Cast)==2,"one extra cast for refresh");
        var status = changes.Last(Cast).Status;
        check(!CastVisuals.Trigger("applied",status with {StackCount=0}) &&
            !CastVisuals.Trigger("applied",status with {IsGrant=true}) &&
            !CastVisuals.Trigger("restored",status) && !CastVisuals.Trigger("updated",status) &&
            CastVisuals.Trigger("stacked",status) && CastVisuals.Trigger("instant",status with {Enabled=false,RemainingMs=0}),
            "cast event selection excludes suppressed, grant and restored instances");
        changes.Clear();
        runtime.Detach(host);
        runtime.Restore(host,false);
        check(!changes.Any(Cast) && runtime.List(host,true).Single().Spec.Json==spec.Json,"saved presentation survives without replay");
        var plan = spec.Visuals!;
        var roll = plan.Roll(new Random(5));
        var packet = new CastPacket { Layers=roll(plan.ObserverMask(100,50)), NearbyRange=50, X=5, Y=10, Z=3, Dimension=4, EntityId=12345678901L, Height=2 };
        using var buffer = new MemoryStream();
        Serializer.Serialize(buffer,packet);
        buffer.Position=0;
        var copy = Serializer.Deserialize<CastPacket>(buffer);
        var layers = VisualLayer.Read(JArray.Parse(roll(plan.Self)));
        check(copy.EntityId==12345678901L && copy.NearbyRange==50 && copy.Dimension==4 && copy.X==5 && copy.Height==2 && layers.Length==3 &&
            VisualLayer.Read(JArray.Parse(copy.Layers)).Single() is ParticleLayer && !copy.Layers.Contains("walkspeed"),
            "cast packet round trip sends only public particles to observers");
        var frost=(ScreenLayer)layers[0];
        check(frost.Alpha(0)==0 && frost.Alpha(.125f)==.4f && frost.Alpha(.5f)==.8f &&
            frost.Alpha(1.375f)==.4f && frost.Alpha(2)==0,"screen envelope fades independently of gameplay");
        var audience=CastVisuals.Read(JObject.Parse("{onCast:[{type:'aura:particles',audience:'others'},{type:'aura:particles',audience:'self'}]}"))!;
        check(audience.Self==2 && audience.ObserverMask(0,50)==1,"self and others exclude one another");
        var overlay=VisualLayer.Read(JArray.Parse("""
        [{type:'aura:tint',color:'#12345680'},{type:'aura:screenFlash'},{type:'aura:texture',texture:'demo:textures/mist.png'}]
        """));
        check(overlay[0].Color==ColorUtil.ColorFromRgba(18,52,86,128) && ((ScreenLayer)overlay[1]).Alpha(0)>0 &&
            ((ScreenLayer)overlay[2]).Fit=="cover","RGBA tint, instant flash and default texture fit");
        check(StatusHud.FitTexture("cover",3200,900,1600,900)==(0,-450,3200,1800) &&
            StatusHud.FitTexture("contain",1200,900,1600,900)==(0,112.5f,1200,675) &&
            StatusHud.FitTexture("stretch",1200,900,1600,900)==(0,0,1200,900),"centered cover, contain and stretch on ultrawide and 4:3");
        foreach(bool ice in new[]{false,true})
        {
            var mask=StatusHud.MaskPixels(65,ice);
            check((mask[32*65+32]>>>24)==0 && mask.Take(65).Any(p=>(p>>>24)>0),"transparent mask center and visible edges");
            if (!ice) check(Enumerable.Range(32,32).All(x=>(mask[x+32*65]>>>24)<=(mask[x+1+32*65]>>>24)),"vignette eases towards center");
        }
        foreach (var (hex,packed) in new[]{("#FF0000",0xFFFF0000u),("#0000FF",0xFF0000FFu),("#12345680",0x80123456u)})
        {
            var particleLayer=(ParticleLayer)VisualLayer.Read(new JArray(new JObject {
                ["type"]="aura:particles", ["color"]=hex
            })).Single();
            check((uint)StatusHud.Burst(copy,particleLayer,1,new Random(4)).Single().Color==packed,
                "human RGB to BGRA particle bytes "+hex);
        }
        foreach(string shape in new[]{"point","box","ring","spiral","burst","sphere","implosion"})
        {
            var layer=(ParticleLayer)layers[2] with {Shape=shape};
            var particles=StatusHud.Burst(copy,layer,28,new Random(4)).ToArray();
            check(particles.Length==28 && particles.All(p=>p.ParticleModel==EnumParticleModel.Cube &&
                p.MinQuantity==1 && p.LifeLength>=.4f && p.LifeLength<=1.2f && double.IsFinite(p.MinPos.Y)),"particle geometry "+shape);
        }
        var shell = StatusHud.Burst(copy,(ParticleLayer)layers[2],28,new Random(42)).ToArray();
        double Distance(SimpleParticleProperties particle)
        {
            var pos = particle.MinPos;
            return Math.Sqrt(Math.Pow(pos.X-copy.X,2)+Math.Pow(pos.Y-copy.Y-copy.Height/2,2)+Math.Pow(pos.Z-copy.Z,2));
        }
        check(shell.All(p => Math.Abs(Distance(p)-1.1)<.00001 &&
            Math.Abs(p.MinPos.X-copy.X-p.MinVelocity.X*1.1/1.5)<.00001 &&
            Math.Abs(p.MinPos.Y-copy.Y-copy.Height/2-p.MinVelocity.Y*1.1/1.5)<.00001 &&
            Math.Abs(p.MinPos.Z-copy.Z-p.MinVelocity.Z*1.1/1.5)<.00001),
            "burst shell starts at the configured distance along its outward velocity");
        var bursts = VisualLayer.Read(JArray.Parse("""
        [{type:'aura:particles'}, {type:'aura:particles',shape:'burst',radius:0},
         {type:'aura:particles',shape:'burst',radius:[1,1.3]}, {type:'aura:particles',shape:'ring'}]
        """)).Cast<ParticleLayer>().ToArray();
        check(bursts.Take(2).All(b=>StatusHud.Burst(copy,b,10,new Random(1)).All(p=>Distance(p)==0)) &&
            bursts[3].Radius==new SpanValue(.45f,.45f),"omitted and zero burst radii use center, ring retains its default");
        var distances=StatusHud.Burst(copy,bursts[2],64,new Random(2)).Select(Distance).ToArray();
        check(distances.Min()>=.99999 && distances.Max()<=1.30001 && distances.Max()-distances.Min()>.2,
            "burst samples a radius per particle within the requested shell");
        var translocator = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","translocator-streams.json")));
        var streams = catalog.Compile(translocator).Spec.Visuals!;
        var random = new Random(86);
        var streamLayer = (ParticleLayer)VisualLayer.Read(JArray.Parse(streams.Roll(random)(streams.Self))).Single();
        var stream = new StatusHud.TwinStream(copy,streamLayer,1000);
        var emissions = new List<SimpleParticleProperties>();
        int budget = 256;
        bool Emit(long time) => stream.Advance(time,random,ref budget,emissions.Add);
        check(Emit(1000) && Emit(1049) && emissions.Count==2 && budget==250 &&
            emissions.All(p=>p.MinQuantity==3 && p.MinPos.Y-copy.Y is >=1.89 and <=2.11 &&
                p.MinVelocity.Y is >=-1.5f and <=-1 && p.Color==0x3235ddac &&
                p.LifeLength==.035f && p.addLifeLength==.5f),"opposed translocator streams share the particle budget");
        check(Emit(1050) && emissions.Count==4 && emissions[2].MinPos.Y==emissions[3].MinPos.Y &&
            Math.Abs(emissions[2].MinPos.X+emissions[3].MinPos.X-2*copy.X)<.00001 &&
            Math.Abs(emissions[3].MinPos.Z-copy.Z-.35*Math.Sin(.25))<.00001 &&
            Math.Abs(emissions[3].MinVelocity.X+.175*Math.Cos(.25))<.00001,
            "stream pair rotates five radians per second and falls inward");
        check(Emit(5350) && emissions.Count==6 && !Emit(5400),"stream skips missed steps and ends after 4.4 seconds");
        budget=3;
        var shortStream = new StatusHud.TwinStream(copy,streamLayer with { StreamDuration=.1f },0);
        check(shortStream.Advance(0,random,ref budget,emissions.Add) && emissions.Count==8 && budget==1 &&
            shortStream.Advance(50,random,ref budget,emissions.Add) && emissions.Count==8 &&
            !shortStream.Advance(100,random,ref budget,emissions.Add),"stream reserves equal shares and respects custom duration");
        var golden = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","golden-ring.json")));
        var ringPlan = catalog.Compile(golden).Spec.Visuals!;
        var rng = new Random(85);
        var ring = (ParticleLayer)VisualLayer.Read(JArray.Parse(ringPlan.Roll(rng)(ringPlan.Self))).Single();
        var counts = Enumerable.Range(0,512).Select(_ => ring.Count(rng,256)).ToArray();
        check(counts.Min()==40 && counts.Max()==64 && ring.Count(rng,12)==12 &&
            ((ParticleLayer)layers[2]).Count(rng,256)==28,"inclusive quantity, client budget and fixed count");
        var quads = StatusHud.Burst(copy,ring,64,rng).ToArray();
        var radii = quads.Select(q=>Math.Sqrt(Math.Pow(q.MinPos.X-copy.X,2)+Math.Pow(q.MinPos.Z-copy.Z,2))).ToArray();
        check(radii.Min()>=.69999 && radii.Max()<=.90001 && radii.Max()-radii.Min()>.1,
            "each ring particle uses one sampled radius for both horizontal axes");
        check(quads.All(q=>q.MinPos.Y-copy.Y is >=.19999 and <=.60001 && q.MinVelocity.Y==.8f) &&
            quads.Select(q=>q.MinPos.Y).Distinct().Count()>32,"vertical offsets vary independently of velocity");
        var point = (ParticleLayer)VisualLayer.Read(JArray.Parse("""
        [{type:'aura:particles',shape:'point',offset:{x:-1,y:0.25,z:[2,3]}}]
        """)).Single();
        check(StatusHud.Burst(copy,point,8,rng).All(q=>q.MinPos.X==4 && q.MinPos.Y==11.25 &&
            q.MinPos.Z is >=5 and <=6),"offsets add to base position on all axes");
        foreach (string field in new[]{"quantity:[1,1.5]","quantity:[64,40]","quantity:[0,1]","quantity:[1]",
            "radius:[1,0]","radius:[-1,2]","offset:{y:[2,1]}","offset:{z:9}","offset:{w:0}","offset:3","shape:'twinStreams',duration:0","shape:'twinStreams',angularSpeed:50","shape:'ring',angularSpeed:2"})
        {
            try { VisualLayer.Read(JArray.Parse("[{type:'aura:particles',"+field+"}]")); throw new Exception("Invalid particle range accepted"); }
            catch (ArgumentException) { check(true,"invalid particle field rejected "+field); }
        }
        foreach(string invalid in new[]{"{type:'aura:particles',quantity:200}","{type:'aura:particles',size:[2,1]}",
            "{type:'aura:tint',audience:'nearby'}","{type:'aura:texture',texture:'demo:textures/../bad.png'}",
            "{type:'aura:frost',opacity:2}","{type:'fake'}","{type:'aura:vignette',color:'blue'}"})
        {
            try { VisualLayer.Read(JArray.Parse("["+invalid+"]")); throw new Exception("Invalid cast accepted"); }
            catch (ArgumentException) { check(true,"invalid cast rejected"); }
        }
    }
}
