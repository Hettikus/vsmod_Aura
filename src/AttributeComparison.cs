using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

// Compile the literals once. Missing or incompatible values never become
// successful comparisons through negation.
internal sealed class AttributeComparison
{
    private enum Kind { Invalid, String, Boolean, Number }
    private readonly string op;
    private readonly Kind kind;
    private readonly HashSet<object> operands = new();

    internal AttributeComparison(JObject obj)
    {
        var fields = obj.Properties().Where(p => p.Name is not ("source" or "key" or "negate")).ToArray();
        if (fields.Length != 1) throw new ArgumentException("Expected one attribute comparison");
        op = fields[0].Name;
        JToken token = fields[0].Value;
        IEnumerable<JToken> values = op switch
        {
            "exists" when token.Type == JTokenType.Boolean => [token],
            "equals" or "contains" => [token],
            "oneOf" or "containsAny" or "containsAll" when token is JArray { Count: > 0 } list => list,
            _ => throw new ArgumentException("Invalid attribute operator or operand")
        };
        foreach (var value in values)
        {
            var scalar = Normalize((value as JValue)?.Value);
            var next = TypeOf(scalar);
            if (next == Kind.Invalid || (next == Kind.Boolean && op == "oneOf") ||
                (kind != Kind.Invalid && kind != next))
                throw new ArgumentException("Expected homogeneous strings, booleans or finite numbers");
            kind = next;
            operands.Add(scalar!);
        }
    }

    private static Kind TypeOf(object? value) => value switch
    {
        string => Kind.String, bool => Kind.Boolean, long or double => Kind.Number, _ => Kind.Invalid
    };

    // Preserve all 64 bits of integral IDs, including values above 2^53.
    private static object? Normalize(object? value)
    {
        if (value is JValue json) value = json.Value;
        if (value is float f) value = (double)f;
        if (value is double d)
        {
            if (!double.IsFinite(d)) return null;
            if (d >= long.MinValue && d < 9223372036854775808d && d == Math.Truncate(d)) return (long)d;
        }
        if (value is int n) return (long)n;
        if (value is byte b) return (long)b;
        return value;
    }

    internal bool Test(NumericInput input, Entity? host, ItemStack? stack, bool negate)
    {
        if (!input.TryAttribute(host, stack, out var value)) return false;
        if (op == "exists") return operands.Contains(value != null) != negate;
        if (value is IAttribute attr) value = attr.GetValue();
        if (op is "equals" or "oneOf")
        {
            object? scalar = Normalize(value);
            return TypeOf(scalar) == kind && operands.Contains(scalar!) != negate;
        }

        // Check the whole array even after a hit. Mixed JSON arrays are invalid.
        int length;
        if (value is JArray list) length = list.Count;
        else if (value is Array array)
        {
            var element = value switch
            {
                string[] => Kind.String, bool[] => Kind.Boolean,
                int[] or long[] or float[] or double[] or byte[] => Kind.Number,
                _ => Kind.Invalid
            };
            if (element != kind) return false;
            length = array.Length;
        }
        else return false;

        bool hit = false;
        HashSet<object>? found = op == "containsAll" && operands.Count > 1 ? new() : null;
        for (int i = 0; i < length; i++)
        {
            object? item = Normalize(value is JArray json ? (object)json[i] : ((Array)value).GetValue(i));
            if (TypeOf(item) != kind) return false;
            if (!operands.Contains(item!)) continue;
            hit = true;
            found?.Add(item!);
        }
        return (found == null ? hit : found.Count == operands.Count) != negate;
    }
}
