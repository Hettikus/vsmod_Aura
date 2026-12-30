using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace Aura;

// Read the synchronized stack directly. EffectStorage.Get can delete expired rows
// and compiling a definition would require the server's operation registry.
internal sealed partial class ItemTooltips(Func<string,string?> lookup, Calendar calendar, double rate, bool gameTime)
{
    private static readonly ConditionalWeakTable<string,JObject> specs = new();

    internal static string Append(string original, ITreeAttribute root, long generation, long now,
        HudConfig config, Calendar calendar, Func<string,string?> lookup, int quantity = 1)
    {
        if (!config.ShowItemTooltips || generation < 0 || root.GetLong("generation") != generation ||
            root.GetTreeAttribute("effects") is not {} rows) return original;
        var formatter = new ItemTooltips(lookup, calendar, config.DisplayRate(calendar.Speed),
            config.UseGameTime && calendar.Speed > 0 && double.IsFinite(calendar.Speed));
        StringBuilder? result = null;
        foreach (var pair in rows)
        {
            if (pair.Value is not ITreeAttribute row) continue;
            try
            {
                long? paused = row.TryGetLong("pausedAt");
                if (ItemModifiers.Expired(root,row,paused ?? now) || row.GetString("spec") is not {} json) continue;
                var data = specs.GetValue(json, static key => JObject.Parse(key));
                var text = formatter.Describe(data, row, root.GetDouble("wear"), paused ?? now, paused.HasValue,quantity);
                result ??= new StringBuilder(original);
                result.AppendLine().Append(text);
            }
            catch (Exception ex) when (ex is Newtonsoft.Json.JsonException or ArgumentException or
                InvalidCastException or FormatException or OverflowException or InvalidOperationException)
            {
                // A stale or malformed provider entry must not hide vanilla text or other entries.
            }
        }
        return result?.ToString() ?? original;
    }

    private string T(string key, params object[] args) =>
        string.Format(lookup("aura:tip-"+key) ?? key,args);
    private static string Clean(string text) => text.Replace('<','‹').Replace('>','›').Replace('\n',' ').Replace('\r',' ');
    private static string Human(string text)
    {
        string words = Regex.Replace(Clean(text), @"(?<=[a-z])(?=[A-Z])|[-_.]+", " ").Trim();
        return words.Length == 0 ? "" : char.ToUpperInvariant(words[0]) + words[1..];
    }
    internal static string EffectName(string code) => ResolveName(code,"effect",static key =>
    {
        string name = Vintagestory.API.Config.Lang.GetUnformatted(key);
        return name == key ? null : name;
    });

    private string Name(string code, string kind) => ResolveName(code,kind,lookup);
    private static string ResolveName(string code, string kind, Func<string,string?> lookup)
    {
        int split = code.IndexOf(':');
        if (split < 1) throw new ArgumentException("Expected qualified code");
        string path = code[(split+1)..];
        return lookup(code[..split]+":aura-"+kind+"-"+path) ?? Human(path);
    }

    private string Time(long ms)
    {
        double seconds = Math.Ceiling(ms * rate / 1000d);
        string time = $"{Math.Floor(seconds/3600):00}:{Math.Floor(seconds/60)%60:00}:{seconds%60:00}";
        return T(gameTime ? "game-time" : "time",time);
    }
    private string PeriodText(JToken period) => Time(Definition.ReadPeriod(period).Resolve(calendar));

    private string Describe(JObject data, ITreeAttribute row, double wear, long now, bool paused, int quantity)
    {
        var ops = data["operations"] as JArray ?? new JArray();
        var grants = data["wearerEffects"] as JArray;
        if (data["code"]?.Type != JTokenType.String || (ops.Count == 0 && grants == null && data["reactions"] == null &&
            (data["presentation"] as JObject)?["whileActive"] is not JArray {Count: >0}))
            throw new ArgumentException("Missing effect data");
        string code = data["code"]!.ToString();
        var details = new List<string>();
        if (!row.GetBool("enabled")) details.Add(T("disabled"));
        if (paused) details.Add(T("paused"));
        if (data["conditions"] is JArray {Count: >0}) details.Add(T("conditional"));
        if (row.TryGetDouble("charges") is double charges) details.Add(T("charges",charges));
        if (row.TryGetDouble("wearEnd") is double endWear) details.Add(T("wear",endWear-wear));
        bool item = row.GetBool("item");
        if (row.TryGetLong("end") is long end) details.Add(T(item ? "remaining" : "stored",Time(end-now)));
        if (!item)
        {
            var duration = data["duration"];
            switch ((string?)duration?["type"])
            {
                case "time": details.Add(T("duration",PeriodText(duration!))); break;
                case "permanent": details.Add(T("permanent")); break;
                case null or "instant": details.Add(T("instant")); break;
            }
        }
        else if (!row.HasAttribute("end") && !row.HasAttribute("wearEnd")) details.Add(T("permanent"));
        if ((string?)data["trigger"]?["type"] == "interval") details.Add(T("interval",PeriodText(data["trigger"]!)));

        var text = new StringBuilder("<font color=\"#9edcd5\">").Append(Name(code,"effect")).Append("</font>");
        if (details.Count > 0) text.AppendLine().Append("  ").AppendJoin(" · ",details);
        var description = lookup(code.Replace(":",":aura-description-"));
        if (!string.IsNullOrWhiteSpace(description)) text.AppendLine().Append("  ").Append(description);
        else
            foreach (var op in ops.OfType<JObject>()) text.AppendLine().Append("  ").Append(Operation(op));

        // Keep live counters visible even when the provider replaces the operation list.
        for (int i = 0; grants != null && i < grants.Count; i++)
        {
            if (grants[i] is not JObject child || child["code"] is not {} key) continue;
            int? limit = (int?)child["charges"];
            bool consumes = (bool?)child["trigger"]?["consumeHost"] == true ||
                child["reactions"] is JArray listeners && listeners.Any(r => (bool?)r["trigger"]?["consumeHost"] == true);
            if (!consumes && limit == null && !string.IsNullOrWhiteSpace(description)) continue;
            text.AppendLine().Append("  ").Append(T((string?)data["activation"]?["location"] switch
            {
                "held" => "held", "hotbar" => "hotbar", "inventory" => "inventory", "backpack" => "backpack", _ => "wearer"
            }, Name(key.ToString(),"effect")));
            if (consumes) text.Append(" · ").Append(T("charges",quantity));
            else if (limit is int total)
            {
                int spent = row.GetTreeAttribute(HitBudget.ChildKey(i))?.GetInt("spent") ?? 0;
                text.Append(" · ").Append(T("charges", total - Math.Clamp(spent, 0, total)));
            }
        }
        return text.ToString();
    }

    private string Operation(JObject op)
    {
        string type = (string?)op["type"] ?? throw new ArgumentException("Missing operation");
        string label = Name(type,"operation");
        if (!type.StartsWith("aura:",StringComparison.Ordinal)) return label;
        string List(string key) => op[key] is JArray a ? string.Join(", ",a.Select(t=>Clean(t.ToString()))) : "";
        string Signed(JToken? value) => ((double?)value ?? 0).ToString("+0.####;-0.####;0");
        string stat = (string?)op["stat"] ?? (string?)op["property"] ?? "";
        string Amount(JToken? amount) => amount?.Type == JTokenType.Boolean
            ? T((bool)amount ? "yes" : "no")
            : stat == Effects.ArrowBreakageStat ? T("percentage-points", ((double?)amount ?? 0) * 100)
            : (string?)op["operation"] == "multiply" ? "×"+amount : Signed(amount);
        string Numeric() => op["valueByTier"] is JObject tiers
            ? string.Join(", ",tiers.Properties().Select(p=>T("tier",Clean(p.Name),Amount(p.Value))))
            : Amount(op["value"]);
        string value = type switch
        {
            "aura:teleport" => Human((string?)op["destination"] ?? ""),
            "aura:modifyBodyTemperature" => Signed(op["value"])+" °C"+
                (op["targetTemperature"] is {} target ? " → "+target+" °C" : ""),
            "aura:modifyHealth" when op["valueFrom"] is JObject from => Signed(from["multiplier"])+" × "+from["source"],
            "aura:modifyHealth" or "aura:modifyMaxHealth" or "aura:damageReduction" => Signed(op["value"])+" HP",
            "aura:modifyHealthPercent" or "aura:modifyMaxHealthPercent" or "aura:modifyTemporalStabilityPercent"
                => Signed(op["percent"])+"%",
            "aura:modifyStat" or "aura:modifyEntityProperty" or "aura:modifyItemStat" or "aura:stepHeight" => Numeric(),
            "aura:modifyStackLimit" => Clean((string?)op["tag"] ?? (string?)op["effect"] ?? "")+" "+Numeric(),
            "aura:damageResistance" or "aura:terrainPenaltyResistance" => $"{(double)op["value"]!*100:0.####}%",
            "aura:groundSpeed" or "aura:fallGravity" or "aura:climbingSpeed" or "aura:stepUpSpeed" or "aura:healingMultiplier" or "aura:naturalRegenMultiplier" or "aura:temporalStabilityDrain" or "aura:temporalStabilityRecovery" => "×"+op["value"],
            "aura:modifyWatchedAttribute" => (string?)op["operation"] == "set"
                ? "= "+(op["value"]?.Type == JTokenType.Boolean ? T((bool)op["value"]! ? "yes" : "no") : op["value"]?.ToString())
                : Numeric(),
            "aura:actionSpeed" => "×"+op["multiplier"],
            "aura:nightVision" => op["strength"]?.ToString() ?? "",
            "aura:nightVisionProsequor" => Signed(op["perceptionBonus"]),
            "aura:emitLight" when op["value"] != null => Signed(op["value"]),
            "aura:emitLight" => ((string?)op["operation"] == "add" ? "+ HSV " : "HSV ")+
                (op["lightHSV"] == null ? string.Join(", ", EmitLight.DefaultLight) : List("lightHSV")),
            "aura:effectResistance" => string.Join(", ",new[]{"magnitude","duration"}
                .Where(k=>op[k]!=null).Select(k=>T(k+"-resistance",(double)op[k]!*100))),
            "aura:cleanse" => op["count"]?.ToString() ?? T("all"),
            _ => ""
        };
        if (type == "aura:cleanse")
            foreach (var key in new[] { "magnitude", "duration" })
                if (op[key+"Reduction"] is {} reduction)
                    value += " · " + T(key+"-reduction", (double)reduction * 100);
        if (type == "aura:modifyWatchedAttribute") label = Clean((string?)op["key"] ?? label);
        if (type == "aura:actionSpeed") label = T("action-smithing");
        if (stat.Length > 0) label = lookup("aura:tip-stat-"+stat) ?? Human(stat);
        string result = value.Length==0 ? label : label+" "+Clean(value);
        string filter = List("damageTypes")+List("tags");
        if (filter.Length > 0) result += " ("+filter+")";
        if (op["scaling"] is JObject scale)
            result += " · "+T("scaling",Human((string?)scale["key"] ?? (string?)scale["source"] ?? ""));
        return result;
    }
}
