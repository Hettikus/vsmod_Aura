using Aura;
using HarmonyLib;
using Vintagestory.API.Config;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

internal static class HotItemTests
{
    // Headless fixture has no language assets for the vanilla heat warning.
    private sealed class LanguageStub : IDisposable
    {
        private readonly Harmony patch = new("aura.tests.heatlang");
        internal LanguageStub() => patch.Patch(AccessTools.Method(typeof(Lang), nameof(Lang.Get)),
            prefix: new HarmonyMethod(typeof(LanguageStub), nameof(Raw)));
        private static bool Raw(string __0, ref string __result) { __result = __0; return false; }
        public void Dispose() => patch.UnpatchAll(patch.Id);
    }

    private sealed class Smith : EntityPlayer
    {
        public override ItemSlot LeftHandItemSlot => null!;
        public int Burns;
        public override bool ReceiveDamage(DamageSource source, float amount)
        {
            if (source.Type == EnumDamageType.Fire && amount == .25f) Burns++;
            return true;
        }
    }

    private sealed class Ingot : Item
    {
        public override float GetTemperature(IWorldAccessor world, ItemStack? stack) => 800;
    }

    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => 0, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        using var hooks = new GameHooks(effects, () => 0);
        var api = SurvivalTests.Stub.Create<ICoreServerAPI>(m => m == "get_Side" ? EnumAppSide.Server : null);
        var data = SurvivalTests.Stub.Create<IWorldPlayerData>(m => m == "get_CurrentGameMode" ? EnumGameMode.Survival : null);
        int drops = 0;
        var bag = SurvivalTests.Stub.Create<IPlayerInventoryManager>(m => m == "DropItem" ? ++drops > 0 : null);
        var smith = new Smith();
        // The 1.22 IPlayer interface has an internal abstract member that DispatchProxy cannot implement.
        IPlayer? player = null;
        try
        {
            player = SurvivalTests.Stub.Create<IServerPlayer>(m => m switch
            {
                "get_Entity" => smith, "get_WorldData" => data, "get_InventoryManager" => bag, _ => null
            });
        }
        catch (TypeLoadException ex) when (ex.Message.Contains("IsInInteractionRangeOf")) { }
        check(HarmonyLib.Harmony.GetPatchInfo(typeof(InventoryBase).GetMethod(nameof(InventoryBase.DropSlotIfHot))!)!
            .Owners.Contains("aura.hotitems"), "hot item prefix installed");
        Console.WriteLine(player == null ? "Hot items: permission cache fixture" : "Hot items: vanilla DropSlotIfHot fixture");
        using var language = new LanguageStub();
        var hotbar = new InventoryGeneric(1,"hotbar","1",null) { Api = api };
        var grid = new InventoryGeneric(1,"craftinggrid","1",null) { Api = api };
        var ingot = new Ingot { Code = new("example:ingot") };
        bool Kept(InventoryBase inv)
        {
            if (player == null) return effects.Modifiers.AllowsHotItem(smith,inv.ClassName == "craftinggrid");
            var slot = new DummySlot(new ItemStack(ingot),inv);
            int before = drops;
            inv.DropSlotIfHot(slot,player);
            if (smith.Burns != drops) throw new Exception("burn and drop disagree");
            return before == drops;
        }
        JObject Permission(string name) => JObject.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory,"specs","heat-resist-"+name+".json")));
        var json=Permission("hold");
        var hold=catalog.Compile(new(json));
        var craft=catalog.Compile(new(Permission("craft")));
        check(!effects.Apply(new TestHost(),hold,"hold",1,true) && !effects.Apply(new TestHost(),craft,"craft",1,true),
            "both hot item permissions require players");
        check(!Kept(hotbar) && !Kept(grid),"no bypass by default");
        check(effects.Apply(smith,hold,"hold",1,true) && Kept(hotbar) && !Kept(grid),"holding alone preserves crafting restriction");
        check(effects.Apply(smith,craft,"craft",1,true) && Kept(hotbar) && Kept(grid),"independent permission sources combine");
        effects.Enable(smith,"hold",false);
        check(!Kept(hotbar) && Kept(grid),"crafting alone preserves holding restriction");
        effects.Enable(smith,"hold",true);
        effects.Remove(smith,"craft");
        check(Kept(hotbar) && !Kept(grid),"removing one permission leaves the other");
        effects.Detach(smith);
        check(!Kept(hotbar),"detach clears hot item permissions");
        ((JArray)json["operations"]!).Add(Permission("craft")["operations"]![0]!);
        check(effects.Apply(smith,catalog.Compile(new(json)),"both",1,true) && Kept(hotbar) && Kept(grid),"both permissions in one effect");
        effects.Uninstall([smith]);
        check(!Kept(hotbar) && !Kept(grid),"uninstall restores both vanilla checks");
        foreach(var operation in new[]{"aura:heatResistHold","aura:heatResistCraft"})
        {
            var pulse=JObject.Parse("{code:'test:hot',duration:{type:'permanent'},trigger:{type:'interval',unit:'seconds',value:1}}");
            pulse["operations"]=new JArray(new JObject { ["type"]=operation });
            try { catalog.Compile(new(pulse)); throw new Exception("accepted periodic hot item permission"); }
            catch (ArgumentException) { check(true,"hot item permission rejects pulses"); }
        }
    }
}
