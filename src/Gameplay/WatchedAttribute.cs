using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

// A single server-side mutation. Never retain the destination tree or an old value.
// Return acceptance from the write itself so failed operations refund a stored charge.
internal sealed class ModifyWatchedAttribute : IAuraOperation
{
    // Vanilla applies these limits in gameplay code, outside the watched tree.
    // Resolve the rule once, but read sibling capacities from each recipient at use.
    private sealed record Limit(double Maximum = 0, string? Capacity = null, bool IsDouble = false);
    private static readonly Dictionary<string, Limit> Limits = new(StringComparer.Ordinal)
    {
        ["intoxication"] = new(1.1f),
        ["psychedelic"] = new(2),
        ["wetness"] = new(1),
        ["freezingEffectStrength"] = new(1),
        ["temporalStability"] = new(1, IsDouble: true),
        ["health.currenthealth"] = new(Capacity: "maxhealth"),
        ["oxygen.currentoxygen"] = new(Capacity: "maxoxygen"),
        ["hunger.currentsaturation"] = new(Capacity: "maxsaturation"),
        ["hunger.fruitLevel"] = new(Capacity: "maxsaturation"),
        ["hunger.vegetableLevel"] = new(Capacity: "maxsaturation"),
        ["hunger.grainLevel"] = new(Capacity: "maxsaturation"),
        ["hunger.proteinLevel"] = new(Capacity: "maxsaturation"),
        ["hunger.dairyLevel"] = new(Capacity: "maxsaturation")
    };

    private Limit? limit;
    private string[] path = [];
    private string operation = "";
    private bool? flag;
    internal bool Numeric => flag == null;
    private double number;
    private decimal? precise;

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "key" or "operation" or "value")) ||
            settings["key"]?.Type != JTokenType.String || settings["operation"]?.Type != JTokenType.String)
            throw new ArgumentException("Expected instant modifyWatchedAttribute with key, operation and value");
        path = NumericInput.ParsePath((string)settings["key"]!);
        Limits.TryGetValue(string.Join(".", path), out limit);
        if (path[0] == "stats" || path[0].StartsWith("aura:", StringComparison.Ordinal))
            throw new ArgumentException("Cannot write the stats tree or Aura's synchronized attributes");
        operation = (string)settings["operation"]!;
        if (operation is not ("add" or "multiply" or "set"))
            throw new ArgumentException("Expected add, multiply or set");
        var value = settings["value"];
        if (operation == "set" && value?.Type == JTokenType.Boolean)
        {
            flag = (bool)value;
            return;
        }
        if (value?.Type is not (JTokenType.Integer or JTokenType.Float) ||
            !double.TryParse(value.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ||
            !double.IsFinite(number)) throw new ArgumentException("Expected a finite number or a boolean for set");
        // Preserve all 64 bits for integer operands, including values above 2^53.
        if (decimal.TryParse(value.ToString(Formatting.None), NumberStyles.Float, CultureInfo.InvariantCulture, out var exact))
            precise = exact;
    }

    private double Result(double current, float magnitude) => operation switch
    {
        "add" => current + number * magnitude,
        "multiply" => current * (1 + (number - 1) * magnitude),
        _ => magnitude == 1 ? number : current + (number - current) * magnitude
    };

    private bool Integer(long current, float magnitude, out long result)
    {
        result = current;
        if (precise is not decimal operand) return false;
        try
        {
            decimal delta = operation switch
            {
                "add" => operand,
                "multiply" => current * (operand - 1),
                _ => operand - current
            };
            result = checked((long)(current + decimal.Round(delta * (decimal)magnitude, 0, MidpointRounding.AwayFromZero)));
            return result != current;
        }
        catch (OverflowException) { return false; }
    }

    internal bool TryApply(Entity host, float magnitude) => Evaluate(host, magnitude, true, out _);

    internal bool Evaluate(Entity host, float magnitude, bool apply, out double? result)
    {
        result = null;
        ITreeAttribute tree = host.WatchedAttributes;
        for (int i = 0; i < path.Length - 1; i++)
        {
            if (tree[path[i]] is not ITreeAttribute child) return false;
            tree = child;
        }
        string key = path[^1];
        var attr = tree[key];
        double maximum = 0;
        if (limit != null)
        {
            if (limit.IsDouble ? attr is not DoubleAttribute : attr is not FloatAttribute) return false;
            maximum = limit.Maximum;
            if (limit.Capacity is string capacity)
            {
                if (tree[capacity] is not FloatAttribute cap || !float.IsFinite(cap.value) || cap.value < 0) return false;
                maximum = cap.value;
            }
        }
        if (flag is bool state)
        {
            if (attr is not BoolAttribute b || b.value == state) return false;
            if (apply) tree.SetBool(key, state);
        }
        else
        {
            if (magnitude == 0) return false;
            switch (attr)
            {
                case IntAttribute i:
                    if (!Integer(i.value, magnitude, out var n) || n < int.MinValue || n > int.MaxValue) return false;
                    result = n;
                    if (apply) tree.SetInt(key, (int)n);
                    break;
                case LongAttribute l:
                    if (!Integer(l.value, magnitude, out var m)) return false;
                    result = m;
                    if (apply) tree.SetLong(key, m);
                    break;
                case FloatAttribute f when float.IsFinite(f.value):
                    float single = (float)Result(f.value, magnitude);
                    if (!float.IsFinite(single)) return false;
                    if (limit != null) single = Math.Clamp(single, 0, (float)maximum);
                    if (single == f.value) return false;
                    result = single;
                    if (apply) tree.SetFloat(key, single);
                    break;
                case DoubleAttribute d when double.IsFinite(d.value):
                    double next = Result(d.value, magnitude);
                    if (!double.IsFinite(next)) return false;
                    if (limit != null) next = Math.Clamp(next, 0, maximum);
                    if (next == d.value) return false;
                    result = next;
                    if (apply) tree.SetDouble(key, next);
                    break;
                default: return false;
            }
        }
        // Root setters signal changes themselves. Nested tree setters do not.
        if (apply && path.Length > 1) host.WatchedAttributes.MarkPathDirty(path[0]);
        return true;
    }
}
