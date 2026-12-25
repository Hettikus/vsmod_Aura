using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal static class ClimbingTests
{
    private sealed class Player : EntityPlayer
    {
        internal Player()
        {
            Properties = new() { CanClimb = true, ClimbTouchDistance = .5f };
            CollisionBox = new(-.3f,0,-.3f,.3f,1.85f,.3f);
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        var config=new ServerSettings();
        var server = ImmTests.Settings("movement");
        check(config.EnableClimbingEffects && server.Any(s=>(string?)s["Map"]=="EnableClimbingEffects") &&
            server.Any(s=>(string?)s["Map"]=="WallClimbingExclusions" && (string?)s["Type"]=="String"),"server climbing settings");
        Block Cube(string code) => new() { Code = new(code), CollisionBoxes = [new(0,0,0,1,1,1)] };
        var filter = new WallFilter(config.WallClimbingExclusions);
        foreach (string code in new[]{"rockpolished-granite","polishedrockslab-basalt-up","glass-plain","glasspane-leaded-oak",
            "tile-2x2-plain-blue","tileslab-2x2-plain-blue-up","lakeice","packedglacierice","ice-packedglacier","glacierice","metalblock-new-plain-iron","metalsheet-copper"})
            check(filter.Excluded(Cube("game:"+code)),"exclude "+code);
        var rock=Cube("game:rock-granite");
        check(!filter.Excluded(rock) && !filter.Excluded(Cube("mod:glass-plain")) &&
            new WallFilter(" rock-*, *:tile-*-blue ").Excluded(Cube("mod:tile-red-blue")) &&
            new WallFilter("").Excluded(rock)==false,"anchored wildcard matching and empty filter");
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        var effects=new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var spec=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","wall-climber.json")));
        var player=new Player();
        bool Apply() => effects.Apply(player,catalog.Compile(new(spec)),"test",1,false);
        var physics=new EntityBehaviorPlayerPhysics(player);
        var controls=new EntityControls { Forward=true, Jump=true };
        controls.WalkVector.Set(1,0,0);
        var pos=player.Pos;
        pos.SetPos(.65,10,.5);
        var wall=rock;
        int reads=0;
        var blocks=SurvivalTests.Stub.Create<IBlockAccessor>((name,args)=>{
            if (name!="GetBlock") return null;
            reads++;
            return wall;
        });
        player.World=SurvivalTests.Stub.Create<IWorldAccessor>(m=>m=="get_BlockAccessor"?blocks:null);
        bool Grab()
        {
            controls.IsClimbing=false;
            return Climbing.Resolve(controls,physics,pos);
        }
        check(Apply() && Climbing.ScaleSpeed(1,physics)==1.5f,"wall and speed effect");
        controls.Jump=false;
        check(!Grab() && reads==0,"no passive attachment or block checks");
        controls.Jump=true;
        controls.WalkVector.Set(0,0,0);
        check(!Grab(),"require motion into wall");
        controls.WalkVector.Set(1,0,0);
        player.OnGround=false;
        pos.Motion.Y=-.1;
        check(!Grab(),"reject fall catch");
        pos.Motion.Y=0;
        check(Grab() && controls.IsClimbing && player.ClimbingOnFace==BlockFacing.EAST,"grip wall in reach");
        controls.Forward=controls.Jump=false;
        pos.Motion.Y=.03;
        check(Grab() && pos.Motion.Y==0,"hang without input");
        controls.Sneak=true;
        check(Grab(),"allow descent");
        controls.Backward=true;
        check(!Grab(),"detach backwards");
        controls.Backward=controls.Sneak=false;
        controls.Forward=controls.Jump=true;
        wall=Cube("game:glass-plain");
        check(!Grab(),"default glass exclusion");
        effects.SetClimbing(true,"game:rock-*");
        check(Grab(),"live exclusion replacement");
        wall=rock;
        check(!Grab(),"drop grip on excluded block");
        effects.SetClimbing(true,"*");
        controls.IsClimbing=true;
        check(Climbing.Resolve(controls,physics,pos) && Climbing.ScaleSpeed(1,physics)==1.5f,"vanilla climbing remains active");
        effects.SetStepping(false);
        check(Climbing.ScaleSpeed(1,physics)==1.5f,"independent stepping switch");
        effects.SetClimbing(false,"");
        check(!Grab() && Climbing.ScaleSpeed(1,physics)==1 && effects.List(player,false).Length==0,"suspend both");
        effects.SetClimbing(true,"");
        check(Grab(),"resume wall grip");
        effects.Detach(player);
        check(!Grab() && Climbing.ScaleSpeed(1,physics)==1,"reset climbing");
        var speedOnly=(JObject)spec.DeepClone();
        ((JArray)speedOnly["operations"]!).RemoveAt(0);
        check(effects.Apply(player,catalog.Compile(new(speedOnly)),"speed",1,false) && !Grab(),"speed never grants wall access");
        using (var hooks=new GameHooks(effects,()=>0))
        {
            var ladder=Cube("game:ladder-stick-north");
            ladder.Climbable=true;
            var cell=new BlockPos(0,10,0,0);
            ladder.OnEntityCollide(player.World,player,cell,BlockFacing.EAST,new Vec3d(),false);
            check(Math.Abs(pos.Motion.Y-.06)<1e-6,"patched ladder collision push");
        }
        effects.Detach(player);
        var wallOnly=(JObject)spec.DeepClone();
        ((JArray)wallOnly["operations"]!).RemoveAt(1);
        check(effects.Apply(player,catalog.Compile(new(wallOnly)),"wall",1,false) && Grab() &&
            Climbing.ScaleSpeed(1,physics)==1,"wall access alone preserves speed");
        effects.Detach(player);
        foreach(var change in new[]{"{touchDistance:-1}","{allowHanging:'yes'}","{touchDistance:1.5}","{unknown:true}"})
        {
            var copy=(JObject)spec.DeepClone();
            foreach(var p in JObject.Parse(change).Properties()) copy["operations"]![0]![p.Name]=p.Value;
            try { catalog.Compile(new(copy)); throw new Exception("Invalid climbing settings accepted"); }
            catch(ArgumentException) { check(true,"reject invalid climbing options"); }
        }
    }
}
