using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace Aura;

public sealed partial class AuraSystem
{
    private ItemHooks? itemHooks;
    private readonly Dictionary<EntityPlayer, GearTimers> equipment = new();

    private void TrackGear(EntityPlayer player)
    {
        if (equipment.ContainsKey(player) ||
            player.Player?.InventoryManager?.GetOwnInventory(GlobalConstants.characterInvClassName) is not {} inv) return;
        equipment[player] = new GearTimers(inv, runtime);
    }
}

// One deadline per occupied equipment slot with timed item modifiers.
// Moving a stack cancels its old callback. Unequipped modifiers expire lazily.
internal sealed class GearTimers : IDisposable
{
    private readonly IInventory inventory;
    private readonly Effects runtime;
    private readonly Dictionary<int, Action<long>> pending = new();

    internal GearTimers(IInventory inventory, Effects runtime)
    {
        this.inventory = inventory;
        this.runtime = runtime;
        inventory.SlotModified += Changed;
        for (int i = 0; i < inventory.Count; i++) Changed(i);
    }

    private void Changed(int index)
    {
        if (pending.Remove(index, out var old)) runtime.SetGearWake(old, null);
        if (index < 0 || index >= inventory.Count || runtime.Disabled ||
            inventory[index]?.Itemstack?.Attributes.GetTreeAttribute(EffectStorage.Key) is not {} root ||
            root.GetLong("generation") != runtime.Generation || root.GetTreeAttribute("effects") is not {} rows) return;
        long now = runtime.Time;
        long? due = rows.Select(p => p.Value).OfType<ITreeAttribute>()
            .Where(r => r.GetBool("item") && r.GetBool("enabled"))
            .Select(r => r.TryGetLong("end")).Where(end => end > now).Min();
        if (due == null) return;
        var slot = inventory[index]!;
        var stack = slot.Itemstack;
        pending[index] = _ =>
        {
            pending.Remove(index);
            if (ReferenceEquals(slot.Itemstack, stack)) slot.MarkDirty();
        };
        runtime.SetGearWake(pending[index], due);
    }

    internal void Invalidate()
    {
        for (int i = 0; i < inventory.Count; i++)
            if (inventory[i] is {} slot && slot.Itemstack?.Attributes.HasAttribute(EffectStorage.Key) == true) slot.MarkDirty();
    }

    public void Dispose()
    {
        inventory.SlotModified -= Changed;
        foreach (var action in pending.Values) runtime.SetGearWake(action, null);
        pending.Clear();
    }
}

internal sealed partial class Effects
{
    internal void SetGearWake(Action<long> action, long? due)
    {
        Schedule.Set(action, due);
        rearm();
    }
}
