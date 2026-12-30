namespace AuraIntegration;

public partial class Scenarios
{
    [AtlasScenario]
    public async Task C_ArrowBreakage()
    {
        var inv = a.Player.InventoryManager;
        var bow = inv.ActiveHotbarSlot!;
        var ammo = Bar(a, inv.ActiveHotbarSlotNumber == 2 ? 3 : 2);
        var original = (bow.Itemstack, ammo.Itemstack);
        var arrows = Item("arrow-flint", 3);
        var host = a.Entity;
        var shooter = EffectSpec.Parse("""
            {"code":"integration:archery","duration":{"type":"permanent"},
             "operations":[{"type":"aura:modifyStat","stat":"arrowBreakageReduction","value":0.1}]}
            """);
        var reinforced = EffectSpec.Parse("""
            {"code":"integration:reinforced","duration":{"type":"permanent"},
             "operations":[{"type":"aura:modifyItemStat","stat":"arrowBreakageReduction","value":0.05}]}
            """);
        var launched = new List<Entity>();
        void Observe(Entity entity)
        {
            if (entity is IProjectile p && p.FiredBy == host && p.ProjectileStack?.Collectible.Code.Path == "arrow-flint")
                launched.Add(entity);
        }
        async Task Shoot(float expected)
        {
            int before = launched.Count;
            bow.Itemstack!.Collectible.OnHeldInteractStop(1f, bow, host, null!, null!);
            await World.Until(() => launched.Count > before, 30);
            var shot = launched[before];
            Close(expected, ((IProjectile)shot).DropOnImpactChance);
            if (shot.Alive) shot.Die(EnumDespawnReason.Removed);
        }
        World.Api.Event.OnEntitySpawn += Observe;
        try
        {
            Put(bow, Item("bow-simple"));
            Put(ammo, arrows);
            await Shoot(.75f);
            Aura.Storage(ammo).Add("fletching", reinforced);
            Assert.True(Aura.ApplyDirect(host, shooter, Source).Success);
            await Shoot(.90f);
            Assert.Equal(1, ammo.StackSize);
            Aura.RemoveBySource(host, Source);
            await Shoot(.80f);
            Assert.True(ammo.Empty);
        }
        finally
        {
            World.Api.Event.OnEntitySpawn -= Observe;
            foreach (var shot in launched) if (shot.Alive) shot.Die(EnumDespawnReason.Removed);
            Aura.RemoveBySource(host, Source);
            Put(bow, original.Item1);
            Put(ammo, original.Item2);
        }
    }

    [AtlasScenario]
    public async Task D_Areas()
    {
        var site=World.Spawn.AddCopy(0,1,0);
        var outside=site.AddCopy(8,0,0);
        var inside=site.AddCopy(1,0,0);
        var high=site.AddCopy(1,6,0);
        var column=site.AddCopy(0,0,1);
        World.SetBlock("game:rock-granite",high.AddCopy(0,-1,0));
        await a.TeleportTo(outside);
        await b.TeleportTo(inside);
        var bird=World.SpawnEntity("game:chicken-rooster",site.AddCopy(-1,0,0));
        const string cube="auratestprovider:beacon-cuboid", tall="auratestprovider:beacon-column";
        bool Has(Entity e,string code)=>Aura.HasEffect(e,code);
        try
        {
            World.SetBlock(cube,site);
            await World.Until(()=>Has(b.Entity,cube) && Has(bird,cube),240);
            Assert.False(Has(a.Entity,cube));
            await a.TeleportTo(inside);
            await World.Until(()=>Has(a.Entity,cube),180);
            World.SetBlock(tall,column);
            await World.Until(()=>Has(a.Entity,tall) && Has(b.Entity,tall),180);
            await a.TeleportTo(high);
            await World.Until(()=>!Has(a.Entity,cube),180);
            Assert.True(Has(a.Entity,tall));
            Assert.True(Has(b.Entity,cube));
            await a.TeleportTo(outside);
            await World.Until(()=>!Has(a.Entity,tall),180);
            World.SetBlock("game:air",site);
            await World.Until(()=>!Has(b.Entity,cube) && !Has(bird,cube),180);
            Assert.True(Has(b.Entity,tall));
            World.SetBlock("game:air",column);
            await World.Until(()=>!Has(b.Entity,tall),180);
        }
        finally
        {
            World.SetBlock("game:air",column);
            World.SetBlock("game:air",site);
            World.SetBlock("game:air",high.AddCopy(0,-1,0));
            bird.Die(EnumDespawnReason.Removed);
        }
    }

    [AtlasScenario]
    public async Task D_FilteredAreaAndKillCredit()
    {
        var site=World.Spawn.AddCopy(0,1,0);
        const string reward="integration:monster-kill";
        var rule=EffectSpec.Parse("""
            {"code":"integration:monster-kill","duration":{"type":"permanent"},"charges":3,
             "trigger":{"type":"onKill","spawnGroups":["hostile"],"excludedTags":["animal"],
                        "conditions":[{"source":"watchedAttribute","key":"atlasMarked","equals":true}],
                        "cooldown":{"value":15,"unit":"seconds"}},
             "operations":[{"type":"aura:modifyHealth","value":2}]}
            """);
        var bird=World.SpawnEntity("game:chicken-rooster",site.AddCopy(-1,0,0));
        var wolf=World.SpawnEntity("game:wolf-eurasian-adult-male",site.AddCopy(1,0,0));
        var drifter=World.SpawnEntity("game:drifter-normal",site.AddCopy(0,0,1));
        var unmarked=World.SpawnEntity("game:drifter-normal",site.AddCopy(0,0,-1));
        foreach (var marked in new[]{bird,wolf,drifter}) marked.WatchedAttributes.SetBool("atlasMarked",true);
        EffectStatus Status()=>Assert.Single(Aura.GetActiveEffects(a.Entity),e=>e.Code==reward);
        bool Slowed(Entity e)=>Aura.HasEffect(e,"aurafixture:slowed");
        var source=new DamageSource {Source=EnumDamageSource.Player,SourceEntity=a.Entity,Type=EnumDamageType.BluntAttack};
        try
        {
            World.SetBlock("aurafixture:ward",site);
            await World.Until(()=>Slowed(drifter),180);
            Assert.False(Slowed(bird));
            Assert.False(Slowed(wolf));
            Assert.False(Slowed(unmarked));
            drifter.WatchedAttributes.SetBool("atlasMarked",false);
            await World.Until(()=>!Slowed(drifter),180);
            drifter.WatchedAttributes.SetBool("atlasMarked",true);
            await World.Until(()=>Slowed(drifter),180);
            Assert.True(Aura.ApplyDirect(a.Entity,rule,Source).Success);
            bird.Die(EnumDespawnReason.Death,source);
            wolf.Die(EnumDespawnReason.Death,source);
            unmarked.Die(EnumDespawnReason.Death,source);
            Assert.Equal(3,Status().RemainingCharges);
            drifter.Die(EnumDespawnReason.Death,source);
            Assert.Equal(2,Status().RemainingCharges);
            Assert.False(Slowed(drifter));
        }
        finally
        {
            Aura.RemoveBySource(a.Entity,Source);
            World.SetBlock("game:air",site);
            foreach (var e in new[]{bird,wolf,drifter,unmarked})
                if (e.Alive) e.Die(EnumDespawnReason.Removed);
        }
    }

    [AtlasScenario]
    public async Task E_Room()
    {
        var center=World.Spawn.AddCopy(-8,0,0);
        const string room="auratestprovider:beacon-room";
        var walls=new List<BlockPos>();
        for (int x=-2;x<=2;x++)
        for (int z=-2;z<=2;z++)
        for (int y=0;y<=4;y++)
            if (Math.Abs(x)==2 || Math.Abs(z)==2 || y==0 || y==4)
                walls.Add(center.AddCopy(x,y,z));
        try
        {
            foreach (var wall in walls) World.SetBlock("game:rock-granite",wall);
            World.SetBlock(room,center);
            await a.TeleportTo(center.AddCopy(1,1,0));
            await b.TeleportTo(center.AddCopy(3,1,0));
            await World.Until(()=>Aura.HasEffect(a.Entity,room),300);
            Assert.False(Aura.HasEffect(b.Entity,room));
            await a.TeleportTo(center.AddCopy(3,1,0));
            await World.Until(()=>!Aura.HasEffect(a.Entity,room),180);
            await b.TeleportTo(center.AddCopy(-1,1,0));
            await World.Until(()=>Aura.HasEffect(b.Entity,room),180);
            World.SetBlock("game:rock-granite",center);
            await World.Until(()=>!Aura.HasEffect(b.Entity,room),180);
        }
        finally
        {
            await b.TeleportTo(World.Spawn.AddCopy(2,1,0));
            foreach (var wall in walls) World.SetBlock(wall.Y==center.Y?"game:rock-granite":"game:air",wall);
        }
    }

    [AtlasScenario]
    public async Task F_Combat()
    {
        var host=a.Entity;
        var mode=a.Player.WorldData.CurrentGameMode;
        a.Player.WorldData.CurrentGameMode=EnumGameMode.Survival;
        float Hp()=>host.WatchedAttributes.GetTreeAttribute("health")!.GetFloat("currenthealth");
        float Hit(EnumDamageType type,float amount,Entity? arrow=null,int tier=0)
        {
            float before=Hp();
            host.ReceiveDamage(new DamageSource {Source=arrow==null?EnumDamageSource.Internal:EnumDamageSource.Entity,
                Type=type,SourceEntity=arrow,DamageTier=tier,IgnoreInvFrames=true,KnockbackStrength=0},amount);
            return before-Hp();
        }
        try
        {
            await World.Ticks(4);
            Assert.True(host.Alive && Hp()>7);
            Apply(host,"damage-immunity","integration:immune");
            Close(0,Hit(EnumDamageType.Poison,1));
            Aura.RemoveBySource(host,"integration:immune");
            Close(1,Hit(EnumDamageType.Poison,1));
            Apply(host,"damage-resistance","integration:resist");
            Close(1,Hit(EnumDamageType.Heat,4));
            Apply(host,"damage-reduction","integration:flat");
            Close(1,Hit(EnumDamageType.BluntAttack,3));
            var arrow=World.Api.ClassRegistry.CreateEntity(World.Api.World.GetEntityType(new AssetLocation("game:arrow-flint"))!);
            arrow.Pos.SetFrom(host.Pos);
            arrow.World=World.Api.World;
            arrow.Api=World.Api;
            ((IProjectile)arrow).ProjectileStack=Item("arrow-flint");
            var catchId=Apply(host,"arrow-catch").Id;
            EffectStatus Catch()=>Aura.GetEffect(host,catchId)!;
            Close(0,Hit(EnumDamageType.PiercingAttack,1,arrow));
            Assert.Equal(5,Catch().RemainingCharges);
            Close(0,Hit(EnumDamageType.PiercingAttack,3,arrow));
            Assert.Equal(4,Catch().RemainingCharges);
            Assert.True(Catch().CooldownRemainingMs>0);
            Close(1,Hit(EnumDamageType.PiercingAttack,3,arrow));
            Assert.Equal(4,Catch().RemainingCharges);
            Aura.RemoveBySource(host,Source);
            Aura.RemoveBySource(host,"integration:flat");
            await ArmorHit(host,tier=>Hit(EnumDamageType.PiercingAttack,6,arrow,tier));
            using var example=new StreamReader(typeof(Scenarios).Assembly.GetManifestResourceStream("last-chance.json")!);
            var protection=Aura.ApplyDirect(host,EffectSpec.Parse(example.ReadToEnd()),Source);
            Assert.True(protection.Success && protection.Suppressed);
            Hit(EnumDamageType.Poison,Hp()+10);
            Assert.True(host.Alive);
            Close(1,Hp());
            Assert.Null(Aura.GetEffect(host,protection.InstanceId!));
            using var charm=new StreamReader(typeof(Scenarios).Assembly.GetManifestResourceStream("last-chance-charm.json")!);
            var slot=Bar(a,7);
            var original=slot.Itemstack;
            try
            {
                var stack=Item("stick",2);
                Aura.Storage(stack).Add("charm",EffectSpec.Parse(charm.ReadToEnd()));
                Put(slot,stack);
                Hit(EnumDamageType.Poison,Hp()+10);
                Assert.True(host.Alive);
                Close(1,Hp());
                Assert.Same(stack,slot.Itemstack);
                Assert.Equal(1,stack.StackSize);
                Hit(EnumDamageType.Poison,Hp()+10);
                Assert.True(host.Alive);
                Close(1,Hp());
                Assert.True(slot.Empty);
            }
            finally { Put(slot,original); }
        }
        finally
        {
            a.Player.WorldData.CurrentGameMode=mode;
            foreach (string key in new[]{Source,"integration:immune","integration:resist","integration:flat"})
                Aura.RemoveBySource(host,key);
        }
    }

    private async Task ArmorHit(EntityPlayer host,System.Func<int,float> strike)
    {
        // Vanilla chooses the slot. Coat all three pieces and check that only
        // the one which actually took wear paid for the deflection.
        var slots=new[]{EnumCharacterDressType.ArmorHead,EnumCharacterDressType.ArmorBody,EnumCharacterDressType.ArmorLegs}
            .Select(t=>Gear(a,t)).ToArray();
        var original=slots.Select(slot=>slot.Itemstack).ToArray();
        int Durability(ItemSlot slot)=>slot.Itemstack!.Collectible.GetRemainingDurability(slot.Itemstack);
        EffectStatus[] Deflectors()=>Aura.GetActiveEffects(host).Where(e=>e.Code=="auratestprovider:armor-deflection").ToArray();
        try
        {
            foreach (var (slot,part) in slots.Zip(new[]{"head","body","legs"}))
                Put(slot,FinishedArmor(part));
            await World.Ticks(6);
            Assert.Equal(3,Deflectors().Length);
#if COMBINED_WEARABLES
            // The pre.5 damage table gives a tier-zero attack no penetration.
            // Armor can take wear while a fully absorbed hit preserves every charge.
            var fresh=slots.Select(Durability).Sum();
            Close(0,strike(0));
            await World.Ticks(3);
            Assert.True(slots.Sum(Durability)<fresh);
            Assert.All(Deflectors(),e=>Assert.Equal(3,e.RemainingCharges));
#endif
            var baseline=slots.Select(Durability).ToArray();
            Close(0,strike(1));
            await World.Ticks(3);
            int hit=Assert.Single(Enumerable.Range(0,3),i=>Durability(slots[i])<baseline[i]);
            var changed=Assert.Single(Deflectors(),e=>e.RemainingCharges==2);
            Assert.Equal(slots[hit].Itemstack!.Collectible.Code.ToString(),changed.Origin!.HostCode);
            Assert.Equal(2,Deflectors().Count(e=>e.RemainingCharges==3));
        }
        finally
        {
            for(int i=0;i<slots.Length;i++) Put(slots[i],original[i]);
            await World.Ticks(4);
        }
    }

    [AtlasScenario]
    public async Task G_OfflineAndDeath()
    {
        var host=a.Entity;
        var timed=Apply(host,"timer");
        var kept=Apply(host,"persistent","integration:keep");
        await World.Ticks(3);
        var before=Aura.GetEffect(host,timed.Id)!.RemainingMs!.Value;
        await Leave(a);
        long now=Aura.NowMs;
        await World.Until(()=>Aura.NowMs>=now+5000,450);
        Assert.True(b.IsConnected);
        a=await World.JoinPlayer("Hunter");
        await World.Ticks(3);
        host=a.Entity;
        var after=Aura.GetEffect(host,timed.Id)!.RemainingMs!.Value;
        Assert.InRange(before-after,0,2500);
        await World.Until(()=>Aura.GetEffect(host,timed.Id)?.RemainingMs<after,150);
        host.Die(EnumDespawnReason.Death,new DamageSource{Source=EnumDamageSource.Internal,Type=EnumDamageType.Poison});
        await World.Ticks(4);
        Assert.False(host.Alive);
        Assert.Null(Aura.GetEffect(host,timed.Id));
        host.Revive();
        await World.Ticks(6);
        Assert.True(host.Alive);
        Assert.Contains(Aura.GetActiveEffects(host),e=>e.Id==kept.Id);
        Aura.RemoveBySource(host,"integration:keep");
    }
}
