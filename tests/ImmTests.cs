using Aura;
using Newtonsoft.Json.Linq;

internal static class ImmTests
{
    private static JObject Read(string path) =>
        JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, path)));

    private static readonly JToken Sections = Read("assets/aura/config/imm.json")["Configuration"]!;
    internal static JToken Settings(string section) =>
        Sections.Single(b => (string?)b["ConfigLabel"] == "aura:" + section)["Settings"]!;

    internal static void Run(Action<bool,string> check)
    {
        var labels = Read("assets/aura/lang/en.json");
        bool Localized(JToken? key) => (string?)key is string id && id.StartsWith("aura:") &&
            !string.IsNullOrWhiteSpace((string?)labels[id[5..]]);
        var hud = JObject.FromObject(new HudConfig());
        hud["Bars"]![0]!["StartX"] = -73.5;
        hud["Filters"]!["Custom"] = "brew,-poison";
        var server = JObject.FromObject(new ServerSettings());
        var groups = new Dictionary<string,string[]>
        {
            ["hud"] = ["UseGameTime","Filters.Buffs","Filters.Debuffs","ShowEffectNotifications","ShowItemTooltips"],
            ["visuals"] = ["ShowScreenEffects","ShowCastParticles","EnableContinuousEffects","ShowEntityHighlights","MaxHighlightedEntities","ContinuousParticleBudget","ParticleLodStart","SoundVolume"],
            ["server"] = ["EnablePollingEffects","DeferredWatchedAttributes","DeferExternalNotifications","NearbyRange","MaxReactionDepth","EnableEntityPropertyEffects"],
            ["movement"] = ["EnableSteppingEffects","EnableClimbingEffects","WallClimbingExclusions","EnableVelocityFallDamage","EnableActionSpeedEffects"],
            ["debug-section"] = ["EnableTestingCommands","EnableDetailedApplicationReports","EnablePatchDiagnostics","EnableTimingDiagnostics",
                "EnableWatchedAttributeDiagnostics","WatchedAttributeIncludeNonPlayers","WatchedAttributeThreshold","WatchedAttributeReportInterval"]
        };
        check(Sections.Count() == groups.Count, "IMM section count");
        foreach (var block in Sections)
        {
            string key = ((string)block["ConfigLabel"]!)[5..];
            bool client = key is "hud" or "visuals";
            check(Localized(block["ConfigLabel"]) && (string?)block["ConfigSource"] == "ModConfig" &&
                (string?)block["ConfigSide"] == (client ? "Client" : "Server") &&
                (string?)block["ConfigFile"] == (client ? "aura-hud.json" : "aura-server.json"), $"IMM {key} routing");
            var fields = Settings(key);
            check(fields.Select(f => (string)f["Map"]!).Order().SequenceEqual(groups[key].Order()), $"IMM {key} controls");

            // Model successive IMM path edits, reloading through Aura after each one.
            var file = client ? hud : server;
            foreach (var field in fields)
            {
                string path = (string)field["Map"]!;
                var value = file.SelectToken(path, true)!;
                string type = value.Type == JTokenType.Integer ? "Slider" : value.Type.ToString();
                check((string?)field["Type"] == type && Localized(field["Label"]) && Localized(field["Description"]), $"IMM {path} control");
                if (type == "Slider")
                {
                    int min = (int)field["Min"]!, max = (int)field["Max"]!, step = (int)field["Step"]!;
                    check(min < max && step > 0 && (int)value >= min && (int)value <= max &&
                        ((int)value - min) % step == 0 && (max - min) % step == 0, $"IMM {path} bounds");
                    value.Replace((int)value == min ? max : min);
                }
                else if (type == "Boolean") value.Replace(!(bool)value);
                else value.Replace("custom,-excluded");
                var loaded = client ? JObject.FromObject(file.ToObject<HudConfig>()!) : JObject.FromObject(file.ToObject<ServerSettings>()!);
                check(JToken.DeepEquals(file, loaded), $"IMM {path} round trip preserves other settings");
            }
        }
    }
}
