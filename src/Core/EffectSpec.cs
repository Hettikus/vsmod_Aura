using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Text.RegularExpressions;

namespace Aura;

/// Immutable configuration. Operations are validated by the server's registry on use.
public sealed class EffectSpec
{
    public string Code { get; }
    public string Json { get; }
    private string? preview;
    internal string Preview => preview ??= ItemTooltips.Preview(ToJson());
    internal bool IsBlock { get; }
    internal ActiveLayer[] Continuous { get; }
    internal CastVisuals? TriggerVisuals { get; }
    internal CastVisuals? Visuals { get; }
    public bool? Dispellable { get; }
    public bool PersistThroughDeath { get; }

    public EffectSpec(JObject data)
    {
        try
        {
            if (data["code"]?.Type != JTokenType.String ||
                !Regex.IsMatch(data["code"]!.ToString(), @"^[\w.-]+:[\w.-]+$"))
                throw AuraValidationException.ForField(data, "code", "A qualified domain:name effect code");
            if (data["persistThroughDeath"] is { Type: not JTokenType.Boolean })
                throw AuraValidationException.ForField(data, "persistThroughDeath", "A boolean");
            if (data["dispellable"] is { Type: not JTokenType.Boolean })
                throw AuraValidationException.ForField(data, "dispellable", "A boolean");
            Dispellable = (bool?)data["dispellable"];
            PersistThroughDeath = (bool?)data["persistThroughDeath"] ?? false;
            if (data["target"] != null && (string?)data["target"] != "block")
                throw AuraValidationException.ForField(data, "target", "Omit target or use block");
            IsBlock = data["target"] != null;
            Code = data["code"]!.ToString();
            data = (JObject)Canonical(data);
            Visuals = CastVisuals.Read(data["presentation"]);
            TriggerVisuals = CastVisuals.Read(data["presentation"], "onTrigger");
            Continuous = ActiveLayer.Read(data["presentation"]?["whileActive"],IsBlock);
            Json = data.ToString(Formatting.None);
        }
        catch (Exception ex) when (AuraValidationException.IsInput(ex))
        {
            string? code = data["code"]?.Type == JTokenType.String ? (string?)data["code"] : null;
            throw AuraValidationException.Wrap(ex, data["presentation"] ?? data).Context(code);
        }
    }

    // Vanilla compares the stored JSON as a string. Normalize once, before storage,
    // keeping execution order and leaving the provider's tokens untouched.
    private static JToken Canonical(JToken token, string? field = null)
    {
        if (token is JObject obj)
            return new JObject(obj.Properties().OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => new JProperty(p.Name, Canonical(p.Value, p.Name))));
        if (token is JArray array)
        {
            IEnumerable<JToken> values = array;
            if (field is "tags" or "excludedHostTags" or "excludedTargetTags" or "otherHandTags"
                && array.All(t => t.Type == JTokenType.String))
                values = array.OrderBy(t => (string?)t, StringComparer.Ordinal);
            return new JArray(values.Select(t => Canonical(t)));
        }
        if (token is JValue { Type: JTokenType.Float } number)
        {
            // Only convert whole numbers within the exact integer range of their type.
            switch (number.Value)
            {
                case double d when Math.Abs(d) < 9007199254740992d && Math.Truncate(d) == d:
                    return new JValue((long)d);
                case float f when MathF.Abs(f) < 16777216f && MathF.Truncate(f) == f:
                    return new JValue((long)f);
                case decimal m when m >= long.MinValue && m <= long.MaxValue && decimal.Truncate(m) == m:
                    return new JValue((long)m);
            }
        }
        return token.DeepClone();
    }

    public static EffectSpec Parse(string json)
    {
        try { return new(Read(json)); }
        catch (JsonReaderException ex) { throw AuraValidationException.Syntax(ex); }
    }
    public JObject ToJson() => Read(Json);

    private static JObject Read(string json)
    {
        using var reader = new JsonTextReader(new StringReader(json)) { DateParseHandling = DateParseHandling.None };
        var data = JObject.Load(reader, new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
        if (reader.Read()) throw AuraValidationException.At(data, "One effect object without trailing data");
        return data;
    }
}

internal sealed partial class Catalog
{
    // Compile each independent snapshot locally. A code is a stacking identity,
    // never a key into a cache of rolled values or third-party operation objects.
    internal Definition Compile(EffectSpec spec, bool itemSnapshot = false, bool wearer = false)
    {
        var data = spec.ToJson();
        try { return CompileCore(spec, itemSnapshot, data, wearer); }
        catch (Exception ex) when (AuraValidationException.IsInput(ex))
        {
            throw AuraValidationException.Wrap(ex, data).Context(spec.Code);
        }
    }

    private Definition CompileCore(EffectSpec spec, bool itemSnapshot, JObject data, bool isWearer)
    {
        foreach (var field in data.Properties())
            if (field.Name is not ("code" or "target" or "tags" or "icon" or "iconUV" or "activation" or "wearerEffects" or "duration" or "trigger" or "operations"
                or "reactions" or "charges" or "presentation" or "conditions" or "dispellable" or "persistThroughDeath" or "stacking" or "overflow" or "comparisonValue" or "excludedTargetTags" or "excludedHostTags"))
                throw AuraValidationException.At(field.Value, "A supported specification field");
        EffectSpec[] wearer = [];
        if (data["wearerEffects"] is {} token)
        {
            if (token is not JArray { Count: > 0 } list)
                throw AuraValidationException.ForField(data, "wearerEffects", "Expected a nonempty array of non-nested wearer effects");
            wearer = new EffectSpec[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is not JObject childData)
                    throw AuraValidationException.At(list[i], "A wearer effect object");
                if (childData["wearerEffects"] is {} nested)
                    throw AuraValidationException.At(nested, "Only one level of wearer effects");
                try
                {
                    // Child diagnostics use local paths until they cross this boundary.
                    var child = wearer[i] = new EffectSpec((JObject)childData.DeepClone());
                    if (itemSnapshot) continue;
                    var grant = Compile(child, wearer:true);
                    if (grant.StoredModifier || grant.Wear != null || grant.Lifetime != null ||
                        Definition.IsInstant(grant.Operations[0]) || grant.HostExclusions.Length != 0)
                        throw AuraValidationException.At(child.ToJson(), "A permanent entity wearer effect without host exclusions").Context(child.Code);
                }
                catch (AuraValidationException ex) { throw ex.Context(prefix: list[i].Path); }
            }
        }
        bool block = spec.IsBlock;
        if (!ClientProjection)
            for (int i=0;i<spec.Continuous.Length;i++)
                if (spec.Continuous[i].Visual is ProviderLayer layer)
                    Presentations.Validate(layer,block,(JObject)data["presentation"]!["whileActive"]![i]!);
        if (!block && spec.Continuous.Any(layer => layer.Block))
            throw AuraValidationException.ForField(data, "target", "Block layers require target block");
        if (block)
        {
            if (spec.Continuous.Any(layer => !layer.Block) || spec.Visuals != null || spec.TriggerVisuals != null)
                throw AuraValidationException.ForField(data, "presentation", "Only block layers in whileActive");
            foreach (var field in data.Properties())
                if (field.Name is not ("code" or "target" or "tags" or "duration" or "trigger" or "presentation" or
                    "operations" or "stacking" or "overflow" or "excludedHostTags" or "excludedTargetTags"))
                    throw AuraValidationException.At(field.Value, "Unsupported setting for a block effect");
            if (data["operations"] is JArray { Count: 0 })
                throw AuraValidationException.ForField(data, "operations", "Omit operations or supply block operations");
            if (spec.Continuous.Length == 0 && data["operations"] is not JArray { Count: > 0 })
                throw AuraValidationException.ForField(data, "presentation", "Supply a block layer or block operation");
        }
        var ops = data["operations"] as JArray;
        bool presentationOnly = !block && wearer.Length == 0 && spec.Continuous.Length > 0 &&
            ops is not { Count: > 0 } && data["reactions"] == null;
        if (presentationOnly && ((string?)(data["duration"] as JObject)?["type"] is not ("permanent" or "time") ||
            data["trigger"] is JObject triggerData && (string?)triggerData["type"] != "whileEnabled"))
            throw AuraValidationException.ForField(data,"duration","Presentation-only effects require time or permanent duration and whileEnabled");
        if (ops?.FirstOrDefault(o => o is not JObject) is {} invalid)
            throw AuraValidationException.At(invalid, "An operation object");
        if (data["operations"] is not (null or JArray) || !presentationOnly && !block && wearer.Length == 0 && data["reactions"] == null && ops is not { Count: > 0 })
            throw AuraValidationException.ForField(data, "operations", "Expected an operations array or wearerEffects");
        ops ??= new JArray();
        if (data["stacking"] is not (null or JObject)) throw AuraValidationException.ForField(data, "stacking", "Expected stacking dictionary");
        var permissions = new Dictionary<string, int>();
        foreach (var pair in (JObject?)data["stacking"] ?? new JObject())
        {
            if (pair.Value?.Type != JTokenType.Integer || (double)pair.Value is < 0 or > int.MaxValue ||
                !Regex.IsMatch(pair.Key, @"^([\w.-]+:)?[\w.-]+$"))
                throw AuraValidationException.ForField((JObject)data["stacking"]!, pair.Key, "A tag with a nonnegative integer bonus");
            permissions.Add(pair.Key, (int)pair.Value);
        }
        int same = permissions.GetValueOrDefault("sameEffect");
        permissions.Remove("sameEffect");
        var duration = data["duration"] as JObject;
        if (data["duration"] != null && duration == null) throw AuraValidationException.ForField(data, "duration", "Invalid duration");
        if (duration != null)
        {
            if (duration["type"]?.Type != JTokenType.String)
                throw AuraValidationException.ForField(duration, "type", "instant, permanent, time or durability");
            foreach (var field in duration.Properties())
                if (field.Name != "type" && !((string?)duration["type"] switch {
                    "time" => field.Name is "value" or "unit",
                    "durability" => field.Name is "fraction" or "value", _ => false }))
                    throw AuraValidationException.At(field.Value, "A field supported by this duration");
        }
        bool instant = duration == null || (string?)duration["type"] == "instant";
        if (instant && (same != 0 || permissions.Count > 0 || data["overflow"] != null))
            throw AuraValidationException.At((data["overflow"] ?? data["stacking"])!, "Instant actions cannot occupy stacking slots");
        if (data["icon"] is {} icon && (icon.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)icon)))
            throw AuraValidationException.At(icon, "A nonempty icon path");
        var trigger = data["trigger"];
        if (trigger != null && (trigger is not JObject || trigger["type"]?.Type != JTokenType.String))
            throw AuraValidationException.At(trigger, "A trigger object with a string type");
        bool primary = !instant && trigger != null && (string?)trigger["type"] is not ("whileEnabled" or "interval" or "onHitReceived");
        if (!primary && trigger is JObject t && (string?)t["type"] != "onHitReceived")
            foreach (var field in t.Properties())
                if (field.Name != "type" && ((string?)t["type"] != "interval" || field.Name is not ("value" or "unit" or "missedExecution")))
                    throw AuraValidationException.At(field.Value, "A field supported by this trigger");
        string? kind = trigger == null ? instant ? "onApply" : "whileEnabled" : (string?)trigger["type"];
        if (block && (kind != "whileEnabled" || instant || (string?)duration?["type"] == "durability"))
            throw AuraValidationException.ForField(data, "duration", "Block effects require permanent or time duration and whileEnabled");
        Period? interval = kind switch
        {
            "whileEnabled" or "onHitReceived" when !instant => null,
            _ when primary => null,
            "onApply" when instant => null,
            "interval" when !instant && ((string?)trigger!["missedExecution"] ?? "skip") == "skip"
                => Definition.ReadPeriod(trigger),
            _ => throw AuraValidationException.ForField((JObject)trigger!, kind == "interval" ? "missedExecution" : "type", "A trigger compatible with the duration and missedExecution skip")
        };
        Period? lifetime = instant ? null : (string?)duration!["type"] switch
        {
            "permanent" or "durability" => null,
            "time" => Definition.ReadPeriod(duration),
            _ => throw AuraValidationException.ForField(duration!, "type", "instant, permanent, time or durability")
        };
        var reactions = !primary && data["reactions"] == null ? Array.Empty<Reaction>() : ReadReactions(data,primary,instant,isWearer);
        bool marker = presentationOnly || primary || reactions.Length > 0 && ops.Count == 0;
        if (marker && (interval.HasValue || wearer.Length > 0))
            throw AuraValidationException.ForField(data,"operations","Reactions require a lasting entity or wearer child");
        List<HostOperation>? hostOps = null;
        IAuraOperation[] operations = marker ? [new ReactionMarker()] : ops.Cast<JObject>().Select((settings,index) =>
        {
            string? type = settings["type"]?.Type == JTokenType.String ? (string?)settings["type"] : null;
            try
            {
                if (type == null || !factories.TryGetValue(type, out var factory))
                {
                    // A client can render the native layers of a server-validated row
                    // without installing or running the provider's gameplay code.
                    if (itemSnapshot && ClientProjection && type != null && !type.StartsWith("aura:",StringComparison.Ordinal)
                        && type.Contains(':') && Definition.ValidTag(type))
                        return block ? (IAuraOperation)new ProjectedBlock() : new ProjectedItem();
                    throw AuraValidationException.ForField(settings, "type", "A registered operation type");
                }
                var operation = factory();
                if (operation is IAuraCombatReaction)
                    throw AuraValidationException.ForField(settings,"type","Use this action inside a combat or healing reaction");
                if (block ? operation is not (EmitLight or IAuraBlockOperation) : operation is IAuraBlockOperation)
                    throw AuraValidationException.ForField(settings, "type", block
                        ? "Expected emitLight or a block operation" : "Block operations require target block");
                if (interval.HasValue && operation is ModifyHealth or ModifyHealthPercent)
                    operation = new HealthPulse((IInstantOperation)operation);
                if (settings["scaling"] != null && type.StartsWith("aura:", StringComparison.Ordinal) &&
                    operation is not (ModifyStat or ModifyItemStat or ModifyEntityProperty or ScaledMultiplier or MovementModifier))
                    throw AuraValidationException.ForField(settings, "scaling", "An operation supporting scaling");
                if (block && operation is EmitLight light) light.ConfigureBlock(settings);
                else operation.Configure(settings, interval.HasValue);
                if (operation is HidePlayerShape hide) ResolveParts(hide, settings);
                if (operation is IAuraBlockOperation || operation is IAuraItemOperation and not (ModifyItemStat or SilentArmor))
                    (hostOps ??= []).Add(new(index,type,operation));
                return operation;
            }
            catch (Exception ex) when (AuraValidationException.IsInput(ex))
            {
                throw AuraValidationException.Wrap(ex, settings).Context(operation: type);
            }
        }).ToArray();
        if (instant && operations.Length != 1)
            throw AuraValidationException.ForField(data, "operations", "Exactly one operation for an instant effect");
        for (int i = 0; i < operations.Length; i++)
            if (Definition.IsInstant(operations[i]) != instant)
                throw AuraValidationException.At(ops[i], instant ? "An instant operation or a lasting duration" :
                    "A lasting operation or an instant duration").Context(operation: (string?)ops[i]["type"]);
        var hit = kind == "onHitReceived" ? HitRule.Read(trigger!, data["charges"],wearer:isWearer) : null;
        if (hit != null ? operations is not [Deflect] :
            operations.Any(o => o is Deflect) || reactions.Length == 0 && (data["charges"] != null || spec.TriggerVisuals != null))
            throw AuraValidationException.ForField(data, hit == null && data["charges"] != null ? "charges" :
                hit == null && spec.TriggerVisuals != null ? "presentation" : "operations",
                "onHitReceived requires exactly one deflect operation. Charges and onTrigger require reactions or deflection");
        var wear = (string?)duration?["type"] == "durability" ? WearDuration.Read(duration!) : null;
        if (operations.Any(o => o is IAuraItemOperation) && operations.Any(o => o is not IAuraItemOperation))
            throw AuraValidationException.ForField(data, "operations", "Use separate item and entity specifications");
        bool stored = block || operations.Length == 0 || operations[0] is IAuraItemOperation;
        if (stored && interval.HasValue)
            throw AuraValidationException.ForField(data,"trigger","Stored modifiers require whileEnabled");
        if (stored && reactions.Length > 0)
            throw AuraValidationException.ForField(data,"reactions","Place reactions inside wearerEffects");
        if (wearer.Length > 0 && (!stored || interval != null))
            throw AuraValidationException.ForField(data, "wearerEffects", "wearerEffects require a lasting item parent without an interval");
        if (data["activation"] != null && wearer.Length == 0)
            throw AuraValidationException.ForField(data, "activation", "activation belongs on an item with wearerEffects");
        if (data["overflow"] is { Type: not JTokenType.String } badPolicy)
            throw AuraValidationException.At(badPolicy, "A stacking overflow policy");
        string? policy = (string?)data["overflow"];
        if (spec.Continuous.Length>0 && (instant || spec.Continuous.Any(l => (l.Block || l.Tool!=null || l.Visual is ItemAppearance)!=stored)))
            throw AuraValidationException.ForField(data, "presentation", "Active layers require a lasting effect and matching entity or item attachment");
        if (stored && spec.Visuals != null) throw AuraValidationException.ForField(data, "presentation", "Cast visuals require an entity recipient");
        if (stored && policy is not (null or "suppress"))
            throw AuraValidationException.ForField(data, "overflow", "Stored modifiers support suppress overflow");
        if (policy != null && policy is not ("refresh" or "replaceOldest" or "replaceNewest" or
            "replaceWeakest" or "replaceShortest" or "reject" or "suppress"))
            throw AuraValidationException.ForField(data, "overflow", "refresh, replaceOldest, replaceNewest, replaceWeakest, replaceShortest, reject or suppress");
        float? rating = data["comparisonValue"] is {} n ? Definition.Number(n) : null;
        if (policy == "replaceWeakest" && rating == null) throw AuraValidationException.ForField(data, "comparisonValue", "A numeric comparisonValue for replaceWeakest");
        if (operations.OfType<ModifyStackLimit>().Any() &&
            (permissions.Count > 0 || same > 0 || operations.OfType<ModifyStackLimit>().Any(m => !m.ByTag && m.Code == spec.Code)))
            throw AuraValidationException.ForField(data, "stacking", "Capacity providers must be independent of the limits they supply");
        var rules = new StackRules(new(null, same, policy ?? "refresh"),
            permissions.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new StackRule(p.Key, p.Value,
                policy is null or "refresh" ? "replaceOldest" : policy)).ToArray(), rating);
        var conditions = Condition.Read(data["conditions"], operations);
        var countConditions = conditions.SelectMany(c => c.CountKeys).Distinct().ToArray();
        var countScales = operations.Select(Scaling.Of).Where(s => s?.Input.Counter != null)
            .Select(s => s!.Input.Counter!.Value).Distinct().ToArray();
        var statScales = operations.Select(Scaling.Of).Where(s => s?.Source == "stat").Select(s => s!.Input).ToArray();
        var statKeys = conditions.SelectMany(c => c.StatKeys).Concat(statScales.SelectMany(s => s.StatKeys)).Distinct().ToArray();
        // A count-driven stat can also feed a condition on an effect being counted.
        string[] outputs = statKeys.Length == 0 && countConditions.Length == 0 && countScales.Length == 0 ? [] : operations.Select(op => op switch
        {
            ModifyStat stat => stat.Stat,
            ModifyMaxHealth => "maxhealthExtraPoints",
            _ => null
        }).OfType<string>().Distinct().ToArray();
        foreach (string output in outputs)
            if (statKeys.Contains(output))
                throw AuraValidationException.ForField(data, "operations", $"Cannot read and modify the same stat '{output}'");
        var conditionKeys = conditions.SelectMany(c => c.ExternalKeys).Distinct().ToArray();
        var scaleKeys = operations.SelectMany(op => Scaling.Of(op)?.Input.ExternalKeys ?? []).Distinct().ToArray();
        return new(spec, Definition.TagsOf(data["tags"]), Definition.TagsOf(data["excludedTargetTags"]),
            Definition.TagsOf(data["excludedHostTags"]), (string?)data["icon"], lifetime, interval, operations, rules)
        {
            PatchFailure = GameHooks.Patches.Blocker(data),
            HostOperations = hostOps?.ToArray() ?? [],
            Reactions = reactions, LifecycleRules = reactions.Length < 2 ? reactions :
                reactions.OrderByDescending(r => r.Filter.Priority).ToArray(),
            Activation = Activation.Read(data["activation"]), Hit = hit, WearerEffects = wearer, IconUV = IconRegion.Read(data), Wear = wear, Conditions = conditions,
            ConsumesHost = hit?.ConsumeHost == true || Array.Exists(reactions,static r => r.Filter.ConsumeHost),
            Environmental = conditions.Any(c => c.Environmental), AltitudeCondition = conditions.Any(c => c.UsesAltitude),
            MovementMask = MovementConditions.Mask(conditions),
            CountConditions = countConditions, CountScales = countScales,
            StatKeys = statKeys, StatScales = statScales, StatOutputs = outputs,
            ExternalConditions = conditionKeys, ExternalScaling = scaleKeys,
            ExternalKeys = conditionKeys.Union(scaleKeys).ToArray()
        };
    }
}
