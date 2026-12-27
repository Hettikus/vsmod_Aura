using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

using static Aura.EffectApplicationResult;

namespace Aura;

public sealed record StoredEffect(string Id, EffectSpec Spec, bool Enabled = true,
    double? Charges = null, long? ExpiresAtMs = null, double? RemainingWear = null);

internal sealed record StorageLink(ITreeAttribute Owner, string Id, long? End, ItemStack? Stack = null, Action? Dirty = null, bool Wearer = false, int Child = 0, long Application = 0, bool Worn = false)
{
    internal int Quantity { get; } = Stack?.StackSize ?? 0;
}

/// Add the AuraStorage behavior to a block entity to persist passive doses and placed block effects.
public sealed partial class AuraStorageBehavior(BlockEntity entity) : BlockEntityBehavior(entity)
{
    internal ITreeAttribute Attributes = new TreeAttribute();
    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        var lights = Lamps;
        if (lights.Length == 0) tree.RemoveAttribute(LightKey);
        else tree[LightKey] = new IntArrayAttribute(lights.SelectMany(l => new int[] {l.X,l.Y,l.Z,l.H,l.S,l.V}).ToArray());
        if (Attributes.HasAttribute(EffectStorage.Key)) tree["auraStorage"] = Attributes;
        else tree.RemoveAttribute("auraStorage");
    }
    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
    {
        if (Current != null) NextEnd = long.MinValue;
        Attributes = tree.GetTreeAttribute("auraStorage") ?? new TreeAttribute();
        synced = tree[LightKey] is IntArrayAttribute { value: {} values } && values.Length % 6 == 0
            ? values.Chunk(6).Select(a => new BlockLamp(a[0],a[1],a[2],(byte)a[3],(byte)a[4],(byte)a[5])).ToArray() : [];
        if (Api == null) Lamps = synced;
        RefreshVisuals();
    }
}

/// A short-lived server-side view over the owning object's persistent attributes.
public sealed partial class EffectStorage
{
    internal const string Key = "aura:stored";
    private readonly ItemStack? stack;
    private readonly AuraStorageBehavior? block;
    private readonly Effects runtime;
    private readonly ITreeAttribute owner;
    private readonly EffectOrigin origin;
    private readonly Action dirty;
    private readonly Action<Entity> ready;
    private readonly HashSet<string> tags;

    internal EffectStorage(Effects runtime, ITreeAttribute owner, EffectOrigin origin,
        Action dirty, Action<Entity> ready, IEnumerable<string>? hostTags, ItemStack? stack = null, AuraStorageBehavior? block = null)
    {
        this.runtime = runtime;
        this.stack = stack;
        this.block = block;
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

    public void Set(StoredEffect entry) => Write(entry, false, true);

    public EffectApplicationResult TrySet(StoredEffect entry, bool details = false) =>
        Write(entry, details || runtime.DetailedReports, false);

    private EffectApplicationResult Write(StoredEffect entry, bool details, bool throwing)
    {
        GuardMutation();
        EffectApplicationResult Invalid(ApplicationFailure reason, string message) =>
            throwing ? throw new ArgumentException(message) : Reject(reason);
        if (runtime.Disabled)
            return throwing ? throw new InvalidOperationException("Aura disabled") : Reject(ApplicationFailure.Disabled);
        if (string.IsNullOrWhiteSpace(entry.Id) || entry.ExpiresAtMs <= runtime.Time ||
            entry.Charges is double c && (!double.IsFinite(c) || c <= 0))
            return Invalid(ApplicationFailure.InvalidStorage, "Invalid stored effect");
        var def = runtime.Compile(entry.Spec);
        if (def.StoredModifier && def.PatchFailure != null)
            return Invalid(ApplicationFailure.Unavailable, def.PatchFailure);
        if (Excluded(def)) return Invalid(ApplicationFailure.HostExcluded, "Excluded storage host or unfinished equipment");
        var existing = Get(entry.Id);
        if (def.IsBlock && origin.HostType != "block")
            return Invalid(ApplicationFailure.InvalidHost, "Block operations require a block entity");
        if ((def.IsItem || def.Wear != null || def.NeedsStack)
            && stack == null) return Invalid(ApplicationFailure.InvalidHost, "Item host required");
        if (def.StoredModifier && entry.Charges != null) return Invalid(ApplicationFailure.InvalidStorage, "Stored modifiers do not consume charges");
        if (def.StoredModifier && def.Lifetime is Period period && entry.ExpiresAtMs == null)
            entry = entry with { ExpiresAtMs = existing?.ExpiresAtMs ?? runtime.Deadline(period) };
        if (def.Wear != null)
        {
            double limit;
            try { limit = def.Wear.Resolve(stack!); }
            catch (ArgumentException) when (!throwing) { return Reject(ApplicationFailure.InvalidHost); }
            entry = entry with { RemainingWear = entry.RemainingWear ?? limit };
            if (entry.RemainingWear <= 0 || !double.IsFinite(entry.RemainingWear.Value))
                return Invalid(ApplicationFailure.InvalidStorage, "Invalid remaining wear");
        }
        else if (entry.RemainingWear != null) return Invalid(ApplicationFailure.InvalidStorage, "Unexpected remaining wear");
        bool toggle = existing != null && existing.Enabled != entry.Enabled && existing.Spec.Code == entry.Spec.Code;
        bool application = def.StoredModifier && entry.Enabled && !toggle;
        if (existing == entry && !application) return Accept(ApplicationOutcome.Unchanged, entry.Id);
        var plan = application ? Plan(def, entry.Id, details) : null;
        var displaced = plan?.Replaced ?? Array.Empty<string>();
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
        if (def.StoredModifier)
        {
            if (!application && rows.GetTreeAttribute(entry.Id) is {} prior)
                foreach (var (key, value) in prior)
                    if (key.StartsWith("hit", StringComparison.Ordinal)) row[key] = value;
            row.SetBool(def.IsBlock ? "block" : "item", true);
            if (def.IsBlock && def.Spec.Continuous.Any(l=>l.Visual is ProviderLayer))
            {
                var previous = existing is { Enabled:true } && existing.Spec.Code == def.Code
                    ? rows.GetTreeAttribute(entry.Id)?.TryGetLong("presentationStart") : null;
                row.SetLong("presentationStart",previous ?? runtime.Time);
            }
            long order = rows.GetTreeAttribute(entry.Id)?.GetLong("order") ?? 0;
            if (application || order == 0) root.SetLong("sequence", order = checked(root.GetLong("sequence") + 1));
            row.SetLong("order", order);
        }
        foreach (var old in displaced)
            if (old != entry.Id) rows.RemoveAttribute(old);
        rows[entry.Id] = row;
        runtime.HostCatalog.Remember(row,def);
        ItemModifiers.Invalidate(rows);
        Cleanup(root, rows);
        foreach (var old in displaced)
            if (old != entry.Id) runtime.StorageChanged(owner, old, null, null);
        runtime.StorageChanged(owner, entry.Id, entry.Enabled ? def : null, entry.ExpiresAtMs);
        if (stack != null) runtime.EvaluateItem(stack);
        runtime.GearChanged(stack);
        dirty();
        var outcome = application ? ApplicationOutcome.Applied :
            existing != null ? ApplicationOutcome.Updated : ApplicationOutcome.Stored;
        int? failed = null;
        if (!throwing && application)
            for (int i = 0; i < def.Conditions.Length; i++)
                if (!def.Conditions[i].Test(null, stack)) { failed = i; break; }
        return Accept(outcome, entry.Id) with
        {
            ReplacedCount = displaced.Length, SuppressedCount = plan?.Suppressed.Length ?? 0,
            Suppressed = failed.HasValue,
            Details = details ? new(displaced, plan?.Suppressed ?? [], plan?.Reactivated ?? [], failed) : null
        };
    }

    public EffectApplicationResult TryAdd(string id, EffectSpec spec, double? charges = null,
        double? lifetime = null, string unit = "milliseconds", bool details = false)
    {
        if (runtime.Disabled) return Reject(ApplicationFailure.Disabled);
        if (string.IsNullOrWhiteSpace(id)) return Reject(ApplicationFailure.InvalidStorage);
        if (Get(id) != null) return Reject(ApplicationFailure.SourceConflict);
        long? end = null;
        if (lifetime is double value)
        {
            try { end = runtime.Deadline(new Period(value, unit)); }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            { return Reject(ApplicationFailure.InvalidStorage); }
        }
        return TrySet(new(id, spec, Charges: charges, ExpiresAtMs: end), details);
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
        GuardMutation();
        var rows = Rows();
        if (rows?.HasAttribute(id) != true) return false;
        rows.RemoveAttribute(id);
        ItemModifiers.Invalidate(rows);
        if (!rows.Any()) owner.RemoveAttribute(Key);
        else Cleanup(owner.GetTreeAttribute(Key)!, rows);
        runtime.StorageChanged(owner, id, null, null);
        if (stack != null) runtime.EvaluateItem(stack);
        runtime.GearChanged(stack);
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
        GuardMutation();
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

    public EffectApplicationResult Apply(string id, Entity target, string source, int tier = 1, bool details = false)
    {
        ready(target);
        if (runtime.Disabled) return Reject(ApplicationFailure.Disabled);
        if (Get(id) is not {} entry) return Reject(ApplicationFailure.EffectMissing);
        if (!entry.Enabled) return Reject(ApplicationFailure.EffectDisabled);
        if (entry.Charges < 1) return Reject(ApplicationFailure.NoCharges);
        var def = runtime.Compile(entry.Spec);
        if (def.HostExclusions.Any(tags.Contains)) return Reject(ApplicationFailure.HostExcluded);
        if (def.PatchFailure != null) return Reject(ApplicationFailure.Unavailable);
        if (def.NeedsStack && stack == null) return Reject(ApplicationFailure.InvalidHost);
        details |= runtime.DetailedReports;
        if (runtime.Sample(def, stack, details, out var failed, out var indices) is not {} sampled)
            return Reject(ApplicationFailure.ConditionsFailed, details: details, condition: failed);
        // Reserve before executing actions, which may call back into the provider.
        var row = Rows()!.GetTreeAttribute(id)!;
        if (entry.Charges is double charges) row.SetDouble("charges", charges - 1);
        EffectApplicationResult applied = default;
        try
        {
            applied = runtime.Apply(target, sampled, source, tier, false, origin, details: details);
            if (indices != null && applied.Details is { FailedConditionIndex: int index } report)
                applied = applied with { Details = report with { FailedConditionIndex = indices[index] } };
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

    public EffectApplicationResult Link(string id, Entity target, string source, int tier = 1, bool details = false)
    {
        ready(target);
        if (runtime.Disabled) return Reject(ApplicationFailure.Disabled);
        if (Get(id) is not {} entry) return Reject(ApplicationFailure.EffectMissing);
        if (!entry.Enabled) return Reject(ApplicationFailure.EffectDisabled);
        if (tier < 1) return Reject(ApplicationFailure.InvalidTier);
        var def = runtime.Compile(entry.Spec);
        if (def.HostExclusions.Any(tags.Contains)) return Reject(ApplicationFailure.HostExcluded);
        return runtime.Apply(target, def, source, tier,
            true, origin, new(owner, id, entry.ExpiresAtMs, stack, dirty), details: details);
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
            if (!Present(e) || e.Link?.Wearer == true) continue;
            if (def == null || def.StoredModifier || def.Code != e.Definition.Code || def.Lifetime != null ||
                Definition.IsInstant(def.Operations[0]) || !Allowed(e.Host, def))
            {
                RemoveInstance(e.Host, e.Id);
                continue;
            }
            ApplyIndependent(e.Host, def, e.Source, e.Tier, true, e.Origin, e.Link! with { End = end });
        }
    }
}
