using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace AuraTestProvider;

public sealed partial class Provider
{
    private void Snapshot(Run r, IServerPlayer p)
    {
        if (aura.GetEffect(p.Entity,r.Instance) is not {} status) return;
        r.Remaining=status.RemainingMs??-1;
        r.Charges=status.RemainingCharges??-1;
    }

    private void Left(IServerPlayer p)
    {
        if (Current is not {} r || p.PlayerUID!=r.Owner || r.Case.Id is not ("offline" or "restart")) return;
        if (p.Entity!=null && !r.Returned) Snapshot(r,p);
        r.OfflineSince=Utc;
        Save();
    }

    private void Joined(IServerPlayer p)
    {
        if (!ready) return;
        if (journal.Cleanup.Remove(p.PlayerUID)) ClearPlayer(p,null);
        var r=Current;
        if (r==null || (p.PlayerUID!=r.Owner && p.PlayerUID!=r.Partner))
        {
            ClearItems(p,r?.Token);
            return;
        }
        if(p.PlayerUID==r.Owner)
        {
            if (r.Case.Id=="restart" && r.Boot!=boot) r.Returned=true;
            if (r.Case.Id=="offline" && r.OfflineSince!=0)
            {
                r.Returned=Utc-r.OfflineSince>=60000;
                if (!r.Returned) Tell(p,"Returned early. Disconnect again for at least 60 seconds.");
                r.OfflineSince=0;
            }
        }
        Tell(p,r.Status());
    }

    private void Died(IServerPlayer p,DamageSource source)
    {
        if (Current is {} r && r.Owner==p.PlayerUID && r.Case.Id=="death") { r.SawDeath=true; Save(); }
    }
    private void Respawn(IServerPlayer p)
    {
        if (Current is {} r && r.Owner==p.PlayerUID && r.Case.Id=="death") { r.Returned=true; Save(); }
    }

    private void Placed(IServerPlayer p,int oldId,BlockSelection selection,ItemStack stack)
    {
        if (Current is not {Group:"area",Beacon:null} r || p?.PlayerUID!=r.Owner ||
            stack!=null && stack.Attributes.GetString(Mark)!=r.Token) return;
        var pos=selection.Position;
        if (!IsBeaconAt(r,pos))
        {
            if (selection.Face==null) return;
            pos=pos.AddCopy(selection.Face);
            if (!IsBeaconAt(r,pos)) return;
        }
        r.Beacon=[pos.X,pos.Y,pos.Z,pos.dimension];
        Save();
    }

    private static BlockPos Position(int[] b) => new(b[0],b[1],b[2],b[3]);
    private bool IsBeaconAt(Run r,BlockPos pos) =>
        api.World.BlockAccessor.GetBlock(pos).Code?.ToString()==Prefix+"beacon-"+r.Case.Id;

    private static void ClearItems(IServerPlayer p,string? keep)
    {
        foreach (var slot in Slots(p).Distinct().ToArray())
            if (slot.Itemstack?.Attributes.GetString(Mark) is string id && id!=keep)
            {
                slot.TakeOutWhole();
                slot.MarkDirty();
            }
    }
    private void ClearPlayer(IServerPlayer p,string? keep)
    {
        ClearItems(p,keep);
        aura.RemoveByDomain(p.Entity,Domain);
    }
    private void Clean(Run r)
    {
        StopWatching();
        if (probe!=null) { aura.RemoveByDomain(probe,Domain); probe=null; }
        if (r.Beacon is {} b)
        {
            var pos=Position(b);
            if (api.World.BlockAccessor.GetChunkAtBlockPos(pos)==null)
                Say(r,$"Beacon chunk unloaded. Break the test beacon at {pos} when it loads.");
            else if (IsBeaconAt(r,pos)) api.World.BlockAccessor.SetBlock(0,pos);
            r.Beacon=null;
        }
        if (r.Group=="automatic") return;
        foreach (var uid in new[]{r.Owner,r.Partner}.Where(u=>u!=""))
            if (Player(uid) is {} p) ClearPlayer(p,null);
            else journal.Cleanup.Add(uid);
    }
}
