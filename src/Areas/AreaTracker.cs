using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

// All membership and grant changes run on the server thread.
internal sealed class AreaTracker(Effects runtime, Func<long> clock, Action arm,
    System.Func<AreaEmitter,Room?> findRoom, System.Func<AreaEmitter,IEnumerable<Entity>> findCreatures,
    Action<Exception> error)
{
    private readonly Dictionary<BlockPosition,AreaEmitter> sources = new();
    // Grant callbacks can unregister emitters. Reuse an immutable snapshot between
    // changes instead of copying a cell on each stationary filter check.
    private sealed class Cell
    {
        private readonly HashSet<AreaEmitter> areas = new();
        private AreaEmitter[]? snapshot;
        internal AreaEmitter[] Areas => snapshot ??= areas.ToArray();
        internal void Add(AreaEmitter area) { areas.Add(area); snapshot=null; }
        internal bool RemoveLast(AreaEmitter area) { areas.Remove(area); snapshot=null; return areas.Count==0; }
    }
    private readonly Dictionary<(int,int),Cell> cells = new();
    private readonly Dictionary<EntityPlayer,PositionTracker.Subscription?> players = new();
    private readonly Dictionary<Entity,HashSet<AreaEmitter>> memberships = new();
    private readonly HashSet<AreaEmitter> creatureAreas = new(), pendingRooms = new();
    private int playerAreas;
    private bool enabled = true;
    // Chunk notifications may come from another thread. Only read this index there.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(int,int),int> roomCells = new();
    internal bool WatchesRoom(int x, int z) => roomCells.ContainsKey((x,z));

    internal void Enable(bool value)
    {
        if (enabled == value) return;
        enabled = value;
        foreach (var area in sources.Values.ToArray())
            if (value) Activate(area); else Deactivate(area);
        arm();
    }

    private static BlockPosition Id(AreaEmitter area) =>
        new(area.Source.X,area.Source.Y,area.Source.Z,area.Source.dimension);

    internal void Add(AreaEmitter area)
    {
        if (sources.TryGetValue(Id(area),out var old)) Remove(old);
        sources.Add(Id(area),area);
        if (enabled) Activate(area);
        arm();
    }

    internal void Remove(AreaEmitter area)
    {
        if (sources.GetValueOrDefault(Id(area)) != area) return;
        sources.Remove(Id(area));
        Deactivate(area);
        arm();
    }

    private void Activate(AreaEmitter area)
    {
        area.Registered = true;
        foreach (var cell in area.Cells())
        {
            if (!cells.TryGetValue(cell,out var set)) cells[cell] = set = new();
            set.Add(area);
        }
        if (area.UsesRoom)
        {
            foreach (var cell in area.Cells()) roomCells.AddOrUpdate(cell,1,static (_,n)=>n+1);
            QueueRoom(area);
        }
        if (area.Creatures && creatureAreas.Add(area) && creatureAreas.Count == 1)
            runtime.Schedule.Set(ScanCreatures,clock()+1000);
        if (!area.Players) return;
        bool first = ++playerAreas == 1;
        foreach (var player in players.Keys.ToArray())
        {
            if (first) Track(player);
            if (!area.UsesRoom) Check(area,player,BlockPosition.Read(player));
        }
    }

    private void Deactivate(AreaEmitter area)
    {
        if (!area.Registered) return;
        area.Registered = false;
        foreach (var cell in area.Cells())
        {
            var set = cells[cell];
            if (set.RemoveLast(area)) cells.Remove(cell);
        }
        if (area.UsesRoom)
        {
            area.Room = null;
            foreach (var cell in area.Cells())
            {
                if (roomCells[cell] == 1) roomCells.TryRemove(cell,out _);
                else roomCells[cell]--;
            }
            if (pendingRooms.Remove(area) && pendingRooms.Count == 0) runtime.Schedule.Set(RefreshRooms,null);
        }
        if (creatureAreas.Remove(area) && creatureAreas.Count == 0) runtime.Schedule.Set(ScanCreatures,null);
        if (area.Players && --playerAreas == 0)
            foreach (var (player,listener) in players)
            {
                listener?.Dispose();
                players[player] = null;
            }
        foreach (var host in area.Members.ToArray()) Leave(area,host);
    }

    internal void Join(EntityPlayer player)
    {
        if (!players.TryAdd(player,null) || playerAreas == 0) return;
        Track(player);
        Move(player,BlockPosition.Read(player));
        arm();
    }

    private void Track(EntityPlayer player)
    {
        players[player] = runtime.Positions.Subscribe(player,clock(),250,
            PositionChange.Vertical | PositionChange.Horizontal | PositionChange.Dimension,
            (_,pos,changes) => Move(player,pos,changes==PositionChange.None));
    }

    internal void Exit(Entity host)
    {
        if (host is EntityPlayer player && players.Remove(player,out var listener)) listener?.Dispose();
        if (memberships.TryGetValue(host,out var set))
            foreach (var area in set.ToArray()) Leave(area,host);
        if (host is EntityPlayer) arm();
    }

    private void Move(EntityPlayer player, BlockPosition pos, bool stationary=false)
    {
        if (players.GetValueOrDefault(player) is {} listener) listener.EverySample=false;
        // Check old memberships even if the destination has no emitters at all.
        if (!stationary && memberships.TryGetValue(player,out var previous))
            foreach (var area in previous.ToArray())
                if (!player.Alive || !area.Contains(pos)) Leave(area,player);
        if (!player.Alive || !cells.TryGetValue((AreaEmitter.Chunk(pos.X),AreaEmitter.Chunk(pos.Z)),out var local)) return;
        foreach (var area in local.Areas)
            if (area.Players && (!stationary || area.Filter?.HasConditions==true)) Check(area,player,pos);
    }

    private void Check(AreaEmitter area, Entity host, BlockPosition pos)
    {
        // An emitter or room can change between movement samples. If the player
        // returns to their previous block before the next sample, reconcile anyway.
        bool inside=area.Registered && host.Alive && area.Contains(pos);
        if (host is EntityPlayer player && players.GetValueOrDefault(player) is {} listener)
        {
            if (listener.Last != pos) listener.Invalidated = true;
            // Keep checking while inside even when a watched condition currently fails.
            if (inside && area.Filter?.HasConditions==true) listener.EverySample=true;
        }
        if (!inside || area.Filter?.Matches(host)==false)
        {
            Leave(area,host);
            return;
        }
        if (!area.Members.Add(host)) return;
        if (!memberships.TryGetValue(host,out var set)) memberships[host] = set = new();
        set.Add(area);
        for (int i=0; i<area.Specs.Length && area.Members.Contains(host); i++)
        {
            try
            {
                // Compile a fresh operation set per recipient, including provider operations.
                runtime.Apply(host,runtime.Compile(area.Specs[i]),area.Key(i),1,true,area.Origin,transient:true);
            }
            catch (Exception ex) { error(ex); }
        }
    }

    private void Leave(AreaEmitter area, Entity host)
    {
        if (!area.Members.Remove(host)) return;
        var set = memberships[host];
        set.Remove(area);
        if (set.Count == 0) memberships.Remove(host);
        if (area.Specs.Length == 1) runtime.Remove(host,area.Key(0));
        else runtime.RemoveMatching(host, area.OwnsGrant, includeExpired: true);
    }

    private void ScanCreatures(long now)
    {
        runtime.Schedule.Set(ScanCreatures,now+1000);
        foreach (var area in creatureAreas.ToArray())
        {
            if (!area.Registered || (area.UsesRoom && area.Room == null)) continue;
            try
            {
                foreach (var previous in area.Members.ToArray())
                    if (previous is not EntityPlayer) Check(area,previous,BlockPosition.Read(previous));
                foreach (var host in findCreatures(area))
                    if (host is EntityAgent and not EntityPlayer && host.Alive && !area.Members.Contains(host))
                        Check(area,host,BlockPosition.Read(host));
            }
            catch (Exception ex) { error(ex); }
        }
    }

    internal void Invalidate(int x,int z)
    {
        if (!cells.TryGetValue((x,z),out var local)) return;
        foreach (var area in local.Areas)
            if (area.UsesRoom) QueueRoom(area);
        arm();
    }

    private void QueueRoom(AreaEmitter area)
    {
        if (pendingRooms.Add(area) && pendingRooms.Count == 1) runtime.Schedule.Set(RefreshRooms,clock()+500);
    }

    private void RefreshRooms(long now)
    {
        var batch = pendingRooms.ToArray();
        pendingRooms.Clear();
        foreach (var area in batch)
        {
            if (!area.Registered) continue;
            area.Room = null;
            try
            {
                var room = findRoom(area);
                if (room is { AnyChunkUnloaded: 0 } && (!area.EnclosedOnly || room.ExitCount == 0))
                    area.Room = room;
            }
            catch (Exception ex) { error(ex); }
            foreach (var host in area.Members.ToArray()) Check(area,host,BlockPosition.Read(host));
            if (area.Players && area.Room != null)
                foreach (var player in players.Keys.ToArray()) Check(area,player,BlockPosition.Read(player));
        }
    }
}
