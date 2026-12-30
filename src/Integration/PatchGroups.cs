using HarmonyLib;
using Newtonsoft.Json.Linq;
using System.Reflection;

namespace Aura;

// Shared by the two sides in single player. Each owner is installed at most once per session.
internal sealed class PatchGroups
{
    internal sealed record Entry(string Name, string[] Targets, string? Error)
    {
        internal string Summary => $"{Name}: {Error ?? "Installed"}";
        internal string Describe() => $"{Summary}\nOwner: aura.{Name}\nTarget methods: {string.Join(", ", Targets)}\nAffects: {Affects(Name)}";
    }

    private readonly Dictionary<string,Entry> entries = new(StringComparer.Ordinal);
    private readonly Action<string>? logError;
    private bool logged;
    internal PatchGroups(Action<string>? logError = null) => this.logError = logError;
    internal bool Failed(string name) => entries.TryGetValue(name, out var group) && group.Error != null;

    internal void Install(string name, Action<Harmony> install)
    {
        if (entries.ContainsKey(name)) return;
        var harmony = new Harmony("aura." + name);
        Exception? failure = null;
        try { install(harmony); }
        catch (Exception ex) { failure = ex; }
        var targets = harmony.GetPatchedMethods().Select(m => $"{m.DeclaringType?.Name}.{m.Name}")
            .Distinct().Order(StringComparer.Ordinal).ToArray();
        if (failure != null)
        {
            logError?.Invoke($"[Aura] {harmony.Id} installation failed. Rolling back this group. {failure}");
            // An incomplete rollback cannot safely be treated as an isolated, inactive feature.
            harmony.UnpatchAll(harmony.Id);
        }
        entries.Add(name, new(name, targets, failure == null ? null :
            $"Failed ({failure.GetType().Name}): {failure.Message}"));
    }

    internal string Describe(string name)
    {
        if (name.Length == 0)
        {
            int failed = entries.Values.Count(e => e.Error != null);
            return $"Installed: {entries.Count-failed}, failed: {failed}\n" +
                string.Join("\n", entries.Values.Select(e => e.Summary));
        }
        if (name.StartsWith("aura.",StringComparison.Ordinal)) name = name[5..];
        return entries.TryGetValue(name, out var entry) ? entry.Describe() :
            throw new ArgumentException("Unknown Aura patch group");
    }

    internal void LogInstalled(Action<string> log)
    {
        if (logged) return;
        logged = true;
        foreach (var group in entries.Values)
            if (group.Error == null) log("[Aura] " + group.Describe());
    }

    internal void Remove()
    {
        foreach (var group in entries.Values.Reverse())
            if (group.Error == null)
            {
                var harmony = new Harmony("aura." + group.Name);
                harmony.UnpatchAll(harmony.Id);
            }
    }

    private static readonly Dictionary<string,string> groups = new()
    {
        ["aura:deflect"]="deflection", ["aura:damageReduction"]="deflection", ["aura:actionSpeed"]="smithing",
        ["aura:stepHeight"]="stepping", ["aura:stepUpSpeed"]="stepping",
        ["aura:wallClimbing"]="climbing", ["aura:climbingSpeed"]="climbing",
        ["aura:groundSpeed"]="groundmovement", ["aura:terrainPenaltyResistance"]="groundmovement",
        ["aura:fallGravity"]="fallgravity", ["aura:naturalRegenMultiplier"]="regeneration",
        ["aura:oxygenDeprivation"]="oxygen", ["aura:temporalStabilityDrain"]="stability",
        ["aura:temporalStabilityRecovery"]="stability",
        ["aura:emitLight"]="lighting", ["aura:heatResistHold"]="hotitems", ["aura:heatResistCraft"]="hotitems",
        ["aura:silentArmor"]="armorstep"
    };

    private static readonly bool hasKnockback = typeof(Vintagestory.API.Common.CollectibleObject)
        .GetMethod("GetKnockbackStrength", [typeof(Vintagestory.API.Common.ItemStack)]) != null;
    private static string? ItemGroup(string stat) => stat switch
    {
        Effects.ArrowBreakageStat => null, // Server spawn event, independent of Harmony.
        "durabilityLoss" => "durability",
        "warmth" => "wearablestats",
        _ => ModifyItemStat.Wearable(stat) ? "wearablestats" : "itemstats"
    };

    private static string Affects(string name) => name switch
    {
        "itemstats" => "aura:modifyItemStat tool stats" + (hasKnockback ? "" : " (knockbackStrength unsupported)"),
        "wearablestats" => "aura:modifyItemStat clothing and armor stats",
        "durability" => "durability durations and aura:modifyItemStat durabilityLoss",
        "falldamage" => "velocity-based landing damage (vanilla fallback)",
        "inventory" => "linked item refresh (SlotModified fallback)",
        "tooltips" => "item tooltip text",
        "itemappearance" => "item appearance",
        "reactions" => "damage and healing reactions",
        "shieldreaction" => "onBlock reactions",
        "blocklighting" => "aura:emitLight on placed blocks",
        "heldparticles" => "held-item particle attachment",
        "mapvisibility" => "aura:hidePlayerShape map marker and hover name",
        "visibility" => "aura:hidePlayerShape client rendering",
        "visibilitypml" => "aura:hidePlayerShape Player Model Lib wearables",
        _ => string.Join(", ", groups.Where(p => p.Value == name).Select(p => p.Key))
    };

    internal string? Blocker(string code, string? feature = null)
    {
        if (code == "aura:hidePlayerShape" && feature == "map" && Failed("mapvisibility"))
            return "aura.mapvisibility patch failed";
        if (code == "aura:modifyItemStat" && feature == "knockbackStrength" && !hasKnockback)
            return "knockbackStrength requires the vanilla knockback getter";
        var group = code == "aura:modifyItemStat" && feature != null ? ItemGroup(feature) : groups.GetValueOrDefault(code);
        return group != null && Failed(group) ? $"aura.{group} patch failed" : null;
    }

    internal OperationCapability? Capability(string code, string? feature)
    {
        if (code == "aura:hidePlayerShape" && feature == null && Blocker(code,"map") is {} failureReason)
            return new(code,OperationState.PartiallyAvailable,failureReason);
        if (code == "aura:modifyItemStat" && feature == null)
        {
            var reasons = new[] { "attackPower","knockbackStrength","walkSpeed","durabilityLoss",Effects.ArrowBreakageStat }
                .Select(s => Blocker(code,s)).ToArray();
            if (reasons.All(r => r == null)) return null;
            return new(code, reasons.All(r => r != null) ? OperationState.Unavailable : OperationState.PartiallyAvailable,
                string.Join(", ", reasons.Where(r => r != null).Distinct()));
        }
        return Blocker(code,feature) is string failure ? new(code, OperationState.Unavailable, failure) : null;
    }

    internal static string? Feature(string code,JObject op) => code switch
    {
        "aura:modifyItemStat" => (string?)op["stat"],
        "aura:hidePlayerShape" => op["parts"] is JArray parts && parts.Any(p=>p.Type==JTokenType.String && (string?)p=="map") ? "map" : "shape",
        _ => null
    };

    // Evaluate once when compiling a snapshot, including children of cached item snapshots.
    internal string? Blocker(JObject data)
    {
        string? kind = (string?)data["trigger"]?["type"];
        if (kind == "onBlock" && Failed("shieldreaction")) return "aura.shieldreaction patch failed";
        if (kind is "onAttack" or "onDamageReceived" or "onDamageDealt" or "onDeflect" or "onBlock" or "onHealReceived" &&
            (Failed("reactions") || Failed("deflection"))) return "aura.reactions or deflection patch failed";
        if (data["reactions"] is JArray reactions)
            foreach (var reaction in reactions.OfType<JObject>())
                if (Blocker(reaction) is string failure) return failure;
        if ((string?)data["target"] == "block")
            return data["operations"] is JArray operations && operations.Any(o => (string?)o["type"] == "aura:emitLight") && Failed("blocklighting")
                ? "aura.blocklighting patch failed" : null;
        if (Failed("durability") && (string?)data["duration"]?["type"] == "durability")
            return "aura.durability patch failed";
        if (data["operations"] is JArray ops)
            foreach (var op in ops.OfType<JObject>())
                if (op["type"]?.Value<string>() is string code &&
                    Blocker(code,Feature(code,op)) is string reason) return reason;
        if (data["wearerEffects"] is JArray children)
            foreach (var child in children.OfType<JObject>())
                if (Blocker(child) is string reason) return reason;
        return null;
    }
}
