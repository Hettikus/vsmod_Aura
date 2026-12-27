namespace Aura;

public sealed record ItemApplicationPreview(bool CanApply, string[] Replaced, string[] Suppressed)
{
    public EffectApplicationPreview Prediction { get; internal init; } = Empty;
    private static readonly EffectApplicationPreview Empty = new(default);
    internal string[] Reactivated { get; init; } = [];
}

internal sealed record ItemCandidate(string Id, Definition Def, bool Temporary);

public sealed partial class EffectStorage
{
    // Pure reads for previews. Get() and Rows() may clean up stale data.
    private List<ItemCandidate> Candidates(bool includeUnavailable = false)
    {
        if (stack == null && origin.HostType != "block" || runtime.Disabled || owner.GetTreeAttribute(Key) is not {} root ||
            root.GetLong("generation") != runtime.Generation || root.GetTreeAttribute("effects") is not {} rows) return [];
        return ItemModifiers.Candidates(root, rows, runtime.Time, includeUnavailable, origin.HostType == "block", runtime.HostCatalog);
    }

    private StoredEffect[] Selected(bool active)
    {
        if (stack != null) runtime.EvaluateItem(stack);
        var items = Candidates(!active);
        var chosen = ItemModifiers.Select(items.Where(i => i.Def.PatchFailure == null));
        return items.Where(i => chosen.Contains(i.Id) == active &&
            (!active || i.Def.Conditions.All(c => c.Test(null, stack))))
            .Select(i => Get(i.Id)).OfType<StoredEffect>().ToArray();
    }

    public StoredEffect[] GetActiveEffects() => Selected(true);
    public StoredEffect[] GetSuppressedEffects() => Selected(false);
    public bool IsActive(string id) => GetActiveEffects().Any(e => e.Id == id);
    public bool IsSuppressed(string id) => GetSuppressedEffects().Any(e => e.Id == id);

    public bool CanApply(EffectSpec spec, string? id = null) => PreviewApplication(spec, id).CanApply;

    /// Without an ID, preview a new independent storage entry.
    public ItemApplicationPreview PreviewApplication(EffectSpec spec, string? id = null, bool details = false)
    {
        static ItemApplicationPreview Fail(ApplicationFailure failure) => new(false, [], [])
            { Prediction = new(EffectApplicationResult.Reject(failure)) };
        if (runtime.Disabled) return Fail(ApplicationFailure.Disabled);
        if (stack == null && origin.HostType != "block") return Fail(ApplicationFailure.InvalidHost);
        if (id != null && string.IsNullOrWhiteSpace(id)) return Fail(ApplicationFailure.InvalidStorage);
        var def = runtime.Compile(spec);
        if (!(origin.HostType == "block" ? def.IsBlock : def.IsItem)) return Fail(ApplicationFailure.InvalidTarget);
        if (def.PatchFailure != null) return Fail(ApplicationFailure.Unavailable);
        if (Excluded(def)) return Fail(ApplicationFailure.HostExcluded);
        try { def.Wear?.Resolve(stack!); }
        catch (ArgumentException) { return Fail(ApplicationFailure.InvalidHost); }
        details |= runtime.DetailedReports;
        var items = Candidates();
        var plan = Plan(def, id, true, items);
        int? failed = null;
        for (int i = 0; i < def.Conditions.Length; i++)
            if (!def.Conditions[i].Test(null, stack)) { failed = i; break; }
        var active = ItemModifiers.Select(items);
        var matching = items.Where(i => active.Contains(i.Id) && i.Def.Code == spec.Code).ToArray();
        bool Contributes(ItemCandidate item) => item.Def.Conditions.All(c => c.Test(null, stack));
        var duration = runtime.PreviewDuration(def);
        if (duration.HasValue && id != null && owner.GetTreeAttribute(Key) is {} stored &&
            stored.GetLong("generation") == runtime.Generation &&
            stored.GetTreeAttribute("effects")?.GetTreeAttribute(id) is {} existing &&
            !ItemModifiers.Expired(stored, existing, runtime.Time) && existing.TryGetLong("end") is long deadline)
            duration = deadline - runtime.Time;
        var result = EffectApplicationResult.Accept(ApplicationOutcome.Applied, id) with
        {
            Suppressed = failed.HasValue, ReplacedCount = plan.Replaced.Length, SuppressedCount = plan.Suppressed.Length,
            Details = details ? new(plan.Replaced, plan.Suppressed, plan.Reactivated, failed) : null
        };
        return plan with { Prediction = new(result)
        {
            IsComplete = def.HostOperations.Length == 0,
            BaseDurationMs = duration, EffectiveDurationMs = duration, StackCount = matching.Count(Contributes),
            StackLimit = (int)Math.Min(int.MaxValue, 1L + matching.Select(i => i.Def.Rules.Same.Bonus).DefaultIfEmpty().Max()),
            ResultingStackCount = matching.Count(i => !plan.Replaced.Contains(i.Id) && !plan.Suppressed.Contains(i.Id) && Contributes(i))
                + items.Count(i => i.Def.Code == spec.Code && plan.Reactivated.Contains(i.Id) && Contributes(i))
                + (failed.HasValue ? 0 : 1),
            Values = def.Operations.OfType<ModifyItemStat>().Select(m =>
                new OperationPreview("aura:modifyItemStat", m.Stat, m.Preview(stack!))).ToArray()
        } };
    }

    private bool Excluded(Definition def) =>
        stack?.Collectible.CollectibleBehaviors?.Any(b => b.GetType().FullName is
            "Vintagestory.GameContent.CollectibleBehaviorAttachableBit" or
            "Vintagestory.GameContent.CollectibleBehaviorArmorBitStats") == true ||
        def.HostExclusions.Any(tags.Contains) || (def.StoredModifier && def.Exclusions.Any(tags.Contains));

    private ItemApplicationPreview Plan(Definition def, string? id, bool details = false, List<ItemCandidate>? candidates = null)
    {
        var items = candidates ?? Candidates();
        var before = ItemModifiers.Select(items);
        var previous = items.FirstOrDefault(i => i.Id == id);
        var after = ItemModifiers.Select(items.Where(i => i.Id != id).Prepend(new(id ?? "", def, false)));
        List<string> replaced = [], suppressed = [];
        if (id != null && owner.GetTreeAttribute(Key) is {} root && root.GetLong("generation") == runtime.Generation &&
            root.GetTreeAttribute("effects")?.GetTreeAttribute(id) is {} row && !ItemModifiers.Expired(root, row, runtime.Time))
            replaced.Add(id);
        // Capacity reductions on an existing source must never destroy other coats.
        bool updating = previous?.Def.Code == def.Code &&
            (previous.Def.Rules.Same.Bonus > def.Rules.Same.Bonus ||
             previous.Def.Rules.Types.Any(r => r.Bonus > (def.Rules.Types.FirstOrDefault(t => t.Tag == r.Tag)?.Bonus ?? 0)));
        foreach (var item in items)
        {
            if (item.Id == id || !before.Contains(item.Id) || after.Contains(item.Id)) continue;
            if (item.Temporary && !updating && def.Rules.Same.Overflow != "suppress") replaced.Add(item.Id);
            else suppressed.Add(item.Id);
        }
        return new(true, replaced.ToArray(), suppressed.ToArray())
        {
            Reactivated = details ? after.Where(key => key != id && !before.Contains(key)).ToArray() : []
        };
    }
}
