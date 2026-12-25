using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace AuraTestProvider;

public sealed partial class Provider
{
    private sealed class Target : Entity {}
    private Target? probe;
    private static void Require(bool ok,string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }
    private static bool Close(double a,double b) => Math.Abs(a-b)<.0001;
    private static float Speed(Entity host) => host.Stats.GetBlended("walkspeed");
    private static string Source(Run r,string key) => Prefix+r.Token+"/"+key;

    private void Automatic(Run r)
    {
        var host=probe=new Target();
        var key=Source(r,"test");
        var brew=presets["brew"];
        var marker=presets["marker"];
        string result;
        switch (r.Case.Id)
        {
            case "catalog":
                var codes=new HashSet<string>();
                foreach (var (name,spec) in presets)
                {
                    aura.Validate(spec,Domain);
                    foreach(var op in spec.ToJson().SelectTokens("$..operations[*].type")) codes.Add((string)op!);
                }
                aura.Validate(SavedCatch(),Domain);
                foreach (string itemCode in Items.Values.Distinct()) Item(itemCode);
                foreach (var beacon in Suite.Groups["area"])
                    Require(api.World.GetBlock(new AssetLocation(Domain,"beacon-"+beacon.Id))?.Code?.Domain==Domain,
                        $"Missing {beacon.Id} beacon.");
                var missing=aura.GetRegisteredOperations().Where(c=>c.StartsWith("aura:") && !codes.Contains(c)).ToArray();
                Require(missing.Length==0,"Missing examples for "+string.Join(", ",missing));
                result=$"Validated {presets.Count} presets covering {codes.Count-1} built-ins and one custom operation.";
                break;
            case "operation":
                float initial=host.Stats.GetBlended("auratestmarker");
                Require(aura.ApplyDirect(host,marker,key) && Close(host.Stats.GetBlended("auratestmarker"),initial+.125) &&
                    aura.RemoveBySource(host,key)==1 && Close(host.Stats.GetBlended("auratestmarker"),initial),"Custom activation or removal mismatch.");
                result="Custom operation applied and reverted."; break;
            case "preview":
                Require(aura.PreviewDirect(host,brew,key).CanApply && aura.GetRetainedEffects(host).Length==0 && Close(Speed(host),1),"Preview changed the recipient.");
                result="Preview left stats and effects untouched."; break;
            case "stacking":
                var data=brew.ToJson();
                data["stacking"]!["sameEffect"]=1;
                var stackable=new EffectSpec(data);
                Require(aura.ApplyDirect(host,stackable,key) && aura.ApplyDirect(host,stackable,key+"2") &&
                    aura.GetStackCount(host,brew.Code)==2 && Close(Speed(host),1.4) &&
                    aura.RemoveByCode(host,brew.Code)==2 && Close(Speed(host),1),"Unexpected stack count or combined stat.");
                result="Two stacks combined and cleared."; break;
            case "resistance":
                Require(aura.ApplyDirect(host,presets["effect-resistance"],key) &&
                    aura.ApplyDirect(host,presets["poison"],key+"2") && Close(Speed(host),.9) &&
                    Close(aura.GetEffectResistance(host,Prefix+"poison").DurationRate,1.5),"Resistance magnitude or duration mismatch.");
                result="Half magnitude and 1.5x duration rate."; break;
            case "immunity":
                Require(aura.ApplyDirect(host,presets["effect-immunity"],key) &&
                    !aura.ApplyDirect(host,presets["poison"],key+"2") && !aura.HasEffect(host,Prefix+"poison"),"Timed poison bypassed immunity.");
                result="Immune target rejected poison."; break;
            case "charge":
                var bottle=aura.Storage(new ItemStack(new Item{Code=new(Prefix+"bottle")}));
                bottle.Add("dose",brew,charges:3);
                Require(bottle.PreviewApply("dose",host,key).CanApply && bottle.Get("dose")?.Charges==3 &&
                    bottle.Apply("dose",host,key) && bottle.Get("dose")?.Charges==2 && Close(Speed(host),1.2),"Dose or stat mismatch.");
                result="Preview preserved all three charges. Application spent one."; break;
            case "coating":
                var item=new Item{Code=new(Prefix+"tool"),Durability=1000};
                var stack=new ItemStack(item);
                var slot=new DummySlot(stack);
                var view=aura.Storage(stack);
                view.Add("oil",presets["flexibility"]);
                for(int i=0;i<10;i++) item.DamageItem(api.World,host,slot,1,false);
                int left=item.GetRemainingDurability(stack);
                var wear=view.Get("oil")?.RemainingWear;
                Require(left==987 && wear==87,$"Expected 987 durability and 87 wear. Got {left} and {wear}.");
                result="Ten 1-point hits consumed 13 durability and 13 coating wear."; break;
            case "grant":
                var talent=presets["talent"];
                Require(aura.UpsertGrant(host,talent,key,1) && aura.UpsertGrant(host,talent,key,2) &&
                    aura.GetTagLimit(host,Prefix+"brew")==3 && aura.UpsertGrant(host,talent,key,0) &&
                    aura.GetRetainedEffects(host).Length==0,"Grant update or withdrawal mismatch.");
                result="Tier change updated one grant. Tier zero withdrew it."; break;
            case "duration":
                string id=aura.ApplyDirect(host,brew,key).InstanceId!;
                Require(aura.AddDuration(host,id,5000) && aura.GetEffect(host,id)?.RemainingMs is >=64000 and <=65000 &&
                    aura.SetDuration(host,id,30000) && aura.GetEffect(host,id)?.RemainingMs is >=29000 and <=30000,"Duration edit failed.");
                result="Timer edits preserved the instance ID."; break;
            case "expiry":
                var active=aura.ApplyDirect(host,brew,key);
                Require(active && Close(Speed(host),1.2) && aura.SetDuration(host,active.InstanceId!,300),"Timer setup failed.");
                r.Time=aura.NowMs;
                r.Prompt="Waiting for Aura to expire the 300 ms speed bonus.";
                Watch();
                Save();
                return;
            default: throw new InvalidOperationException("Unknown automatic case.");
        }
        Finish("Passed",result);
    }
}
