using Aura;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace AuraTestProvider;

public sealed partial class Provider
{
    private const string Mark=Prefix+"issued";
    private static readonly Dictionary<string,string> Items=new()
    {
        ["boots"]="clothes-foot-commoner-boots", ["weapon"]="blade-falx-iron", ["shield"]="stick",
        ["armor"]="armor-body-jerkin-leather", ["quiet-armor"]="armor-body-chain-iron", ["flexibility"]="armor-body-jerkin-leather"
    };
    private static IEnumerable<ItemSlot> Slots(IServerPlayer p)
    {
        var inv=p.InventoryManager;
        foreach (string name in new[]{GlobalConstants.hotBarInvClassName,GlobalConstants.backpackInvClassName,GlobalConstants.characterInvClassName})
            if (inv.GetOwnInventory(name) is {} own)
                for (int i=0;i<own.Count;i++) if (own[i] is {} slot) yield return slot;
        if (inv.MouseItemSlot is {} mouse) yield return mouse;
        if (inv.OffhandHotbarSlot is {} off) yield return off;
    }
    private static IEnumerable<ItemStack> Issued(Run r,IServerPlayer p) =>
        Slots(p).Distinct().Select(s=>s.Itemstack).Where(s=>s?.Attributes.GetString(Mark)==r.Token)!;

    private ItemStack Item(string code) =>
        new(api.World.GetItem(new AssetLocation("game",code)) ?? throw new InvalidOperationException($"Missing game:{code}."));

    private static void Give(Run r,IServerPlayer p,ItemStack stack)
    {
        stack.Attributes.SetString(Mark,r.Token);
        Require(p.InventoryManager.TryGiveItemstack(stack,true),"No room for the test item. Free an inventory slot.");
    }
    private void Dose(Run r,IServerPlayer p,int amount,int charges,double? lifetime=null)
    {
        var stack=Item("stick");
        stack.StackSize=amount;
        aura.Storage(stack).Add("dose",presets["brew"],charges,lifetime);
        Give(r,p,stack);
    }

    private EffectStatus Apply(Run r,IServerPlayer p,string key,EffectSpec spec)
    {
        var result=aura.ApplyDirect(p.Entity,spec,Source(r,key),details:true);
        Require(result && !result.Suppressed,$"{key} rejected or suppressed ({result.Failure}). Check other effects and server options.");
        return aura.GetEffect(p.Entity,result.InstanceId!) ?? throw new InvalidOperationException("Expected a lasting effect.");
    }

    private EffectSpec SavedCatch()
    {
        var data=presets["arrow-catch"].ToJson();
        data["code"]=Prefix+"saved-catch";
        data["duration"]=presets["timer"].ToJson()["duration"];
        return new(data);
    }

    private void Prepare(Run r,IServerPlayer p,IServerPlayer? other)
    {
        r.Base=Speed(p.Entity);
        r.OtherBase=other==null ? 0 : Speed(other.Entity);
        r.Time=aura.NowMs;
        if (r.Case.Preset is string key)
        {
            var spec=presets[key];
            if (Items.TryGetValue(key,out var item))
            {
                var stack=Item(item);
                aura.Storage(stack).Add("gear",spec);
                Give(r,p,stack);
                if (r.Group=="preset") r.Prompt=key=="quiet-armor"
                    ? "Compare the issued iron chain body armor with untreated iron chain armor. Listen for normal footsteps without the chain rattle."
                    : $"Inspect and use the issued {item} with {key}.";
            }
            else
            {
                if (key=="hunter-vision")
                    r.Prompt="Look for animal silhouettes below 10 blocks, outlines through grass at 10–30 and visible outlines at 30–50.";
                if (key=="hunter-pulse")
                    r.Prompt="Stand within 40 blocks of an animal behind a wall. Only hidden surfaces should pulse every eight seconds.";
                if (key=="trail-rider")
                    r.Prompt="Walk and ride across stone paths and snow for 60 seconds. Expect 20% more road speed and half the snow penalty.";
                if (key=="screen-shaders")
                    r.Prompt="Look for icy edges for 3.5 seconds and a subtle ripple for ten. The HUD and other players should be unaffected.";
                if (key=="animation-rage")
                    r.Prompt="Keep your hands idle. Check one rage gesture with a stag roar, then a silent cough every five seconds until expiry.";
                if (key=="partial-antidote")
                {
                    Require(aura.ApplyDirect(p.Entity,presets["poison"],Source(r,"poison")),
                        "Could not apply the test poison.");
                    r.Prompt="Check the remaining poison. Expect a 10% walking penalty and about 45 seconds left.";
                }
                var result=aura.ApplyDirect(p.Entity,spec,Source(r,key),details:true);
                Require(result && !result.Suppressed,$"{key} rejected or suppressed ({result.Failure}). Check prerequisites and server switches.");
                r.Instance=result.InstanceId??"";
                if (r.Case.Id=="projectile")
                {
                    r.Base=Health(p);
                    Require(r.Base>0,"A living player with health is required.");
                    Tell(other,"Shoot one low-damage projectile at "+p.PlayerName+" after their signal. PvP must be enabled.");
                }
            }
        }
        switch(r.Case.Id)
        {
            case "split": Dose(r,p,4,3); break;
            case "different": Dose(r,p,1,2); Dose(r,p,1,3); break;
            case "handoff": Tell(other,"Wait for the issued boots, then equip them when prompted."); break;
            case "offline": case "restart":
                var status=Apply(r,p,"saved",SavedCatch());
                r.Instance=status.Id;
                Snapshot(r,p);
                Require(r.Charges==5 && r.Remaining>0,"Missing charge or timer snapshot.");
                break;
            case "death":
                Apply(r,p,"timer",presets["timer"]);
                r.Instance=Apply(r,p,"persistent",presets["persistent"]).Id;
                break;
            case "chest":
                Dose(r,p,1,3,600000);
                r.Remaining=aura.Storage(Issued(r,p).Single()).Get("dose")!.ExpiresAtMs!.Value;
                break;
            case "isolation":
                Apply(r,p,"brew",presets["brew"]);
                Apply(r,other!,"timer",presets["timer"]);
                break;
        }
        if (r.Group=="area")
        {
            var block=api.World.GetBlock(new AssetLocation(Domain,"beacon-"+r.Case.Id));
            Require(block?.Code?.Domain==Domain,"Missing test beacon.");
            Give(r,p,new ItemStack(block));
        }
    }

    private static float Health(IServerPlayer p) =>
        p.Entity.WatchedAttributes.GetTreeAttribute("health")?.GetFloat("currenthealth")??0;

    private void Watch()
    {
        if(Current?.Case.Mode==Mode.Manual) { StopWatching(); return; }
        listener ??= api.Event.RegisterGameTickListener(_=>Tick(),400);
    }
    private void StopWatching()
    {
        if(listener is long id) api.Event.UnregisterGameTickListener(id);
        listener=null;
    }
    private void Stage(Run r,string prompt)
    {
        r.Phase++;
        r.Prompt=prompt;
        r.Time=aura.NowMs;
        Save();
        Say(r,prompt);
    }
    private void Tick()
    {
        if (!ready || Current is not {} r) return;
        try
        {
            if (r.Group=="automatic")
            {
                if (aura.NowMs-r.Time<1000) return;
                Require(probe!=null && !aura.HasEffect(probe,presets["brew"].Code) && Close(Speed(probe),1),"Expired bonus still active.");
                Finish("Passed","Aura expired the bonus and restored walking speed.");
                return;
            }
            var p=Player(r.Owner);
            var other=Player(r.Partner);
            if(p==null || !p.Entity.Alive || r.Partner!="" && other==null) return;
            var detail=Observe(r,p,other);
            if (detail!=null) Finish("Passed",detail);
        }
        catch(Exception e) { Finish("Failed",e.Message); }
    }

    private string? Observe(Run r,IServerPlayer p,IServerPlayer? peer)
    {
        long elapsed=aura.NowMs-r.Time;
        string id=r.Case.Id;
        switch(id)
        {
            case "footwear": case "hand": case "offhand": case "handoff":
                string code=Prefix+r.Case.Preset+"-bonus";
                bool Active(IServerPlayer who)
                {
                    var all=aura.GetRetainedEffects(who.Entity).Where(x=>x.Code==code).ToArray();
                    Require(all.Length<=1,"Duplicate equipment grants.");
                    if (all.Length==0) return false;
                    Require(!all[0].IsSuppressed && all[0].Enabled,"Equipment grant suppressed or disabled.");
                    return true;
                }
                bool on=Active(p);
                double delta=id is "footwear" or "handoff" ? .2 : .1;
                if(r.Phase==0 && on)
                {
                    Require(Close(Speed(p.Entity),r.Base+delta),"Unexpected equipped speed. Start with the tested slot empty.");
                    Stage(r,id=="handoff" ? $"Bonus verified. Unequip and give the boots to {peer!.PlayerName}." : "Bonus verified. Remove the item from the tested slot.");
                }
                else if(r.Phase==1 && !on)
                {
                    Require(Close(Speed(p.Entity),r.Base),"Original speed did not return.");
                    if(id!="handoff") return $"Verified +{delta:F2}, single grant and full removal.";
                    Stage(r,$"{peer!.PlayerName}, equip the transferred boots.");
                }
                else if(r.Phase==2 && Active(peer!))
                {
                    Require(!on && Close(Speed(p.Entity),r.Base) && Close(Speed(peer!.Entity),r.OtherBase+delta) &&
                        Issued(r,peer).Any(s=>aura.Storage(s).Get("gear")?.Spec.Json==presets["boots"].Json),"Transfer changed the item or bonus.");
                    return "Original owner cleared. New owner has one unchanged grant.";
                }
                break;
            case "split":
                var parts=Issued(r,p).ToArray();
                if (r.Phase==0 && parts.Length==2 && parts.All(i=>i.StackSize==2))
                {
                    Require(parts.All(i=>aura.Storage(i).Get("dose")?.Charges==3),"Split changed charge count.");
                    Stage(r,"Both halves retained their charges. Merge them back into four.");
                }
                else if (r.Phase==1 && parts.Length==1 && parts[0].StackSize==4)
                {
                    Require(aura.Storage(parts[0]).Get("dose")?.Charges==3,"Merge changed the dose.");
                    return "Split and merge preserved charges.";
                }
                break;
            case "isolation":
                if(elapsed<1200) break;
                Require(Close(Speed(p.Entity),r.Base+.2) && Close(Speed(peer!.Entity),r.OtherBase+.1) &&
                    !aura.HasEffect(p.Entity,presets["timer"].Code) && !aura.HasEffect(peer.Entity,presets["brew"].Code),"Player stats or codes crossed.");
                return "Independent bonuses on both players.";
            case "projectile":
                var hit=aura.GetEffect(p.Entity,r.Instance);
                Require(hit!=null,"Deflection expired or was removed.");
                if(hit!.RemainingCharges==5) break;
                Require(hit.RemainingCharges==4 && hit.CooldownRemainingMs>0 && Health(p)>=r.Base-.001,"Expected one attempt, cooldown and no HP loss.");
                return "One charge spent, cooldown active and no net HP loss.";
            case "death":
                if(!r.SawDeath || !r.Returned) break;
                Require(aura.GetEffect(p.Entity,r.Instance) is {IsPaused:false,RemainingMs:>0} &&
                    !aura.HasEffect(p.Entity,presets["timer"].Code),"Unexpected retained or dispelled status.");
                return "Only the persistent effect resumed.";
            case "offline": case "restart":
                if(!r.Returned)
                {
                    // Aura can detach the player before our disconnect handler runs.
                    if (r.OfflineSince==0 && r.Boot==boot) Snapshot(r,p);
                    break;
                }
                if(id=="restart" && r.Boot==boot) break;
                var restored=aura.GetEffect(p.Entity,r.Instance);
                Require(restored?.RemainingCharges==r.Charges && restored?.RemainingMs is long left &&
                    Math.Abs(left-r.Remaining)<=3000,$"Expected {r.Remaining} ms and {r.Charges} charges. Found {restored?.RemainingMs} ms and {restored?.RemainingCharges}.");
                return $"Same instance, {restored!.RemainingCharges} charges, {restored.RemainingMs} ms vs {r.Remaining} ms saved.";
            case "chest":
                var stack=Issued(r,p).FirstOrDefault();
                if (r.Phase==0 && stack==null) Stage(r,"Keep it outside your inventory for 10 seconds.");
                else if(r.Phase==1 && stack!=null) { r.Phase=0; r.Prompt=r.Case.Task; Say(r,r.Prompt); }
                else if(r.Phase==1 && elapsed>=10000) Stage(r,"Retrieve the issued stick from the chest.");
                else if(r.Phase==2 && stack!=null)
                {
                    var entry=aura.Storage(stack).Get("dose");
                    Require(entry?.ExpiresAtMs==r.Remaining && entry.Charges==3,"Storage deadline or charges changed.");
                    return "Reacquired stack preserves absolute deadline and charges. Container location is operator-observed.";
                }
                break;
            case "cuboid": case "column": case "room":
                bool inside=aura.HasEffect(p.Entity,Prefix+"beacon-"+id);
                if (r.Phase==0 && r.Beacon!=null && inside) Stage(r,"Grant detected. Leave the area. Columns require horizontal movement.");
                else if(r.Phase==1 && !inside) Stage(r,"Grant withdrawn. Move back inside.");
                else if(r.Phase==2 && inside) Stage(r,"Grant restored. Break the beacon while inside.");
                else if(r.Phase==3 && !inside && r.Beacon is {} b &&
                    api.World.BlockAccessor.GetChunkAtBlockPos(Position(b))!=null && !IsBeaconAt(r,Position(b))) return "Entry, exit, re-entry and removal verified.";
                break;
        }
        return null;
    }
}
