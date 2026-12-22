using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

public sealed partial class AuraSystem
{
    /// World simulation time in milliseconds. Use for absolute deadlines.
    public long NowMs => Now();

    public EffectStorage Storage(ItemStack stack, Action? markDirty = null, IEnumerable<string>? hostTags = null) =>
        new(runtime, stack.Attributes, new("item", stack.Collectible.Code.ToString()),
            markDirty ?? (() => { }), EnsureOnline, hostTags, stack);

    public EffectStorage Storage(ItemSlot slot, IEnumerable<string>? hostTags = null) =>
        Storage(slot.Itemstack ?? throw new ArgumentException("Empty slot"), () => slot.MarkDirty(), hostTags);

    public void NotifyAttributeChanged(Entity target, string? key = null) => runtime.RefreshEntity(target, key);

    public void NotifyAttributeChanged(ItemSlot slot)
    {
        if (slot.Itemstack == null) return;
        runtime.RefreshItem(slot.Itemstack);
        slot.MarkDirty();
    }

    /// For providers that bypass vanilla DamageItem/ChangeCondition. Call once after the change.
    public void NotifyItemWear(ItemSlot slot, double actualLoss)
    {
        if (!double.IsFinite(actualLoss) || actualLoss < 0) throw new ArgumentOutOfRangeException(nameof(actualLoss));
        var view = Storage(slot.Itemstack ?? throw new ArgumentException("Empty slot"));
        view.RecordLoss(actualLoss);
        slot.MarkDirty();
    }

    public EffectStorage Storage(Entity entity, IEnumerable<string>? hostTags = null)
    {
        EnsureOnline(entity);
        return new(runtime, entity.Attributes, new("entity", entity.Code.ToString()), () => { }, EnsureOnline,
            hostTags ?? entity.Api.EntityTagRegistry.SlowEnumerateTagNames(entity.Tags));
    }

    public EffectStorage Storage(BlockEntity block, IEnumerable<string>? hostTags = null)
    {
        var behavior = block.GetBehavior<AuraStorageBehavior>()
            ?? throw new ArgumentException("Block entity needs the AuraStorage behavior");
        return new(runtime, behavior.Attributes, new("block", block.Block.Code.ToString()),
            () => block.MarkDirty(), EnsureOnline, hostTags);
    }

    public void Validate(EffectSpec spec) => catalog.Compile(spec);

    public bool ApplyDirect(Entity target, EffectSpec spec, string source, int tier = 1) =>
        ApplySpec(target, spec, source, tier, false);

    public bool UpsertGrant(Entity target, EffectSpec spec, string source, int tier = 1) =>
        ApplySpec(target, spec, source, tier, true);

    private bool ApplySpec(Entity target, EffectSpec spec, string source, int tier, bool grant)
    {
        EnsureOnline(target);
        return runtime.Apply(target, catalog.Compile(spec), source, tier, grant);
    }

    public bool Unlink(Entity target, string source) => runtime.Unlink(target, source);
}

internal sealed partial class Effects
{
    internal bool Unlink(Entity target, string source)
    {
        if (Find(target, source) is {} live)
            return live.Link != null && RemoveInstance(target, live.Id);
        if (SavedId(target, source) is not string id) return false;
        var row = Rows(target)!.GetTreeAttribute(id)!;
        return row.GetBool("linked") && Remove(target, source);
    }
}
