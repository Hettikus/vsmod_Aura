using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

internal static class HitTests
{
    internal sealed class Player : EntityPlayer
    {
        internal readonly Health Hp;
        internal Player() => Hp = new(this);
        public override T GetBehavior<T>() => (Hp as T)!;
    }

    internal sealed class Health(Entity host) : EntityBehaviorHealth(host)
    {
        internal float Hit(DamageSource source, float damage = 4)
        {
            ApplyOnDamageDelegates(source, ref damage);
            return damage;
        }
    }

    private sealed class Slot() : ItemSlotCharacter(EnumCharacterDressType.ArmorBody, null!)
    {
        public override void MarkDirty() { }
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var events = new List<EffectChange>();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, events.Add, () => {});
        using var hooks = new GameHooks(runtime, () => now);
        JObject Sample(string name) => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        var spec = Sample("arrow-catch");
        var player = new Player();
        var arrow = new DamageSource { Source = EnumDamageSource.Player, SourceEntity = new EntityProjectile(), Type = EnumDamageType.PiercingAttack };
        var melee = new DamageSource { Source = EnumDamageSource.Entity, SourceEntity = new EntityPlayer(), Type = arrow.Type };
        var hunger = player.WatchedAttributes.GetOrAddTreeAttribute("hunger");
        hunger.SetFloat("currentsaturation", 500);
        hunger.SetFloat("maxsaturation", 1000);
        var preview = runtime.Preview(player, catalog.Compile(new(spec)), "catch", 1, false, true);
        check(preview is {CanApply:true,Suppressed:true,Hit: {Chance:0.5,CooldownMs:10000,RemainingCharges:5}} &&
            events.Count==0 && runtime.Schedule.First==null, "preview exposes hit parameters without attempting");
        spec["trigger"]!["chance"] = 1;
        spec["trigger"]!["minimumDamage"] = 3;
        spec["trigger"]!["damageTypes"] = new JArray("PiercingAttack");
        Definition Build(JObject data) => catalog.Compile(new(data));
        check(runtime.Apply(player,Build(spec),"catch",1,false) && player.Hp.Hit(arrow)==4,"hungry catch inactive above threshold");
        hunger.SetFloat("currentsaturation",250);
        player.WatchedAttributes.MarkPathDirty("hunger");
        EffectStatus Status() => runtime.List(player,true).Single();
        check(player.Hp.Hit(melee)==4 && player.Hp.Hit(arrow,2)==2 && Status().RemainingCharges==5,"wrong attack or incoming damage preserves charges");
        bool block = true;
        Slot? struck = null;
        player.Hp.onDamaged += (amount, _) => {
            if (struck?.Itemstack is {} piece) piece.Collectible.DamageItem(null!, player, struck, 1, false);
            return block ? 0 : amount / 2;
        };
        check(player.Hp.Hit(arrow)==0 && Status().RemainingCharges==5,"fully blocked damage spends nothing");
        var flat = Sample("damage-reduction");
        flat["operations"]![0]!["value"] = -2;
        runtime.Apply(player,Build(flat),"weak-flat",1,false);
        check(player.Hp.Hit(arrow)==0 && StatusForCatch()==5,"flat vulnerability cannot restore shielded damage");
        runtime.Remove(player,"weak-flat");
        block = false;
        int? StatusForCatch() => runtime.List(player,true).Single(s => s.Code==(string)spec["code"]!).RemainingCharges;
        runtime.Apply(player,Build(Sample("damage-reduction")),"flat",1,false);
        check(player.Hp.Hit(arrow)==0 && StatusForCatch()==5,"flat reduction after armor prevents deflection cost");
        runtime.Remove(player,"flat");
        check(player.Hp.Hit(arrow)==0 && Status().RemainingCharges==4 && events.Last().Reason=="triggered","post-armor deflect uses pre-armor minimum");
        check(player.Hp.Hit(arrow)==2 && Status().RemainingCharges==4 && runtime.Schedule.First==null,"cooldown needs no wakeup");
        var hud = runtime.ClientSnapshot(player).Items.Single();
        check(hud.Charges==4 && hud.CooldownMs==10000 && hud.CooldownLeft(2000)==8000,"client cooldown and charges");
        player.Attributes.GetTreeAttribute("aura")!.SetLong("checkpoint",now);
        runtime.Detach(player);
        now += 60000;
        runtime.Restore(player,true);
        check(Status().CooldownRemainingMs==10000 && Status().RemainingCharges==4,"offline cooldown and budget restored");
        now += 10000;
        check(player.Hp.Hit(arrow)==0 && Status().RemainingCharges==3,"cooldown boundary");
        runtime.Remove(player,"catch");

        var armor = Sample("deflecting-armor");
        var child = armor["wearerEffects"]![0]!;
        child["charges"]=2;
        child["trigger"]!["chance"]=0;
        var slot = new Slot { Itemstack = new ItemStack(new Item { Code = new("test:armor"), Durability = 100 }) };
        var stack = slot.Itemstack!;
        var storage = new EffectStorage(runtime,stack.Attributes,new("item","test:armor"),()=>{},_=>{},null,stack);
        storage.Add("oil",new(armor));
        var inv = SurvivalTests.Stub.Create<IInventory>((name,args) => name switch
            { "get_Item" => slot, "get_Count" => 1, _ => null });
        GearTimers Equip(Player p) => new(inv,runtime,p);
        using (Equip(player))
        {
            struck = new Slot { Itemstack = stack.Clone() };
            check(player.Hp.Hit(arrow)==2 && Status().RemainingCharges==2,"unstruck armor never rolls");
            struck = slot;
            spec.Remove("conditions");
            runtime.Apply(player,Build(spec),"talent",1,true);
            events.Clear();
            check(player.Hp.Hit(arrow)==0 && events.Select(e=>e.Reason).SequenceEqual(["attempted","triggered"]),"failed armor spends then talent catches");
            runtime.Remove(player,"talent");
        }
        var second = new Player();
        second.Hp.onDamaged += (amount,_) => { stack.Collectible.DamageItem(null!,second,slot,1,false); return amount; };
        using (Equip(second))
        {
            check(runtime.List(second,false).Single().RemainingCharges==1,"armor budget follows transfer");
            var immune = Build(JObject.Parse("{code:'test:immune',duration:{type:'permanent'},operations:[{type:'aura:damageImmunity',damageTypes:['PiercingAttack']}]}"));
            runtime.Apply(second,immune,"immune",1,true);
            runtime.Apply(second,Build(spec),"talent",1,true);
            var api = new AuraSystem();
            HarmonyLib.AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api)=runtime;
            int before=events.Count;
            check(api.IsImmuneToDamage(second,arrow.Type) && api.GetDamageMultiplier(second,EnumDamageType.Fire)==1 &&
                api.GetLeastResistedDamageType(second,arrow.Type,EnumDamageType.Fire,EnumDamageType.Frost)==EnumDamageType.Fire &&
                events.Count==before && runtime.List(second,false).Single(e=>e.Origin?.HostType=="item").RemainingCharges==1,
                "damage query uses only Aura modifiers and spends no charge");
            check(second.Hp.Hit(arrow)==0 && runtime.List(second,false).Single(e=>e.Source=="talent").RemainingCharges==5 &&
                runtime.List(second,false).Length==2,"armor attempts before personal immunity and immunity protects talent charges");
            runtime.Remove(second,"immune");
            runtime.Remove(second,"talent");
        }
        using (Equip(player))
        {
            check(storage.Get("oil")==null && runtime.List(player,true).Length==0,
                "failed final attempt removes coating and stays depleted on reequip");
            check(stack.Collectible.GetRemainingDurability(stack)==98,"vanilla wear remains on intercepted attacks");
            child["trigger"]!["chance"]=1;
            storage.Set(new("oil",new(armor)));
            check(player.Hp.Hit(arrow)==0 && Status().RemainingCharges==1,"armor success intercepts directly");
            var entry=storage.Get("oil")!;
            storage.Set(entry with { Enabled=false });
            storage.Set(entry);
            check(Status().RemainingCharges==1,"coating toggle preserves attempts");
            storage.Set(entry);
            check(Status().RemainingCharges==2,"fresh coating resets budget even with identical spec");
            var immunity=EffectSpec.Parse("""
                {code:'test:protected',duration:{type:'permanent'},wearerEffects:[
                 {code:'test:guard',duration:{type:'permanent'},operations:[{type:'aura:damageImmunity',damageTypes:['PiercingAttack']}]}]}
                """);
            storage.Add("guard",immunity);
            check(player.Hp.Hit(arrow)==0 && runtime.List(player,false).Single(e=>e.RemainingCharges!=null).RemainingCharges==2,
                "equipment immunity prevents armor attempts");
            storage.Remove("guard");
            storage.Remove("oil");
            var passive = Sample("quiet-coating");
            passive["duration"] = JObject.Parse("{type:'permanent'}");
            storage.Add("passive",new(passive));
            armor["stacking"] = JObject.Parse("{'armor-oil':0}");
            armor["duration"] = JObject.Parse("{type:'durability',value:25}");
            child["charges"]=1;
            var backup = child.DeepClone();
            backup["code"]="example:backup-armor";
            ((JArray)armor["wearerEffects"]!).Add(backup);
            storage.Add("pair",new(armor));
            check(player.Hp.Hit(arrow)==0 && storage.IsActive("pair") && storage.IsSuppressed("passive"),
                "first depleted reaction leaves second reaction and coating intact");
            check(player.Hp.Hit(arrow)==0 && storage.Get("pair")==null && storage.IsActive("passive") &&
                Status().Code=="example:subtlety","last successful charge releases slot and restores suppressed coating");
            ((JArray)armor["wearerEffects"]!).RemoveAt(1);
            armor["operations"]=JArray.Parse("[{type:'aura:silentArmor'}]");
            storage.Add("mixed",new(armor));
            check(player.Hp.Hit(arrow)==0 && storage.IsActive("mixed") &&
                ItemModifiers.ReadStack(stack,now,0).Silent(),"spent reaction preserves independent item operation");
            storage.RecordLoss(25);
            check(storage.Get("mixed")==null && storage.IsActive("passive"),"wear expiry still clears mixed coating");
            armor.Remove("operations");
            ((JArray)armor["wearerEffects"]!).Add(passive["wearerEffects"]![0]!.DeepClone());
            storage.Add("hybrid",new(armor));
            check(player.Hp.Hit(arrow)==0 && storage.IsActive("hybrid") && Status().Code=="example:subtlety",
                "unlimited wearer effect keeps coating after last attempt");
        }
        var shield = new ItemSlotOffhand(null!) { Itemstack = new ItemStack(new Item { Code=new("test:shield"), Durability=100 }) };
        var shieldStore = new EffectStorage(runtime,shield.Itemstack!.Attributes,new("item","test:shield"),()=>{},_=>{},null,shield.Itemstack);
        var ward = Sample("deflecting-armor");
        ward["activation"]=JObject.Parse("{location:'held',hand:'off'}");
        var reaction = ward["wearerEffects"]![0]!;
        reaction["trigger"]!["chance"]=1;
        reaction["trigger"]!["cooldown"]=JObject.Parse("{value:2,unit:'seconds'}");
        shieldStore.Add("ward",new(ward));
        var hotbar = SurvivalTests.Stub.Create<IInventory>((name,args) => name switch
            { "get_Item" => shield, "get_Count" => 1, "GetSlotId" => 0, _ => null });
        var hands = SurvivalTests.Stub.Create<IPlayerInventoryManager>(name=>name=="get_OffhandHotbarSlot" ? shield : null);
        struck=null;
        using (new GearTimers(hotbar,runtime,player,"hotbar",hands))
            check(player.Hp.Hit(arrow)==0 && Status().RemainingCharges==2,"offhand ward activates without an armor impact");
        using (new GearTimers(hotbar,runtime,player,"hotbar",hands))
            check(player.Hp.Hit(arrow)==2 && Status().RemainingCharges==2 && Status().CooldownRemainingMs==2000,
                "hand reactivation keeps item cooldown and charges");
        spec["trigger"]!["chance"]=0;
        spec["trigger"]!["priority"]=1;
        runtime.Apply(player,Build(spec),"first",1,true);
        spec["code"]="example:backup";
        spec["trigger"]!["chance"]=1;
        spec["trigger"]!["priority"]=0;
        runtime.Apply(player,Build(spec),"second",1,true);
        events.Clear();
        check(player.Hp.Hit(arrow)==0 && events.Select(e=>e.Reason).SequenceEqual(["attempted","triggered"]) &&
            runtime.List(player,true).All(e=>e.CooldownRemainingMs==10000 && e.RemainingCharges==4),
            "failed roll starts its own cooldown before next eligible protection");
        check(player.Hp.Hit(arrow)==2,"both cooling down skip without new attempts");
    }
}
