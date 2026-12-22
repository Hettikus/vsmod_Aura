using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace Aura;

/// Immutable configuration. Operations are validated by the server's registry on use.
public sealed class EffectSpec
{
    public string Code { get; }
    public string Json { get; }
    public bool? Dispellable { get; }
    public bool PersistThroughDeath { get; }

    public EffectSpec(JObject data)
    {
        if (data["code"]?.Type != JTokenType.String ||
            !Regex.IsMatch(data["code"]!.ToString(), @"^[\w.-]+:[\w.-]+$"))
            throw new ArgumentException("Expected a qualified effect code");
        if (data["persistThroughDeath"] is { Type: not JTokenType.Boolean })
            throw new ArgumentException("persistThroughDeath must be a boolean");
        if (data["dispellable"] is { Type: not JTokenType.Boolean })
            throw new ArgumentException("dispellable must be a boolean");
        Dispellable = (bool?)data["dispellable"];
        PersistThroughDeath = (bool?)data["persistThroughDeath"] ?? false;
        Code = data["code"]!.ToString();
        Json = data.ToString(Formatting.None);
    }

    public static EffectSpec Parse(string json) => new(Read(json));
    public JObject ToJson() => Read(Json);

    private static JObject Read(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw new ArgumentException("Unexpected data after effect");
        return data;
    }
}

internal sealed partial class Catalog
{
    // Compile each independent snapshot locally. A code is a stacking identity,
    // never a key into a cache of rolled values or third-party operation objects.
    internal Definition Compile(EffectSpec spec)
    {
        var data = spec.ToJson();
        foreach (var field in data.Properties())
            if (field.Name is not ("code" or "tags" or "icon" or "duration" or "trigger" or "operations"
                or "conditions" or "dispellable" or "persistThroughDeath" or "stacking" or "overflow" or "comparisonValue" or "excludedTargetTags" or "excludedHostTags"))
                throw new ArgumentException($"Unknown specification field {field.Name}");
        if (data["operations"] is not JArray { Count: > 0 } ops || ops.Any(o => o is not JObject))
            throw new ArgumentException("Expected an operations array");
        if (data["stacking"] is not (null or JObject)) throw new ArgumentException("Expected stacking dictionary");
        var permissions = new Dictionary<string, int>();
        foreach (var pair in (JObject?)data["stacking"] ?? new JObject())
        {
            if (pair.Value?.Type != JTokenType.Integer || (int)pair.Value < 0 ||
                !Regex.IsMatch(pair.Key, @"^([\w.-]+:)?[\w.-]+$"))
                throw new ArgumentException($"Invalid stacking entry {pair.Key}");
            permissions.Add(pair.Key, (int)pair.Value);
        }
        int same = permissions.GetValueOrDefault("sameEffect");
        permissions.Remove("sameEffect");
        var duration = data["duration"] as JObject;
        if (data["duration"] != null && duration == null) throw new ArgumentException("Invalid duration");
        bool instant = duration == null || (string?)duration["type"] == "instant";
        if (instant && (same != 0 || permissions.Count > 0 || data["overflow"] != null))
            throw new ArgumentException("Instant actions cannot occupy stacking slots");
        if (data["icon"] is { Type: not JTokenType.String }) throw new ArgumentException("Invalid icon");
        var trigger = data["trigger"];
        string? kind = trigger == null ? instant ? "onApply" : "whileEnabled" : (string?)trigger["type"];
        Period? interval = kind switch
        {
            "whileEnabled" when !instant => null,
            "onApply" when instant => null,
            "interval" when !instant && ((string?)trigger!["missedExecution"] ?? "skip") == "skip"
                => Definition.ReadPeriod(trigger),
            _ => throw new ArgumentException("Unsupported trigger or missed execution policy")
        };
        Period? lifetime = instant ? null : (string?)duration!["type"] switch
        {
            "permanent" or "durability" => null,
            "time" => Definition.ReadPeriod(duration),
            _ => throw new ArgumentException("Unsupported duration")
        };
        var operations = ops.Cast<JObject>().Select(settings =>
        {
            string type = (string?)settings["type"] ?? "";
            if (!factories.TryGetValue(type, out var factory)) throw new ArgumentException($"Unknown operation {type}");
            var operation = factory();
            if (interval.HasValue && operation is ModifyHealth or ModifyHealthPercent)
                operation = new HealthPulse((IInstantOperation)operation);
            if (settings["scaling"] != null && type.StartsWith("aura:", StringComparison.Ordinal) &&
                operation is not (ModifyStat or ModifyItemStat or ModifyEntityProperty)) throw new ArgumentException("Unsupported scaling operation");
            operation.Configure(settings, interval.HasValue);
            return operation;
        }).ToArray();
        if (operations.Any(op => Definition.IsInstant(op) != instant) || (instant && operations.Length != 1))
            throw new ArgumentException("Instant effects require one onApply operation");
        var wear = (string?)duration?["type"] == "durability" ? WearDuration.Read(duration!) : null;
        if (operations.Any(o => o is IItemOperation) && operations.Any(o => o is not IItemOperation))
            throw new ArgumentException("Use separate item and entity specifications");
        string? policy = (string?)data["overflow"];
        if (operations[0] is IItemOperation && policy is not (null or "suppress"))
            throw new ArgumentException("Stored item modifiers support suppress overflow");
        if (policy != null && policy is not ("refresh" or "replaceOldest" or "replaceNewest" or
            "replaceWeakest" or "replaceShortest" or "reject" or "suppress"))
            throw new ArgumentException("Invalid overflow");
        float? rating = data["comparisonValue"] is {} n ? Definition.Number(n) : null;
        if (policy == "replaceWeakest" && rating == null) throw new ArgumentException("Missing comparisonValue");
        if (operations.OfType<ModifyStackLimit>().Any() &&
            (permissions.Count > 0 || same > 0 || operations.OfType<ModifyStackLimit>().Any(m => !m.ByTag && m.Code == spec.Code)))
            throw new ArgumentException("Capacity providers must be independent of the limits they supply");
        var rules = new StackRules(new(null, same, policy ?? "refresh"),
            permissions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new StackRule(p.Key, p.Value,
                policy is null or "refresh" ? "replaceOldest" : policy)).ToArray(), rating);
        return new(spec, Definition.TagsOf(data["tags"]), Definition.TagsOf(data["excludedTargetTags"]),
            Definition.TagsOf(data["excludedHostTags"]), (string?)data["icon"], lifetime, interval, operations, rules) { Wear = wear, Conditions = Condition.Read(data["conditions"], operations) };
    }
}
