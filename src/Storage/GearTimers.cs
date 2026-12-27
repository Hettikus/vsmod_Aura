using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

public sealed partial class AuraSystem
{
    private readonly Dictionary<EntityPlayer, PlayerEquipment> equipment = new();

    private void TrackGear(EntityPlayer player)
    {
        if (player.Player?.InventoryManager is not {} manager) return;
        if (!equipment.TryGetValue(player, out var gear)) equipment[player] = gear = new(runtime,player);
        gear.Bind(manager);
    }
}

// One deadline per occupied equipment slot with timed item modifiers.
// Moving a stack cancels its old callback. Unequipped modifiers expire lazily.
internal sealed class GearTimers : IDisposable
{
    private readonly IInventory inventory;
    private readonly Effects runtime;
    private readonly Dictionary<int, Action<long>> pending = new();

    private readonly EntityPlayer? player;
    private readonly Dictionary<int, HashSet<string>> sources = new();
    private readonly Dictionary<int, ItemStack> watched = new();
    private readonly HashSet<int> refreshing = new();
    private bool suspended;
    private readonly string area;
    private readonly IPlayerInventoryManager? manager;
    private int count;
    private int mainIndex = -1, offIndex = -1;
    private ItemSlot? main, off;
    private const int ExtraOffhand = -2;

    internal GearTimers(IInventory inventory, Effects runtime, EntityPlayer? player = null,
        string area = "equipped", IPlayerInventoryManager? manager = null, bool suspended = false)
    {
        this.area = area;
        this.manager = manager;
        this.suspended = suspended;
        this.player = player;
        this.inventory = inventory;
        this.runtime = runtime;
        inventory.SlotModified += Modified;
        Rebuild();
    }

    internal bool BoundTo(IInventory? inv, IPlayerInventoryManager owner) =>
        ReferenceEquals(inv,inventory) && ReferenceEquals(manager,owner);

    private ItemSlot? Slot(int index) => index == ExtraOffhand ? off :
        index >= 0 && index < inventory.Count ? inventory[index] : null;

    // Resolve the live slot, including rebuilt bags and the separately indexed offhand.
    // Never use an equal-looking replacement or take a bag with its contents.
    internal ItemSlot? ConsumableSlot(int index, Effect effect, ItemStack stack)
    {
        if (suspended || player != effect.Host || stack.StackSize < 1 ||
            Slot(index) is not {} slot || !ReferenceEquals(slot.Itemstack,stack) || !slot.CanTake()) return null;
        if (stack.Collectible.GetCollectibleInterface<IHeldBag>() is {} bag && !bag.IsEmpty(stack)) return null;
        return slot;
    }

    private void ReadHands()
    {
        if (area != "hotbar" || manager == null) return;
        off = manager.OffhandHotbarSlot;
        main = manager.ActiveHotbarSlot;
        if (main == off || main is ItemSlotSkill or ItemSlotOffhand) main = null;
        mainIndex = main == null ? -1 : inventory.GetSlotId(main);
        offIndex = off == null ? -1 : inventory.GetSlotId(off);
        if (off != null && offIndex < 0) offIndex = ExtraOffhand;
    }

    private void Rebuild()
    {
        ReadHands();
        int old = count;
        count = inventory.Count;
        for (int i = 0; i < Math.Max(old,count); i++) Changed(i);
        if (area == "hotbar") Changed(ExtraOffhand);
    }

    private void Modified(int index)
    {
        // Changing a bag can replace every content slot even if capacity stays the same.
        if (inventory.Count != count || area == "backpack" && Slot(index) is not ItemSlotBagContent)
        {
            Rebuild();
            return;
        }
        if (area == "hotbar") HandsChanged(index);
        else Changed(index);
    }

    internal void HandsChanged(int index = -1)
    {
        int prior = mainIndex, priorOff = offIndex;
        ReadHands();
        if (prior != mainIndex && prior != offIndex) Changed(prior);
        if (priorOff != offIndex && priorOff != mainIndex) Changed(priorOff);
        if (index >= 0 && index != prior && index != priorOff && index != mainIndex && index != offIndex) Changed(index);
        Changed(mainIndex);
        Changed(offIndex);
    }

    private void Changed(int index)
    {
        if ((index < 0 && index != ExtraOffhand) || !refreshing.Add(index)) return;
        try
        {
            var slot = index == ExtraOffhand && offIndex != ExtraOffhand ? null : Slot(index);
            if (slot is ItemSlotSkill || (area == "equipped" && player != null && slot is not ItemSlotCharacter)) slot = null;
            var stack = runtime.Disabled ? null : slot?.Itemstack;
            if (pending.Remove(index, out var old)) runtime.SetGearWake(old, null);
            if (watched.TryGetValue(index, out var prior) && !ReferenceEquals(prior, stack))
            {
                runtime.UnwatchGear(prior, this, index);
                watched.Remove(index);
            }
            if (player != null && stack != null && !watched.ContainsKey(index))
            {
                watched[index] = stack;
                runtime.WatchGear(stack, this, index, () => Changed(index));
            }
            var root = stack?.Attributes.GetTreeAttribute(EffectStorage.Key);
            var rows = root?.GetLong("generation") == runtime.Generation ? root.GetTreeAttribute("effects") : null;
            if (player != null && stack != null && rows != null) runtime.EvaluateItem(stack);
            if (player != null)
                Sync(index, !suspended && rows != null ? slot : null, rows);
            // SlotModified already reconciled membership. Avoid calling GearChanged again.
            if (stack != null && GameHooks.Patches.Failed("inventory")) runtime.RefreshLinkedInputs(stack);
            if (rows == null || slot == null) return;
            long now = runtime.Time;
            long? due = rows.Select(p => p.Value).OfType<ITreeAttribute>()
                .Where(r => r.GetBool("item") && r.GetBool("enabled"))
                .Select(r => r.TryGetLong("end")).Where(end => end > now).Min();
            if (due != null)
            {
                pending[index] = _ =>
                {
                    pending.Remove(index);
                    Changed(index);
                    if (ReferenceEquals(slot.Itemstack, stack)) slot.MarkDirty();
                };
                runtime.SetGearWake(pending[index], due);
            }
        }
        finally { refreshing.Remove(index); }
        // A reaction during Sync can spend the last item. Its nested slot event
        // was coalesced by the guard above, so reconcile the now-empty slot.
        if (watched.TryGetValue(index,out var current) && !ReferenceEquals(current,Slot(index)?.Itemstack))
            Changed(index);
    }

    private void Sync(int index, ItemSlot? slot, ITreeAttribute? rows)
    {
        var stack = slot?.Itemstack;
        var snapshot = stack == null ? default : ItemModifiers.ReadStack(stack, runtime.Time, runtime.Generation, runtime.HostCatalog);
        if (snapshot.Wearers.IsEmpty && !sources.ContainsKey(index)) return;
        var desired = new Dictionary<string, (string Id, EffectSpec Spec, int Index)>();
        foreach (var item in snapshot.Wearers)
        {
            if (!item.Def.Activation.Matches(area,slot!,main,off,player!.Api) || !snapshot.Passes(item.Def.Conditions)) continue;
            for (int i = 0; i < item.Def.WearerEffects.Length; i++)
            {
                var child = item.Def.WearerEffects[i];
                string source = $"aura:gear/{area}/{index}/{item.Id.Length}:{item.Id}/{i}/{child.Code}";
                desired.Add(source, (item.Id, child, i));
            }
        }
        if (sources.Remove(index, out var previous))
            foreach (var key in previous)
                if (!desired.ContainsKey(key)) runtime.Unlink(player!, key);
        if (desired.Count == 0) return;
        sources[index] = desired.Keys.ToHashSet();
        foreach (var (source, child) in desired)
        {
            var row = rows!.GetTreeAttribute(child.Id)!;
            var end = row.TryGetLong("end");
            runtime.Wear(player!, source, child.Spec, new(stack!.Attributes, child.Id, end, stack, slot!.MarkDirty, true, child.Index, row.GetLong("order"), area == "equipped"));
        }
    }

    internal void Suspend(bool value)
    {
        suspended = value;
        Rebuild();
    }

    internal void Invalidate()
    {
        if (offIndex == ExtraOffhand && off?.Itemstack?.Attributes.HasAttribute(EffectStorage.Key) == true) off.MarkDirty();
        for (int i = 0; i < inventory.Count; i++)
            if (inventory[i] is {} slot && slot.Itemstack?.Attributes.HasAttribute(EffectStorage.Key) == true) slot.MarkDirty();
    }

    public void Dispose()
    {
        inventory.SlotModified -= Modified;
        foreach (var (index, stack) in watched) runtime.UnwatchGear(stack, this, index);
        watched.Clear();
        foreach (var source in sources.Values.SelectMany(s => s)) runtime.Unlink(player!, source);
        sources.Clear();
        foreach (var action in pending.Values) runtime.SetGearWake(action, null);
        pending.Clear();
    }
}

internal sealed partial class Effects
{
    // A provider can mutate an equipped stack through Storage(stack) without a slot notification.
    private readonly Dictionary<ItemStack, (GearTimers Gear, int Index, Action Changed)> worn = new(ReferenceEqualityComparer.Instance);
    internal void WatchGear(ItemStack stack, GearTimers gear, int index, Action changed) =>
        worn[stack] = (gear, index, changed);
    internal void UnwatchGear(ItemStack stack, GearTimers gear, int index)
    {
        if (worn.TryGetValue(stack, out var info) && info.Gear == gear && info.Index == index) worn.Remove(stack);
    }
    internal void GearChanged(ItemStack? stack)
    {
        if (stack != null && worn.TryGetValue(stack, out var info)) info.Changed();
    }

    internal void Wear(EntityPlayer player, string source, EffectSpec spec, StorageLink link)
    {
        var existing = Find(player, source);
        if (existing?.Link is { Wearer: true } old && ReferenceEquals(old.Stack, link.Stack) &&
            old.Application == link.Application && old.End == link.End && existing.Definition.Spec.Json == spec.Json)
        {
            existing.Link = link;
            if (existing.Definition.ConsumesHost && old.Quantity != link.Quantity)
                notify(new(player,"stacksChanged",existing.Snapshot(Time)));
            return;
        }
        try
        {
            if (Apply(player, catalog.Compile(spec,wearer:true), source, 1, true,
                new("item", link.Stack!.Collectible.Code.ToString()), link)) return;
        }
        catch (Exception ex) { error(ex); }
        Unlink(player, source);
    }

    internal void SetGearWake(Action<long> action, long? due)
    {
        Schedule.Set(action, due);
        rearm();
    }
}
