using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using static Aura.EffectApplicationResult;

namespace Aura;

public sealed partial class EffectStorage
{
    // Do not call Get, Rows, List or ready. Those paths can restore players and clean up records.
    internal IEnumerable<string> PreviewKeys()
    {
        if (owner.GetTreeAttribute(Key) is {} root && root.GetLong("generation") == runtime.Generation &&
            root.GetTreeAttribute("effects") is {} rows)
            foreach (var pair in rows)
                if (pair.Value is ITreeAttribute row && (row.HasAttribute("pausedAt") ||
                    !ItemModifiers.Expired(root, row, runtime.Time))) yield return pair.Key;
    }

    public EffectApplicationPreview PreviewApply(string id, Entity target, string source, int tier = 1, bool details = false)
        => PreviewStored(id, target, source, tier, false, details);

    public EffectApplicationPreview PreviewLink(string id, Entity target, string source, int tier = 1, bool details = false)
        => PreviewStored(id, target, source, tier, true, details);

    private EffectApplicationPreview PreviewStored(string id, Entity target, string source, int tier, bool link, bool details)
    {
        details |= runtime.DetailedReports;
        if (runtime.Disabled) return new(Reject(ApplicationFailure.Disabled));
        if (owner.GetTreeAttribute(Key) is not {} root || root.GetLong("generation") != runtime.Generation ||
            root.GetTreeAttribute("effects")?.GetTreeAttribute(id) is not {} row)
            return new(Reject(ApplicationFailure.EffectMissing));
        long? end = row.TryGetLong("end");
        if (row.TryGetLong("pausedAt") is long paused) end += runtime.Time - paused;
        else if (ItemModifiers.Expired(root,row,runtime.Time)) return new(Reject(ApplicationFailure.EffectMissing));
        if (!row.GetBool("enabled")) return new(Reject(ApplicationFailure.EffectDisabled));
        if (!link && row.TryGetDouble("charges") < 1) return new(Reject(ApplicationFailure.NoCharges));
        if (link && tier < 1) return new(Reject(ApplicationFailure.InvalidTier));
        var def = runtime.Compile(EffectSpec.Parse(row.GetString("spec")!));
        if (def.HostExclusions.Any(tags.Contains)) return new(Reject(ApplicationFailure.HostExcluded));
        if (link) return runtime.Preview(target, def, source, tier, true, details, new(owner,id,end,stack));
        if (def.PatchFailure != null) return new(Reject(ApplicationFailure.Unavailable));
        if (def.NeedsStack && stack == null) return new(Reject(ApplicationFailure.InvalidHost));
        if (runtime.Sample(def, stack, details, out var failed, out var indices) is not {} sampled)
            return new(Reject(ApplicationFailure.ConditionsFailed, details:details, condition:failed));
        var preview = runtime.Preview(target, sampled, source, tier, false, details);
        if (indices != null && preview.Details is { FailedConditionIndex: int i } report)
            return preview with { Result = preview.Result with { Details = report with { FailedConditionIndex = indices[i] } } };
        return preview;
    }
}

internal sealed partial class Effects
{
    internal long? PreviewDuration(Definition def) => def.Lifetime?.Resolve(calendar());
}
