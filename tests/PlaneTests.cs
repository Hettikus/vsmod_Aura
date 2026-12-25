using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

internal static class PlaneTests
{
    internal static void Run(Action<bool,string> check)
    {
        var spec = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","plane-cast.json")));
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var plan = catalog.Compile(spec).Spec.Visuals!;
        var rng = new Random(23);
        var layer = (ParticleLayer)VisualLayer.Read(JArray.Parse(plan.Roll(rng)(plan.Self))).Single();
        var plane = layer.Plane!;
        check(plane.Due(0,48)==1 && plane.Due(750,48)==24 && plane.Due(1499,48)==47 &&
            plane.Due(1500,48)==48 && plane.Due(0,1)==1,"plane includes first and last spawn at duration endpoints");
        var packet = new CastPacket { X=4,Y=2,Z=3,Height=2,Dimension=1,EntityId=59 };
        var emitter = new StatusHud.PlaneEmission(packet,layer,1000,rng);
        int budget=128;
        var particles = new List<SimpleParticleProperties>();
        var feet = new Vec3d(4,2,3);
        bool Advance(long now) => emitter.Advance(now,rng,ref budget,e=>e.BodyPosition(feet,2),particles.Add);
        check(Advance(1000) && Advance(1010) && particles.Count==1 && Advance(1750) && particles.Count==24,
            "plane count is total and independent of frame rate");
        feet.Y=5;
        check(!Advance(2500) && particles.Count==48 && budget==80 &&
            particles.Take(24).All(p=>Math.Abs(p.MinPos.Y-2.1)<.00001) &&
            particles.Skip(24).All(p=>Math.Abs(p.MinPos.Y-5.1)<.00001),"recipient motion affects only future spawns");
        check(particles.All(p=>p.MinPos.X is >=3 and <=5 && p.MinPos.Z is >=2.25 and <=3.75 &&
            p.MinVelocity.X==0 && p.MinVelocity.Z==0 && p.MinVelocity.Y is >=.8f and <=1.4f &&
            (uint)p.Color==0xFFFFD877u && p.ParticleModel==EnumParticleModel.Quad) && particles.Select(p=>p.MinPos.X).Distinct().Count()>40 &&
            particles.Select(p=>p.MinPos.Z).Distinct().Count()>40,"uniform rectangular samples with parallel velocities");
        ParticleLayer Read(string fields) => (ParticleLayer)VisualLayer.Read(JArray.Parse(
            "[{type:'aura:particles',shape:'plane',"+fields+"}]")).Single();
        var fixedLayer=Read("attachment:'cast',duration:0,normal:{z:3},direction:{x:-2},speed:4,offset:{z:1}");
        var fixedPlane=new StatusHud.PlaneEmission(packet,fixedLayer,0,rng);
        particles.Clear();
        budget=7;
        check(!fixedPlane.Advance(0,rng,ref budget,_=>throw new Exception("fixed anchor looked up entity"),particles.Add)
            && particles.Count==7 && budget==0 && particles.All(p=>p.MinPos.Z==4 && p.MinVelocity.X==-4 &&
                p.MinVelocity.Y==0 && p.MinVelocity.Z==0),"independent normal, instant fixed plane and budget");
        var named=Read("attachmentPoint:'RightHand',direction:{x:1,y:2,z:3},quantity:1");
        var anchored=new StatusHud.PlaneEmission(packet,named,0,rng);
        budget=10;
        particles.Clear();
        check(!anchored.Advance(0,rng,ref budget,e=>e.Plane.Point=="RightHand" ? new Vec3d() : null,particles.Add)
            && particles.Count==1 && Math.Abs(particles[0].MinPos.X+2*particles[0].MinPos.Y+3*particles[0].MinPos.Z)<.00001,
            "named anchor receives an oblique plane perpendicular to travel");
        check(!new StatusHud.PlaneEmission(packet,named,0,rng).Advance(0,rng,ref budget,_=>null,particles.Add)
            && particles.Count==1,"missing body attachment skips layer");
        foreach (string invalid in new[]{"normal:{x:0}","direction:{}","direction:{a:1}","width:0",
            "duration:-1","speed:[2,1]","attachmentPoint:'Eyes',attachment:'cast'","attachmentPoint:'Eyes',position:'feet'"})
        {
            try { Read(invalid); throw new Exception("Invalid plane accepted"); }
            catch (ArgumentException) { check(true,"invalid plane rejected "+invalid); }
        }
    }
}
