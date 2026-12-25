using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Aura;

/// A specification error. Paths use zero-based JSON array indices. Missing values have a null Received.
public sealed class AuraValidationException : ArgumentException
{
    public string? Provider { get; }
    public string? EffectCode { get; }
    public string? OperationType { get; }
    public string Path { get; }
    public string Expected { get; }
    public string? Received { get; }

    private AuraValidationException(string? provider, string? code, string? operation, string path,
        string expected, string? received, Exception? inner = null)
        : base("Invalid Aura specification", inner)
    {
        EffectCode = code;
        Provider = provider ?? (code?.IndexOf(':') > 0 ? code[..code.IndexOf(':')] : null);
        OperationType = operation;
        Path = path.Length == 0 ? "$" : path;
        Expected = expected;
        Received = received;
    }

    public override string Message => $"{base.Message}\nProvider: {Provider ?? "unknown"}\nEffect: {EffectCode ?? "unknown"}" +
        (OperationType == null ? "" : $"\nOperation: {OperationType}") +
        $"\nPath: {Path}\nExpected: {Expected}\nReceived: {Received ?? "<missing>"}";

    private static string? Display(JToken? value)
    {
        if (value == null) return null;
        string text = value.ToString(Formatting.None);
        return text.Length <= 200 ? text : text[..197] + "...";
    }

    // Providers can pinpoint their own configuration errors without supplying Aura's context.
    public static AuraValidationException ForField(JObject settings, string field, string expected) =>
        settings[field] is {} value ? At(value, expected) :
        new(null, null, null, Join(settings.Path, field), expected, null);

    internal static AuraValidationException At(JToken token, string expected, Exception? inner = null) =>
        new(null, null, null, token.Path, expected, Display(token), inner);

    internal static AuraValidationException Syntax(JsonReaderException ex) =>
        new(null, null, null, ex.Path ?? "", "A single JSON object with unique keys",
            $"line {ex.LineNumber}, column {ex.LinePosition}: {ex.Message}", ex);

    internal static bool IsInput(Exception ex) => ex is ArgumentException or FormatException or
        OverflowException or InvalidCastException or InvalidOperationException or JsonException;

    private static string Join(string prefix, string suffix) =>
        suffix is "" or "$" ? prefix : prefix.Length == 0 ? suffix :
        prefix + (suffix.StartsWith('[') ? "" : ".") + suffix;

    internal AuraValidationException Context(string? code = null, string? operation = null,
        string? provider = null, string prefix = "") =>
        new(provider ?? Provider, EffectCode ?? code, OperationType ?? operation,
            Join(prefix, Path), Expected, Received, this);

    internal static AuraValidationException Wrap(Exception ex, JToken node) =>
        ex as AuraValidationException ?? At(node, ex.Message, ex);
}
