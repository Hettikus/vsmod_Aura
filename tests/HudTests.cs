using Aura;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ProtoBuf;

internal static class HudTests
{
    internal static void Run(Action<bool,string> check)
    {
        HudStatus Item(params string[] tags) => new() { Code="demo:test", Tags=tags };
        var settings = new HudConfig();
        List<HudSlot> Arrange(params HudStatus[] items) => HudLayout.Arrange(settings,items,1200,936,1);
        var configJson = JsonConvert.SerializeObject(settings);
        var defaults = JObject.Parse(configJson);
        JObject Read(string relative) => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,relative)));
        var sample = Read("hud/aura-hud.json");
        check(JsonConvert.SerializeObject(JsonConvert.DeserializeObject<HudConfig>(sample.ToString()))==configJson,
            "documented HUD defaults match runtime");
        var imm = Read("assets/aura/config/imm.json")["Configuration"]![0]!;
        var labels = Read("assets/aura/lang/en.json");
        var server = Read("assets/aura/config/imm.json")["Configuration"]![1]!;
        var toggle = server["Settings"]![0]!;
        check((string?)server["ConfigSide"]=="Server" && (string?)server["ConfigFile"]=="aura-server.json" &&
            (string?)toggle["Type"]=="Boolean" && (string?)toggle["Map"]==nameof(ServerSettings.EnablePollingEffects) &&
            labels[((string)toggle["Label"]!).Split(':')[1]] != null && labels[((string)toggle["Description"]!).Split(':')[1]] != null &&
            new ServerSettings().EnablePollingEffects &&
            !JsonConvert.DeserializeObject<ServerSettings>("""{"EnablePollingEffects":false}""")!.EnablePollingEffects,
            "server IMM switch defaults on and reads false");
        check((string?)imm["ConfigSide"]=="Client" && (string?)imm["ConfigFile"]=="aura-hud.json" &&
            imm["Settings"] is JArray { Count:4 } fields &&
            fields.Select(f => (string?)f["Map"]).ToHashSet().SetEquals(["ShowItemTooltips","UseGameTime","Filters.Buffs","Filters.Debuffs"]) &&
            fields.All(f => (string?)f["Type"]==defaults.SelectToken((string)f["Map"]!)?.Type.ToString() &&
                labels[((string)f["Label"]!).Split(':')[1]] != null &&
                labels[((string)f["Description"]!).Split(':')[1]] != null),
            "IMM item tooltips, timer switch and both tag filters match the client config and translations");
        check(settings.UseGameTime && (bool?)sample["UseGameTime"]==true &&
            HudLayout.Timer(120000,settings.DisplayRate(30))=="01:00" &&
            HudLayout.Timer(119000,settings.DisplayRate(30))=="01:00" &&
            HudLayout.Timer(118000,settings.DisplayRate(30))=="00:59","game time default and minute rounding");
        check(HudLayout.Timer(120000,settings.DisplayRate(15))=="00:30" &&
            HudLayout.Timer(null,settings.DisplayRate(15))==null &&
            HudLayout.Timer(0,settings.DisplayRate(15))=="00:00","live calendar rate, permanent and expired effects");
        check(settings.DisplayRate(0)==1 && settings.DisplayRate(double.NaN)==1,"invalid calendar rate fallback");
        settings.UseGameTime=false;
        check(HudLayout.Timer(120000,settings.DisplayRate(30))=="00:02" &&
            !JsonConvert.DeserializeObject<HudConfig>(JsonConvert.SerializeObject(settings))!.UseGameTime,
            "real time switch survives reload");
        settings = JsonConvert.DeserializeObject<HudConfig>(configJson)!;
        check(settings.Bars.Count==2 && settings.Filters.Count==2,"settings round trip without duplicating bars");
        var bad = Item("debuff");
        var good = Item("buff");
        var pair = Arrange(bad,good);
        check(pair.Count==2 && pair[0].Status==good && pair[0].X+pair[0].Size==926 && pair[0].Y==10 &&
            pair[1].Status==bad && pair[1].Y>pair[0].Y+pair[0].Size,"map anchor and buff before debuff");
        var buffs = Enumerable.Range(0,21).Select(_=>Item("buff")).ToArray();
        var rows=Arrange([..buffs,bad]);
        check(rows.Count==22 && rows[9].Y==rows[0].Y && rows[9].X<rows[1].X &&
            rows[10].X==rows[0].X && rows[10].Y>rows[9].Y && rows[20].Y>rows[19].Y,
            "right to left, ten per row, independent copies");
        check(rows[21].Y==pair[1].Y+rows[20].Y-rows[0].Y,"extra rows push the lower bar down");
        check(Arrange(Item("buff","debuff")).Count==1 && Arrange(Item("unrelated")).Count==0,
            "first matching bar owns each instance");
        settings.Filters["Buffs"]=" blessing, buff, -hidden, -debuff, ";
        check(Arrange(Item("blessing","hidden"),Item("hidden","buff"),Item("blessing"),Item("buff","debuff")).Count==2,
            "negative tag wins regardless of tag order");
        check(Arrange(Item("buff","debuff")).Single().Y==pair[1].Y,"excluded status can match a later bar");
        settings.Filters["Private"]="demo:rare";
        settings.Bars.Add(new HudBar { Filter="Private",Anchor="left",StartX=8,StartY=17,IconSize=22,
            TextSize=9,WrapCount=2,Growth="right" });
        var extra = Arrange(good,Item("demo:rare"),Item("demo:rare"),Item("demo:rare"));
        check(extra[1].X==8 && extra[1].Y==17 && extra[1].TextSize==9 && extra[1].Size==22 &&
            extra[2].X>extra[1].X && extra[3].Y>extra[1].Y && extra[0].Size==40,"third bar with independent layout");
        settings.Bars.Clear();
        check(Arrange(good,bad).Count==0,"empty bar collection");
        check(HudLayout.Timer(null)==null && HudLayout.Timer(1)=="00:01" && HudLayout.Timer(60000)=="00:01" &&
            HudLayout.Timer(3660000)=="01:01" && HudLayout.Timer(360000000)=="100:00" &&
            HudLayout.Timer(-200)=="00:00","hours and minutes without permanent labels or negative time");
        check(HudLayout.Fit(128,64,40)==(40d,20d) && HudLayout.Fit(16,32,40)==(20d,40d),"contain icons without distortion");
        check(HudLayout.Arrange(new(),[good],1920,1600,2)[0].Size==64,"physical icon size cap");
        good.Icon="demo:textures/icons/oil.png";
        good.RemainingMs=123456;
        using var buffer = new MemoryStream();
        Serializer.Serialize(buffer,new HudSnapshot { Items=[good,bad] });
        buffer.Position=0;
        var snapshot=Serializer.Deserialize<HudSnapshot>(buffer);
        check(snapshot.Items.Length==2 && snapshot.Items[0].Icon==good.Icon && snapshot.Items[0].RemainingMs==123456 &&
            snapshot.Items[0].Tags.Single()=="buff" && snapshot.Items[1].RemainingMs==null,"HUD packet round trip");
        check(Serializer.Deserialize<HudSnapshot>(new MemoryStream()).Items.Length==0,"empty clearing packet");
    }
}
