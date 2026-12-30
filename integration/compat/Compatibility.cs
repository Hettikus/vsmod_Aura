using Atlas.XUnit;
using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
#if WITH_ARL
using AttributeRenderingLibrary;
#endif

[assembly: AtlasMods("aura.zip"
#if WITH_ARL
    , "attributerenderinglibrary.zip"
#endif
#if WITH_PML
    , "playermodellib.zip", "jsonpatcheslib.zip", "overhaullib.zip"
#endif
)]

namespace AuraIntegration;

[AtlasDataFiles("fixtures/stratum.json")]
[AtlasWorld(Seed=737373)]
public partial class Compatibility : AtlasScenarioBase
{
    private AuraSystem Aura => World.Api.ModLoader.GetModSystem<AuraSystem>()!;

    [AtlasScenario(TimeoutMs=120000)]
    public async Task HeldCommands()
    {
        var loader = World.Api.ModLoader;
        Assert.NotNull(Aura);
#if !WITH_ARL
        Assert.False(loader.IsModEnabled("attributerenderinglibrary"));
#endif
#if WITH_PML
        Assert.True(loader.IsModEnabled("playermodellib"));
        Assert.True(loader.IsModEnabled("jsonpatcheslib"));
        Assert.True(loader.IsModEnabled("overhaullib"));
#else
        Assert.False(loader.IsModEnabled("playermodellib"));
#endif
        var user = await World.JoinPlayer("Inspector");
        World.Api.Permissions.GrantPrivilege(user.Player.PlayerUID, "auraadmin");
        var slot = user.Player.InventoryManager.ActiveHotbarSlot!;
        slot.Itemstack = null;
        slot.MarkDirty();
        await World.Ticks(3);
        await user.Say("/aura held");
        await World.Until(() => user.Client.ChatLines().Any(line => line.Contains("active hotbar slot")), 90);

        // A short, nonempty definition lets us compare the full reply without chat truncation.
        var item = World.Api.World.Items.First(i => i?.Code?.Domain == "game"
            && i.Attributes?.Token is JObject { Count: > 0 } obj && obj.ToString().Length < 100);
        var definition = item!.Attributes!.Token!.DeepClone();
        var stack = new ItemStack(item);
        stack.Attributes.SetString("auraprobe", "marked");
#if WITH_ARL
        SetWood(stack, "oak");
#endif
        slot.Itemstack = stack;
        slot.MarkDirty();
        await World.Ticks(3);
        World.Api.Logger.Notification("[AuraCompat] Begin held JSON replies");
        await user.Say("/aura held attributes");
        await user.Say("/aura held collectible");
        await user.Say("/aura held");
        await World.Until(() => user.Client.ChatLines().Contains("No stored effects."), 90);
        World.Api.Logger.Notification("[AuraCompat] End held JSON replies");
        var json = user.Client.ChatLines().Where(line => line.StartsWith('{')).Select(JObject.Parse).ToArray();
        Assert.Contains(json, value => JToken.DeepEquals(value, JObject.Parse(stack.Attributes.ToJsonToken())));
        Assert.Contains(json, value => JToken.DeepEquals(value, definition));
        Assert.True(JToken.DeepEquals(definition, item.Attributes.Token));
    }

#if WITH_ARL
    private static void SetWood(ItemStack stack, string wood)
    {
        var variants = Variants.FromStack(stack);
        variants.Set("wood", wood);
        variants.ToStack(stack);
    }

    [AtlasScenario]
    public void VariantsAndItemModifiers()
    {
        // A direct DLL reference can resolve even when the game rejected the mod.
        Assert.True(World.Api.ModLoader.IsModEnabled("attributerenderinglibrary"), "ARL failed to load");
        var item = World.Api.World.GetItem(new AssetLocation("game:stick"));
        Assert.NotNull(item);
        var stack = new ItemStack(item);
        var baseline = item.GetAttackPower(stack);
        SetWood(stack, "oak");
        Aura.Storage(stack).Add("edge", EffectSpec.Parse("""
            {"code":"compat:edge","duration":{"type":"permanent"},
             "operations":[{"type":"aura:modifyItemStat","stat":"attackPower","operation":"add","value":2}]}
            """));
        Assert.Equal("oak", Variants.FromStack(stack).Get("wood"));
        Assert.Equal(baseline + 2, item.GetAttackPower(stack));
        var copy = stack.Clone();
        SetWood(copy, "pine");
        Assert.Equal(baseline + 2, item.GetAttackPower(copy));
        Assert.True(Aura.Storage(copy).Remove("edge"));
        Assert.Equal("pine", Variants.FromStack(copy).Get("wood"));
        Assert.Equal(baseline, item.GetAttackPower(copy));
        Assert.Equal("oak", Variants.FromStack(stack).Get("wood"));
        Assert.Equal(baseline + 2, item.GetAttackPower(stack));
        Assert.Equal(baseline, item.GetAttackPower(new ItemStack(item)));
    }
#endif
}
