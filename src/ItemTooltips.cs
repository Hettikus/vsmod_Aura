using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Datastructures;

namespace Aura;

// Read the synchronized stack directly. EffectStorage.Get can delete expired rows
// and compiling a definition would require the server's operation registry.
internal sealed class ItemTooltips(Func<string,string?> lookup, Calendar calendar, double rate, bool gameTime)
{
    private static readonly ConditionalWeakTable<string,JObject> specs = new();

    internal static string Append(string original, ITreeAttribute root, long generation, long now,
        HudConfig config, Calendar calendar, Func<string,string?> lookup)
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
                var text = formatter.Describe(data, row, root.GetDouble("wear"), paused ?? now, paused.HasValue);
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
    private string Name(string code, string kind)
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

    private string Describe(JObject data, ITreeAttribute row, double wear, long now, bool paused)
    {
        if (data["code"]?.Type != JTokenType.String || data["operations"] is not JArray { Count: >0 } ops)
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
        else foreach (var op in ops.OfType<JObject>()) text.AppendLine().Append("  ").Append(Operation(op));
        return text.ToString();
    }

    private string Operation(JObject op)
    {
        string type = (string?)op["type"] ?? throw new ArgumentException("Missing operation");
        string label = Name(type,"operation");
        if (!type.StartsWith("aura:",StringComparison.Ordinal)) return label;
        string List(string key) => op[key] is JArray a ? string.Join(", ",a.Select(t=>Clean(t.ToString()))) : "";
        string Signed(JToken? value) => ((double?)value ?? 0).ToString("+0.####;-0.####;0");
        string Amount(JToken? amount) => amount?.Type == JTokenType.Boolean
            ? T((bool)amount ? "yes" : "no")
            : (string?)op["operation"] == "multiply" ? "×"+amount : Signed(amount);
        string Numeric() => op["valueByTier"] is JObject tiers
            ? string.Join(", ",tiers.Properties().Select(p=>T("tier",Clean(p.Name),Amount(p.Value))))
            : Amount(op["value"]);
        string stat = (string?)op["stat"] ?? (string?)op["property"] ?? "";
        string value = type switch
        {
            "aura:modifyHealth" or "aura:modifyMaxHealth" => Signed(op["value"])+" HP",
            "aura:modifyHealthPercent" or "aura:modifyMaxHealthPercent" or "aura:modifyTemporalStabilityPercent"
                => Signed(op["percent"])+"%",
            "aura:modifyStat" or "aura:modifyEntityProperty" or "aura:modifyItemStat" => Numeric(),
            "aura:modifyStackLimit" => Clean((string?)op["tag"] ?? (string?)op["effect"] ?? "")+" "+Numeric(),
            "aura:damageResistance" => $"{(double)op["value"]!*100:0.####}%",
            "aura:healingMultiplier" or "aura:naturalRegenMultiplier" or "aura:temporalStabilityDrain" => "×"+op["value"],
            "aura:nightVision" => op["strength"]?.ToString() ?? "",
            "aura:nightVisionProsequor" => Signed(op["perceptionBonus"]),
            "aura:emitLight" => "HSV "+List("lightHSV"),
            "aura:heatResistantHands" => string.Join(", ",new[]{"allowHolding","allowCrafting"}
                .Where(k=>(bool?)op[k]==true).Select(k=>T(k))),
            "aura:effectResistance" => string.Join(", ",new[]{"magnitude","duration"}
                .Where(k=>op[k]!=null).Select(k=>T(k+"-resistance",(double)op[k]!*100))),
            "aura:cleanse" => op["count"]?.ToString() ?? T("all"),
            _ => ""
        };
        if (stat.Length > 0) label = lookup("aura:tip-stat-"+stat) ?? Human(stat);
        string result = value.Length==0 ? label : label+" "+Clean(value);
        string filter = List("damageTypes")+List("tags");
        if (filter.Length > 0) result += " ("+filter+")";
        if (op["scaling"] is JObject scale)
            result += " · "+T("scaling",Human((string?)scale["key"] ?? (string?)scale["source"] ?? ""));
        return result;
    }
}
