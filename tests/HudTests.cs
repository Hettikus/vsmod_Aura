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
        JObject Read(string relative) => JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,relative)));
        var sample = Read("hud/aura-hud.json");
        check(JsonConvert.SerializeObject(JsonConvert.DeserializeObject<HudConfig>(sample.ToString()))==configJson,
            "documented HUD defaults match runtime");
        var labels = Read("assets/aura/lang/en.json");
        var format = new ItemTooltips(k=>(string?)labels[k[5..]],new(30,24,30,360),1,false);
        var tooltip = new HudStatus { Code="demo:arrow-catch", Source="test:sword", Charges=2,MaxCharges=5,
            CooldownRemainingMs=5000, CooldownMs=10000, Stacks=2, StackLimit=3, RemainingMs=61000,
            Preview=ItemTooltips.Preview(Read("specs/arrow-catch.json")) };
        string hover=format.Hover(tooltip,1000);
        check(hover.Contains("50% chance") && hover.Contains("Charges 2/5") && hover.Contains("Cooldown 4/10 s") &&
            hover.Contains("25%") && hover.Contains("Stacks 2/3") && hover.Contains("00:01:00") &&
            hover.Contains("test:sword") && !tooltip.Preview.Contains("particles"),"hover shows conditional attack, counters and source");
        tooltip.Preview=ItemTooltips.Preview(JObject.Parse("""
            {trigger:{type:'onHitReceived',spawnGroups:['hostile'],excludedTags:['animal'],codes:['game:*'],
                conditions:[{any:[{source:'healthPercent',max:50},{source:'watchedAttribute',key:'mark',equals:true}]}]}}
            """));
        hover=format.Hover(tooltip,0);
        check(hover.Contains("Attacker must satisfy") && hover.Contains("50%") && hover.Contains("mark") &&
            hover.Contains("Attacker spawn groups hostile") && hover.Contains("Excluded attacker tags animal") &&
            hover.Contains("Attacker codes game:*"),"filtered deflection hover names the incoming restrictions");
        tooltip.Preview=ItemTooltips.Preview(JObject.Parse("""
            {operations:[{type:'aura:modifyStat',stat:'walkspeed',valueByTier:{'1':0.1,'2':0.25},scaling:{source:'altitude'}},
                {type:'demo:custom',secret:'private'}]}
            """));
        tooltip.Tier=2;
        check(format.Hover(tooltip,0).Contains("Walking speed +0.25") && !tooltip.Preview.Contains("private") &&
            !tooltip.Preview.Contains("altitude"),"HUD uses current tier base value and omits provider payload");
        check(!settings.ShowEffectNotifications && !new JObject().ToObject<HudConfig>()!.ShowEffectNotifications &&
            JObject.Parse("{ShowEffectNotifications:true}").ToObject<HudConfig>()!.ShowEffectNotifications,
            "effect notifications opt in per client");
        var one=Item("buff");
        var two=Item("buff");
        var different=Item("debuff");
        different.Code="test:cold";
        two.Charges=3;
        check(!StatusNotifications.Changes([one],[two]).Any(),"charge or timer update is silent");
        check(StatusNotifications.Changes([one,different],[one,two]).SequenceEqual(
            new[] { ("test:cold","lost",0),("demo:test","stacks",2) }) &&
            StatusNotifications.Changes([], [one,two]).Single()==("demo:test","gained",2),
            "one local notice per changed effect code");
        check(new[]{"gained","lost","stacks"}.All(k=>labels["notice-"+k]!=null),"localized status notifications");
        var server = ImmTests.Settings("server");
        var roots = server.Single(t => (string?)t["Map"] == nameof(ServerSettings.DeferredWatchedAttributes));
        check((string?)roots["Type"]=="String" && labels["defer-watched"] != null && labels["defer-watched-help"] != null &&
            new ServerSettings().DeferredWatchedAttributes=="temporalStability,hunger" &&
            JsonConvert.DeserializeObject<ServerSettings>("""{"DeferredWatchedAttributes":""}""")!.DeferredWatchedAttributes=="",
            "server IMM watched defaults and empty immediate mode");
        var external = server.Single(t => (string?)t["Map"] == nameof(ServerSettings.DeferExternalNotifications));
        check((string?)external["Type"]=="Boolean" && labels["defer-external"] != null && labels["defer-external-help"] != null &&
            new ServerSettings().DeferExternalNotifications &&
            !JsonConvert.DeserializeObject<ServerSettings>("""{"DeferExternalNotifications":false}""")!.DeferExternalNotifications,
            "server IMM defers external notifications by default and accepts immediate mode");
        var toggle = server.Single(t => (string?)t["Map"] == nameof(ServerSettings.EnablePollingEffects));
        check((string?)toggle["Type"]=="Boolean" && (string?)toggle["Map"]==nameof(ServerSettings.EnablePollingEffects) &&
            labels[((string)toggle["Label"]!).Split(':')[1]] != null && labels[((string)toggle["Description"]!).Split(':')[1]] != null &&
            new ServerSettings().EnablePollingEffects &&
            !JsonConvert.DeserializeObject<ServerSettings>("""{"EnablePollingEffects":false}""")!.EnablePollingEffects,
            "server IMM switch defaults on and reads false");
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
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var spec = Read("specs/night-vision.json");
        spec["icon"] = "demo:textures/icons/sheet.png";
        spec["iconUV"] = new JArray(32, 8, 64, 24);
        var definition = catalog.Compile(new(spec));
        var host = new Vintagestory.API.Common.EntityPlayer();
        var effects = new Effects(catalog, () => 0, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        effects.Apply(host, definition, "sheet", 1, false);
        var cropped = Serializer.DeepClone(effects.ClientSnapshot(host)).Items.Single();
        var region = cropped.IconUV!;
        check(region == definition.IconUV && cropped.Icon == definition.Icon &&
            region.Quad(128,32).Uv.SequenceEqual(new float[] {.25f,.25f,.5f,.25f,.5f,.75f,.25f,.75f}) &&
            HudLayout.Fit(region.Width,region.Height,40)==(40d,20d), "HUD atlas rectangle and aspect survive sync");
        bool outside = false;
        try { region.Quad(64,23); } catch (InvalidDataException) { outside = true; }
        check(outside, "icon rectangle cannot extend past PNG");
        bool InvalidCrop()
        {
            try { catalog.Compile(new(spec)); return false; }
            catch (ArgumentException) { return true; }
        }
        foreach (string invalid in new[] {"null","[0,0,10]","[-1,0,2,2]","[0,0,0,4]","[0,5,4,4]","[0,0,1.5,2]","[0,0,2,2147483648]"})
        {
            spec["iconUV"] = JToken.Parse(invalid);
            check(InvalidCrop(), "reject iconUV " + invalid);
        }
        spec["iconUV"] = new JArray(0,0,10,10);
        check(catalog.Compile(new(spec)).IconUV!.Quad(12,12).Uv[4]==10f/12, "padded HUD icon");
        spec.Remove("icon");
        check(InvalidCrop(), "iconUV requires icon");
        good.Icon="demo:textures/icons/oil.png";
        good.RemainingMs=123456;
        using var buffer = new MemoryStream();
        Serializer.Serialize(buffer,new HudSnapshot { Items=[good,bad] });
        buffer.Position=0;
        var snapshot=Serializer.Deserialize<HudSnapshot>(buffer);
        check(snapshot.Items.Length==2 && snapshot.Items[0].Icon==good.Icon && snapshot.Items[0].IconUV==null && snapshot.Items[0].RemainingMs==123456 &&
            snapshot.Items[0].Tags.Single()=="buff" && snapshot.Items[1].RemainingMs==null,"HUD packet round trip");
        check(Serializer.Deserialize<HudSnapshot>(new MemoryStream()).Items.Length==0,"empty clearing packet");
    }
}
