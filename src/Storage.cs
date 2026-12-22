using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

public sealed record StoredEffect(string Id, EffectSpec Spec, bool Enabled = true,
    double? Charges = null, long? ExpiresAtMs = null, double? RemainingWear = null);

internal sealed record StorageLink(ITreeAttribute Owner, string Id, long? End, ItemStack? Stack = null, Action? Dirty = null);

/// Add the AuraStorage behavior to a block entity to persist passive effects.
public sealed class AuraStorageBehavior(BlockEntity entity) : BlockEntityBehavior(entity)
{
    internal ITreeAttribute Attributes = new TreeAttribute();
    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        if (Attributes.HasAttribute(EffectStorage.Key)) tree["auraStorage"] = Attributes;
        else tree.RemoveAttribute("auraStorage");
    }
    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve) =>
        Attributes = tree.GetTreeAttribute("auraStorage") ?? new TreeAttribute();
}

/// A short-lived server-side view over the owning object's persistent attributes.
public sealed partial class EffectStorage
{
    internal const string Key = "aura:stored";
    private readonly ItemStack? stack;
    private readonly Effects runtime;
    private readonly ITreeAttribute owner;
    private readonly EffectOrigin origin;
    private readonly Action dirty;
    private readonly Action<Entity> ready;
    private readonly HashSet<string> tags;

    internal EffectStorage(Effects runtime, ITreeAttribute owner, EffectOrigin origin,
        Action dirty, Action<Entity> ready, IEnumerable<string>? hostTags, ItemStack? stack = null)
    {
        this.runtime = runtime;
        this.stack = stack;
        this.owner = owner;
        this.origin = origin;
        this.dirty = dirty;
        this.ready = ready;
        tags = new(hostTags ?? [], StringComparer.Ordinal);
    }

    private ITreeAttribute? Rows()
    {
        var root = owner.GetTreeAttribute(Key);
        if (root == null) return null;
        if (!runtime.Disabled && root.GetLong("generation") == runtime.Generation)
            return root.GetTreeAttribute("effects");
        owner.RemoveAttribute(Key);
        dirty();
        return null;
    }

    public StoredEffect? Get(string id)
    {
        if (Rows()?.GetTreeAttribute(id) is not {} row) return null;
        long? end = row.TryGetLong("end");
        var root = owner.GetTreeAttribute(Key)!;
        if (row.TryGetLong("pausedAt") is long paused)
            end = checked(end + (runtime.Time - paused));
        else if (ItemModifiers.Expired(root, row, runtime.Time))
        {
            Remove(id);
            return null;
        }
        return new(id, EffectSpec.Parse(row.GetString("spec")!), row.GetBool("enabled"),
            row.HasAttribute("charges") ? row.GetDouble("charges") : null, end, row.TryGetDouble("wearEnd") - root.GetDouble("wear"));
    }

    public StoredEffect[] List() => Rows()?.Select(pair => pair.Key).ToArray()
        .Select(Get).OfType<StoredEffect>().ToArray() ?? [];

    public void Set(StoredEffect entry)
    {
        if (runtime.Disabled) throw new InvalidOperationException("Aura disabled");
        if (string.IsNullOrWhiteSpace(entry.Id) || entry.ExpiresAtMs <= runtime.Time ||
            entry.Charges is double c && (!double.IsFinite(c) || c <= 0))
            throw new ArgumentException("Invalid stored effect");
        var def = runtime.Compile(entry.Spec);
        if (stack?.Collectible.CollectibleBehaviors?.Any(b => b.GetType().FullName is
            "Vintagestory.GameContent.CollectibleBehaviorAttachableBit" or
            "Vintagestory.GameContent.CollectibleBehaviorArmorBitStats") == true)
            throw new ArgumentException("Apply effects to finished equipment");
        if (def.HostExclusions.Any(tags.Contains) || (def.IsItem && def.Exclusions.Any(tags.Contains))) throw new ArgumentException("Excluded storage host");
        var existing = Get(entry.Id);
        if ((def.IsItem || def.Wear != null || def.NeedsStack)
            && stack == null) throw new ArgumentException("Item host required");
        if (def.IsItem && entry.Charges != null) throw new ArgumentException("Item modifiers do not consume charges");
        if (def.IsItem && def.Lifetime is Period period && entry.ExpiresAtMs == null)
            entry = entry with { ExpiresAtMs = existing?.ExpiresAtMs ?? runtime.Deadline(period) };
        if (def.Wear != null)
        {
            double limit = def.Wear.Resolve(stack!);
            entry = entry with { RemainingWear = entry.RemainingWear ?? limit };
            if (entry.RemainingWear <= 0 || !double.IsFinite(entry.RemainingWear.Value))
                throw new ArgumentException("Invalid remaining wear");
        }
        else if (entry.RemainingWear != null) throw new ArgumentException("Unexpected remaining wear");
        if (existing == entry) return;
        var row = new TreeAttribute();
        row.SetString("spec", entry.Spec.Json);
        if (entry.Spec.PersistThroughDeath) row.SetBool("persistThroughDeath", true);
        row.SetBool("enabled", entry.Enabled);
        if (entry.Charges is double charges) row.SetDouble("charges", charges);
        if (entry.ExpiresAtMs is long end) row.SetLong("end", end);
        var root = owner.GetOrAddTreeAttribute(Key);
        root.SetLong("generation", runtime.Generation);
        if (entry.RemainingWear is double remaining)
            row.SetDouble("wearEnd", root.GetDouble("wear") + remaining);
        var rows = root.GetOrAddTreeAttribute("effects");
        if (def.IsItem)
        {
            row.SetBool("item", true);
            long order = rows.GetTreeAttribute(entry.Id)?.GetLong("order") ?? 0;
            if (order == 0) root.SetLong("sequence", order = checked(root.GetLong("sequence") + 1));
            row.SetLong("order", order);
        }
        rows[entry.Id] = row;
        ItemModifiers.Invalidate(rows);
        Cleanup(root, rows);
        runtime.StorageChanged(owner, entry.Id, entry.Enabled ? def : null, entry.ExpiresAtMs);
        dirty();
    }

    /// Seed one provider-owned slot from inline JSON. Call once at creation.
    public void Add(string id, EffectSpec spec, double? charges = null, double? lifetime = null, string unit = "milliseconds")
    {
        if (Get(id) != null) throw new ArgumentException("Stored effect ID already exists");
        Set(new(id, spec, Charges: charges, ExpiresAtMs: lifetime is double value
            ? runtime.Deadline(new Period(value, unit)) : null));
    }

    public bool Remove(string id)
    {
        var rows = Rows();
        if (rows?.HasAttribute(id) != true) return false;
        rows.RemoveAttribute(id);
        ItemModifiers.Invalidate(rows);
        if (!rows.Any()) owner.RemoveAttribute(Key);
        else Cleanup(owner.GetTreeAttribute(Key)!, rows);
        runtime.StorageChanged(owner, id, null, null);
        dirty();
        return true;
    }

    internal static void Cleanup(ITreeAttribute root, ITreeAttribute rows)
    {
        if (!rows.Any(p => ((ITreeAttribute)p.Value).HasAttribute("wearEnd"))) root.RemoveAttribute("wear");
        if (!rows.Any(p => ((ITreeAttribute)p.Value).GetBool("item"))) root.RemoveAttribute("carry");
    }

    // One monotonic counter, shared by every coating on this stack.
    internal void RecordLoss(double loss)
    {
        if (Rows() is not {} rows || stack == null) return;
        var root = owner.GetTreeAttribute(Key)!;
        if (loss > 0 && double.IsFinite(loss) && rows.Any(p => ((ITreeAttribute)p.Value).HasAttribute("wearEnd")))
        {
            root.SetDouble("wear", root.GetDouble("wear") + loss);
            foreach (var id in rows.Select(p => p.Key).ToArray())
                if (rows.GetTreeAttribute(id) is {} row && ItemModifiers.Expired(root, row, runtime.Time)) Remove(id);
        }
        runtime.RefreshItem(stack);
    }

    public bool Apply(string id, Entity target, string source, int tier = 1)
    {
        ready(target);
        if (Get(id) is not { Enabled: true } entry || entry.Charges < 1) return false;
        var def = runtime.Compile(entry.Spec);
        if (def.HostExclusions.Any(tags.Contains)) return false;
        if (runtime.Sample(def, stack) is not {} sampled) return false;
        // Reserve before executing actions, which may call back into the provider.
        var row = Rows()!.GetTreeAttribute(id)!;
        if (entry.Charges is double charges) row.SetDouble("charges", charges - 1);
        bool applied = false;
        try
        {
            applied = runtime.Apply(target, sampled, source, tier, false, origin);
            return applied;
        }
        finally
        {
            if (entry.Charges.HasValue && ReferenceEquals(Rows()?.GetTreeAttribute(id), row))
            {
                if (!applied) row.SetDouble("charges", row.GetDouble("charges") + 1);
                else if (row.GetDouble("charges") <= 0) Remove(id);
                else dirty();
            }
        }
    }

    public bool Link(string id, Entity target, string source, int tier = 1)
    {
        ready(target);
        if (Get(id) is not { Enabled: true } entry || tier < 1) return false;
        var def = runtime.Compile(entry.Spec);
        return !def.HostExclusions.Any(tags.Contains) && runtime.Apply(target, def, source, tier,
            true, origin, new(owner, id, entry.ExpiresAtMs, stack, dirty));
    }
}

internal sealed partial class Effects
{
    internal long Time => clock();
    internal long Deadline(Period lifetime) => checked(clock() + lifetime.Resolve(calendar()));
    internal Definition Compile(EffectSpec spec) => catalog.Compile(spec);

    private readonly Dictionary<ITreeAttribute, HashSet<Effect>> links = new(ReferenceEqualityComparer.Instance);
    private void Bind(Effect effect, StorageLink? link)
    {
        if (effect.Link is {} old && links.TryGetValue(old.Owner, out var previous))
        {
            previous.Remove(effect);
            if (previous.Count == 0) links.Remove(old.Owner);
        }
        effect.Link = link;
        if (link == null) return;
        if (!links.TryGetValue(link.Owner, out var set)) links.Add(link.Owner, set = new());
        set.Add(effect);
    }

    internal void StorageChanged(ITreeAttribute owner, string id, Definition? def, long? end)
    {
        if (!links.TryGetValue(owner, out var set)) return;
        foreach (var e in set.Where(e => e.Link?.Id == id).ToArray())
        {
            if (!Present(e)) continue;
            if (def == null || def.IsItem || def.Code != e.Definition.Code || def.Lifetime != null ||
                Definition.IsInstant(def.Operations[0]) || !Allowed(e.Host, def))
            {
                RemoveInstance(e.Host, e.Id);
                continue;
            }
            ApplyIndependent(e.Host, def, e.Source, e.Tier, true, e.Origin, e.Link! with { End = end });
        }
    }
}
