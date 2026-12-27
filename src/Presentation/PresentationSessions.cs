using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

// All renderer ownership changes happen on the client thread. Track only custom
// layers visible to this client. No per-frame calls into presentation handlers.
internal sealed class PresentationSessions(ICoreClientAPI api, PresentationRegistry registry, Func<Entity?> localPlayer, Action<string> warn)
{
    internal readonly record struct Layer(LayerIdentity Identity,ProviderLayer Spec,string Json);
    private readonly record struct Key(string Id,int Index,string Type,string Code);
    private readonly Dictionary<object,Dictionary<Key,Session>> hosts = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<string> warned = new(StringComparer.Ordinal);
    private readonly HashSet<Session> ranged = [];
    private long nextRange;
    private void Warning(string type,string message)
    {
        if (warned.Add(type)) warn($"[Aura] Skipping presentation {type}. {message}");
    }

    internal void Sync(object host,IEnumerable<Layer> layers,long now,int nearby)
    {
        hosts.TryGetValue(host,out var current);
        Dictionary<Key,Layer>? desired = null;
        foreach (var layer in layers)
        {
            var id = layer.Identity;
            (desired ??= [])[new(id.Id,id.Index,layer.Spec.Type,id.Code)] = layer;
        }
        if (desired == null) { Forget(host,now); return; }
        if (current == null) hosts.Add(host,current=[]);
        else foreach (var key in current.Keys.Where(k=>!desired.ContainsKey(k)).ToArray())
        {
            var previous = current[key];
            current.Remove(key);
            ranged.Remove(previous);
            previous.Release(now);
        }
        foreach (var (key,layer) in desired)
        {
            if (!current.TryGetValue(key,out var session))
                current.Add(key,session=new(this,host,layer));
            if (layer.Spec.Range.HasValue) ranged.Add(session);
            else ranged.Remove(session);
            session.Reconcile(layer,now,nearby);
        }
    }

    internal void Notify(object host,long now)
    {
        if (hosts.TryGetValue(host,out var sessions))
            foreach (var session in sessions.Values.ToArray()) session.Refresh(now);
    }

    internal void Forget(object host,long now)
    {
        if (!hosts.Remove(host,out var sessions)) return;
        foreach (var session in sessions.Values)
        {
            ranged.Remove(session);
            session.Release(now);
        }
    }

    internal void Clear(long now)
    {
        foreach (var host in hosts.Keys.ToArray()) Forget(host,now);
        nextRange = 0;
        warned.Clear();
    }

    internal void CheckRanges(long now,int nearby)
    {
        if (ranged.Count == 0 || now < nextRange) return;
        nextRange = now + 250;
        foreach (var session in ranged) session.CheckRange(now,nearby);
    }

    private bool InRange(object host,float? multiplier,int nearby)
    {
        if (!multiplier.HasValue) return true;
        if (localPlayer() is not {} player) return false;
        var pos = player.Pos;
        double range = nearby*multiplier.Value;
        if (host is Entity entity)
            return entity.Pos.Dimension==pos.Dimension && entity.Pos.SquareDistanceTo(pos.XYZ)<=range*range;
        var block = ((BlockEntity)host).Pos;
        double dx=block.X+.5-pos.X, dy=block.InternalY+.5-pos.InternalY, dz=block.Z+.5-pos.Z;
        return block.dimension==pos.Dimension && dx*dx+dy*dy+dz*dz<=range*range;
    }

    private IAuraPresentation? Create(string type,object host) => registry.Create(type,host is BlockEntity);
    private ICoreClientAPI Client => api;

    private sealed class Session(PresentationSessions owner,object host, Layer initial)
    {
        private Layer layer = initial;
        private IAuraPresentation? handler;
        private bool failed,active,busy;
        private LayerIdentity Id => layer.Identity;
        private EntityPresentationContext EntityContext(long now) => new(owner.Client,(Entity)host,Id.Id,Id.Code,
            Id.Index,Id.Tier,Id.Count,Math.Max(0,now-Id.Started));
        private BlockPresentationContext BlockContext(long now) => new(owner.Client,(BlockEntity)host,Id.Id,Id.Code,
            Id.Index,Math.Max(0,now-Id.Started));

        internal void CheckRange(long now,int nearby)
        {
            if (!failed && active != owner.InRange(host,layer.Spec.Range,nearby))
                Reconcile(layer,now,nearby);
        }

        internal void Refresh(long now)
        {
            if (!active || busy) return;
            try
            {
                busy = true;
                if (handler is IAuraEntityPresentation entity) entity.Update(EntityContext(now));
                if (handler is IAuraBlockPresentation block) block.Update(BlockContext(now));
            }
            catch (Exception ex) { Fail(ex,now); }
            finally { busy = false; }
        }

        internal void Reconcile(Layer next,long now,int nearby)
        {
            if (busy) return;
            bool configure = layer.Json != next.Json;
            bool changed = configure || layer.Identity != next.Identity;
            if (configure) failed = false;
            layer = next;
            if (failed) return;
            if (!owner.InRange(host,layer.Spec.Range,nearby)) { Release(now); return; }
            if (active && !changed) return;
            try
            {
                if (handler == null)
                {
                    handler = owner.Create(layer.Spec.Type,host) ??
                        throw new InvalidOperationException("No matching client handler registered");
                    configure = true;
                }
                if (configure) handler.Configure(JObject.Parse(layer.Json));
                if (active) { Refresh(now); return; }
                busy = active = true;
                if (handler is IAuraEntityPresentation entity) entity.Activate(EntityContext(now));
                if (handler is IAuraBlockPresentation block) block.Activate(BlockContext(now));
            }
            catch (Exception ex) { Fail(ex,now); }
            finally { busy = false; }
        }

        private void Fail(Exception ex,long now)
        {
            failed = true;
            owner.Warning(layer.Spec.Type,ex.Message);
            Release(now);
        }

        internal void Release(long now)
        {
            if (handler == null) return;
            var old = handler;
            handler = null;
            bool stop = active;
            active = false;
            try
            {
                if (stop && old is IAuraEntityPresentation entity) entity.Deactivate(EntityContext(now));
                if (stop && old is IAuraBlockPresentation block) block.Deactivate(BlockContext(now));
            }
            catch (Exception ex) { owner.Warning(layer.Spec.Type,ex.Message); }
            try { old.Dispose(); }
            catch (Exception ex) { owner.Warning(layer.Spec.Type,ex.Message); }
        }
    }
}
