using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

public sealed partial class AuraSystem
{
    public bool AddDuration(Entity host, string id, long deltaMs) => runtime.Edit(host, id, new(Add: deltaMs));
    public bool MultiplyDuration(Entity host, string id, double factor) => runtime.Edit(host, id, new(Factor: factor));
    public bool SetDuration(Entity host, string id, long? remainingMs) => runtime.Edit(host, id, new(remainingMs));
    public bool SetExpiration(Entity host, string id, long? expirationMs) => runtime.Edit(host, id, new(expirationMs, Absolute: true));
}

public sealed partial class EffectStorage
{
    public bool AddDuration(string id, long deltaMs) => Edit(id, new(Add: deltaMs));
    public bool MultiplyDuration(string id, double factor) => Edit(id, new(Factor: factor));
    public bool SetDuration(string id, long? remainingMs) => Edit(id, new(remainingMs));
    public bool SetExpiration(string id, long? expirationMs) => Edit(id, new(expirationMs, Absolute: true));

    private bool Edit(string id, DurationEdit edit)
    {
        GuardMutation();
        return runtime.EditStored(new(owner, id, null, stack, dirty), edit, runtime.Time);
    }
}

internal readonly record struct DurationEdit(long? Value = null, bool Absolute = false, long? Add = null, double? Factor = null)
{
    internal bool Resolve(long now, long anchor, long? end, out long? result)
    {
        result = null;
        if (end <= anchor || (end == null && (Add != null || Factor != null))) return false;
        try
        {
            checked
            {
                long? remaining = Value;
                if (Add is long delta) remaining = end - anchor + delta;
                else if (Factor is double factor)
                {
                    if (!double.IsFinite(factor) || factor < 0) return false;
                    long current = end!.Value - anchor;
                    remaining = factor == 1 ? current : (long)Math.Ceiling(current * factor);
                }
                else if (Absolute) remaining = Value <= now ? 0 : Value - now;
                result = remaining <= 0 ? anchor : anchor + remaining;
                return true;
            }
        }
        catch (OverflowException) { return false; }
    }
}

internal sealed partial class Effects
{
    internal bool Edit(Entity host, string id, DurationEdit edit)
    {
        if (Disabled || active.GetValueOrDefault(host)?.GetValueOrDefault(id) is not {} effect) return false;
        long now = clock();
        if (effect.Link is {} link) return EditStored(link, edit, now);
        long anchor = effect.PausedAt ?? now;
        if (!ResolveDuration(effect, edit, now, out var end, out var rounding)) return false;
        if (effect.Response.Immune && !effect.Grant && end > anchor)
            return RemoveInstance(host, id, "immune");
        if (end != effect.Timer.End || rounding != effect.Rounding)
        {
            effect.Rounding = rounding;
            UpdateTimers([effect], end, anchor, now);
        }
        return true;
    }

    private static bool ResolveDuration(Effect effect, DurationEdit edit, long now, out long? end, out double rounding)
    {
        long anchor = effect.PausedAt ?? now;
        end = null;
        rounding = 0;
        if (effect.Timer.End <= anchor) return false;
        if ((effect.Rate != 1 || effect.Rounding != 0) && !edit.Absolute)
        {
            double? budget = effect.BaseRemaining(now);
            if (edit.Add is long delta) budget += delta;
            else if (edit.Factor is double factor)
            {
                if (!double.IsFinite(factor) || factor < 0) return false;
                budget *= factor;
            }
            else budget = edit.Value;
            if (budget is double remaining)
            {
                double actual = Math.Max(0, remaining) / effect.Rate;
                if (actual >= long.MaxValue || remaining >= long.MaxValue) return false;
                long ms = Effect.CeilMs(actual);
                if (ms > long.MaxValue - anchor) return false;
                end = anchor + ms;
                rounding = Math.Max(0, ms - actual);
            }
            else if (edit.Add != null || edit.Factor != null) return false;
            else end = null;
        }
        else if (!edit.Resolve(now, anchor, effect.Timer.End, out end)) return false;
        return true;
    }

    internal bool EditStored(StorageLink link, DurationEdit edit, long now)
    {
        GuardHostWrite(link.Stack);
        if (Disabled || link.Owner.GetTreeAttribute(EffectStorage.Key) is not {} root ||
            root.GetLong("generation") != Generation || root.GetTreeAttribute("effects") is not {} rows ||
            rows.GetTreeAttribute(link.Id) is not {} row) return false;
        long anchor = row.TryGetLong("pausedAt") ?? now;
        long? old = row.TryGetLong("end");
        if (ItemModifiers.Expired(root, row, anchor) || !edit.Resolve(now, anchor, old, out var end)) return false;
        if (end == old) return true;
        if (end == anchor)
        {
            rows.RemoveAttribute(link.Id);
            if (!rows.Any()) link.Owner.RemoveAttribute(EffectStorage.Key);
            else EffectStorage.Cleanup(root, rows);
        }
        else if (end is long deadline) row.SetLong("end", deadline);
        else row.RemoveAttribute("end");
        ItemModifiers.Invalidate(rows);
        if (links.TryGetValue(link.Owner, out var set))
            UpdateTimers(set.Where(e => e.Link?.Id == link.Id).ToArray(), end, anchor, now);
        if (link.Stack != null) EvaluateItem(link.Stack);
        GearChanged(link.Stack);
        link.Dirty?.Invoke();
        return true;
    }

    private void UpdateTimers(Effect[] targets, long? end, long anchor, long now)
    {
        // Keep the original operation instances, stack order and pulse phase.
        foreach (var e in targets)
        {
            if (e.Link != null) e.Link = e.Link with { End = end };
            e.Timer = e.Timer with { Duration = end - anchor, End = end };
            if (end == anchor) continue;
            Store(e);
            Schedule.Set(e.Wake, e.Due);
        }
        if (end == anchor) { RemoveBatch(targets, "expired"); return; }
        rearm();
        foreach (var e in targets)
            if (Present(e)) notify(new(e.Host, "durationChanged", e.Snapshot(now)));
    }
}
