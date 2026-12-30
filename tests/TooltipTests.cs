using Aura;
using Vintagestory.API.Config;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

internal static class TooltipTests
{
    private sealed class TestItem : Item
    {
        public override void GetHeldItemInfo(ItemSlot slot, System.Text.StringBuilder text, IWorldAccessor world, bool debug)
            => text.Append("Vanilla");
    }

    internal static void Run(Action<bool,string> check)
    {
        var labels = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"assets/aura/lang/en.json")));
        string? Localize(string key) => (string?)labels[key.StartsWith("aura:") ? key[5..] : key];
        var config = new HudConfig();
        long now = 100;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var stack = new ItemStack(new TestItem { Code=new("example:sword"), Durability=1000 });
        var storage = new EffectStorage(effects,stack.Attributes,new("item","example:sword"),()=>{},_=>{},null,stack);
        string Sample(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json"));
        storage.Add("oil",EffectSpec.Parse(Sample("flexibility")));
        storage.Add("brew",EffectSpec.Parse(Sample("bleeding")),1.5,60,"seconds");
        var root = stack.Attributes.GetTreeAttribute(EffectStorage.Key)!;
        var rows = root.GetTreeAttribute("effects")!;
        string Show(long generation=0) => ItemTooltips.Append("Vanilla",root,generation,now,config,new(30,24,30,360),Localize);
        storage.Add("fletching",EffectSpec.Parse(Sample("reinforced-arrows")));
        check(Show().Contains("Arrow breakage reduction +5 percentage points"),"arrow bonus tooltip uses percentage points");
        storage.Remove("fletching");
        storage.Add("light",EffectSpec.Parse(Sample("default-light")));
        check(Show().Contains("HSV 0, 0, 10"),"tooltip includes default light");
        storage.Set(new("light",EffectSpec.Parse(Sample("stacking-light"))));
        check(Show().Contains("+ HSV 7, 7, 7"),"tooltip distinguishes additive light");
        storage.Remove("light");
        storage.Add("chill",EffectSpec.Parse(Sample("body-cooling")));
        check(Show().Contains("Body temperature -0.5 °C → 35 °C"),"temperature tooltip includes signed step and target");
        storage.Remove("chill");
        storage.Add("weak",EffectSpec.Parse(Sample("partial-antidote")));
        check(Show().Contains("strength −50%") && Show().Contains("remaining time −25%"),
            "partial cleanser tooltip distinguishes both reductions");
        storage.Remove("weak");
        string first = Show();
        check(config.ShowItemTooltips && first.StartsWith("Vanilla") && first.Contains("Flexibility") &&
            first.Contains("Walking speed ×0.75") && first.Contains("Durability loss ×1.3") &&
            first.Contains("Wear remaining 100"),"stored item modifiers, wear and original tooltip");
        check(first.Contains("Charges 1.5") && first.Contains("Storage expires in 00:30:00 game time") &&
            first.Contains("Lasts 00:05:00 game time") && first.Contains("Every 00:01:30 game time") &&
            first.Contains("Health -2 HP"),"charges, storage expiry and applied interval are distinct");
        string previous = Lang.CurrentLocale, fallback = Lang.DefaultLocale;
        Lang.ChangeLanguage("test-aura");
        Lang.DefaultLocale = "test-aura";
        Lang.AvailableLanguages["test-aura"] = SurvivalTests.Stub.Create<ITranslationService>((name,args) =>
        {
            string key = (string)args![0]!;
            return name switch
            {
                "HasTranslation" => Localize(key) != null,
                "GetUnformatted" => Localize(key) ?? key,
                _ => throw new InvalidOperationException(name)
            };
        });
        try
        {
            using var hooks = new GameHooks(null,()=>now) { ClientGeneration=0, TooltipSettings=()=>config };
            var slot = new DummySlot(stack);
            check(slot.GetStackDescription(null!,false).Contains("Wear remaining 100"),"slot hook renders localized templates");
            config.ShowItemTooltips=false;
            check(slot.GetStackDescription(null!,false)=="Vanilla","slot hook follows live client toggle");
            config.ShowItemTooltips=true;
        }
        finally
        {
            Lang.AvailableLanguages.Remove("test-aura");
            Lang.DefaultLocale=fallback;
            Lang.ChangeLanguage(previous);
        }
        config.UseGameTime=false;
        now+=10000;
        root.SetDouble("wear",12.5);
        var brew=rows.GetTreeAttribute("brew")!;
        brew.SetLong("pausedAt",now);
        now+=70000;
        check(Show().Contains("Paused") && Show().Contains("00:00:50 play time") &&
            Show().Contains("Wear remaining 87.5"),"paused storage and current wear follow client display settings");
        check(Show(2)=="Vanilla" && Show(-1)=="Vanilla","uninstalled and unsynchronized rows hidden");
        config.ShowItemTooltips=false;
        check(Show()=="Vanilla","client disables the entire item effect section");
        config.ShowItemTooltips=true;
        brew.RemoveAttribute("pausedAt");
        check(!Show().Contains("Bleeding") && rows.HasAttribute("brew"),"expired effects hidden without client deletion");
        labels["example:aura-effect-flexibility"]="Oil of Flexibility";
        labels["example:aura-description-flexibility"]="More flexible armor";
        check(Show().Contains("Oil of Flexibility") && Show().Contains("More flexible armor") &&
            !Show().Contains("Walking speed") && Show().Contains("Wear remaining"),"provider titles and operation replacements preserve metadata");
        root.SetDouble("wear",100);
        check(Show()=="Vanilla","spent wear hidden");
        var coating = JObject.Parse(Sample("deflecting-armor"));
        coating["duration"] = JObject.Parse("{type:'durability',fraction:0.1}");
        var children = (JArray)coating["wearerEffects"]!;
        children.Insert(0,JToken.Parse(Sample("talent")));
        storage.Add("guard",new(coating));
        var guard = rows.GetTreeAttribute("guard")!;
        check(Show().Contains("Armor deflection · Charges 3") && Show().Contains("Wear remaining 100") &&
            !guard.HasAttribute("hit1"),"new coating shows wear and full charges without modifying the stack");
        guard.GetOrAddTreeAttribute("hit1").SetInt("spent",2);
        storage.RecordLoss(13);
        labels["example:aura-description-deflecting-armor"]="Custom guard";
        check(Show().Contains("Custom guard") && Show().Contains("Armor deflection · Charges 1") &&
            Show().Contains("Wear remaining 87"),"localized tooltip preserves independent charge and wear counters");
        guard.GetTreeAttribute("hit1")!.SetInt("spent",3);
        check(Show().Contains("Armor deflection · Charges 0") && Show().Contains("Wear remaining 87"),
            "exhausted reaction shows zero while coating remains");
        storage.Remove("guard");
        var test=rows.GetOrAddTreeAttribute("test");
        test.SetString("spec","{");
        check(Show()=="Vanilla","malformed record ignored");
        foreach (var file in Directory.GetFiles(Path.Combine(AppContext.BaseDirectory,"specs"),"*.json"))
        {
            test.SetString("spec",File.ReadAllText(file));
            string text=Show();
            if (!text.Contains("Disabled") || !text.Contains("</font>")) throw new Exception("Missing tooltip for "+file);
        }
        check(true,"all sample specifications produce descriptions including third-party operations");
    }
}
