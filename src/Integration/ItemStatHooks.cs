using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace Aura;

internal sealed partial class GameHooks
{
    private static double Value(ItemStack? stack, string stat, double initial) =>
        For(stack) is {} hooks ? ItemModifiers.Value(stack!, stat, initial, hooks.clock(), hooks.Generation, hooks.runtime?.HostCatalog) : initial;

    private static void Attack(ItemStack __0, ref float __result) =>
        __result = (float)Value(__0, "attackPower", __result);
    private static void Knockback(ItemStack __0, ref float __result) =>
        __result = (float)Value(__0, "knockbackStrength", __result);
    private static void Range(IItemStack __0, ref float __result) =>
        __result = (float)Value(__0 as ItemStack, "attackRange", __result);
    private static void Mine(IItemStack __0, ref float __result) =>
        __result = (float)Value(__0 as ItemStack, "miningSpeed", __result);
    private static void Tier(ItemSlot __0, ref int __result) =>
        __result = (int)Math.Clamp(Math.Round(Value(__0?.Itemstack, "toolTier", __result)), int.MinValue, int.MaxValue);
    private static void Maximum(ItemStack __0, ref int __result)
    {
        if (__result > 1)
            __result = (int)Math.Clamp(Math.Round(Value(__0, "maxDurability", __result)), 2, int.MaxValue);
    }

    private static void ArmorSounds(IWearableStatsSupplier __instance, ItemSlot __0, ref AssetLocation[]? __result)
    {
        if (__result is not { Length: > 0 } || __0?.Itemstack is not {} stack || For(stack) is not {} hooks) return;
        if (ItemModifiers.ReadStack(stack, hooks.clock(), hooks.Generation, hooks.runtime?.HostCatalog).Silent() && __instance.IsArmorType(__0))
            __result = [];
    }

    private static void Warmth(IWearableStatsSupplier __instance, ItemSlot __0, ref float __result)
    {
        if (__0?.Itemstack is not {} stack || For(stack) is not {} hooks || __instance.IsArmorType(__0)) return;
        double value = ItemModifiers.Value(stack, "warmth", __result, hooks.clock(), hooks.Generation, hooks.runtime?.HostCatalog);
        if (value != __result) __result = (float)Math.Max(0, value);
    }

    private static void WearableStats(ItemSlot __0, ref StatModifiers? __result)
    {
        if (__0?.Itemstack is not {} stack || For(stack) is not {} hooks) return;
        var snapshot = ItemModifiers.ReadStack(stack, hooks.clock(), hooks.Generation, hooks.runtime?.HostCatalog);
        float walk = (float)snapshot.Value("walkSpeed", __result?.walkSpeed ?? 0);
        float speed = (float)snapshot.Value("rangedWeaponsSpeed", __result?.rangedWeaponsSpeed ?? 0);
        float accuracy = (float)snapshot.Value("rangedWeaponsAcc", __result?.rangedWeaponsAcc ?? 0);
        float healing = (float)snapshot.Value("healingeffectivness", __result?.healingeffectivness ?? 0);
        float hunger = (float)snapshot.Value("hungerrate", __result?.hungerrate ?? 0);
        if (walk == (__result?.walkSpeed ?? 0) && speed == (__result?.rangedWeaponsSpeed ?? 0) &&
            accuracy == (__result?.rangedWeaponsAcc ?? 0) && healing == (__result?.healingeffectivness ?? 0) &&
            hunger == (__result?.hungerrate ?? 0)) return;
        // Vanilla shares these objects across stacks. Only change scalar fields on a private copy.
        __result = __result == null ? new() : (StatModifiers)clone.Invoke(__result, null)!;
        __result.walkSpeed = walk;
        __result.rangedWeaponsSpeed = speed;
        __result.rangedWeaponsAcc = accuracy;
        __result.healingeffectivness = healing;
        __result.hungerrate = hunger;
    }
}
