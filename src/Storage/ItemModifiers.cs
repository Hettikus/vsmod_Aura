using System.Runtime.CompilerServices;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

namespace Aura;

internal sealed record WearDuration(double Value, bool Fraction)
{
    internal static WearDuration Read(JObject settings)
    {
        bool fraction = settings["fraction"] != null;
        var token = settings[fraction ? "fraction" : "value"];
        if (settings.Count != 2 || token?.Type is not (JTokenType.Integer or JTokenType.Float) ||
            !double.IsFinite((double)token) || (double)token <= 0 ||
            (fraction ? (double)token > 1 : token.Type != JTokenType.Integer || (double)token > int.MaxValue))
            throw AuraValidationException.ForField(settings, fraction ? "fraction" : "value", "Durability requires positive integer value or fraction in (0,1]");
        return new((double)token, fraction);
    }

    internal double Resolve(ItemStack stack)
    {
        int max = stack.Collectible.GetMaxDurability(stack);
        if (max > 1) return Fraction ? Math.Max(1, Math.Floor(Value * max)) : Value;
        if (Fraction && stack.Attributes.HasAttribute("condition")) return Value;
        throw new ArgumentException("Requires a durable item or a fraction on initialized clothing");
    }
}

internal interface IItemOperation : IAuraOperation { }

internal sealed class SilentArmor : IItemOperation
{
    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name != "type"))
            throw new ArgumentException("silentArmor accepts no parameters or interval");
    }
}

internal sealed class ModifyItemStat : IItemOperation
{
    internal string Stat { get; private set; } = "";
    internal static bool Wearable(string stat) => stat is "walkSpeed" or "rangedWeaponsSpeed" or
        "rangedWeaponsAcc" or "healingeffectivness" or "hungerrate";
    private bool multiply;
    private double value;
    private Scaling? scale;

    public void Configure(JObject settings, bool periodic)
    {
        Stat = (string?)settings["stat"] ?? "";
        if (!Wearable(Stat) && Stat is not ("attackPower" or "warmth" or "durabilityLoss" or "attackRange" or
            "miningSpeed" or "toolTier" or "knockbackStrength" or "maxDurability"))
            throw AuraValidationException.ForField(settings, "stat", "A supported item stat");
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "stat" or "operation" or "value" or "scaling")))
            throw new ArgumentException("Invalid continuous item modifier");
        multiply = ((string?)settings["operation"] ?? "add") switch
        {
            "add" => false, "multiply" => true, _ => throw AuraValidationException.ForField(settings, "operation", "Expected add or multiply")
        };
        Definition.Number(settings, "value");
        value = (double)settings["value"]!;
        if (Stat == "durabilityLoss" && (!multiply || value < 0))
            throw AuraValidationException.ForField(settings, multiply ? "value" : "operation", "durabilityLoss requires a nonnegative multiplier");
        scale = Scaling.Read(settings["scaling"]);
        if (scale is { FromStack: false } || (Stat == "maxDurability" && scale?.Source == "durability"))
            throw AuraValidationException.ForField((JObject)settings["scaling"]!, "source", "An item source independent of the modified maximum durability");
    }

    internal double Preview(ItemStack stack) => Apply(stack, multiply ? 1 : 0);

    internal double Apply(ItemStack stack, double input)
    {
        if (Wearable(Stat) && stack.Collectible.GetMaxDurability(stack) > 1 &&
            stack.Collectible.GetRemainingDurability(stack) <= 0) return input;
        double factor = scale?.Factor(stack, null) ?? 1;
        return multiply ? input * (1 + (value - 1) * factor) : input + value * factor;
    }
}

// Rows are immutable with respect to their spec. Never key rolled data by item or effect code.
internal static class ItemModifiers
{
    private sealed record Cached(ItemCandidate[] Wearers, Definition[] Visuals, long From, long? Until, (IItemOperation Op, Condition[] Conditions)[] Operations);
    internal static void ResetCache() => cache.Clear();
    internal static void Invalidate(ITreeAttribute rows) => cache.Remove(rows);
    private static readonly ConditionalWeakTable<ITreeAttribute, Cached> cache = new();
    private static readonly Catalog builtins = CreateCatalog();
    private static Catalog CreateCatalog()
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        catalog.CloseRegistration();
        return catalog;
    }

    private static Definition? Read(ITreeAttribute row)
    {
        string json = row.GetString("spec", "");
        Definition? def = null;
        try
        {
            var spec = EffectSpec.Parse(json);
            def = builtins.Compile(spec, itemSnapshot: true);
        }
        catch (Exception ex) when (ex is ArgumentException or Newtonsoft.Json.JsonException or
            InvalidOperationException or InvalidCastException or OverflowException or FormatException) { }
        return def;
    }

    internal static bool Expired(ITreeAttribute root, ITreeAttribute row, long now) =>
        row.TryGetLong("end") <= now || row.TryGetDouble("wearEnd") <= root.GetDouble("wear") + 1e-8;

    // Newer coatings take precedence. An older suppressed source can resume on expiry.
    private static bool Fits(List<Definition> chosen, Definition next)
    {
        var same = chosen.Where(d => d.Code == next.Code);
        if (same.LongCount() > same.Append(next).Max(d => d.Rules.Same.Bonus)) return false;
        foreach (var rule in next.Rules.Types)
        {
            var members = chosen.Where(d => d.Rules.Types.Any(r => r.Tag == rule.Tag)).Append(next);
            long count = members.Select(d => d.Code).Distinct().LongCount();
            int bonus = members.Max(d => d.Rules.Types.First(r => r.Tag == rule.Tag).Bonus);
            if (count > 1L + bonus) return false;
        }
        return true;
    }

    internal static double Value(ItemStack stack, string stat, double initial, long now, long generation)
        => ReadStack(stack, now, generation).Value(stat, initial);

    internal static Snapshot ReadStack(ItemStack stack, long now, long generation)
    {
        var root = stack.Attributes?.GetTreeAttribute(EffectStorage.Key);
        if (root == null || root.GetLong("generation") != generation ||
            root.GetTreeAttribute("effects") is not {} rows) return default;
        if (!cache.TryGetValue(rows, out var entry) || now < entry.From || entry.Until <= now)
        {
            entry = Resolve(root, rows, now);
            cache.AddOrUpdate(rows, entry);
        }
        return new(stack, entry.Operations, entry.Visuals, entry.Wearers);
    }

    internal readonly struct Snapshot(ItemStack stack, (IItemOperation Op, Condition[] Conditions)[] operations, Definition[] visuals, ItemCandidate[] wearers)
    {
        internal ReadOnlySpan<ItemCandidate> Wearers => wearers;
        internal ReadOnlySpan<Definition> Visuals => visuals;

        public bool Silent()
        {
            if (operations != null)
                foreach (var (op, conditions) in operations)
                    if (op is SilentArmor && Passes(conditions)) return true;
            return false;
        }

        internal bool Passes(Condition[] conditions)
        {
            foreach (var condition in conditions)
                if (!condition.Test(null, stack)) return false;
            return true;
        }

        public double Value(string stat, double initial)
        {
            double result = initial;
            if (operations != null)
                foreach (var (op, conditions) in operations)
                    if (op is ModifyItemStat modifier && modifier.Stat == stat && Passes(conditions))
                        result = modifier.Apply(stack, result);
            return double.IsFinite(result) && Math.Abs(result) <= float.MaxValue ? result : initial;
        }
    }

    internal static List<ItemCandidate> Candidates(ITreeAttribute root, ITreeAttribute rows, long now, bool includeUnavailable = false, bool block = false)
    {
        List<ItemCandidate> result = [];
        foreach (var pair in rows.Where(p => p.Value is ITreeAttribute r &&
            r.GetBool(block ? "block" : "item") && r.GetBool("enabled") && !Expired(root, r, now))
            .OrderByDescending(p => ((ITreeAttribute)p.Value).GetLong("order")))
        {
            var row = (ITreeAttribute)pair.Value;
            if (Read(row) is {} def && (block ? def.IsBlock : def.IsItem) && (includeUnavailable || def.PatchFailure == null))
                result.Add(new(pair.Key, def, row.HasAttribute("end") || row.HasAttribute("wearEnd")));
        }
        return result;
    }

    internal static HashSet<string> Select(IEnumerable<ItemCandidate> items)
    {
        List<Definition> chosen = [];
        HashSet<string> ids = [];
        foreach (var item in items)
            if (Fits(chosen, item.Def)) { chosen.Add(item.Def); ids.Add(item.Id); }
        return ids;
    }

    private static Cached Resolve(ITreeAttribute root, ITreeAttribute rows, long now)
    {
        var items = Candidates(root, rows, now);
        var selected = Select(items);
        long? until = items.Select(i => rows.GetTreeAttribute(i.Id)!.TryGetLong("end")).Min();
        var chosen = items.Where(i => selected.Contains(i.Id)).Select(i => i.Def).ToList();
        chosen.Reverse();
        return new(items.Where(i => selected.Contains(i.Id) && i.Def.WearerEffects.Length > 0).ToArray(),
            chosen.Where(d=>d.Spec.Continuous.Length>0).ToArray(),now, until, chosen.SelectMany(d => d.Operations.Cast<IItemOperation>().Select(op => (op, d.Conditions))).ToArray());
    }

    internal static int AdjustWear(ITreeAttribute root, int amount, double multiplier)
    {
        if (amount <= 0 || multiplier == 1) return amount;
        double total = Math.Clamp(amount * multiplier + root.GetDouble("carry"), 0, int.MaxValue);
        int whole = (int)Math.Floor(total + 1e-9);
        root.SetDouble("carry", Math.Max(0, total - whole));
        return whole;
    }
}
