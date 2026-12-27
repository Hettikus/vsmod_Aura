global using Atlas.Api;
global using Atlas.XUnit;
global using Aura;
global using Vintagestory.API.Common;
global using Vintagestory.API.Common.Entities;
global using Vintagestory.API.Config;
global using Vintagestory.API.MathTools;
global using Vintagestory.API.Server;
using Newtonsoft.Json.Linq;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: CollectionBehavior(DisableTestParallelization = true)]
[assembly: AtlasMods("aura.zip","auratestprovider.zip","fixtures/aurafixture")]

namespace AuraIntegration;

public sealed class LifecycleOrder : ITestCaseOrderer
{
    public IEnumerable<T> OrderTestCases<T>(IEnumerable<T> cases) where T:ITestCase =>
        cases.OrderBy(c=>c.TestMethod.Method.Name,StringComparer.Ordinal);
}

// One disposable world. xUnit creates a new class instance per scenario.
// Keep connection handles only for the lifetime of their server.
[AtlasDataFiles("fixtures/stratum.json")]
[AtlasWorld(Seed=737373)]
[TestCaseOrderer("AuraIntegration.LifecycleOrder","Aura.Integration")]
public partial class Scenarios : AtlasScenarioBase
{
    private static ITestPlayer a=null!, b=null!;
    private const string Source="integration:case";
    private AuraSystem Aura => World.Api.ModLoader.GetModSystem<AuraSystem>()!;
    private static readonly Lazy<JObject> Presets=new(()=>
    {
        var provider=AppDomain.CurrentDomain.GetAssemblies().Single(x=>x.GetName().Name=="AuraTestProvider");
        using var r=new StreamReader(provider.GetManifestResourceStream("presets.json")!);
        return JObject.Parse(r.ReadToEnd());
    });
    private static EffectSpec Preset(string key)=>new((JObject)Presets.Value[key]!);
    private EffectStatus Apply(Entity host,string key,string source=Source)
    {
        var result=Aura.ApplyDirect(host,Preset(key),source,details:true);
        Assert.True(result.Success && !result.Suppressed,$"{key}: {result.Failure}");
        return Assert.Single(Aura.GetActiveEffects(host),e=>e.Id==result.InstanceId);
    }
    private static float Speed(Entity host)=>host.Stats.GetBlended("walkspeed");
    private static void Close(double expected,double actual)=>Assert.InRange(actual,expected-.0001,expected+.0001);
    private ItemStack Item(string code,int quantity=1)=>new(World.Api.World.GetItem(new AssetLocation("game",code))
        ??throw new InvalidOperationException(code),quantity);
    private static ItemSlot Gear(ITestPlayer player,EnumCharacterDressType type)=>
        player.Player.InventoryManager.GetOwnInventory(GlobalConstants.characterInvClassName)![(int)type]!;
    private static ItemSlot Bar(ITestPlayer player,int index)=>
        player.Player.InventoryManager.GetOwnInventory(GlobalConstants.hotBarInvClassName)![index]!;
    private static void Put(ItemSlot slot,ItemStack? stack)
    {
        slot.Itemstack=stack;
        slot.MarkDirty();
    }
    private ItemStack Coated(string code,string key)
    {
        var stack=Item(code);
        Aura.Storage(stack).Add("coat",Preset(key));
        return stack;
    }
    private async Task Leave(ITestPlayer player)
    {
        var uid=player.Player.PlayerUID;
        player.Player.Disconnect("Integration test");
        await World.Until(()=>!player.IsConnected && !World.Api.World.AllOnlinePlayers.Any(p=>p.PlayerUID==uid),300);
        await World.Ticks(3);
    }

    [AtlasScenario(TimeoutMs=120000)]
    public async Task A_BootAndProviderAutomatic()
    {
        Assert.NotNull(Aura);
        a=await World.JoinPlayer("Hunter");
        b=await World.JoinPlayer("Observer");
        World.Api.Permissions.GrantPrivilege(a.Player.PlayerUID,"auraadmin");
        await a.Say("/auratest start automatic");
        await World.Until(()=>a.Client.ChatLines().Any(line=>line.Contains("11 Passed") || line.Contains("Failed")),450);
        Assert.Contains(a.Client.ChatLines(),line=>line.Contains("11 Passed"));
        Assert.DoesNotContain(a.Client.ChatLines(),line=>line.Contains("Failed"));
        await a.Say("/auratest status");
        Assert.Contains(a.Client.ChatLines(),line=>line.Contains("Idle. 11 Passed"));
    }

    [AtlasScenario]
    public async Task B_EquipmentAndTransfer()
    {
        var feet=Gear(a,EnumCharacterDressType.Foot);
        var other=Gear(b,EnumCharacterDressType.Foot);
        var inv=a.Player.InventoryManager;
        var off=inv.OffhandHotbarSlot!;
        var active=inv.ActiveHotbarSlot!;
        var hand=Bar(a,inv.ActiveHotbarSlotNumber==2?3:2);
        var previous=(feet.Itemstack,other.Itemstack,hand.Itemstack,off.Itemstack,active.Itemstack);
        float start=Speed(a.Entity), second=Speed(b.Entity);
        try
        {
            Put(active,null);
            Put(feet,Coated("clothes-foot-commoner-boots","boots"));
            Put(other,null);
            await World.Ticks(6);
            Close(start+.2,Speed(a.Entity));
            feet.MarkDirty();
            await World.Ticks(4);
            Assert.Equal(1,Aura.GetStackCount(a.Entity,"auratestprovider:boots-bonus"));
            Assert.Equal(1,feet.TryPutInto(World.Api.World,other));
            await World.Ticks(6);
            Close(start,Speed(a.Entity));
            Close(second+.2,Speed(b.Entity));
            Put(hand,Coated("blade-falx-iron","weapon"));
            await World.Ticks(4);
            Close(start,Speed(a.Entity));
            Assert.True(active.TryFlipWith(hand));
            await World.Ticks(8);
            Close(start+.1,Speed(a.Entity));
            Put(off,Coated("stick","shield"));
            await World.Ticks(5);
            Close(start+.2,Speed(a.Entity));
            Assert.True(hand.TryFlipWith(active));
            await World.Ticks(8);
            Close(start+.1,Speed(a.Entity));
        }
        finally
        {
            Put(feet,previous.Item1); Put(other,previous.Item2); Put(hand,previous.Item3); Put(off,previous.Item4);
            Put(active,previous.Item5);
            await World.Ticks(6);
        }
        Close(start,Speed(a.Entity));
        Close(second,Speed(b.Entity));
    }
}
