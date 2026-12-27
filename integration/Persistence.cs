namespace AuraIntegration;

public partial class Scenarios
{
    private static BlockPos chest=null!, station=null!;
    private static long deadline, coatingDeadline;
    private static string savedId="";
    private static WeakReference<ICoreServerAPI>? previous;
    private ItemSlot StoredSlot=>Chest[0]!;
    private ItemSlot Weapon=>Chest[1]!;
    private IInventory Chest=>Assert.IsAssignableFrom<IBlockEntityContainer>(
        World.Api.World.BlockAccessor.GetBlockEntity(chest)).Inventory;
    private EffectStorage Station=>Aura.Storage(World.Api.World.BlockAccessor.GetBlockEntity(station)!);

    [AtlasScenario]
    public async Task H_SplitMergeAndSave()
    {
        chest=World.Spawn.AddCopy(5,1,1);
        station=chest.AddCopy(1,0,0);
        World.SetBlock("game:chest-east",chest);
        World.SetBlock("aurafixture:station",station);
        await World.Ticks(4);
        var first=Bar(b,4);
        var second=Bar(b,5);
        var original=(first.Itemstack,second.Itemstack);
        try
        {
            Put(first,Item("stick",4));
            Put(second,null);
            Aura.Storage(first).Add("dose",Preset("brew"),charges:3,lifetime:600000);
            deadline=Aura.Storage(first).Get("dose")!.ExpiresAtMs!.Value;
            Assert.Equal(2,first.TryPutInto(World.Api.World,second,2));
            foreach (var slot in new[]{first,second})
            {
                Assert.Equal(2,slot.StackSize);
                Assert.Equal(3,Aura.Storage(slot).Get("dose")!.Charges);
            }
            Assert.Equal(2,second.TryPutInto(World.Api.World,first,2));
            Put(second,Item("stick"));
            Aura.Storage(second).Set(Aura.Storage(first).Get("dose")! with {Charges=2});
            Assert.Equal(0,second.TryPutInto(World.Api.World,first));
            Assert.Equal(4,first.TryPutInto(World.Api.World,StoredSlot,4));
            Assert.Equal(4,StoredSlot.StackSize);
        }
        finally { Put(first,original.Item1); Put(second,original.Item2); }

        Put(Weapon,Item("blade-falx-iron"));
        Aura.Storage(Weapon).Add("coat",Preset("weapon"),lifetime:600000);
        coatingDeadline=Aura.Storage(Weapon).Get("coat")!.ExpiresAtMs!.Value;
        Station.Add("dose",Preset("brew"),charges:3);
        Station.Add("light",EffectSpec.Parse("""
            {"code":"integration:lamp","target":"block","duration":{"type":"permanent"},
             "operations":[{"type":"aura:emitLight","lightHSV":[3,4,9]}]}
            """));
        Assert.Equal(2,Station.List().Length);
        savedId=Apply(b.Entity,"timer").Id;
        await Leave(a);
        await Leave(b);
        await World.SaveNow();
        a=b=null!;
        previous=new(World.Api);
    }

    [AtlasScenario(RestartWorld=true,TimeoutMs=120000)]
    public async Task I_RestoreThenUninstall()
    {
        Assert.NotNull(previous);
        if (previous.TryGetTarget(out var old)) Assert.NotSame(old,World.Api);
        b=await World.JoinPlayer("Observer");
        await World.Ticks(5);
        Assert.Contains(Aura.GetActiveEffects(b.Entity),e=>e.Id==savedId && e.RemainingMs>0);
        Assert.Equal(4,StoredSlot.StackSize);
        var dose=Aura.Storage(StoredSlot).Get("dose");
        Assert.NotNull(dose);
        Assert.Equal(3,dose.Charges);
        Assert.Equal(deadline,dose.ExpiresAtMs);
        Assert.True(deadline>Aura.NowMs);
        Assert.Equal(coatingDeadline,Aura.Storage(Weapon).Get("coat")!.ExpiresAtMs);
        var hand=b.Player.InventoryManager.ActiveHotbarSlot!;
        var held=hand.Itemstack;
        var start=Speed(b.Entity);
        try
        {
            Put(hand,null);
            Assert.Equal(1,Weapon.TryPutInto(World.Api.World,hand));
            await World.Ticks(5);
            Close(start+.1,Speed(b.Entity));
            Assert.Equal(1,hand.TryPutInto(World.Api.World,Weapon));
            await World.Ticks(5);
            Close(start,Speed(b.Entity));
        }
        finally { Put(hand,held); }
        Assert.Equal(3,Station.Get("dose")!.Charges);
        Assert.True(Station.Get("light")!.Enabled);
        await Leave(b);

        a=await World.JoinPlayer("Hunter");
        var boots=Gear(a,EnumCharacterDressType.Foot);
        var baseline=Speed(a.Entity);
        Put(boots,Coated("clothes-foot-commoner-boots","boots"));
        Apply(a.Entity,"timer");
        await World.Ticks(6);
        Close(baseline+.3,Speed(a.Entity));
        var result=await World.ExecuteCommand("/aura uninstall confirm");
        Assert.True(result.Ok,result.Message);
        await World.Ticks(5);
        Assert.Empty(Aura.GetRetainedEffects(a.Entity));
        Close(baseline,Speed(a.Entity));
        Assert.Empty(Aura.Storage(boots).List());
        Assert.Empty(Station.List());
        Assert.False(Aura.ApplyDirect(a.Entity,Preset("timer"),Source).Success);
        // Keep the chest untouched until the next boot to test lazy invalidation.
        await Leave(a);
        await World.SaveNow();
        a=b=null!;
        previous=new(World.Api);
    }

    [AtlasScenario(RestartWorld=true,TimeoutMs=120000)]
    public async Task J_DisabledWorldAndResume()
    {
        Assert.NotNull(previous);
        if (previous.TryGetTarget(out var old)) Assert.NotSame(old,World.Api);
        previous=null;
        b=await World.JoinPlayer("Observer");
        Assert.Empty(Aura.GetRetainedEffects(b.Entity));
        Assert.False(Aura.ApplyDirect(b.Entity,Preset("timer"),Source).Success);
        var result=await World.ExecuteCommand("/aura resume");
        Assert.True(result.Ok,result.Message);
        Assert.Equal(4,StoredSlot.StackSize);
        Assert.Empty(Aura.Storage(StoredSlot).List());
        Assert.False(Weapon.Empty);
        Assert.Empty(Aura.Storage(Weapon).List());
        Assert.Empty(Station.List());
        Assert.Empty(Aura.GetRetainedEffects(b.Entity));
        var effect=Apply(b.Entity,"timer");
        Assert.NotEqual(savedId,effect.Id);
        Assert.Equal(1,Aura.RemoveBySource(b.Entity,Source));
    }
}
