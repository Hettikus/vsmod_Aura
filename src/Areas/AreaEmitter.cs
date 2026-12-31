using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

// All geometry is in whole blocks. Coordinates are local to the emitter's dimension.
internal sealed class AreaEmitter
{
    internal required BlockPos Source;
    internal required BlockPos Center;
    internal required BlockPos Min;
    internal required BlockPos Max;
    internal required bool Players, Creatures, UsesRoom, EnclosedOnly, Column;
    internal required EffectSpec[] Specs;
    internal EntityFilter? Filter;
    internal required EffectOrigin Origin;
    internal Room? Room;
    internal bool Registered;
    internal readonly HashSet<Vintagestory.API.Common.Entities.Entity> Members = new();

    // Each parsed emitter creates one origin shared by its transient grants.
    // Origin value equality would also match other blocks of the same type.
    internal bool OwnsGrant(Effect effect) =>
        effect.Transient && effect.Grant && ReferenceEquals(effect.Origin, Origin);

    internal string Key(int index) =>
        $"aura:area:{Source.dimension}:{Source.X}:{Source.Y}:{Source.Z}:{index}";

    internal static int Chunk(int n) => (int)Math.Floor((double)n / GlobalConstants.ChunkSize);

    internal IEnumerable<(int X, int Z)> Cells()
    {
        for (int x = Chunk(Min.X); x <= Chunk(Max.X); x++)
            for (int z = Chunk(Min.Z); z <= Chunk(Max.Z); z++) yield return (x,z);
    }

    internal bool Contains(BlockPosition p)
    {
        if (p.Dimension != Center.dimension || p.X < Min.X || p.X > Max.X ||
            p.Z < Min.Z || p.Z > Max.Z || (!Column && (p.Y < Min.Y || p.Y > Max.Y))) return false;
        return !UsesRoom || Room?.Contains(new BlockPos(p.X,p.Y,p.Z,p.Dimension)) == true;
    }

    private static int[] Vector(JToken? token, int length, string field)
    {
        if (token is not JArray array || array.Count != length || array.Any(n=>n.Type!=JTokenType.Integer))
            throw new ArgumentException($"Expected {length} integers in {field}");
        return array.Select(n=>(int)n).ToArray();
    }

    internal static AreaEmitter Parse(JObject data, BlockPos source, string blockCode, int height, Catalog catalog)
    {
        if (data["area"] is not JObject area || data["targets"] is not JArray {Count: >0} targets ||
            data["effects"] is not JArray {Count: >0} effects ||
            targets.Any(t => t.Type != JTokenType.String || (string?)t is not ("players" or "creatures")))
            throw new ArgumentException("Expected area, targets (players and/or creatures) and effects");
        string? shape = (string?)area["shape"];
        bool room = shape == "room", column = shape == "column";
        if (!room && !column && shape != "cuboid") throw new ArgumentException("Expected cuboid, column or room");
        if (area.Properties().Any(p => p.Name != "shape" && p.Name != "offset" &&
            p.Name != (room ? "enclosedOnly" : "radius")) || area["enclosedOnly"] is {Type:not JTokenType.Boolean})
            throw new ArgumentException("Invalid area settings for " + shape);
        int[] offset = area["offset"] == null ? [0,room ? 1 : 0,0] : Vector(area["offset"],3,"offset");
        // Vanilla's room search spans at most 14 blocks per axis. Include boundary walls
        // in the invalidation index even when no complete room exists yet.
        int[] radius = room ? [14,14,14] : Vector(area["radius"],column ? 2 : 3,"radius");
        if (radius.Any(n=>n<0)) throw new ArgumentException("Negative area radius");
        BlockPos center, min, max;
        checked
        {
            center = new(source.X+offset[0],source.Y+offset[1],source.Z+offset[2],source.dimension);
            min = new(center.X-radius[0],column ? 0 : center.Y-radius[1],center.Z-radius[^1],source.dimension);
            max = new(center.X+radius[0],column ? height-1 : center.Y+radius[1],center.Z+radius[^1],source.dimension);
            if ((long)(Chunk(max.X)-Chunk(min.X)+1)*(Chunk(max.Z)-Chunk(min.Z)+1)>4096)
                throw new ArgumentException("Area spans more than 4096 chunk columns");
        }
        var tags = data["hostTags"] == null ? Array.Empty<string>() : Definition.TagsOf(data["hostTags"]);
        var specs = effects.Select(t =>
        {
            if (t is not JObject row) throw new ArgumentException("Expected a complete effect specification");
            var spec = new EffectSpec(row);
            var def = catalog.Compile(spec);
            if (def.RuleCount != 0 || def.StoredModifier || def.NeedsStack || def.Wear != null || def.Interval != null ||
                (string?)row["duration"]?["type"] != "permanent" || def.HostExclusions.Intersect(tags).Any())
                throw new ArgumentException($"Emitter requires an eligible permanent whileEnabled entity effect: {spec.Code}");
            return spec;
        }).ToArray();
        return new()
        {
            Source = source.Copy(), Center = center, Min = min, Max = max,
            UsesRoom = room, Column = column, EnclosedOnly = (bool?)area["enclosedOnly"] ?? false,
            Players = targets.Any(t=>(string?)t=="players"), Creatures = targets.Any(t=>(string?)t=="creatures"),
            Filter = EntityFilter.Read(data), Specs = specs, Origin = new("block",blockCode)
        };
    }
}

public sealed class AuraEmitterBehavior(BlockEntity block) : BlockEntityBehavior(block)
{
    private AuraSystem? system;
    private AreaEmitter? emitter;

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);
        if (api.Side != EnumAppSide.Server) return;
        Stop();
        system = api.ModLoader.GetModSystem<AuraSystem>();
        if (system == null)
        {
            api.Logger.Error("[Aura] Cannot register emitter at {0} because AuraSystem is unavailable", Pos);
            return;
        }
        try
        {
            emitter = system.RegisterEmitter(properties?.Token as JObject ??
                throw new ArgumentException("Missing emitter properties"), Pos, Block.Code.ToString());
        }
        catch (Exception ex) { api.Logger.Error("[Aura] Cannot register emitter at {0}: {1}",Pos,ex.Message); }
    }

    private void Stop()
    {
        if (emitter != null) system?.UnregisterEmitter(emitter);
        emitter = null;
    }

    public override void OnBlockRemoved() { Stop(); base.OnBlockRemoved(); }
    public override void OnBlockUnloaded() { Stop(); base.OnBlockUnloaded(); }
}
