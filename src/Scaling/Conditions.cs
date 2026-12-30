using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

// Per recipient, never on a shared definition. New branches read lazily on first use.
internal sealed class EnvironmentSample
{
    internal ExternalValues? External;
    internal MovementState? Movement;
    private readonly Dictionary<string, double> numbers = new();
    private string? liquid;
    internal void Reset() { numbers.Clear(); liquid = null; }
    internal double Read(NumericInput input, Entity host) =>
        input.Source == "external" ? input.ExternalValue(External) :
        numbers.TryGetValue(input.Source, out double n) ? n : numbers[input.Source] = input.Value(host, null);

    internal string? Liquid(Entity host)
    {
        if (liquid != null) return liquid;
        if (host.World?.BlockAccessor is not {} blocks || host.Properties == null) return null;
        var pos = host.Pos;
        double y = pos.Y + (host.Swimming ? host.Properties.SwimmingEyeHeight : host.Properties.EyeHeight);
        var eye = new BlockPos((int)Math.Floor(pos.X + host.LocalEyePos.X), (int)Math.Floor(y),
            (int)Math.Floor(pos.Z + host.LocalEyePos.Z), pos.Dimension);
        var block = blocks.GetBlock(eye, BlockLayersAccess.FluidOrSolid);
        if (block == null) return null;
        // Match the liquid surface check in BehaviorBreathe, independent of oxygen effects.
        return liquid = block.IsLiquid() && block.LiquidLevel / 7f > y - Math.Floor(y)
            ? block.GetLiquidCode(blocks, eye) ?? "" : "";
    }
}

internal sealed class Condition
{
    private NumericInput? input;
    private AttributeComparison? comparison;
    private bool negate;
    private double min, max;
    private string source = "";
    private string[] keys = [];
    private bool expected, any;
    private Condition[] children = [];
    internal Condition[] Children => children;
    internal IEnumerable<CountKey> CountKeys => children.Length > 0 ? children.SelectMany(c => c.CountKeys)
        : input?.Counter is {} key ? [key] : [];
    internal bool FromStack { get; private init; }
    internal IEnumerable<string> StatKeys => children.Length > 0 ?
        children.SelectMany(c => c.StatKeys) : input?.StatKeys ?? [];
    internal IEnumerable<string> ExternalKeys => children.Length > 0 ?
        children.SelectMany(c => c.ExternalKeys) : input?.ExternalKeys ?? [];
    internal bool UsesAltitude => input?.Source == "altitude" || children.Any(c => c.UsesAltitude);
    internal MovementState MovementMask { get; private init; }
    internal bool Environmental => Polled && (children.Length == 0
        ? source != "movement" && input?.Source is not ("altitude" or "external") : children.Any(c => c.Environmental));
    internal bool Polled { get; private init; }
    internal string[] WatchKeys { get; private init; } = [];

    internal bool DependsOn(string? key)
    {
        if (input?.Source == "entityAttribute") return input.DependsOn(key);
        foreach (var child in children) if (child.DependsOn(key)) return true;
        return false;
    }

    internal static Condition[] Read(JToken? token, IAuraOperation[] ops, bool watchedOnly = false)
    {
        if (token == null) return [];
        if (token is not JArray rows) throw AuraValidationException.At(token, "A conditions array");
        if (watchedOnly && rows.Count == 0) throw AuraValidationException.At(token, "At least one entity filter condition");
        return rows.Select(row => Parse(row, ops, 0, watchedOnly)).ToArray();
    }

    private static double Bound(JToken? value, double fallback) => value == null ? fallback :
        value.Type is JTokenType.Float or JTokenType.Integer && double.IsFinite((double)value)
        ? (double)value : throw AuraValidationException.At(value, "A finite condition bound");

    private static string[] Codes(JToken? token)
    {
        if (token?.Type == JTokenType.String) token = new JArray(token.DeepClone());
        if (token is not JArray { Count: > 0 } list ||
            list.Any(t => t.Type != JTokenType.String || string.IsNullOrWhiteSpace((string?)t)))
            throw new ArgumentException("Expected a code or a nonempty array of codes");
        return list.Select(t => (string)t!).Distinct().ToArray();
    }

    private static Condition Parse(JToken row, IAuraOperation[] ops, int depth, bool watchedOnly)
    {
        try { return ParseCore(row, ops, depth, watchedOnly); }
        catch (Exception ex) when (AuraValidationException.IsInput(ex) && ex is not AuraValidationException)
        { throw AuraValidationException.At(row, ex.Message, ex); }
    }

    private static Condition ParseCore(JToken row, IAuraOperation[] ops, int depth, bool watchedOnly)
    {
        if (row is not JObject obj || depth > 16) throw new ArgumentException("Invalid or overly nested condition");
        if (obj["any"] != null || obj["all"] != null)
        {
            if (obj.Count != 1 || (obj["any"] ?? obj["all"]) is not JArray { Count: > 0 } items)
                throw new ArgumentException("Use one nonempty any or all array");
            var parts = items.Select(t => Parse(t, ops, depth + 1, watchedOnly)).ToArray();
            return new() { children = parts, any = obj["any"] != null, FromStack = parts.Any(c => c.FromStack),
                MovementMask = MovementConditions.Mask(parts),
                Polled = parts.Any(c => c.Polled), WatchKeys = parts.SelectMany(c => c.WatchKeys).Distinct().ToArray() };
        }
        if (obj["source"]?.Type != JTokenType.String) throw AuraValidationException.ForField(obj, "source", "Expected a condition source");
        string source = (string)obj["source"]!;
        // Entity filters also run on remote creatures in the viewing client.
        if (watchedOnly && source is not ("watchedAttribute" or "healthPercent" or "saturationPercent" or
            "bodyTemperature" or "temporalStability" or "generation"))
            throw AuraValidationException.ForField(obj, "source", "A watched attribute or watched entity shortcut");
        if (obj["negate"] is { Type: not JTokenType.Boolean }) throw AuraValidationException.ForField(obj, "negate", "Expected boolean negate");
        bool negate = (bool?)obj["negate"] ?? false;
        if (source == "movement")
        {
            if (ops.Length == 0 || ops[0] is IAuraItemOperation)
                throw AuraValidationException.ForField(obj, "source", "Movement requires an entity recipient");
            if (obj["value"]?.Type != JTokenType.Boolean)
                throw AuraValidationException.ForField(obj, "value", "A boolean movement state");
            foreach (var p in obj.Properties())
                if (p.Name is not ("source" or "key" or "value" or "negate"))
                    throw AuraValidationException.At(p.Value, "A movement condition field");
            return new() { source = source, MovementMask = MovementConditions.Key(obj),
                expected = (bool)obj["value"]! != negate, Polled = true };
        }
        if (source is "underwater" or "trait" or "characterClass")
        {
            bool water = source == "underwater";
            if ((ops.Length == 0 || ops[0] is IAuraItemOperation) || obj["value"]?.Type != JTokenType.Boolean ||
                obj.Properties().Any(p => p.Name is not ("source" or "value" or "negate") && p.Name != (water ? "liquids" : "key")))
                throw new ArgumentException("Expected a boolean condition for an entity");
            return new() { source = source, expected = (bool)obj["value"]! != negate, Polled = water,
                keys = water ? obj["liquids"] == null ? ["water","saltwater","boilingwater"] : Codes(obj["liquids"]) : Codes(obj["key"]),
                WatchKeys = water ? [] : source == "trait" ? ["characterClass","extraTraits"] : ["characterClass"] };
        }
        AttributeComparison? comparison = null;
        if (obj["min"] != null || obj["max"] != null)
        {
            if (obj.Properties().Any(p => p.Name is not ("source" or "key" or "relativeTo" or "min" or "max" or "negate")))
                throw new ArgumentException("Cannot combine bounds with another comparison");
        }
        else if (source is "watchedAttribute" or "entityAttribute" or "stackAttribute" or "collectibleAttribute")
            comparison = new AttributeComparison(obj);
        else throw new ArgumentException("Expected min or max");
        var input = NumericInput.Read(obj, true);
        var c = new Condition { input = input, comparison = comparison, negate = negate, FromStack = input.FromStack, Polled = input.Polled,
            WatchKeys = input.WatchKeys, min = Bound(obj["min"], double.NegativeInfinity),
            max = Bound(obj["max"], double.PositiveInfinity) };
        if (c.min > c.max) throw AuraValidationException.ForField(obj, "max", "A maximum greater than or equal to min");
        if (!watchedOnly && (ops.Length == 0 || ops[0] is IAuraItemOperation) && (!c.FromStack || (input.Source == "durability" &&
            ops.OfType<ModifyItemStat>().Any(op => op.Stat == "maxDurability"))))
            throw new ArgumentException("Item conditions require item inputs and cannot depend on their own max durability");
        return c;
    }

    // Fold item leaves on consumption. Null means the surviving subtree still depends on the recipient.
    internal bool? Sample(JToken row, ItemStack stack)
    {
        if (!FromStack) return null;
        if (children.Length == 0) return Test(null, stack);
        var items = (JArray)row[any ? "any" : "all"]!;
        for (int i = children.Length - 1; i >= 0; i--)
        {
            if (children[i].Sample(items[i], stack) is not bool result) continue;
            if (result == any) return any;
            items.RemoveAt(i);
        }
        return items.Count == 0 ? !any : null;
    }

    internal bool Test(Entity? host, ItemStack? stack, EnvironmentSample? sample = null, StatSample? stats = null,
        CountSample? counts = null)
    {
        if (children.Length != 0)
        {
            foreach (var child in children)
                if (child.Test(host, stack, sample, stats, counts) == any) return any;
            return !any;
        }
        if (Polled && (sample == null || host == null)) return false;
        if (source == "movement")
        {
            if (host is not EntityAgent agent) return false;
            var state = sample!.Movement ??= MovementConditions.Read(agent);
            return ((state & MovementMask) != 0) == expected;
        }
        if (input != null)
        {
            if (comparison != null) return comparison.Test(input, host, stack, negate);
            double n = input.Counter is {} counter ? counts?.Get(counter) ?? double.NaN :
                input.Source == "stat" && host != null
                ? input.StatValue(stats ?? new StatSample(host, input.StatKeys))
                : Polled ? sample!.Read(input, host!) : input.Value(host, stack);
            return double.IsFinite(n) && (n >= min && n <= max) != negate;
        }
        if (source == "underwater") return sample!.Liquid(host!) is {} liquid && keys.Contains(liquid) == expected;
        if (host is not EntityPlayer || host.WatchedAttributes.GetString("characterClass") is not { Length: > 0 } code)
            return false;
        if (source == "characterClass") return keys.Contains(code) == expected;
        var extra = host.WatchedAttributes.GetStringArray("extraTraits");
        if (extra != null && keys.Any(extra.Contains)) return expected;
        var system = host.Api?.ModLoader?.GetModSystem<CharacterSystem>();
        if (system == null || !system.characterClassesByCode.TryGetValue(code, out var cls)) return false;
        return (cls.Traits != null && keys.Any(cls.Traits.Contains)) == expected;
    }
}

internal sealed partial class Effects
{
    private static int? FailedCondition(Definition def, Entity host, ItemStack? stack, EnvironmentSample? sample, StatSample? stats,
        CountSample? counts)
    {
        for (int i = 0; i < def.Conditions.Length; i++)
            if (!def.Conditions[i].Test(host, stack, sample, stats, counts)) return i;
        return null;
    }

    private bool OperationsEnabled(Definition def) => !def.SwitchableOnly ||
        (propertiesEnabled && def.HasProperties) || (actionSpeedEnabled && def.HasActionSpeed) ||
        (steppingEnabled && def.HasStepping) || (climbingEnabled && def.HasClimbing);

    private void WatchConditions(Effect effect)
    {
        effect.FailedConditionIndex = null;
        effect.InputsReady = effect.Definition.PatchFailure == null && OperationsEnabled(effect.Definition);
        if (!effect.InputsReady || !effect.Enabled) return;
        if (effect.Definition.StatKeys.Length > 0) WatchStats(effect);
        if (effect.Definition.UsesCounts) effect.Counts = ReadCounts(effect.Host, effect.Definition, effect);
        if (effect.Definition.Conditions.Length == 0 && effect.Stats == null) return;
        if (effect.Definition.PollConditions)
        {
            effect.Environment = pollingEnabled ? new() : null;
            WatchAltitude(effect);
            if (effect.Environment != null) effect.Environment.External = altitudes[effect.Host].External;
        }
        effect.FailedConditionIndex = FailedCondition(effect.Definition, effect.Host, effect.Link?.Stack, effect.Environment, effect.Stats, effect.Counts);
        effect.InputsReady = effect.FailedConditionIndex == null && effect.Definition.ScalesReady(effect.Stats);
        foreach (var key in effect.Definition.Conditions.SelectMany(c => c.WatchKeys).Distinct())
        {
            Action listener = () => Recheck(effect);
            (effect.ConditionListeners ??= new()).Add(listener);
            effect.Host.WatchedAttributes.RegisterModifiedListener(key, listener);
        }
    }

    private void UnwatchConditions(Effect effect)
    {
        effect.Counts = null;
        effect.CountCycle = null;
        if (effect.Stats != null) UnwatchStats(effect);
        if (effect.Definition.PollConditions)
        {
            UnwatchAltitude(effect);
            effect.Environment = null;
        }
        if (effect.ConditionListeners == null) return;
        foreach (var listener in effect.ConditionListeners) effect.Host.WatchedAttributes.UnregisterListener(listener);
        effect.ConditionListeners = null;
    }

    private void Recheck(Effect effect, bool refresh = false, EnvironmentSample? sample = null)
    {
        if (effect.Definition.PatchFailure != null || !OperationsEnabled(effect.Definition) || !effect.Enabled || !Present(effect) || effect.Expired(clock())) return;
        if (refresh) effect.Environment = sample;
        effect.FailedConditionIndex = FailedCondition(effect.Definition, effect.Host, effect.Link?.Stack, effect.Environment, effect.Stats, effect.Counts);
        bool pass = effect.FailedConditionIndex == null && effect.Definition.ScalesReady(effect.Stats);
        if (pass == effect.InputsReady) return;
        TrackTransition(effect);
        effect.InputsReady = pass;
        // An operation can change its own input during activation (e.g. warming).
        // Let it finish registering its cleanup before running another balance.
        if (balancing.Contains(effect.Host))
        {
            pendingConditions.Add(effect.Host);
            return;
        }
        Balance(effect.Host);
        rearm();
    }
}
