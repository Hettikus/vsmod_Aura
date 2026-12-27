using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;

namespace Aura;

// Compile paths once. Read the current trees each time because VS can replace a subtree.
internal sealed class NumericInput
{
    internal string Source { get; }
    internal CountKey? Counter { get; }
    internal bool FromStack => Source is "stackAttribute" or "collectibleAttribute" or "durability";
    internal bool Polled => Source is "external" or "altitude" or "light" or "sunlight" or "daylight" or "blockLight" or "maxLight" or "temperature" or "hourOfDay" or "month" or "dayOfYear";
    internal string[] WatchKeys { get; } = [];

    internal string[] StatKeys { get; } = [];
    internal double StatValue(StatSample sample)
    {
        double n = sample.Get(StatKeys[0]);
        if (StatKeys.Length == 1) return n;
        double divisor = sample.Get(StatKeys[1]);
        return divisor > 0 && double.IsFinite(divisor) ? n / divisor : double.NaN;
    }

    internal string[] ExternalKeys { get; } = [];
    internal double ExternalValue(ExternalValues? values)
    {
        if (values == null) return double.NaN;
        double n = values.Get(ExternalKeys[0]);
        if (ExternalKeys.Length == 1) return n;
        double divisor = values.Get(ExternalKeys[1]);
        return divisor > 0 ? n / divisor : double.NaN;
    }

    private readonly string[]? key;
    private readonly string[]? relativeTo;
    private readonly bool percentage;

    private NumericInput(string source, string? path = null, string? divisor = null, bool percent = false)
    {
        Source = source;
        if (path == null) return;
        if (source is "effectCount" or "effectTagCount")
        {
            Counter = new(path, source == "effectTagCount");
            return;
        }
        if (source == "stat")
        {
            if (string.IsNullOrWhiteSpace(path) || divisor != null && string.IsNullOrWhiteSpace(divisor))
                throw new ArgumentException("Expected a nonempty stat name");
            StatKeys = divisor == null ? [path] : [path, divisor];
            return;
        }
        if (source == "external")
        {
            if (!Catalog.ValidSource(path) || (divisor != null && !Catalog.ValidSource(divisor)))
                throw new ArgumentException("External keys require behavior:Property");
            ExternalKeys = divisor == null ? [path] : [path, divisor];
            return;
        }
        key = ParsePath(path);
        relativeTo = divisor == null ? null : ParsePath(divisor);
        percentage = percent;
        if (source is "watchedAttribute" or "generation")
        {
            if (key[0] == "stats" || relativeTo?[0] == "stats")
                throw new ArgumentException("The watched stats tree is reserved");
            if (IsResolvedModifier(key[0]) || IsResolvedModifier(relativeTo?[0]))
                throw new ArgumentException("Resolved movement, smithing and temporal stability modifiers cannot be used as an effect input");
            WatchKeys = relativeTo != null && relativeTo[0] != key[0] ? [key[0], relativeTo[0]] : [key[0]];
        }
    }

    private static bool IsResolvedModifier(string? root) => root is SmithingSpeed.Key or Stepping.Key
        or Climbing.Key or Climbing.SpeedKey or FallGravity.Key or GroundMovement.Key
        or EntityModifiers.DrainKey or EntityModifiers.RecoveryKey;

    internal static string[] ParsePath(string path)
    {
        var segments = path.Split('.');
        if (segments.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Attribute paths require nonempty dot-separated keys");
        return segments;
    }

    internal static NumericInput Read(JObject obj, bool condition)
    {
        if (obj["source"]?.Type != JTokenType.String) throw AuraValidationException.ForField(obj, "source", "Expected numeric source");
        string source = (string)obj["source"]!;
        if (source is "effectCount" or "effectTagCount")
        {
            bool code = source == "effectCount";
            if (obj["key"] is not JValue { Value: string name } || !Definition.ValidTag(name) || code && !name.Contains(':'))
                throw AuraValidationException.ForField(obj, "key", code ? "A qualified domain:name effect code" : "An effect tag");
            if (obj["relativeTo"] != null)
                throw AuraValidationException.ForField(obj, "relativeTo", "Effect counts take one key");
            return new(source, name);
        }
        if (source is "stat" or "external" or "watchedAttribute" or "entityAttribute" or "stackAttribute" or "collectibleAttribute")
        {
            if (obj["key"]?.Type != JTokenType.String || obj["relativeTo"] is { Type: not JTokenType.String })
                throw AuraValidationException.ForField(obj, obj["key"]?.Type != JTokenType.String ? "key" : "relativeTo", "A numeric input path");
            try { return new(source, (string)obj["key"]!, (string?)obj["relativeTo"]); }
            catch (ArgumentException ex)
            {
                if (obj["relativeTo"] != null)
                {
                    try { _ = new NumericInput(source, (string)obj["key"]!); }
                    catch (ArgumentException) { throw AuraValidationException.ForField(obj, "key", ex.Message); }
                    throw AuraValidationException.ForField(obj, "relativeTo", ex.Message);
                }
                throw AuraValidationException.ForField(obj, "key", ex.Message);
            }
        }
        if (obj["key"] != null || obj["relativeTo"] != null)
            throw AuraValidationException.At((obj["key"] ?? obj["relativeTo"])!, "Only attribute, stat and external inputs accept key and relativeTo");
        if (source is "durability" or "altitude") return new(source);
        if (!condition) throw AuraValidationException.ForField(obj, "source", "A supported scaling source");
        return source switch
        {
            "generation" => new(source,source),
            "healthPercent" => new("watchedAttribute", "health.currenthealth", "health.maxhealth", true),
            "saturationPercent" => new("watchedAttribute", "hunger.currentsaturation", "hunger.maxsaturation", true),
            "temporalStability" => new("watchedAttribute", source),
            "bodyTemperature" => new("watchedAttribute", "bodyTemp.bodytemp"),
            "light" or "sunlight" or "daylight" or "blockLight" or "maxLight" or "temperature" or "hourOfDay" or "month" or "dayOfYear" => new(source),
            _ => throw AuraValidationException.ForField(obj, "source", "A supported condition source")
        };
    }

    // Providers may notify the whole entity, a parent subtree or one leaf.
    internal bool DependsOn(string? changed) => changed == null || Matches(key, changed) || Matches(relativeTo, changed);

    private static bool Matches(string[]? path, ReadOnlySpan<char> changed)
    {
        if (path == null) return false;
        foreach (var segment in path)
        {
            int dot = changed.IndexOf('.');
            if (dot < 0) return changed.SequenceEqual(segment);
            if (!changed[..dot].SequenceEqual(segment)) return false;
            changed = changed[(dot + 1)..];
        }
        return false;
    }

    // False means the source or a parent has the wrong type. A null result
    // on a valid tree is an absent path, which exists:false can test.
    internal bool TryAttribute(Entity? host, ItemStack? stack, out object? value)
    {
        if (Source == "collectibleAttribute") return Collectible(stack, key!, out value);
        ITreeAttribute? tree = Source switch
        {
            "entityAttribute" => host?.Attributes,
            "watchedAttribute" => host?.WatchedAttributes,
            "stackAttribute" => stack?.Attributes,
            _ => null
        };
        value = null;
        if (tree == null) return false;
        for (int i = 0; i < key!.Length; i++)
        {
            value = tree[key[i]];
            if (value == null || i == key.Length - 1) return true;
            if (value is not ITreeAttribute child) return false;
            tree = child;
        }
        return true;
    }

    private static bool Collectible(ItemStack? stack, string[] path, out object? value)
    {
        value = null;
        if (stack?.Collectible is not {} collectible) return false;
        if (collectible.Attributes?.Token is not {} root) return true;
        value = root;
        foreach (var part in path)
        {
            if (value is not JObject obj) return false;
            value = obj[part];
            if (value == null) return true;
        }
        return true;
    }

    private static double StaticNumber(ItemStack? stack, string[] path) =>
        Collectible(stack, path, out var raw) && raw is JValue { Type: JTokenType.Integer or JTokenType.Float } n
            ? (double)n : double.NaN;

    private static double Number(ITreeAttribute? tree, string[] path)
    {
        for (int i = 0; i < path.Length - 1; i++)
            tree = tree?.GetTreeAttribute(path[i]);
        return tree?[path[^1]] switch
        {
            IntAttribute i => i.value,
            LongAttribute l => l.value,
            FloatAttribute f => f.value,
            DoubleAttribute d => d.value,
            _ => double.NaN
        };
    }

    private double Attribute(ITreeAttribute? tree)
    {
        return Ratio(Number(tree, key!), relativeTo == null ? 1 : Number(tree, relativeTo));
    }

    private double Ratio(double value, double max)
    {
        if (relativeTo == null) return value;
        if (!double.IsFinite(max) || max <= 0) return double.NaN;
        return percentage ? 100 * value / max : value / max;
    }

    internal double Value(Entity? host, ItemStack? stack) => Source switch
    {
        "generation" when host!=null => GenerationRange.Value(host),
        "entityAttribute" => Attribute(host?.Attributes),
        "watchedAttribute" => Attribute(host?.WatchedAttributes),
        "stackAttribute" => Attribute(stack?.Attributes),
        "collectibleAttribute" => Ratio(StaticNumber(stack, key!), relativeTo == null ? 1 : StaticNumber(stack, relativeTo)),
        "durability" when stack != null => Durability(stack),
        "altitude" when host != null => Altitude(host, Math.Floor(host.Pos.Y)),
        "light" or "sunlight" or "daylight" or "blockLight" or "maxLight" =>
            host?.World?.BlockAccessor?.GetLightLevel(host.Pos.AsBlockPos.Up(), Source switch
            {
                "sunlight" => EnumLightLevelType.OnlySunLight,
                "daylight" => EnumLightLevelType.TimeOfDaySunLight,
                "blockLight" => EnumLightLevelType.OnlyBlockLight,
                "maxLight" => EnumLightLevelType.MaxLight,
                _ => EnumLightLevelType.MaxTimeOfDayLight
            }) ?? double.NaN,
        "temperature" => host?.World?.BlockAccessor?.GetClimateAt(host.Pos.AsBlockPos, EnumGetClimateMode.NowValues)?.Temperature ?? double.NaN,
        "hourOfDay" => host?.World?.Calendar?.HourOfDay ?? double.NaN,
        "month" => host?.World?.Calendar?.Month ?? double.NaN,
        "dayOfYear" => host?.World?.Calendar?.DayOfYear ?? double.NaN,
        _ => double.NaN
    };

    private static readonly string[] ClothingCondition = ["condition"];
    private static double Durability(ItemStack stack)
    {
        int max = stack.Collectible.GetMaxDurability(stack);
        return max > 1 ? Math.Clamp(stack.Collectible.GetRemainingDurability(stack) / (double)max, 0, 1)
            : Math.Clamp(Number(stack.Attributes, ClothingCondition), 0, 1);
    }

    internal static double Altitude(Entity host, double y)
    {
        if (host.World?.BlockAccessor is not {} blocks) return double.NaN;
        int sea = host.World.SeaLevel, top = blocks.MapSizeY - 1;
        if (sea <= 0 || sea >= top) return double.NaN;
        return Math.Clamp((y - sea) / (y < sea ? sea : top - sea), -1, 1);
    }
}
