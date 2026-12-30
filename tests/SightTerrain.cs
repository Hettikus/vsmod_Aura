using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

// Flat test lane. The fluid layer is empty. Expose actual selection boxes to
// the game's AABB traversal for grass, leaves and an optional distant wall.
internal sealed class SightTerrain : IWorldIntersectionSupplier
{
    internal const int X=500000, Y=120, Z=500000;
    private static readonly Block air=new(){Code=new("game:air"),SideSolid=default,SelectionBoxes=null,CollisionBoxes=null};
    private readonly Block grass=new(){Code=new("game:tallgrass-medium")};
    private readonly Block leaves=new(){Code=new("game:leaves-oak"),BlockMaterial=EnumBlockMaterial.Leaves};
    private readonly Block wall=new(){Code=new("game:rock-granite"),BlockMaterial=EnumBlockMaterial.Stone};
    internal bool Foliage;
    internal int WallX=int.MaxValue;
    public IBlockAccessor blockAccessor {get;}=FixedReply.Factory<IBlockAccessor,Block>("GetBlock")(air);

    public Block GetBlock(BlockPos p)
    {
        if(p.X==WallX) return wall;
        if(!Foliage || p.X<=X) return air;
        return (p.X&1)==0 ? leaves : grass;
    }
    public Cuboidf[] GetBlockIntersectionBoxes(BlockPos p)=>GetBlock(p).SelectionBoxes;
    public Entity[] GetEntitiesAround(Vec3d pos,float h,float v,ActionConsumable<Entity>? matches=null)=>[];
    public bool IsValidPos(BlockPos p)=>true;
    public Vec3i MapSize {get;}=new(1000000,256,1000000);
}
