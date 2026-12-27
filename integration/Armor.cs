#if COMBINED_WEARABLES
using Vintagestory.GameContent;
#endif

namespace AuraIntegration;

public partial class Scenarios
{
    private ItemStack FinishedArmor(string part)
    {
#if COMBINED_WEARABLES
        // One occupied location per piece gives vanilla a real target whichever
        // piece it picks. A single location needs no relative hit weights.
        var location=part switch
        {
            "head"=>"helmettop", "body"=>"backupper", "legs"=>"pelvisleft",
            _=>throw new ArgumentOutOfRangeException(nameof(part))
        };
        var carrier=Item($"combinedwearable-{part}");
        var chain=Item("metalchain-iron");
        Assert.Equal(ApplicationFailure.HostExcluded,Aura.Storage(chain).TryAdd("coat",Preset("armor")).Failure);
        var wearable=carrier.Collectible.GetCollectibleInterface<ICombinedWearable>();
        Assert.NotNull(wearable);
        wearable.StoreBits(carrier,[
            new WearableBitEntry{Stack=Item("armorpart-gamboised-plain"),SlotCode=location,LayerCode="inner",LayerIndex=0,HitChance=1},
            new WearableBitEntry{Stack=chain,SlotCode=location,LayerCode="middle",LayerIndex=1,HitChance=1}
        ]);
        Aura.Storage(carrier).Add("coat",Preset("armor"));
        return carrier;
#else
        return Coated($"armor-{part}-chain-iron","armor");
#endif
    }
}
