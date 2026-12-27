using System.Numerics;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;

namespace Aura;

internal sealed partial class StatusHud
{
    private sealed class BlockParticle(ActiveLayer layer, ToolAnchor anchor, Matrix4x4 model,
        Vec3d origin, Vec3d center, int dimension)
    {
        internal readonly ActiveLayer Layer = layer;
        internal readonly ToolAnchor Anchor = anchor;
        internal readonly Matrix4x4 Model = model;
        internal readonly Vec3d Origin = origin, Center = center;
        internal readonly int Dimension = dimension;
        internal readonly Playback State = new(0);
    }

    private readonly HashSet<AuraStorageBehavior> visualBlocks = [];
    private readonly Dictionary<AuraStorageBehavior,BlockParticle[]> blockParticles = [];
    private readonly Dictionary<Block,BlockModel> blockModels = [];
    private readonly Dictionary<(Block,string),MeshData?> blockMeshes = [];
    private long nextBlockSample;

    internal void ForgetBlock(AuraStorageBehavior host)
    {
        sessions.Forget(host.Blockentity,PresentationNow);
        visualBlocks.Remove(host);
        blockParticles.Remove(host);
    }

    private void ClearBlocks()
    {
        foreach (var host in visualBlocks) host.VisualMesh = null;
        visualBlocks.Clear();
        blockParticles.Clear();
        blockModels.Clear();
        blockMeshes.Clear();
        nextBlockSample = 0;
    }

    private void RefreshBlocks(bool reload = false)
    {
        if (reload) { blockModels.Clear(); blockMeshes.Clear(); }
        foreach (var host in visualBlocks.ToArray()) TrackBlock(host);
    }

    internal void TrackBlock(AuraStorageBehavior host)
    {
        if (disposed) return;
        blockParticles.Remove(host,out var previous);
        MeshData? mesh = null;
        try
        {
            var rows = host.Attributes.GetTreeAttribute(EffectStorage.Key)?.GetTreeAttribute("effects");
            if (rows == null || !rows.Any(pair => rows.GetTreeAttribute(pair.Key)?.GetBool("block") == true))
            {
                visualBlocks.Remove(host);
                sessions.Forget(host.Blockentity,PresentationNow);
            }
            else
            {
                visualBlocks.Add(host);
                if (config.EnableContinuousEffects && worldRenderer.Ready && generation >= 0)
                    mesh = PrepareBlock(host,previous);
            }
        }
        catch (Exception ex)
        {
            if (appearances.Warnings.Add("block:"+host.Block.Code))
                capi.Logger.Warning("[Aura] Cannot render block effect on {0}: {1}",host.Block.Code,ex.Message);
        }
        if (ReferenceEquals(host.VisualMesh,mesh)) return;
        host.VisualMesh = mesh;
        capi.World.BlockAccessor.MarkBlockDirty(host.Pos);
    }

    private MeshData? PrepareBlock(AuraStorageBehavior host, BlockParticle[]? previous)
    {
        // The server removes expired rows and synchronizes the result, including suppressed layers.
        var selected = BlockEffects.Selected(host.Attributes,generation,0);
        sessions.Sync(host.Blockentity,CustomLayers(),PresentationNow,nearby);
        IEnumerable<PresentationSessions.Layer> CustomLayers()
        {
            var rows = host.Attributes.GetTreeAttribute(EffectStorage.Key)?.GetTreeAttribute("effects");
            foreach (var entry in selected)
            {
                var active = entry.Def.Spec.Continuous;
                for (int i=0;i<active.Length;i++)
                    if (active[i].Visual is ProviderLayer layer)
                    {
                        long start = rows?.GetTreeAttribute(entry.Id)?.TryGetLong("presentationStart") ?? 0;
                        yield return new(new(entry.Id,entry.Def.Code,i,start),layer,active[i].Json);
                    }
            }
        }
        var layers = selected.SelectMany(c=>c.Def.Spec.Continuous).Where(l=>l.Visual is not ProviderLayer).ToArray();
        var block = host.Block;
        if (layers.Length == 0 || block.Shape is not {Base:not null, Format:EnumShapeFormat.VintageStory} shape ||
            shape.Overlays is {Length:>0} || shape.Alternates is {Length:>0} || shape.Scale != 1 ||
            shape.offsetX != 0 || shape.offsetY != 0 || shape.offsetZ != 0 || shape.VoxelizeTexture) return null;
        if (!blockModels.TryGetValue(block,out var model))
            blockModels.Add(block,model=host.Model(capi.TesselatorManager.GetCachedShape(shape.Base)));
        if (model.Shape == null) return null;

        var pos = host.Pos;
        var origin = new Vec3d(pos.X,pos.InternalY,pos.Z);
        List<BlockParticle> particles = [];
        foreach (var layer in layers)
        {
            if (layer.Tool is not {} tool || model.Find(tool.Anchor) is not {} anchor) continue;
            // Inventory-only updates to a machine must not restart its particle intervals.
            if (previous != null && previous.Length > particles.Count &&
                previous[particles.Count] is {} prior && prior.Layer.Json == layer.Json && prior.Anchor == anchor)
            {
                particles.Add(prior);
                continue;
            }
            var center = Vector3.Transform(anchor.Center,model.Rotation);
            particles.Add(new(layer,anchor,model.Rotation,origin,origin.AddCopy(center.X,center.Y,center.Z),pos.dimension));
        }
        if (particles.Count > 0) blockParticles[host] = particles.ToArray();

        var paint = layers.Where(l => l.Visual is ItemAppearance).ToArray();
        if (paint.Length == 0) return null;
        var key = (block,string.Join("\n",paint.Select(l => l.Json)));
        if (blockMeshes.TryGetValue(key,out var cached)) return cached;
        if (blockMeshes.Count >= AppearanceCache.Limit) blockMeshes.Remove(blockMeshes.Keys.First());
        return blockMeshes[key] = appearances.BuildMesh(capi,capi.BlockTextureAtlas,capi.Tesselator.GetTextureSource(block),
            shape,model.Shape,paint.Select(l => (ItemAppearance)l.Visual).ToArray(),model.Find,"block");
    }

    // Only loaded sources with active particle layers participate. No chunk or inventory scanning.
    private void GatherBlocks(Entity local)
    {
        if (blockParticles.Count == 0 || clock < nextBlockSample) return;
        nextBlockSample = clock+50;
        var eye = local.Pos.XYZ;
        foreach (var group in blockParticles.Values)
        foreach (var emitter in group)
        {
            if (emitter.State.Next > clock || emitter.Dimension != local.Pos.Dimension) continue;
            var layer = emitter.Layer;
            double distance = eye.SquareDistanceTo(emitter.Center);
            float range = nearby*layer.Visual.RangeMultiplier;
            int lod = ContinuousBudget.Lod(distance,config.ParticleLodStart);
            if (lod == 0 || distance > range*range) continue;
            candidates.Add(new(new(local,null,layer.Json,0,emitter),layer,distance,default,lod));
        }
    }
}
