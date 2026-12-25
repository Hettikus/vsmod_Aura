using Vintagestory.API.Common;

namespace Aura;

internal sealed partial class GameHooks
{
    private sealed record Wear(Effects Runtime, ItemStack Stack, double Before);

    private static void BeforeDamage(ItemSlot __2, ref int __3, out Wear? __state)
    {
        __state = null;
        if (__3 <= 0 || __2.Itemstack is not {} stack || For(stack)?.runtime is not {} runtime ||
            stack.Attributes.GetTreeAttribute(EffectStorage.Key) is not {} root ||
            root.GetLong("generation") != runtime.Generation) return;
        int before = stack.Collectible.GetRemainingDurability(stack);
        if (before <= 0) return;
        __state = new(runtime, stack, before);
        __3 = ItemModifiers.AdjustWear(root, __3, Value(stack, "durabilityLoss", 1));
    }

    private static void AfterDamage(ItemSlot __2, Wear? __state)
    {
        if (__state == null) return;
        var stack = __state.Stack;
        int after = ReferenceEquals(__2.Itemstack, stack) ? stack.Collectible.GetRemainingDurability(stack) : 0;
        Finish(__state, __2, Math.Max(0, after));
    }

    private static void BeforeCondition(ItemSlot __0, ref float __1, out Wear? __state)
    {
        __state = null;
        if (__1 >= 0 || __0.Itemstack is not {} stack || For(stack)?.runtime is not {} runtime ||
            stack.Collectible.GetMaxDurability(stack) > 1 || !stack.Attributes.HasAttribute("condition")) return;
        __state = new(runtime, stack, stack.Attributes.GetFloat("condition"));
        __1 *= (float)Value(stack, "durabilityLoss", 1);
    }

    private static void AfterCondition(ItemSlot __0, Wear? __state)
    {
        if (__state != null) Finish(__state, __0, __state.Stack.Attributes.GetFloat("condition"));
    }

    private static void Finish(Wear state, ItemSlot slot, double after)
    {
        bool expired = false;
        var view = new EffectStorage(state.Runtime, state.Stack.Attributes, new("item", state.Stack.Collectible.Code.ToString()),
            () => expired = true, _ => { }, null, state.Stack);
        view.RecordLoss(state.Before - after);
        // Vanilla already dirtied the slot during wear. Only a coating transition
        // needs another equipment refresh after the final loss becomes known.
        if (expired && ReferenceEquals(slot.Itemstack, state.Stack)) slot.MarkDirty();
    }
}
