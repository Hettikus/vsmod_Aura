using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

// A sub-block anchor selects a cell of the owning multiblock. It never places a light block.
internal readonly record struct BlockLamp(int X, int Y, int Z, byte H, byte S, byte V)
{
    internal byte[] Hsv => [H,S,V];
    internal BlockPos At(BlockPos origin) => origin.AddCopy(X,Y,Z);
}

internal static class BlockLighting
{
    internal static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.GetLightHsv)),
            postfix: new HarmonyMethod(typeof(BlockLighting), nameof(AfterLight)));

    // Lighting workers only read an immutable snapshot. Skip held stacks and ordinary blocks.
    private static void AfterLight(CollectibleObject __instance, IBlockAccessor __0, BlockPos? __1, ref byte[] __result)
    {
        if (__1 == null || __0 == null || __instance is not Block block) return;
        var origin = __1;
        if (block is BlockMultiblock part && part.OffsetInv != null) origin = origin.AddCopy(part.OffsetInv);
        else if (!HasStorage(block)) return;
        if (__0.GetBlockEntity(origin)?.GetBehavior<AuraStorageBehavior>() is not {} storage) return;
        foreach (var lamp in storage.Lamps)
            if (lamp.X == __1.X-origin.X && lamp.Y == __1.Y-origin.Y && lamp.Z == __1.Z-origin.Z)
            {
                __result = ColorUtil.MergeLightHSV(__result, lamp.Hsv);
                return;
            }
    }

    private static bool HasStorage(Block block)
    {
        if (block.BlockEntityBehaviors is not {Length:>0} types) return false;
        foreach (var behavior in types)
            if (behavior.Name == "AuraStorage") return true;
        return false;
    }

    internal static bool Owns(Block controller, Block cell, BlockLamp lamp) =>
        lamp is { X:0,Y:0,Z:0 } ? ReferenceEquals(controller,cell) :
        cell is BlockMultiblock { OffsetInv: {} offset } &&
            offset.X == -lamp.X && offset.Y == -lamp.Y && offset.Z == -lamp.Z;

    internal static BlockLamp[] Mix(IEnumerable<EmitLight> lights, System.Func<string,ToolAnchor?> find,
        System.Numerics.Matrix4x4 rotation)
    {
        var cells = new Dictionary<(int X,int Y,int Z),LightMix>();
        foreach (var light in lights)
        {
            (int,int,int) key = default;
            if (light.Anchor is string name)
            {
                if (find(name) is not {} anchor) continue;
                var p = System.Numerics.Vector3.Transform(anchor.Center,rotation);
                key = ((int)Math.Floor(p.X),(int)Math.Floor(p.Y),(int)Math.Floor(p.Z));
            }
            var mix = cells.GetValueOrDefault(key);
            mix.Include(light,1);
            cells[key] = mix;
        }
        List<BlockLamp> result = [];
        foreach (var (cell,mix) in cells)
            if (mix.Resolve() is {} hsv) result.Add(new(cell.X,cell.Y,cell.Z,hsv[0],hsv[1],hsv[2]));
        return result.ToArray();
    }
}

public sealed partial class AuraStorageBehavior
{
    internal volatile BlockLamp[] Lamps = [];
    // Persist the previous emission to remove stale light if the timer ran out while unloaded.
    private const string LightKey = "aura:blockLight";

    private void Relight(BlockLamp[] next, bool removing = false)
    {
        var old = Lamps;
        if (old.AsSpan().SequenceEqual(next)) return;
        Lamps = next;
        if (Api == null) return;
        var accessor = Api.World.BlockAccessor;
        foreach (var lamp in old)
        {
            if (next.Contains(lamp)) continue;
            var cell = lamp.At(Pos);
            var current = accessor.GetBlock(cell);
            if (!BlockLighting.Owns(Block,current,lamp)) continue;
            accessor.RemoveBlockLight(lamp.Hsv,cell);
            if (!removing && current.LightHsv[2] > 0 && !next.Any(n => n.X==lamp.X && n.Y==lamp.Y && n.Z==lamp.Z))
                accessor.ExchangeBlock(current.Id,cell);
        }
        if (removing) return;
        // As in vanilla clutter, exchange the same block ID to request a lighting update.
        foreach (var lamp in next)
        {
            if (old.Contains(lamp)) continue;
            var cell = lamp.At(Pos);
            var current = accessor.GetBlock(cell);
            if (BlockLighting.Owns(Block,current,lamp)) accessor.ExchangeBlock(current.Id,cell);
        }
    }
}
