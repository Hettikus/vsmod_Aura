using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static class HostConsumptionTests
{
    private sealed class Slot : DummySlot
    {
        internal bool Locked;
        internal Action? Changed;
        public override bool CanTake() => !Locked && base.CanTake();
        public override void MarkDirty() => Changed?.Invoke();
        public override void OnItemSlotModified(ItemStack stack) => Changed?.Invoke();
    }

    internal static void Run(Action<bool,string> check)
    {
        long now=0;
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        catalog.RegisterTrigger("test:use");
        catalog.CloseRegistration();
        var changes=new List<EffectChange>();
        var runtime=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,changes.Add,()=>{});
        var player=new HitTests.Player();
        player.WatchedAttributes.SetInt("test:counter",0);
        var slot=new Slot();
        var hotbar=SurvivalTests.Stub.Create<IInventory>((name,args)=>
        {
            if (name=="get_Item") return slot;
            if (name=="get_Count") return 1;
            if (name=="GetSlotId") return 0;
            if (name=="add_SlotModified") slot.Changed=()=>((Action<int>)args![0]!)(0);
            if (name=="remove_SlotModified") slot.Changed=null;
            return null;
        });
        var hands=SurvivalTests.Stub.Create<IPlayerInventoryManager>(name=>name=="get_ActiveHotbarSlot" ? slot : null);
        using var gear=new GearTimers(hotbar,runtime,player,"hotbar",hands);
        var item=new Item { Code=new("test:charm") };
        var parent=JObject.Parse("""
            {code:'test:holder',activation:{location:'held'},duration:{type:'permanent'},wearerEffects:[
              {code:'test:save',duration:{type:'permanent'},reactions:[
                {trigger:{type:'test:use',consumeHost:true,cooldown:{value:1,unit:'seconds'}},
                 operations:[{type:'aura:modifyWatchedAttribute',key:'test:counter',operation:'add',value:1},
                             {type:'aura:modifyWatchedAttribute',key:'test:counter',operation:'add',value:2}]}]},
              {code:'test:passive',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'speed',value:1}]}]}
            """);
        int Use() => runtime.Fire(player,"test:use",default);
        int Counter() => player.WatchedAttributes.GetInt("test:counter");
        EffectStatus Save() => runtime.List(player,true).Single(e=>e.Code=="test:save");
        ItemStack Place(int quantity)
        {
            var stack=new ItemStack(item,quantity);
            var storage=new EffectStorage(runtime,stack.Attributes,new("item","test:charm"),()=>{},_=>{},null,stack);
            storage.Add("holder",new(parent));
            slot.Itemstack=stack;
            slot.MarkDirty();
            return stack;
        }
        var first=Place(3);
        var id=Save().Id;
        check(Save().RemainingCharges==3 && player.Stats.GetBlended("speed")==2,
            "wearer uses are the live stack count alongside a passive grant");
        check(Use()==1 && first.StackSize==2 && Counter()==3 && Save().Id==id && Save().RemainingCharges==2,
            "a successful listener spends one item for all actions without recreating the grant");
        check(runtime.ClientSnapshot(player).Items.Single(s=>s.Code=="test:save").Charges==2,
            "HUD reports the remaining physical quantity");
        first.StackSize=4;
        slot.MarkDirty();
        check(changes.Last().Status.RemainingCharges==4 && Save().Id==id,
            "an ordinary inventory quantity update refreshes the same grant");
        first.StackSize=2;
        slot.MarkDirty();
        check(Use()==0 && first.StackSize==2 && Save().CooldownRemainingMs==1000,
            "physical consumption preserves independent cooldown");
        var root=first.Attributes.GetTreeAttribute(EffectStorage.Key)!;
        string? Localize(string key)=>key=="aura:tip-charges" ? "uses {0}" : null;
        check(ItemTooltips.Append("",root,0,now,new HudConfig(),new(30,24,30,360),Localize,first.StackSize).Contains("uses 2"),
            "wearer tooltip includes live quantity for nested listeners");
        slot.Itemstack=null;
        slot.MarkDirty();
        slot.Itemstack=first;
        slot.MarkDirty();
        check(Use()==0 && Save().RemainingCharges==2 && Save().CooldownRemainingMs==1000,
            "a relink preserves stack cooldown without a spent charge counter");
        now+=1000;
        slot.Locked=true;
        check(Use()==0 && Save().CooldownRemainingMs==0 && first.StackSize==2,"locked slot rejects the roll");
        slot.Locked=false;
        var replacement=first.Clone();
        slot.Itemstack=replacement;
        check(Use()==0 && replacement.StackSize==2 && first.StackSize==2 && Counter()==3,
            "stale link never takes an equal replacement or fires unpaid");
        slot.MarkDirty();
        check(Use()==1 && replacement.StackSize==1 && first.StackSize==2 && Counter()==6,
            "after reconciliation only the new source stack pays");
        now+=1000;
        check(Use()==1 && slot.Empty && Counter()==9 && runtime.List(player,true).Length==0 &&
            player.Stats.GetBlended("speed")==1 && Use()==0,
            "last item still executes the actions and withdraws every sibling grant");
        check(changes.Last(c=>c.Reason=="triggered").Status.RemainingCharges==0,
            "final triggered notification reports an empty stack");
        var trigger=parent["wearerEffects"]![0]!["reactions"]![0]!["trigger"]!;
        trigger["chance"]=0;
        var failed=Place(2);
        check(Use()==0 && failed.StackSize==2 && Save().RemainingCharges==2 && Save().CooldownRemainingMs==1000 &&
            changes.Last().Reason=="attempted","failed roll starts cooldown and keeps both items");
        trigger["chance"]=1;
        trigger["consumeHost"]=false;
        var normal=Place(1);
        check(Use()==1 && normal.StackSize==1 && Save().RemainingCharges==null,"explicit false preserves the old behavior");
        parent["wearerEffects"]=JArray.Parse("""
            [{code:'test:deflect',duration:{type:'permanent'},trigger:{type:'onHitReceived',attackType:'projectile',consumeHost:true},
              operations:[{type:'aura:deflect'}]}]
            """);
        Place(1);
        var shot=new DamageSource { Source=EnumDamageSource.Player, SourceEntity=new EntityProjectile(), Type=EnumDamageType.PiercingAttack };
        check(runtime.BeginHit(player,shot,4)?.Resolve()==true && slot.Empty && runtime.List(player,true).Length==0,
            "a consuming deflection works on the last held item");
        parent["activation"]=JObject.Parse("{location:'equipped'}");
        var armorStack=Place(1);
        slot.Itemstack=null;
        slot.MarkDirty();
        var chest=new ItemSlotCharacter(EnumCharacterDressType.ArmorBody,null!) { Itemstack=armorStack };
        var character=SurvivalTests.Stub.Create<IInventory>((name,args)=>name switch
            { "get_Item"=>chest, "get_Count"=>1, _=>null });
        using var equipment=new GearTimers(character,runtime,player);
        var otherHit=runtime.BeginHit(player,shot,4)!;
        otherHit.Armor=armorStack.Clone();
        check(!otherHit.Resolve() && !chest.Empty,"unstruck equipment keeps the item");
        var bodyHit=runtime.BeginHit(player,shot,4)!;
        bodyHit.Armor=armorStack;
        check(bodyHit.Resolve() && chest.Empty && runtime.List(player,true).Length==0,
            "the matching equipped piece pays for its own successful deflection");
        runtime.Clear();
    }
}
