using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

// Layer state lives only on the viewing client. Preserve pulse phase across
// unrelated HUD snapshots, including when two identical layers are active.
internal sealed class HighlightTargets(ICoreClientAPI api)
{
    internal readonly record struct Target(Entity Entity,HighlightLayer Layer,float Alpha);
    private sealed class Entry(HighlightLayer layer,string json,long start)
    {
        internal readonly HighlightLayer Layer=layer;
        internal readonly string Json=json;
        internal readonly long Start=start;
        internal int Used;
        private TagSetFast tags,excluded;
        private bool resolved;
        private readonly Dictionary<AssetLocation,bool> codes=[];
        private readonly Dictionary<Block,bool> blockers=[];
        internal readonly Dictionary<long,(long Checked,bool Clear)> Sight=[];

        internal bool Matches(ICoreClientAPI api,EntityPlayer self,Entity e)
        {
            if (!Layer.IncludePlayers && e is EntityPlayer || !Layer.IncludeMount && self.MountedOn?.Entity==e ||
                Layer.Life!="both" && e.Alive!=(Layer.Life=="alive") || Layer.Generation?.Matches(e)==false) return false;
            if (!resolved)
            {
                TagSetFast Resolve(string[] names)
                {
                    TagSetFast result=default;
                    foreach (var name in names)
                    {
                        api.EntityTagRegistry.TryCreateTagSet(out var tag,name);
                        result|=tag;
                    }
                    return result;
                }
                tags=Resolve(Layer.Tags);
                excluded=Resolve(Layer.ExcludedTags);
                resolved=true;
            }
            if (Layer.Tags.Length>0 && !e.Tags.Overlaps(tags) || e.Tags.Overlaps(excluded)) return false;
            if (Layer.Codes.Length+Layer.ExcludedCodes.Length==0) return true;
            if (e.Code==null) return false;
            if (!codes.TryGetValue(e.Code,out bool ok)) codes[e.Code]=ok=Layer.MatchesCode(e.Code.ToString());
            return ok;
        }

        internal bool Blocks(BlockPos pos,Block block)
        {
            if (block?.Code==null) return true;
            if (!blockers.TryGetValue(block,out bool solid))
                blockers[block]=solid=!Layer.Ignore(block.Code.ToString(),block.BlockMaterial);
            return solid;
        }
    }

    private List<Entry> active=[];
    private readonly List<(Entity Entity,double D2)> nearby=[];
    private readonly Vec3d center=new();
    private AABBIntersectionTest? test;
    private EntityPartitioning? partitions;
    private long next;
    private float radius;
    internal bool Active=>active.Count>0;
    internal readonly List<Target> Selected=[];

    internal void SetActive(ActiveLayer[] layers,long now)
    {
        if (!Active && !Array.Exists(layers,static l=>l.Visual is HighlightLayer)) return;
        List<Entry> updated=[];
        radius=0;
        foreach (var layer in layers)
        {
            if (layer.Visual is not HighlightLayer h) continue;
            radius=Math.Max(radius,h.MaxRange);
            int i=active.FindIndex(e=>e.Json==layer.Json);
            if (i<0) updated.Add(new(h,layer.Json,now));
            else { updated.Add(active[i]); active.RemoveAt(i); }
        }
        active=updated;
        next=0;
        if (!Active) Clear();
    }

    internal void Clear()
    {
        nearby.Clear();
        Selected.Clear();
        test=null;
        partitions=null;
        next=0;
        foreach (var entry in active) entry.Sight.Clear();
    }

    internal static bool ClearSight(AABBIntersectionTest test,BlockFilter blocks,EntityPlayer viewer,Entity e)
    {
        if (e.SelectionBox is not {} box) return false;
        // Check the player's view in every camera mode. A ray from the base can hit the hill underfoot.
        var ray=test.ray;
        var origin=viewer.Pos;
        var eye=ray.origin.Set(origin.X,origin.InternalY,origin.Z).Add(viewer.LocalEyePos);
        var p=e.Pos;
        foreach (double fraction in (ReadOnlySpan<double>)[.5,.85,.15])
        {
            ray.dir.Set(p.X+(box.X1+box.X2)*.5-eye.X,p.InternalY+box.Y1+box.YSize*fraction-eye.Y,
                p.Z+(box.Z1+box.Z2)*.5-eye.Z);
            test.LoadRayAndPos(ray);
            if (test.GetSelectedBlock((float)ray.dir.Length(),blocks)==null) return true;
        }
        return false;
    }

    private bool Visit(Entity e)
    {
        if (e is EntityAgent && e!=api.World.Player.Entity && e.Pos.Dimension==api.World.Player.Entity.Pos.Dimension)
            nearby.Add((e,DistanceSquared(e)));
        return true;
    }

    private double DistanceSquared(Entity e)
    {
        var p=e.Pos;
        double x=p.X-center.X,y=p.InternalY-center.Y,z=p.Z-center.Z;
        return x*x+y*y+z*z;
    }

    internal void Collect(long now,int limit)
    {
        Selected.Clear();
        if (!Active || api.World.Player?.Entity is not {} self) return;
        center.Set(self.Pos.X,self.Pos.InternalY,self.Pos.Z);
        if (now>=next)
        {
            next=now+250;
            nearby.Clear();
            partitions??=api.ModLoader.GetModSystem<EntityPartitioning>();
            partitions.WalkEntities(center,radius,Visit,EnumEntitySearchType.Creatures);
            nearby.Sort(static (a,b)=>a.D2.CompareTo(b.D2));
            foreach (var entry in active)
                foreach (var (id,sight) in entry.Sight)
                    if (now-sight.Checked>1000) entry.Sight.Remove(id);
        }
        foreach (var entry in active) entry.Used=0;
        int budget=4;
        foreach (var (e,_) in nearby)
        {
            if (Selected.Count>=limit) break;
            var p=e.Pos;
            if (p.Dimension!=self.Pos.Dimension || api.World.GetEntityById(e.EntityId)!=e ||
                !api.Render.DefaultFrustumCuller.SphereInFrustum(p.X,p.InternalY,p.Z,e.FrustumSphereRadius) ||
                e.Properties?.Client?.Renderer is not EntityShapeRenderer ||
                e is EntityPlayer player && player.Player?.WorldData?.CurrentGameMode==EnumGameMode.Spectator) continue;
            double distance=Math.Sqrt(DistanceSquared(e));
            foreach (var entry in active)
            {
                var layer=entry.Layer;
                if (entry.Used>=layer.MaxTargets) continue;
                float alpha=layer.Gain(now-entry.Start,distance);
                if (alpha<=0 || !entry.Matches(api,self,e)) continue;
                if (layer.Occlusion=="vegetation")
                {
                    bool known=entry.Sight.TryGetValue(e.EntityId,out var sight);
                    if ((!known || now-sight.Checked>=250) && budget>0)
                    {
                        budget--;
                        test??=new(api.World.InteresectionTester.bsTester);
                        entry.Sight[e.EntityId]=sight=(now,ClearSight(test,entry.Blocks,self,e));
                    }
                    if (!sight.Clear || now-sight.Checked>=500) continue;
                }
                Selected.Add(new(e,layer,alpha));
                entry.Used++;
                break;
            }
        }
    }
}
