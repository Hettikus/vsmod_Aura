using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

internal static class ItemTests
{
    private sealed class GearSlot(ItemStack stack) : DummySlot(stack)
    {
        public int Refreshes;
        public override void MarkDirty() => Refreshes++;
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 100;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new TestHost();
        EffectSpec Sample(string name) => EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "specs", name+".json")));
        EffectStorage Store(ItemStack item) => new(effects, item.Attributes, new("item","example:gear"), () => {}, _ => {}, null, item);
        bool Near(double a, double b) => Math.Abs(a - b) < 0.00001;
        var arrows = new ItemStack(new ItemArrow { Code = new("game:arrow-flint") }, 3);
        EntityProjectile Shoot(ItemStack ammo, float survival = .75f)
        {
            var shot = new EntityProjectile { FiredBy = host, ProjectileStack = ammo, DropOnImpactChance = survival };
            effects.ApplyArrowBreakage(shot);
            return shot;
        }
        check(Shoot(arrows).DropOnImpactChance == .75f, "plain arrow preserves launch chance");
        Store(arrows).Add("fletching", Sample("reinforced-arrows"));
        var split = new DummySlot(arrows).TakeOut(1);
        check(split.StackSize == 1 && arrows.StackSize == 2 &&
            Near(Shoot(split).DropOnImpactChance,.8) && Near(Shoot(arrows).DropOnImpactChance,.8),
            "arrow craft bonus survives splitting the ammunition stack");
        effects.Apply(host,catalog.Compile(Sample("arrow-recovery")),"archery",1,false);
        var flying = Shoot(split);
        check(Near(flying.DropOnImpactChance,.9) && Near(Shoot(arrows,.5f).DropOnImpactChance,.65),
            "shooter and arrow bonuses add percentage points to the launcher's actual chance");
        check(Shoot(arrows,.95f).DropOnImpactChance == 1, "arrow survival capped at one");
        var spear = new ItemStack(new Item { Code = new("game:spear-flint") });
        Store(spear).Add("fletching", Sample("reinforced-arrows"));
        check(Shoot(spear).DropOnImpactChance == .75f, "spears ignore both arrow bonuses");
        effects.Remove(host,"archery");
        check(Near(flying.DropOnImpactChance,.9) && Near(Shoot(split).DropOnImpactChance,.8),
            "removing shooter bonus only affects subsequent shots");
        var fragile = Sample("reinforced-arrows").ToJson();
        fragile["code"] = "example:fragile";
        fragile["operations"]![0]!["value"] = -.2;
        Store(arrows).Add("fragile",new EffectSpec(fragile));
        check(Near(Shoot(arrows).DropOnImpactChance,.6) && Shoot(arrows,.1f).DropOnImpactChance == 0,
            "negative item bonuses stack and arrow survival cannot fall below zero");
        effects.InitializeWorld(1,false);
        check(Shoot(arrows).DropOnImpactChance == .75f, "uninstalled arrow bonus ignored");
        effects.InitializeWorld(0,false);
        var sword = new Item { Code = new("example:sword"), Durability = 1000, AttackPower = 5 };
        var stack = new ItemStack(sword);
        var slot = new DummySlot(stack);
        var store = Store(stack);
        var oil = Sample("flexibility");
        var conflict = Store(new ItemStack(sword));
        EffectSpec Oil(string name, string kind, int capacity = 0)
        {
            var json = oil.ToJson();
            json["code"]="example:"+name;
            json["stacking"]!["armor-oil"]=capacity;
            json["duration"]=JObject.Parse(kind switch {
                "durability"=>"{type:'durability',value:5}",
                "time"=>"{type:'time',value:50,unit:'milliseconds'}",
                _=>"{type:'permanent'}"
            });
            return new(json);
        }
        var enchant = Oil("fire","permanent");
        var frost = Oil("frost","durability");
        var poison = Oil("poison","time");
        conflict.Add("base",enchant);
        var itemPreview = conflict.PreviewApplication(frost, details:true).Prediction;
        check(itemPreview.CanApply && itemPreview.Values.First().Value==.75 && itemPreview.SuppressedCount==1 &&
            itemPreview.Details!.SuppressedIds.Single()=="base","item preview reports operation values and conflicts");
        check(conflict.CanApply(frost) && conflict.PreviewApplication(frost).Suppressed.SequenceEqual(["base"]) &&
            conflict.IsActive("base"),"preview suppression has no side effects");
        var frostResult = conflict.TryAdd("frost",frost,details:true);
        check(frostResult.Success && frostResult.SuppressedCount==1 && frostResult.Details!.SuppressedIds.SequenceEqual(["base"]),
            "coat reports suppressed item ID");
        check(conflict.PreviewApplication(poison).Replaced.SequenceEqual(["frost"]) &&
            conflict.IsSuppressed("base") && conflict.IsActive("frost"),"preview displaced durability coat");
        var poisonResult = conflict.TrySet(new("poison",poison),details:true);
        check(poisonResult.ReplacedCount==1 && poisonResult.Details!.ReplacedIds.SequenceEqual(["frost"]),
            "coat reports replaced ID");
        check(conflict.Get("frost")==null && conflict.IsActive("poison"),"temporary replaces temporary");
        now+=50;
        check(conflict.IsActive("base") && conflict.GetActiveEffects().Length==1 &&
            conflict.GetSuppressedEffects().Length==0,"only permanent returns");
        conflict.Add("fresh",poison);
        conflict.Add("newbase",Oil("earth","permanent"));
        check(conflict.Get("fresh")==null && conflict.IsSuppressed("base"),"permanent replaces timed, suppresses permanent");
        conflict.Set(new("base",enchant));
        check(conflict.IsActive("base") && conflict.IsSuppressed("newbase"),"reapplication gets newest priority");
        conflict.Add("extra",Oil("extra","durability",1));
        conflict.Add("third",Oil("third","time",1));
        conflict.Add("fourth",Oil("fourth","time",1));
        check(conflict.Get("extra")==null && conflict.IsActive("third") && conflict.IsActive("fourth"),"oldest excess temporary removed");
        var lost = Store(new ItemStack(sword));
        lost.Add("first", frost);
        lost.Add("provider",Oil("provider","permanent",1));
        lost.Set(new("provider",Oil("provider","permanent",0)));
        check(lost.IsSuppressed("first") && lost.Get("first")!.RemainingWear==5,"lost capacity suppresses temporary");
        lost.Remove("provider");
        check(lost.IsActive("first"),"capacity suppression reverses");
        var craft = Sample("craftsmanship");
        using var hooks = new GameHooks(effects, () => now);
        store.Add("craft", craft);
        check(sword.GetAttackPower(stack)==5, "missing stack key neutral");
        stack.Attributes.SetFloat("craftsmanship",75);
        check(sword.GetAttackPower(stack)==8 && sword.GetAttackPower(new ItemStack(sword))==5, "per stack attack power");
        check(!store.Apply("craft",host,"wrong") && !store.Link("craft",host,"wrong"),"item operation stays on item");
        store.Add("oil", oil);
        check(store.Get("oil")?.RemainingWear == 100,"resolve fractional wear");
        double Value(string name, double value) => ItemModifiers.Value(stack,name,value,now,0);
        check(Near(Value("walkSpeed",-.2),-.15) && Near(Value("walkSpeed",.2),.15),"signed walk multiplier");
        for (int i=0;i<10;i++) sword.DamageItem(null!,host,slot,1,false);
        check(sword.GetRemainingDurability(stack)==987 && store.Get("oil")?.RemainingWear==87,"fractional carry and actual loss");
        sword.SetDurability(stack,1000);
        slot.MarkDirty();
        check(store.Get("oil")?.RemainingWear==87, "repair preserves wear budget");
        var other = oil.ToJson();
        other["code"]="example:alternative";
        other["duration"]=new JObject { ["type"]="durability",["value"]=5 };
        other["operations"]![1]!["value"]=1;
        other["overflow"]="suppress";
        store.Add("other",new(other));
        check(Value("durabilityLoss",1)==1,"item tag suppression");
        sword.DamageItem(null!,host,slot,5,false);
        check(store.Get("other")==null && store.Get("oil")?.RemainingWear==82 &&
            Near(Value("durabilityLoss",1),1.3),"independent deadlines, suppressed oil returns");
        var copy=stack.Clone();
        check(Store(copy).Get("oil")?.RemainingWear==82,"counter survives stack copy");
        sword.DamageItem(null!,host,slot,64,false);
        check(store.Get("oil")==null && !stack.Attributes.GetTreeAttribute(EffectStorage.Key)!.HasAttribute("wear"),"last counter cleaned");
        var timed = craft.ToJson();
        timed["duration"] = new JObject { ["type"]="time", ["value"]=1, ["unit"]="seconds" };
        timed["operations"]![0]!["value"]=8;
        store.Add("temporary",new(timed));
        check(sword.GetAttackPower(stack)==11,"timed item takes precedence");
        var gearSlot = new GearSlot(stack);
        var inv = SurvivalTests.Stub.Create<IInventory>(name => name switch
        {
            "get_Item" => gearSlot, "get_Count" => 1, _ => null
        });
        using var timers = new GearTimers(inv, effects);
        check(effects.Schedule.First == now+1000, "equipped timer scheduled");
        now+=1000;
        effects.Schedule.Dispatch(now);
        check(gearSlot.Refreshes == 1 && effects.Schedule.First == null, "equipment refreshed once at expiry");
        check(sword.GetAttackPower(stack)==8 && store.Get("temporary")==null,"lazy item expiry");
        var garment = new Item { Code = new("example:garment") };
        var clothing = new ItemStack(garment);
        var clothes = Store(clothing);
        var worn = new DummySlot(clothing);
        clothing.Attributes.SetFloat("condition",.4f);
        clothes.Add("stride", Sample("condition"));
        bool Speed(double n) => Near(host.Stats.GetBlended("walkspeed"), n);
        check(clothes.Link("stride",host,"feet") && Speed(1.08),"clothing warmth curve");
        var wearable = new CollectibleBehaviorWearable(garment);
        wearable.ChangeCondition(worn, .4f);
        check(Speed(1.1),"repair automatically updates bonus");
        wearable.ChangeCondition(worn,-.6f);
        check(Speed(1.04),"condition loss automatically updates bonus");
        effects.Unlink(host,"feet");
        check(Speed(1) && clothes.Apply("stride",host,"sample"),"snapshot application");
        wearable.ChangeCondition(worn,.6f);
        check(Speed(1.04),"snapshot independent of source");
        effects.Remove(host,"sample");
        store.Add("stride", Sample("condition"));
        sword.SetDurability(stack,250);
        check(store.Link("stride",host,"hand") && Speed(1.05),"tool fraction scaling");
        sword.DamageItem(null!,host,slot,50,false);
        check(Speed(1.04),"wear refreshes linked bonus");
        var rage = Sample("rage");
        bool Damage(double n) => Near(host.Stats.GetBlended("meleeWeaponsDamage"),n);
        host.Attributes.SetInt("rage",60);
        check(effects.Apply(host,catalog.Compile(rage),"rage",1,true) && Damage(1.3),"entity attribute scaling");
        host.Attributes.SetDouble("rage",120);
        effects.RefreshEntity(host,"rage");
        check(Damage(1.5),"manual notification and cap");
        effects.Remove(host,"rage");
        var watched = rage.ToJson();
        watched["operations"]![0]!["scaling"]!["source"]="watchedAttribute";
        effects.Apply(host,catalog.Compile(new(watched)),"watch",1,true);
        host.WatchedAttributes.SetFloat("rage",50);
        check(Damage(1.25),"watched updates automatically");
        effects.Enable(host,"watch",false);
        host.WatchedAttributes.SetInt("rage",90);
        check(Damage(1),"watch released on disable");
        effects.Enable(host,"watch",true);
        check(Damage(1.45),"watch reconnects");
        effects.Remove(host,"watch");
        host.WatchedAttributes.SetFloat("rage",100);
        check(Damage(1),"watch released on remove");
        foreach (var bad in new [] { "remainingDurationFraction","remainingChargesFraction","unknown" })
        {
            watched["operations"]![0]!["scaling"]!["source"]=bad;
            try { catalog.Compile(new(watched)); throw new Exception("accepted unsupported scaling"); }
            catch (ArgumentException) { check(true,"invalid scaling rejected"); }
        }
        var inverse = Sample("unstable-fury");
        check(effects.Apply(host,catalog.Compile(inverse),"inverse",1,true) && Damage(1),"missing input stays neutral when reversed");
        foreach (var (stability, expected) in new[] { (1.1,1d), (1d,1d), (.5,1.25), (0d,1.5), (-.1,1.5), (.75,1.125) })
        {
            host.WatchedAttributes.SetDouble("temporalStability",stability);
            effects.Schedule.Dispatch(now += 1000);
            check(Damage(expected),$"reverse scaling at stability {stability}");
        }
        effects.Remove(host,"inverse");
        var equal = inverse.ToJson();
        equal["operations"]![0]!["scaling"]!["fullEffectAt"]=1;
        try { catalog.Compile(new(equal)); throw new Exception("accepted identical endpoints"); }
        catch (ArgumentException) { check(true,"identical endpoints rejected"); }
        var adjust = oil.ToJson();
        adjust["duration"]=new JObject { ["type"]="permanent" };
        adjust["operations"]![0]!["scaling"]=new JObject { ["source"]="durability" };
        adjust["operations"]![1]!["scaling"]=new JObject { ["source"]="durability" };
        sword.SetDurability(stack,500);
        store.Add("adjust",new(adjust));
        check(Near(Value("walkSpeed",-.2),-.175) && Near(Value("durabilityLoss",1),1.15), "multipliers scale toward neutral");
        sword.SetDurability(stack,0);
        check(Near(Value("walkSpeed",-.2),-.2) && Near(Value("durabilityLoss",1),1),"zero durability neutral");
        store.Remove("adjust");
        adjust["operations"]![0]!["scaling"]=new JObject { ["source"]="durability", ["zeroEffectAt"]=.8, ["fullEffectAt"]=.4 };
        sword.SetDurability(stack,700);
        store.Add("inverse",new(adjust));
        check(Near(Value("walkSpeed",-.2),-.1875),"reverse multiplier at quarter strength");
        store.Remove("inverse");
        sword.SetDurability(stack,0);
        var stride = Sample("condition").ToJson();
        stride["duration"] = new JObject { ["type"]="durability", ["fraction"]=.1 };
        clothes.Add("coat",new(stride));
        check(clothes.Link("coat",host,"coat"),"durability-linked clothing");
        wearable.ChangeCondition(worn,-.15f);
        check(clothes.Get("coat")==null && !effects.List(host,true).Any(s=>s.Source=="coat"), "condition wear removes live link");
        var add=craft.ToJson();
        var operation=(JObject)add["operations"]![0]!;
        operation.Remove("scaling");
        operation["stat"]="walkSpeed";
        operation["value"]=.15;
        clothes.Add("walk",new(add));
        check(Near(wearable.GetStatModifiers(worn).walkSpeed,.15) &&
            (wearable.GetStatModifiers(new DummySlot(new ItemStack(garment)))?.walkSpeed ?? 0)==0,
            "wearable hook isolates stack");
        var armor = new Item { Code = new("example:armor"), Durability = 100,
            Attributes = Vintagestory.API.Datastructures.JsonObject.FromJson("""
            {"clothescategory":"ArmorBody","footStepSound":"example:clank",
             "statModifiers":{"walkSpeed":-0.2,"rangedWeaponsSpeed":-0.2,"rangedWeaponsAcc":-0.2,
             "healingeffectivness":-0.2,"hungerrate":0.2}}
            """) };
        var plate = new CollectibleBehaviorWearable(armor);
        var api = SurvivalTests.Stub.Create<ICoreAPI>(_ => null);
        plate.OnLoaded(api);
        var coated = new DummySlot(new ItemStack(armor));
        var plain = new DummySlot(new ItemStack(armor));
        var coatings = Store(coated.Itemstack!);
        coatings.Add("quiet", Sample("quiet-armor"));
        check(plate.GetFootStepSounds(coated).Length == 0 && plate.GetFootStepSounds(plain).Length == 1 &&
            Near(plate.GetStatModifiers(coated).rangedWeaponsAcc, -.1) &&
            Near(plate.GetStatModifiers(plain).rangedWeaponsAcc, -.2), "quiet armor modifies only the treated stack");
        now += 600000;
        check(plate.GetFootStepSounds(coated).Length == 1 && Near(plate.GetStatModifiers(coated).rangedWeaponsAcc, -.2),
            "expiry restores armor sounds and accuracy");
        var silence = Sample("quiet-armor").ToJson();
        silence["operations"]![1]!.Remove();
        var mute = new StoredEffect("mute", new(silence));
        coatings.Set(mute);
        check(plate.GetFootStepSounds(coated).Length == 0 && !coatings.Apply("mute",host,"mute"),
            "standalone silence stays on the armor");
        coatings.Set(mute with { Enabled=false });
        check(plate.GetFootStepSounds(coated).Length == 1, "disabling silence restores sounds");
        var updates = new JArray();
        foreach (var stat in new[]{"walkSpeed","rangedWeaponsSpeed","rangedWeaponsAcc","healingeffectivness","hungerrate","warmth"})
        {
            updates.Add(new JObject { ["type"]="aura:modifyItemStat", ["stat"]=stat, ["operation"]="add", ["value"]=.1 });
            updates.Add(new JObject { ["type"]="aura:modifyItemStat", ["stat"]=stat, ["operation"]="multiply", ["value"]=.5 });
        }
        var set = new EffectSpec(new JObject { ["code"]="example:lining", ["operations"]=updates,
            ["duration"]=new JObject { ["type"]="permanent" } });
        coatings.Add("lining",set);
        var mods = plate.GetStatModifiers(coated);
        check(Near(mods.walkSpeed,-.05) && Near(mods.rangedWeaponsAcc,-.05) && Near(mods.rangedWeaponsSpeed,-.05)
            && Near(mods.healingeffectivness,-.05) && Near(mods.hungerrate,.15) && plate.GetMaxWarmth(coated)==0,
            "signed addition and multiplication on finished armor without warmth");
        armor.SetDurability(coated.Itemstack ?? throw new InvalidOperationException("Coated armor disappeared"),0);
        check(Near(plate.GetStatModifiers(coated).hungerrate,.2) && Near(plate.GetStatModifiers(coated).walkSpeed,-.2),
            "broken armor retains vanilla penalties");
        garment.Attributes = Vintagestory.API.Datastructures.JsonObject.FromJson("""
            {"clothescategory":"Head","warmth":4,"footStepSound":"example:rustle"}
            """);
        wearable.OnLoaded(api);
        clothing.Attributes.SetFloat("condition",.25f);
        clothes.Add("lining",set);
        clothes.Add("quiet",Sample("quiet-armor"));
        check(Near(wearable.GetMaxWarmth(worn),2.05) && Near(wearable.GetWarmth(worn),1.025) &&
            wearable.GetFootStepSounds(worn).Length==1,"clothing uses native condition once and keeps its sounds");
        operation["stat"]="maxDurability";
        operation["value"]=100;
        add["code"]="example:reinforce";
        store.Add("max",new(add));
        check(sword.GetMaxDurability(stack)==1100 && sword.Durability==1000, "stack-only maximum durability");
        store.Remove("max");
        foreach (var invalid in new JObject[] {
            new() { ["type"]="durability", ["fraction"]=0 },
            new() { ["type"]="durability", ["fraction"]=2 },
            new() { ["type"]="durability", ["fraction"]=.5, ["value"]=5 },
            new() { ["type"]="durability", ["value"]=3.2 }
        })
        {
            add["duration"] = invalid;
            try { catalog.Compile(new(add)); throw new Exception("accepted invalid wear"); }
            catch (ArgumentException) { check(true,"invalid wear rejected"); }
        }
        effects.Uninstall([host]);
        check(sword.GetAttackPower(stack)==5,"uninstall invalidates item contributions");
    }
}
