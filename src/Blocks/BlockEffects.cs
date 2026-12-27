using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

internal static class BlockEffects
{
    internal static Definition[] Select(ITreeAttribute owner, long generation, long now)
        => Selected(owner,generation,now).Select(c => c.Def).ToArray();

    internal static ItemCandidate[] Selected(ITreeAttribute owner, long generation, long now, Catalog? registry = null)
    {
        if (owner.GetTreeAttribute(EffectStorage.Key) is not {} root || root.GetLong("generation") != generation ||
            root.GetTreeAttribute("effects") is not {} rows) return [];
        var candidates = ItemModifiers.Candidates(root,rows,now,block:true,registry:registry);
        var selected = ItemModifiers.Select(candidates);
        // Selection prefers the newest grant. Render oldest first for equal-priority overlays.
        candidates.Reverse();
        return candidates.Where(c => selected.Contains(c.Id)).ToArray();
    }
}

internal sealed partial class Effects
{
    private readonly HashSet<AuraStorageBehavior> loadedBlocks = [];

    internal void ForgetBlock(AuraStorageBehavior host)
    {
        host.Current = null;
        host.NextEnd = null;
        if (catalog.HasHostProviders) Observe(host.Blockentity,[]);
        if (!loadedBlocks.Remove(host)) return;
        Schedule.Set(host.Expire,null);
        rearm();
    }

    // One callback for the earliest end, including disabled and suppressed entries.
    internal void RefreshBlock(AuraStorageBehavior host, bool written = false)
    {
        var root = host.Attributes.GetTreeAttribute(EffectStorage.Key);
        var rows = root?.GetTreeAttribute("effects");
        bool valid = !Disabled && root?.GetLong("generation") == Generation;
        bool dirty = written, any = false;
        long now = clock();
        long? due = null;
        if (rows != null)
        {
            foreach (var (id,value) in rows.ToArray())
            {
                if (value is not ITreeAttribute row || !row.GetBool("block")) continue;
                long? end = row.TryGetLong("end");
                if (!valid || end <= now)
                {
                    rows.RemoveAttribute(id);
                    dirty = true;
                    continue;
                }
                any = true;
                if (end != null && (due == null || end < due)) due = end;
            }
            if (dirty && !rows.Any()) host.Attributes.RemoveAttribute(EffectStorage.Key);
        }
        if (any)
        {
            loadedBlocks.Add(host);
            Schedule.Set(host.Expire,due);
            rearm();
        }
        else ForgetBlock(host);
        var active = any ? BlockEffects.Selected(host.Attributes,Generation,now,catalog) : [];
        if (catalog.HasHostProviders && any)
        {
            host.Current = active;
            host.NextEnd = due;
            Observe(host.Blockentity,active);
        }
        if (host.UpdateLight(active.Select(c=>c.Def).ToArray()) || dirty) host.Blockentity.MarkDirty();
    }

    private void ClearBlockEffects(bool uninstall)
    {
        foreach (var host in loadedBlocks.ToArray())
            if (uninstall) RefreshBlock(host);
            else ForgetBlock(host);
    }
}

public sealed partial class AuraSystem
{
    private readonly HashSet<AuraStorageBehavior> pendingBlocks = [];
    private readonly Dictionary<Block,BlockModel> blockModels = new();

    internal BlockModel ServerBlockModel(AuraStorageBehavior host)
    {
        var block = host.Block;
        if (blockModels.TryGetValue(block,out var cached)) return cached;
        var shape = block.Shape?.Base is {} id
            ? Shape.TryGet(server,id.Clone().WithPathPrefixOnce("shapes/").WithPathAppendixOnce(".json")) : null;
        return blockModels[block] = host.Model(shape);
    }

    internal void BlockChanged(AuraStorageBehavior host, bool written = false)
    {
        if (disposed) return;
        if (hud != null) hud.TrackBlock(host);
        else if (initialized) runtime.RefreshBlock(host,written);
        else
        {
            pendingBlocks.Add(host);
            if (written) host.Blockentity.MarkDirty();
        }
    }

    private void StartBlockEffects()
    {
        foreach (var host in pendingBlocks.ToArray()) runtime.RefreshBlock(host);
        pendingBlocks.Clear();
    }

    internal void BlockGone(AuraStorageBehavior host)
    {
        pendingBlocks.Remove(host);
        runtime?.ForgetBlock(host);
        hud?.ForgetBlock(host);
    }
}

public sealed partial class AuraStorageBehavior
{
    private AuraSystem? system;
    private bool pending, tracking;
    internal bool Detached { get; private set; }
    internal ItemCandidate[]? Current;
    internal long? NextEnd;
    private BlockLamp[] synced = [];
    internal volatile MeshData? VisualMesh;

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api,properties);
        Detached = false;
        this.properties = properties;
        system = api.ModLoader.GetModSystem<AuraSystem>();
        RefreshVisuals();
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);
        if (system == null || Api.Side != EnumAppSide.Server || properties?.Token?["onPlaced"] is not JObject presets) return;
        var storage = system.Storage(Blockentity);
        foreach (var preset in presets.Properties())
        {
            try
            {
                if (preset.Value is not JObject json || new EffectSpec(json) is not { IsBlock:true } spec)
                    throw new ArgumentException("Expected a block effect");
                var result = storage.TryAdd(preset.Name,spec);
                if (!result && result.Failure != ApplicationFailure.Disabled)
                    Api.Logger.Warning("[Aura] Cannot add block effect {0} at {1}: {2}",preset.Name,Pos,result.Failure);
            }
            catch (Exception ex) { Api.Logger.Warning("[Aura] Invalid block effect {0} at {1}: {2}",preset.Name,Pos,ex.Message); }
        }
    }

    internal BlockModel Model(Shape? shape)
    {
        var logger = Api.Logger;
        var code = Block.Code;
        return new(shape,Block.Shape,properties?.Token?["anchors"] as JObject,
            message => logger.Warning("[Aura] {0}: {1}",code,message));
    }

    // Loading and synchronization may happen before the world is ready for mesh or light updates.
    private void RefreshVisuals()
    {
        if (system == null || pending) return;
        if (synced.Length==0 && Lamps.Length==0 && !Attributes.HasAttribute(EffectStorage.Key) &&
            Current == null && (Api.Side==EnumAppSide.Server || !tracking)) return;
        pending = true;
        Api.Event.EnqueueMainThreadTask(() =>
        {
            pending = false;
            if (system == null) return;
            if (Api.Side == EnumAppSide.Client)
            {
                tracking = Attributes.HasAttribute(EffectStorage.Key);
                Relight(synced);
            }
            system.BlockChanged(this);
        },"aura-block-effects");
    }

    internal void Changed()
    {
        if (system == null) Blockentity.MarkDirty();
        else system.BlockChanged(this,true);
    }

    internal void Expire(long now) => system?.BlockChanged(this);

    internal bool UpdateLight(Definition[] definitions)
    {
        if (definitions.Length == 0 && Lamps.Length == 0) return false;
        var sources = definitions.SelectMany(d => d.Operations).OfType<EmitLight>().ToArray();
        var model = sources.Any(s => s.Anchor != null) ? system?.ServerBlockModel(this) : null;
        var next = BlockLighting.Mix(sources,name => model?.Find(name),model?.Rotation ?? System.Numerics.Matrix4x4.Identity);
        if (Lamps.AsSpan().SequenceEqual(next)) return false;
        Relight(next);
        return true;
    }

    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tessThreadTesselator)
    {
        // VS can consume and mutate vertex arrays on a worker thread.
        if (VisualMesh is not {} mesh) return false;
        mesher.AddMeshData(mesh.Clone());
        return true;
    }

    private void Stop(bool removed)
    {
        Detached = true;
        system?.BlockGone(this);
        system = null;
        VisualMesh = null;
        if (removed) Relight([],true);
    }

    public override void OnBlockBroken(IPlayer? byPlayer = null)
    {
        Relight([],true);
        base.OnBlockBroken(byPlayer);
    }

    public override void OnBlockRemoved() { Stop(true); base.OnBlockRemoved(); }
    public override void OnBlockUnloaded() { Stop(false); base.OnBlockUnloaded(); }
}
