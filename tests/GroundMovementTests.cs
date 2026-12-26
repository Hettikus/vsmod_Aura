using Aura;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

internal static class GroundMovementTests
{
    private sealed class Rider : EntityPlayer
    {
        internal void Ride(Entity? mount) => MountedOn = mount == null ? null :
            GameProxy.Make<IMountableSeat>((name,_)=>name=="get_Entity" ? mount : null);
    }

    private sealed class Animal : EntityAgent
    {
        internal Rider? Driver;
        private IMountable? seats;
        public override T? GetInterface<T>() where T:class =>
            (seats ??= GameProxy.Make<IMountable>((name,_)=>name=="get_Controller" ? Driver : null)) as T;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Travel(EntityAgent host)
    {
        PModule module = new PModuleOnGround();
        host.Pos.Motion.Set(0,0,0);
        host.Controls.WalkVector.Set(1,0,0);
        module.DoApply(.02f,host,host.Pos,host.Controls);
        return host.Pos.Motion.X;
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        using var hooks = new GameHooks(effects,()=>now);
        check(!GameHooks.Patches.Failed("groundmovement"),"ground movement installed");
        var rider = new Rider { PrevFrameCanStandUp=true };
        var elk = new Animal();
        static Block Surface(string code,float speed,EnumBlockMaterial material) =>
            new() { Code=new(code), WalkSpeedMultiplier=speed, BlockMaterial=material, DragMultiplier=1 };
        var road = Surface("game:stonepath",1.3f,EnumBlockMaterial.Stone);
        var snow = Surface("game:snowlayer-5",.75f,EnumBlockMaterial.Snow);
        var air = Surface("game:air",1,EnumBlockMaterial.Air);
        var soil = Surface("game:soil",1,EnumBlockMaterial.Soil);
        var below = soil;
        var inside = air;
        int reads = 0;
        var blocks = GameProxy.Make<IBlockAccessor>((name,args) => {
            reads++;
            return name=="GetBlockRaw" ? below : inside;
        });
        var world = GameProxy.Make<IWorldAccessor>((name,args)=>name=="get_BlockAccessor" ? blocks : null);
        foreach (EntityAgent host in new EntityAgent[]{rider,elk})
        {
            host.World = world;
            host.OnGround = true;
            host.Pos.SetPos(.5,10,.5);
        }
        bool Apply(EntityAgent target,string code,string op)
        {
            var def = catalog.Compile(EffectSpec.Parse("{code:'test:"+code+"',duration:{type:'permanent'},operations:["+op+"]}"));
            return effects.Apply(target,def,code,1,false);
        }
        static bool Near(double a,double b) => Math.Abs(a-b)<.00001;
        double baseline = Travel(rider), animal = Travel(elk);
        check(baseline>0 && animal>0,"vanilla player and animal travel");
        below=road;
        inside=snow;
        reads=0;
        check(Near(Travel(rider)/baseline,1.3*.75),"vanilla road and snow");
        int vanillaReads = reads;
        var sample = catalog.Compile(EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","trail-rider.json"))));
        effects.SetPolling(false);
        effects.SetStepping(false);
        check(effects.Apply(rider,sample,"trail",1,false) && effects.Positions.Count==0,"terrain requires no polling or stepping switch");
        reads=0;
        check(Near(Travel(rider)/baseline,1.3*1.2*.875) && reads==vanillaReads,"road boost and snow resistance reuse only vanilla block reads");
        var original = rider.WatchedAttributes[GroundMovement.Key];
        inside=air;
        check(Near(Travel(rider)/baseline,1.56),"immediate terrain change while stationary");
        below=soil;
        check(Near(Travel(rider)/baseline,1) && ReferenceEquals(original,rider.WatchedAttributes[GroundMovement.Key]),"no terrain state writes");
        below=road;
        rider.Ride(elk);
        check(Near(Travel(elk)/animal,1.3),"a passenger grants no bonus");
        elk.Driver=rider;
        check(Near(Travel(elk)/animal,1.56),"current controller contributes on mount terrain");
        check(Apply(elk,"elk","{type:'aura:groundSpeed',value:1.5}") &&
            Near(Travel(elk)/animal,1.56*1.5),"mount's own modifier multiplies with rider");
        check(Apply(rider,"ride","{type:'aura:groundSpeed',value:0.8,subject:'mount'}") &&
            Near(Travel(elk)/animal,1.56*1.5*.8),"mount-only effect");
        rider.Ride(null);
        check(Near(Travel(elk)/animal,1.3*1.5) && Near(Travel(rider)/baseline,1.56),"dismount ignores stale controller and mount-only effects");
        effects.Detach(elk);
        check(Near(Travel(elk)/animal,1.3),"unload removes mount rules");
        below=snow;
        inside=snow;
        check(Near(Travel(rider)/baseline,.875*.875),"each occupied layer restores its own penalty");
        rider.Pos.Y=10.4;
        check(Near(Travel(rider)/baseline,.875),"single occupied block counted once");
        check(Apply(rider,"warm","{type:'aura:terrainPenaltyResistance',value:0.5,terrain:{layer:'inside',materials:['Snow']}}") &&
            Near(Travel(rider)/baseline,.9375),"stack resistances on remaining penalty");
        rider.Pos.Y=10;
        below=road;
        check(Apply(rider,"filter","{type:'aura:groundSpeed',value:2,terrain:{materials:['Snow'],blocks:['game:snow*'],maxSpeed:1}}") &&
            Near(Travel(rider)/baseline,1.56*.9375*2),"combined speed bounds use unmodified terrain");
        below=soil;
        inside=Surface("mod:snowlayer-5",.75f,EnumBlockMaterial.Snow);
        check(Near(Travel(rider)/baseline,.875),"namespace and material matching independent of vanilla code");
        inside=snow;
        effects.Remove(rider,"filter");
        effects.Remove(rider,"warm");
        effects.Remove(rider,"ride");
        effects.Schedule.Dispatch(now=60000);
        check(!rider.WatchedAttributes.HasAttribute(GroundMovement.Key) && Near(Travel(rider)/baseline,.75),"timed terrain effect expires");
        rider.WatchedAttributes.SetFloat("traction",.5f);
        check(Apply(rider,"scaled","{type:'aura:terrainPenaltyResistance',value:1,scaling:{source:'watchedAttribute',key:'traction'}}") &&
            Near(Travel(rider)/baseline,.875),"scaled resistance");
        rider.WatchedAttributes.SetFloat("traction",1);
        check(Near(Travel(rider)/baseline,1),"complete resistance");
        check(Apply(rider,"only","{type:'aura:groundSpeed',value:2,terrain:{blocks:['game:soil'],materials:['Snow']}}") &&
            Near(Travel(rider)/baseline,1),"code and material must match the same block");
        effects.Detach(rider);
        check(!rider.WatchedAttributes.HasAttribute(GroundMovement.Key),"clear terrain rules on detach");
        foreach (var invalid in new[]{"terrain:{minSpeed:1.1,maxSpeed:1}","scaling:{source:'watchedAttribute',key:'aura:groundMovement'}"})
        {
            try { Apply(rider,"invalid","{type:'aura:groundSpeed',value:1,"+invalid+"}"); throw new Exception("Invalid terrain accepted"); }
            catch(ArgumentException) { check(true,"reject invalid terrain bounds and reserved key"); }
        }
    }
}
