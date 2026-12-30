using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Config;

namespace Aura;

internal sealed partial class ItemTooltips
{
    // Do not ship provider payloads, internal source IDs, stack attributes or presentation layers.
    internal static string Preview(JObject data)
    {
        var preview = new JObject();
        var ops = new JArray();
        foreach (var op in (data["operations"] as JArray ?? []).OfType<JObject>())
        {
            var entry = new JObject { ["type"] = op["type"] };
            if (op["type"]?.ToString().StartsWith("aura:",StringComparison.Ordinal) == true)
                foreach (var p in op.Properties())
                    if (p.Name == "effect" && p.Value is JObject) continue;
                    else if (p.Name is "valueFrom" or "value" or "valueByTier" or "stat" or "property" or "operation" or "percent" or
                        "lightHSV" or "tags" or "damageTypes" or "multiplier" or "strength" or "perceptionBonus" or
                        "magnitude" or "duration" or "count" or "tag" or "effect")
                        entry[p.Name] = p.Value;
            ops.Add(entry);
        }
        preview["operations"] = ops;
        if (data["trigger"] is JObject trigger && (string?)trigger["type"] is "onHitReceived" or "interval")
            preview["trigger"] = new JObject(trigger.Properties().Where(p => p.Name is "type" or "chance" or "attackType"
                or "minimumDamage" or "maximumDamage" or "damageTypes" || EntityFilter.IsField(p.Name)));
        if (data["conditions"] != null) preview["conditions"] = data["conditions"];
        return preview.ToString(Formatting.None);
    }

    private string ConditionText(JObject obj)
    {
        foreach (string group in new[] {"any","all"})
            if (obj[group] is JArray nested)
                return "(" + string.Join(" " + T(group == "any" ? "or" : "and") + " ",nested.OfType<JObject>().Select(ConditionText)) + ")";
        string source = (string?)obj["source"] ?? "";
        string name = lookup("aura:tip-stat-"+source) ?? Human(source);
        if (obj["key"] is {} key) name += " " + Clean(key.ToString(Formatting.None).Trim('"'));
        if (obj["relativeTo"] is {} relative) name += " / " + Clean(relative.ToString());
        string suffix = source.EndsWith("Percent",StringComparison.Ordinal) ? "%" : "";
        foreach (var p in obj.Properties())
        {
            if (p.Name is "source" or "key" or "relativeTo" or "negate") continue;
            string op = p.Name switch { "max" => "≤", "min" => "≥", "equals" or "value" => "=", _ => Human(p.Name) };
            name += " " + op + " " + Clean(p.Value.ToString(Formatting.None).Trim('"')) + suffix;
        }
        return (bool?)obj["negate"] == true ? T("negate",name) : name;
    }

    internal string Hover(HudStatus status, long elapsed)
    {
        var lines = new List<string> { Name(status.Code,"effect") };
        var description = lookup(status.Code.Replace(":",":aura-description-"));
        if (!string.IsNullOrWhiteSpace(description)) lines.Add(System.Text.RegularExpressions.Regex.Replace(description,"<[^>]+>",""));
        if (status.Preview is {} json)
        {
            var data = JObject.Parse(json);
            if (data["operations"] is JArray ops)
                foreach (var op in ops.OfType<JObject>())
                {
                    if (op["valueByTier"] is JObject tiers && tiers[status.Tier.ToString()] is {} amount)
                    {
                        op.Remove("valueByTier");
                        op["value"] = amount;
                    }
                    lines.Add(Operation(op));
                }
            if (data["trigger"] is JObject trigger)
            {
                if ((string?)trigger["type"] == "onHitReceived")
                {
                    string attack = T((string?)trigger["attackType"] ?? "any");
                    lines.Add(T("chance",attack,100*((double?)trigger["chance"] ?? 1)));
                    if (trigger["damageTypes"] is JArray types) lines.Add(string.Join(", ",types.Values<string>()));
                    foreach (var field in trigger.Properties())
                        if (EntityFilter.IsField(field.Name) && field.Value is JArray { Count:>0 } values)
                        {
                            if (field.Name=="conditions")
                                foreach (var condition in values.OfType<JObject>())
                                    lines.Add(T("attacker-condition",ConditionText(condition)));
                            else lines.Add(T("attacker-"+field.Name,string.Join(", ",values.Values<string>())));
                        }
                    if (trigger["minGeneration"] != null || trigger["maxGeneration"] != null)
                        lines.Add(T("attacker-generation",trigger["minGeneration"]?.ToString() ?? "0",trigger["maxGeneration"]?.ToString() ?? "∞"));
                    if (trigger["minimumDamage"] != null || trigger["maximumDamage"] != null)
                        lines.Add(T("incoming",trigger["minimumDamage"]?.ToString() ?? "0",trigger["maximumDamage"]?.ToString() ?? "∞"));
                }
                if (status.IntervalMs > 0) lines.Add(T("interval",Time(status.IntervalMs)));
            }
            if (data["conditions"] is JArray conditions)
                foreach (var condition in conditions.OfType<JObject>()) lines.Add(ConditionText(condition));
        }
        if (status.StackLimit > 1 || status.Stacks > 1) lines.Add(T("stacks",status.Stacks,status.StackLimit));
        if (status.Charges is int left) lines.Add(T("charges",left)+(status.MaxCharges > 0 ? "/"+status.MaxCharges : ""));
        if (status.CooldownMs > 0) lines.Add(T("cooldown",Math.Ceiling(status.CooldownLeft(elapsed)/1000d),status.CooldownMs/1000d));
        if (status.RemainingMs is long ms) lines.Add(T("remaining",Time(Math.Max(0,ms-(status.Paused ? 0 : elapsed)))));
        else lines.Add(T("permanent"));
        if (status.Paused) lines.Add(T("paused"));
        if (status.Source is {} source) lines.Add(T("source",Clean(source)));
        return string.Join("\n",lines);
    }
}

internal sealed partial class StatusHud
{
    private LoadedTexture? hoverTexture;
    private HudStatus? hoverStatus;
    private long hoverSecond;
    private void ClearHover()
    {
        hoverTexture?.Dispose();
        hoverTexture = null;
        hoverStatus = null;
    }

    private void DrawHover(long second, double scale)
    {
        if (capi.Input.MouseGrabbed) { ClearHover(); return; }
        int x = capi.Input.MouseX, y = capi.Input.MouseY;
        HudStatus? target = null;
        foreach (var slot in slots)
            if (x >= slot.X && x < slot.X + slot.Size && y >= slot.Y && y < slot.Y + slot.Size)
                target = slot.Status;
        if (target == null) { ClearHover(); return; }
        int width = capi.Render.FrameWidth, height = capi.Render.FrameHeight;
        if (hoverStatus != target || hoverSecond != second && (target.RemainingMs != null || target.CooldownLeft(clock-received-1000) > 0))
        {
            ClearHover();
            hoverStatus = target;
            hoverSecond = second;
            var cal = capi.World.Calendar;
            double speed = cal == null ? 1 : cal.SpeedOfTime * cal.CalendarSpeedMul;
            var formatter = new ItemTooltips(key => Lang.GetUnformatted(key) is {} name && name != key ? name : null,
                default,config.DisplayRate(speed),config.UseGameTime && speed > 0);
            string text;
            try { text = formatter.Hover(target,clock-received); }
            catch (Exception) { text = target.Code; }
            hoverTexture = capi.Gui.TextTexture.GenTextTexture(text,CairoFont.WhiteSmallText(),
                Math.Max(1,Math.Min(width-40,(int)(350*scale))),new TextBackground {
                    Padding = (int)(9*scale), FillColor = [0.09,0.07,0.05,0.96], BorderWidth = 1, Radius = 4 });
        }
        if (hoverTexture is not {} texture) return;
        double factor = Math.Min(1,Math.Min((width-8d)/texture.Width,(height-8d)/texture.Height));
        double w = texture.Width*factor, h = texture.Height*factor;
        double left = x + w + 20 < width ? x + 16 : Math.Max(4,x-w-16);
        capi.Render.Render2DTexturePremultipliedAlpha(texture.TextureId,left,Math.Max(4,Math.Min(y+14,height-h-4)),w,h);
    }
}
