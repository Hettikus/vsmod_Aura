using Aura;
using Newtonsoft.Json.Linq;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal static class FallDamageTests
{
    private sealed class Subject : EntityPlayer
    {
        public float Damage;
        public EnumAppSide Side = EnumAppSide.Server;
        public Subject()
        {
            Properties = new() { FallDamage = true, FallDamageMultiplier = 1 };
            Pos.Y = 100;
            World = SurvivalTests.Stub.Create<IWorldAccessor>(m=>m=="get_Side"?Side:null);
        }
        public override bool ReceiveDamage(DamageSource source, float damage)
        {
            if (source.Source != EnumDamageSource.Fall || source.Type != EnumDamageType.Gravity)
                throw new Exception("Expected vanilla Gravity damage");
            Damage += damage;
            return true;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Land(EntityBehavior health, Vec3d contact, double motion) => health.OnFallToGround(contact,motion);

    internal static void Run(Action<bool,string> check)
    {
        var server = ImmTests.Settings("movement");
        check(new ServerSettings().EnableVelocityFallDamage && server.Any(s=>(string?)s["Map"]=="EnableVelocityFallDamage" &&
            (string?)s["Type"]=="Boolean"),"server velocity damage defaults on");
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var effects=new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        using var hooks=new ItemHooks(effects,()=>0);
        var host=new Subject();
        var health=new EntityBehaviorHealth(host);
        float Damage(double speed,double distance,bool enabled=true)
        {
            effects.VelocityFallDamage=enabled;
            host.Damage=0;
            var contact=new Vec3d(0,host.Pos.Y+distance,0);
            Land(health,contact,-speed/60);
            if (contact.Y!=host.Pos.Y+distance) throw new Exception("Mutated contact position");
            return host.Damage;
        }
        check(Damage(11.81,100)==0 && Damage(11.81,100,false)>60,"reduced gravity long fall and vanilla switch");
        float hit=Damage(25,1);
        check(hit>17 && hit<19 && Damage(25,283)==hit && Damage(25,1,false)==0,"impact speed independent of distance");
        check(Damage(0,100)==0 && Damage(-30,100)==0,"zero and upward motion");
        check(Damage(39.8,1)>230 && Damage(40.10843,1)>280 && float.IsFinite(Damage(125,1)) &&
            Damage(125,1)>Damage(40.10843,1),"terminal and superterminal damage stay finite and lethal");
        check(Math.Abs(Damage(39.800001,1)-Damage(39.799999,1))<.001,"continuity at tangent");
        host.Stats.Set("fallDamageFactor","sample",-.5f,false);
        check(Math.Abs(Damage(25,20)-hit*.5)<.0001,"respect landing damage stat");
        host.Stats.Remove("fallDamageFactor","sample");
        host.Stats.Set("fallDamageThreshold","sample",.5f,false);
        check(Damage(16,90)==0,"respect threshold stat");
        host.Stats.Remove("fallDamageThreshold","sample");
        host.Properties.FallDamageMultiplier=.5f;
        check(Math.Abs(Damage(25,100)-Damage(25,FallDamage.EquivalentHeight(25),false))<.0001 &&
            Damage(25,100)<hit,"apply property multiplier to equivalent distance before threshold");
        host.Properties.FallDamageMultiplier=1;
        host.Properties.FallDamage=false;
        check(Damage(25,100)==0,"respect disabled landing damage");
        host.Properties.FallDamage=true;
        host.Side=EnumAppSide.Client;
        check(Damage(25,1)==0,"client health callback unchanged");
        host.Side=EnumAppSide.Server;
        host.ServerControls.Gliding=true;
        host.Pos.Pitch=4.7f;
        check(Damage(35,1)==0 && Damage(35,50)==Damage(35,50,false),"preserve vanilla glider checks");
        host.ServerControls.Gliding=false;

        // Compare both modes against the same impact sample from real vanilla modules.
        var gravity=new PModuleGravity();
        var drag=new PModuleMotionDrag();
        var controls=new EntityControls();
        double travelled=0, maxError=0;
        host.Pos.Motion.Set(0,0,0);
        int height=1;
        for(int tick=0; height<=283 && tick<1000; tick++)
        {
            double sample=-60*host.Pos.Motion.Y;
            gravity.DoApply(1f/60,host,host.Pos,controls);
            drag.DoApply(1f/60,host,host.Pos,controls);
            travelled-=host.Pos.Motion.Y;
            if(travelled<height) continue;
            maxError=Math.Max(maxError,Math.Abs(Damage(sample,height,false)-Damage(sample,height)));
            height++;
        }
        check(height==284 && maxError<.31,$"vanilla scale at 1–283 blocks, max error {maxError:F4} HP");
    }
}
