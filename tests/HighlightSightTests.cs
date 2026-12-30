using Aura;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

internal static class HighlightSightTests
{
    private const int X=500000,Y=120,Z=500000;

    internal static void Run(HighlightLayer layer,Action<bool,string> check)
    {
        var terrain=new Hill();
        var test=new AABBIntersectionTest(terrain);
        var viewer=new EntityPlayer();
        viewer.Pos.SetPos(X+.5,Y+.001,Z+.5);
        viewer.CameraPos.Set(viewer.Pos.XYZ);
        var animal=new EntityAgent();
        animal.SetSelectionBox(1.2f,1);
        animal.Pos.SetPos(X+20.5,Y-6,Z+.5);
        bool Blocks(BlockPos pos,Block block)=>!layer.Ignore(block.Code.ToString(),block.BlockMaterial);
        bool Visible()=>HighlightTargets.ClearSight(test,Blocks,viewer,animal);

        viewer.LocalEyePos.Set(0,0,0);
        check(!Visible() && test.pos.X==X && test.pos.Y==Y-1,"a foot-level downhill ray hits the supporting block");
        viewer.LocalEyePos.Set(0,1.7,0);
        check(Visible(),"standing player sees a downhill animal on land");
        terrain.Wet=true;
        animal.Pos.SetPos(X+20.5,Y-5.7,Z+.5);
        check(Visible(),"standing player sees a downhill animal in water");
        viewer.CameraPos.Set(X-3,Y+3,Z+1);
        viewer.LocalEyePos.Set(.1,1.36,-.05);
        check(Visible() && test.ray.origin.DistanceTo(viewer.Pos.XYZ.Add(viewer.LocalEyePos))<1e-6,
            "sight follows the full crouched eye offset even with a displaced camera");
        terrain.Obstacle=terrain.Stone;
        check(!Visible(),"a solid wall still hides the animal");
        terrain.Obstacle=new Block {Code=new("game:leaves-oak"),BlockMaterial=EnumBlockMaterial.Leaves};
        check(Visible(),"configured leaves allow the outline");
        terrain.Obstacle=null;
        check(Visible(),"animal stays visible after leaving vegetation");

        var lane=new SightTerrain();
        var rays=new AABBIntersectionTest(lane);
        var visual=HighlightLayer.Read(Newtonsoft.Json.Linq.JObject.Parse(
            "{occlusion:'vegetation',ignoreMaterials:['Leaves']}"));
        var entry=new HighlightTargets.Entry(visual,"",0);
        viewer.LocalEyePos.Set(0,1.7,0);
        animal.Pos.SetPos(X+50.5,Y,Z+.5);
        check(HighlightTargets.ClearSight(rays,entry.Blocks,viewer,animal),"empty fluid layer allows a clear ray");
        lane.Foliage=true;
        check(HighlightTargets.ClearSight(rays,entry.Blocks,viewer,animal),"ignore interleaved grass and leaves");
        lane.WallX=X+48;
        check(!HighlightTargets.ClearSight(rays,entry.Blocks,viewer,animal),"a distant stone wall blocks all three samples");
    }

    private sealed class Hill:IWorldIntersectionSupplier
    {
        internal readonly Block Stone=new(){Code=new("game:rock-granite")};
        private readonly Block air=new(){Code=new("game:air"),SideSolid=default,SelectionBoxes=null,CollisionBoxes=null};
        private readonly Block water=new(){Code=new("game:water-still-7"),BlockMaterial=EnumBlockMaterial.Water,
            SideSolid=default,SelectionBoxes=null,CollisionBoxes=null};
        internal bool Wet;
        internal Block? Obstacle;

        internal Hill()
        {
            blockAccessor=GameProxy.Make<IBlockAccessor>((name,args)=>name=="GetBlock"
                ? (GetBlock((BlockPos)args![0]!)==water ? water : air) : throw new NotSupportedException(name));
        }

        public Block GetBlock(BlockPos p)
        {
            if (p.Y<(Wet?Y-8:Y-6) || (p.X<X+2 && p.Y<Y)) return Stone;
            if (p.X==X+10 && p.Y<Y+1 && Obstacle!=null) return Obstacle;
            return Wet && p.Y<Y-5 ? water : air;
        }
        public Cuboidf[] GetBlockIntersectionBoxes(BlockPos p)=>GetBlock(p).SelectionBoxes;
        public Entity[] GetEntitiesAround(Vec3d pos,float h,float v,ActionConsumable<Entity>? matches=null)=>[];
        public bool IsValidPos(BlockPos p)=>true;
        public Vec3i MapSize=>new(1000000,256,1000000);
        public IBlockAccessor blockAccessor{get;}
    }
}
