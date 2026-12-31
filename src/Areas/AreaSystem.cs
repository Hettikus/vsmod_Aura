using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

public sealed partial class AuraSystem
{
    private AreaTracker? areas;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int X,int Z),byte> changedColumns = new();

    internal AreaEmitter RegisterEmitter(JObject data, BlockPos pos, string code)
    {
        var area = AreaEmitter.Parse(data,pos,code,server.World.BlockAccessor.MapSizeY,catalog);
        areas!.Add(area);
        return area;
    }

    internal void UnregisterEmitter(AreaEmitter emitter) => areas?.Remove(emitter);

    private Room? FindRoom(AreaEmitter area)
    {
        if (server.World.BlockAccessor.GetChunkAtBlockPos(area.Center) == null) return null;
        var room = server.ModLoader.GetModSystem<RoomRegistry>()?.GetRoomForPosition(area.Center);
        if (room == null || room.AnyChunkUnloaded != 0) return null;
        // A cached vanilla room may still span a column that has just unloaded.
        var box = room.Location;
        for (int x=AreaEmitter.Chunk(box.X1); x<=AreaEmitter.Chunk(box.X2); x++)
        for (int z=AreaEmitter.Chunk(box.Z1); z<=AreaEmitter.Chunk(box.Z2); z++)
        for (int y=AreaEmitter.Chunk(box.Y1); y<=AreaEmitter.Chunk(box.Y2); y++)
            if (server.World.BlockAccessor.GetChunk(x,y+area.Center.dimension*Vintagestory.API.Config.GlobalConstants.DimensionSizeInChunks,z)==null)
                return null;
        return room;
    }

    private IEnumerable<Entity> FindCreatures(AreaEmitter area)
    {
        // Pad the query to include the full last block. Membership uses the feet block.
        var start = area.Min.Copy();
        var end = area.Max.AddCopy(1,1,1);
        int height = server.World.BlockAccessor.MapSizeY;
        start.Y = Math.Max(0,start.Y);
        end.Y = Math.Min(height,end.Y);
        if (start.Y >= end.Y) return [];
        return server.World.GetEntitiesInsideCuboid(start,end,
            e => e is EntityAgent and not EntityPlayer && e.Alive && e.GetBehavior<EntityBehaviorHealth>() != null);
    }

    private void AreaDeath(Entity host, DamageSource cause)
    {
        if (host is not EntityPlayer)
        {
            runtime.CombatDeath(host,cause);
            areas?.Exit(host);
        }
    }

    private void AreaDirty(Vec3i pos, IWorldChunk chunk, EnumChunkDirtyReason reason) => DirtyColumn(pos.X,pos.Z);
    private void AreaUnloaded(Vec3i pos) => DirtyColumn(pos.X,pos.Z);
    private void AreaLoaded(Vec2i pos, IWorldChunk[] chunks) => DirtyColumn(pos.X,pos.Y);

    private void DirtyColumn(int x,int z)
    {
        if (disposed || areas?.WatchesRoom(x,z) != true || !changedColumns.TryAdd((x,z),0)) return;
        // Allow vanilla to invalidate its room cache first. Never mutate grants on a chunk thread.
        server.Event.EnqueueMainThreadTask(() =>
        {
            changedColumns.TryRemove((x,z),out _);
            if (!disposed) areas?.Invalidate(x,z);
        },"aura-room");
    }
}
