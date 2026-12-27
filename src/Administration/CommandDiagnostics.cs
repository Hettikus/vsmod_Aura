using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed partial class Effects
{
    internal Effect[] Inspect(Entity host)
    {
        long now = clock();
        return active.TryGetValue(host, out var map)
            ? map.Values.Where(e => !e.Expired(now)).OrderBy(e => e.CommandId).ToArray() : [];
    }

    internal string Status()
    {
        long now = clock();
        var effects = active.Values.SelectMany(m => m.Values).Where(e => !e.Expired(now)).ToArray();
        return $"Aura {(Disabled ? "disabled" : "enabled")} | {catalog.RegisteredTypes.Count()} operation types | {active.Count} loaded recipients\n" +
            $"{effects.Count(e=>e.Count>0)} active, {effects.Count(e=>e.Enabled && e.Count==0)} suppressed, {effects.Count(e=>!e.Enabled)} disabled\n" +
            $"{effects.Count(e=>e.Link!=null)} links, {Cycles(effects).Length} circular groups, {Schedule.Count} scheduled callbacks\n" +
            $"Polling {pollingEnabled} ({PollCount()} scheduled recipients), entity properties {propertiesEnabled}, action speed {actionSpeedEnabled}, stepping {steppingEnabled}, climbing {climbingEnabled}, velocity fall damage {VelocityFallDamage}";
    }

    private int PollCount() => positions?.Count ?? 0;

    internal string ScheduleReport(bool reset)
    {
        if (reset && Schedule.Timing != null) Schedule.Timing = new();
        string next = Schedule.First is long due ? $"{Math.Max(0,due-clock())} ms" : "none";
        return $"{Schedule.Count} callbacks at {Schedule.DistinctTimes} deadlines, including {PollCount()} polls. Next in {next}.\n" +
            (Schedule.Timing?.ToString() ?? "Timing off. Turn on EnableTimingDiagnostics in Aura server settings.");
    }

    internal static string[] Cycles(IEnumerable<Effect> effects) =>
        effects.Where(e => e.Enabled).Select(e => e.StatCycle ?? e.CountCycle ?? (e.MeetsConditions ? e.Cycle : null))
            .OfType<string>().Distinct().ToArray();

    internal string Conditions(Effect e)
    {
        var conditions = e.Definition.Conditions;
        if (e.StatCycle != null) return "Circular stat inputs: " + e.StatCycle;
        if (e.CountCycle != null) return "Circular " + e.CountCycle;
        if (!e.Definition.ScalesReady(e.Stats)) return "Unavailable stat scaling input.";
        if (conditions.Length == 0) return "No activation conditions.";
        var rows = (JArray)e.Definition.Spec.ToJson()["conditions"]!;
        var lines = new List<string> { $"Current gate {(e.MeetsConditions ? "open" : "closed")}. Live checks below." };
        var sample = pollingEnabled ? new EnvironmentSample() : null;
        var counts = ReadCounts(e.Host, e.Definition, e);
        void Describe(Condition condition, JToken row, int depth)
        {
            string indent = new(' ',depth*2);
            if (condition.Children.Length == 0)
            {
                bool pass = condition.Test(e.Host, e.Link?.Stack, sample, counts:counts);
                lines.Add($"{indent}{(pass ? "PASS" : "FAIL")} {row.ToString(Formatting.None)}");
                return;
            }
            string group = row["any"] != null ? "any" : "all";
            lines.Add(indent + group);
            for (int i=0;i<condition.Children.Length;i++) Describe(condition.Children[i],row[group]![i]!,depth+1);
        }
        for (int i=0;i<conditions.Length;i++) Describe(conditions[i],rows[i],0);
        return string.Join("\n",lines);
    }
}

internal static class CommandDiagnostics
{
    internal static string Lines(IEnumerable<string> lines, string empty="No matching entries.")
    {
        string result = string.Join("\n",lines);
        return result.Length == 0 ? empty : result;
    }

    internal static string Time(long? ms) => ms is long t ? $"{t / 1000d:0.###}s" : "permanent";

    internal static string Summary(Effect e,long now)
    {
        string state = !e.Enabled ? "disabled" : e.PausedAt != null ? "paused" :
            e.Definition.PatchFailure is {} failure ? $"suppressed ({failure})" :
            e.StatCycle != null ? "suppressed (stat cycle)" :
            e.CountCycle != null ? "suppressed (effect count cycle)" :
            e.Response.Immune ? "suppressed (immunity)" : !e.MeetsConditions ? "suppressed (conditions)" :
            !e.Reserved ? "suppressed (stack limit)" : "active";
        return $"[{e.CommandId}] {e.Definition.Code}  {Time(e.Remaining(now))}  {state}";
    }

    internal static string Info(Effect e, long now, bool admin, int stacks)
    {
        var status = e.Snapshot(now);
        var lines = new List<string> {
            Summary(e,now), $"Tier {e.Tier}, stacks {stacks}/{e.Limit}, tags {string.Join(", ",status.Tags)}",
            $"Magnitude {status.MagnitudeFactor:G5}x (instance {status.InstanceMagnitude:G5}x), base time {Time(status.BaseRemainingMs)}, rate {status.DurationRate:G5}x",
            $"Dispellable {status.Spec.Dispellable ?? (!e.Grant && e.Timer.End.HasValue)}, persists through death {status.Spec.PersistThroughDeath}"
        };
        if (e.Timer.Interval is long interval)
            lines.Add($"Interval {Time(interval)}, next pulse {(e.Count>0 ? Time(Math.Max(0,(e.Timer.Next ?? now)-(e.PausedAt ?? now))) : "inactive")}");
        if (!admin) return string.Join("\n",lines);
        lines.Add($"ID {e.Id} | source {e.Source} | {(e.Link!=null ? "link "+e.Link.Id : e.Grant ? "grant" : "independent")}");
        if (e.Origin is {} origin) lines.Add($"Origin {origin.HostType} {origin.HostCode}");
        var spec = status.Spec.ToJson();
        if (spec["reactions"] is {} reactions) lines.Add(reactions.ToString(Formatting.None));
        foreach (var op in (spec["operations"] as JArray ?? []).Cast<JObject>())
        {
            string detail = op.ToString(Formatting.None);
            if (op["valueFrom"] == null && (string?)op["type"] is "aura:modifyHealth" or "aura:modifyHealthPercent" or "aura:modifyTemporalStabilityPercent")
            {
                double amount = (double)(op["value"] ?? op["percent"])!;
                detail += $" → {amount*status.MagnitudeFactor:G6}{(op["percent"]!=null ? "%" : " HP")} before recipient modifiers";
            }
            lines.Add(detail);
        }
        return string.Join("\n",lines);
    }

    internal static string Stats(Entity target)
    {
        var lines = new List<string>();
        foreach (var stat in target.Stats)
        foreach (var entry in stat.Value.ValuesByKey)
            if (entry.Key.StartsWith("aura-",StringComparison.Ordinal))
                lines.Add($"{stat.Key} {entry.Value.Value:+0.######;-0.######;0} (blended {stat.Value.GetBlended():G6}) {entry.Key}");
        return Lines(lines);
    }

    internal static string Defenses(Effect[] effects,long now)
    {
        var lines = new List<string>();
        foreach (var e in effects.Where(e=>e.Count>0))
        foreach (var op in (e.Definition.Spec.ToJson()["operations"] as JArray ?? []).Cast<JObject>())
            if ((string?)op["type"] is "aura:effectImmunity" or "aura:effectResistance" or "aura:damageResistance"
                or "aura:damageImmunity" or "aura:damageReduction" or "aura:healingMultiplier")
                lines.Add($"{Summary(e,now)} {e.Source} {op.ToString(Formatting.None)} (factor {e.Response.Magnitude:G5})");
        return Lines(lines);
    }

    internal static string Attribute(Entity target, ItemStack? stack, string source, string key)
    {
        if (source is not ("watchedAttribute" or "entityAttribute" or "stackAttribute" or "collectibleAttribute"))
            throw new ArgumentException("Expected watchedAttribute, entityAttribute, stackAttribute or collectibleAttribute");
        var input = NumericInput.Read(new JObject { ["source"]=source, ["key"]=key }, true);
        if (!input.TryAttribute(target, stack, out var value)) return "Source unavailable or invalid parent type.";
        return $"{source}.{key} = " + (value switch
        {
            IAttribute attr => $"{attr.GetType().Name} {attr.ToJsonToken()}",
            JToken token => $"{token.Type} {token.ToString(Formatting.None)}",
            _ => "missing"
        });
    }

    internal static string Stored(StoredEffect entry,long now) =>
        $"[{entry.Id}] {entry.Spec.Code} {(entry.Enabled ? "enabled" : "disabled")} storage {Time(entry.ExpiresAtMs-now)}" +
        (entry.Charges is double charges ? $", charges {charges:G6}" : "") +
        (entry.RemainingWear is double wear ? $", wear {wear:G6}" : "");
}
