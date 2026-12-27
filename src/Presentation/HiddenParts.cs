using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

// Only built-ins have wire bits. Mod load order must never determine what a client hides.
[Flags]
internal enum HiddenParts
{
    None = 0, Player = 1, Armor = 2, Worn = 4, Backpack = 8, Held = 16, Tag = 32, Map = 64,
    Mesh = Player | Armor | Worn | Backpack
}

internal sealed class HidePlayerShape : IAuraOperation
{
    internal const string Key = "aura:hiddenParts";
    internal HiddenParts Mask { get; private set; }
    internal string[] Custom { get; private set; } = [];
    internal string[] Elements { get; set; } = [];

    internal static HiddenParts Builtin(string part) => part switch
    {
        "player" => HiddenParts.Player,
        "armor" => HiddenParts.Armor,
        "worn" => HiddenParts.Worn,
        "backpack" => HiddenParts.Backpack,
        "held" => HiddenParts.Held,
        "tag" => HiddenParts.Tag,
        "map" => HiddenParts.Map,
        _ => HiddenParts.None
    };

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 2 || settings["parts"] is not JArray { Count: > 0 } parts)
            throw AuraValidationException.ForField(settings, "parts", "A nonempty array of player parts with whileEnabled");
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (var token in parts)
        {
            if (token.Type != JTokenType.String || !seen.Add((string)token!))
                throw AuraValidationException.At(token, "A unique player part name");
            string part = (string)token!;
            var flag = Builtin(part);
            if (flag == HiddenParts.None && (!part.Contains(':') || !Definition.ValidTag(part)))
                throw AuraValidationException.At(token, "player, armor, worn, backpack, held, tag, map or a registered mod:part");
            Mask |= flag;
        }
        Custom = seen.Where(s => Builtin(s) == HiddenParts.None).ToArray();
    }

    internal static HiddenParts Read(ITreeAttribute? tree) => (HiddenParts)(tree?.GetInt("mask") ?? 0);
    internal static string[] Names(ITreeAttribute? tree) => (tree?["parts"] as StringArrayAttribute)?.value ?? [];

    internal static void Publish(EntityPlayer player, HiddenParts mask, HashSet<string>? names)
    {
        var attrs = player.WatchedAttributes;
        var old = attrs.GetTreeAttribute(Key);
        var previous = Read(old);
        if (previous == mask && (names?.SetEquals(Names(old)) ?? Names(old).Length == 0)) return;

        // A single watched write even for mixed effects. Clearing by replacement avoids dirtying the whole tree.
        var next = new TreeAttribute();
        next.SetInt("mask", (int)mask);
        if (names != null) next.SetStringArray("parts", names.Order(StringComparer.Ordinal).ToArray());
        attrs.SetAttribute(Key, next);
        if (((previous ^ mask) & HiddenParts.Map) != 0) MapVisibility.Refresh(player);
    }
}

public sealed partial class AuraSystem
{
    /// Register a named group of player model subtrees during server Start, before AssetsLoaded.
    public void RegisterPlayerShapePart(string code, params string[] elementNames) =>
        catalog.RegisterPlayerShapePart(code, elementNames);
}

internal sealed partial class Catalog
{
    private readonly Dictionary<string,string[]> playerParts = new(StringComparer.Ordinal);

    internal void RegisterPlayerShapePart(string code, params string[] elementNames)
    {
        if (closed || string.IsNullOrEmpty(code) || !code.Contains(':') || !Definition.ValidTag(code) ||
            elementNames is not { Length: > 0 } || elementNames.Any(string.IsNullOrWhiteSpace) ||
            !playerParts.TryAdd(code, elementNames.Distinct(StringComparer.Ordinal).ToArray()))
            throw new ArgumentException($"Invalid, duplicate or late player shape part {code}");
    }

    private void ResolveParts(HidePlayerShape hide, JObject settings)
    {
        if (hide.Custom.Length == 0) return;
        HashSet<string> elements = new(StringComparer.Ordinal);
        foreach (var code in hide.Custom)
        {
            if (!playerParts.TryGetValue(code, out var names))
                throw AuraValidationException.At(settings["parts"]!.First(t => (string?)t == code), "A registered player shape part");
            elements.UnionWith(names);
        }
        hide.Elements = elements.ToArray();
    }
}
