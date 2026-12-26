using Aura;
using Suite = AuraTestProvider.Suite;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

internal static class CommandTests
{
    internal static void Run(Action<bool,string> check)
    {
        static bool PlainText(string message) =>
            VtmlParser.Tokenize(null!,message) is [VtmlTextToken token] && token.Text == message;
        check(AuraSystem.CommandUsage.All(pair => PlainText($"/aura {pair.Key} {pair.Value}")),
            "Aura command help survives the game chat parser verbatim");
        string groups = Suite.ListGroups();
        check(PlainText(groups) && groups.Split('\n').Length == Suite.Groups.Count &&
            Suite.Groups.Keys.Where(Suite.RequiresPartner).All(key => groups.Contains(key+" [partner]")),
            "All test groups and partner hints survive the game chat parser");
        check(new[]{Suite.Usage,Suite.NoActiveTest,Suite.InvalidAction,Suite.ManualHint}.All(PlainText),
            "Provider help, idle errors and manual prompts survive the game chat parser verbatim");

        long now = 0;
        var system = new AuraSystem();
        var catalog = (Catalog)AccessTools.Field(typeof(AuraSystem),"catalog").GetValue(system)!;
        catalog.RegisterBuiltins();
        catalog.Register<Probe>("test:count");
        Calendar Calendar() => new(30,24,30,360);
        var runtime = new Effects(catalog,()=>now,Calendar,e=>throw e,_=>{},()=>{});
        AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(system)=runtime;
        AccessTools.FieldRefAccess<AuraSystem,bool>("initialized")(system)=true;
        var host = new TestHost {EntityId=42};
        var user = new Caller {Type=EnumCallerType.Player,Entity=host,CallerPrivileges=[Privilege.chat]};
        var admin = new Caller {Type=EnumCallerType.Player,Entity=host,CallerPrivileges=[AuraSystem.AdminPrivilege]};
        var control = new Caller {Type=EnumCallerType.Player,Entity=host,CallerPrivileges=[Privilege.controlserver]};
        string Run(string command,string args="", Caller? caller=null,bool ok=true)
        {
            var result=system.RunCommand(caller ?? admin,command,args);
            if ((result.Status==EnumCommandStatus.Success)!=ok) throw new Exception($"{command} {args} => {result.StatusMessage}");
            return result.StatusMessage;
        }
        var config = new ServerSettings();
        var settings=ImmTests.Settings("debug-section");
        var labels=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"assets/aura/lang/en.json")));
        check(!config.EnablePatchDiagnostics && !config.EnableDetailedApplicationReports && !config.EnableTestingCommands && !config.EnableTimingDiagnostics && config.NeedsDefaults &&
            !JsonConvert.DeserializeObject<ServerSettings>(JsonConvert.SerializeObject(config))!.NeedsDefaults &&
            new[]{"EnableTestingCommands","EnableTimingDiagnostics","EnableDetailedApplicationReports","EnablePatchDiagnostics"}.All(k=>settings.Any(t=>(string?)t["Map"]==k &&
                (string?)t["Type"]=="Boolean" && labels[t["Label"]!.ToString().Split(':')[1]]!=null &&
                labels[t["Description"]!.ToString().Split(':')[1]]!=null)),"independent default-off server debug switches");
        var json=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","command-test.json"));
        check(Run("list","",user).Contains("No effects") && Run("status","",control).Contains("Timing",StringComparison.OrdinalIgnoreCase),
            "player self-list and controller diagnostics");
        foreach(var cmd in new[]{"patches","types","clear","held","preview","duration","remove","enable","applyjson","status","debug","stats","attribute","conditions","schedule","watched"})
            check(Run(cmd,"",user,false).Contains("auraadmin"),"restrict "+cmd);
        check(!config.EnableWatchedAttributeDiagnostics && !config.WatchedAttributeIncludeNonPlayers &&
            config.WatchedAttributeThreshold==5 && config.WatchedAttributeReportInterval==60 &&
            new[]{"EnableWatchedAttributeDiagnostics","WatchedAttributeIncludeNonPlayers","WatchedAttributeThreshold","WatchedAttributeReportInterval"}
            .All(k=>settings.Any(t=>(string?)t["Map"]==k && labels[t["Label"]!.ToString().Split(':')[1]]!=null &&
                labels[t["Description"]!.ToString().Split(':')[1]]!=null)), "watched profiling defaults and IMM labels");
        var target = typeof(SyncedTreeAttribute).GetMethod(nameof(SyncedTreeAttribute.MarkPathDirty))!;
        bool Installed() => Harmony.GetPatchInfo(target)?.Owners.Contains(WatchedDiagnostics.Owner)==true;
        check(!Installed() && Run("watched").Contains("off"),"watch hook absent by default");
        var player = new EntityPlayer();
        var other = new EntityPlayer();
        var log = new List<string>();
        var report = AccessTools.FieldRefAccess<AuraSystem,WatchedDiagnostics?>("watchedDiagnostics");
        using (var profiler = new WatchedDiagnostics(runtime,()=>{},log.Add))
        {
            report(system)=profiler;
            config.EnableWatchedAttributeDiagnostics=true;
            config.WatchedAttributeReportInterval=2;
            profiler.Configure(config,[player,other,host]);
            check(Installed() && runtime.Schedule.First==2000,"opt-in hook and single report deadline");
            var tree=player.WatchedAttributes;
            int calls=0;
            tree.RegisterModifiedListener("hunger",()=>calls++);
            tree.RegisterModifiedListener("hunger",()=>calls++);
            host.WatchedAttributes.MarkPathDirty("npc");
            player.Attributes.MarkPathDirty("private");
            new EntityPlayer().WatchedAttributes.MarkPathDirty("untracked");
            for(int i=0;i<5;i++)
            {
                tree.MarkPathDirty("low");
                other.WatchedAttributes.MarkPathDirty("low");
                tree.MarkPathDirty("hunger/food");
            }
            tree.MarkPathDirty("hunger.other");
            now=1000;
            tree.MarkPathDirty("low");
            string view=Run("watched","",control);
            check(calls==12 && view.Contains("hunger | 1 | 6 | 6 | 1s") &&
                !view.Contains("food") && !view.Contains("private") && !view.Contains("npc") && !view.Contains("untracked"),
                "count root notifications once across listeners and server player trees only");
            check(view.Contains("low | 2 |") && view.Contains("| 5 | no"),"separate entities and one-second windows");
            runtime.Schedule.Dispatch(now=2000);
            check(log.Count==1 && log[0].Contains("hunger | 1 | 3 | 6 | 1s") && !log[0].Contains("low") &&
                Run("watched").Contains("No watched"),"strict threshold, burst peak and periodic reset");
            runtime.Schedule.Dispatch(now=4000);
            check(log.Count==1 && runtime.Schedule.First==6000,"no empty log reports");
            profiler.Untrack(player);
            tree.MarkPathDirty("gone");
            check(Run("watched").Contains("No watched"),"unloaded tree no longer observed");
            config.WatchedAttributeIncludeNonPlayers=true;
            config.WatchedAttributeThreshold=0;
            profiler.Configure(config,[other,host]);
            host.WatchedAttributes.MarkPathDirty("mod:meter/saturation");
            check(Run("watched").Contains("mod:meter | 1"),"live non-player opt-in preserves namespaces");
            now=4200;
            check(Run("watched","reset").Contains("reset") && Run("watched").Contains("No watched") &&
                runtime.Schedule.First==6200,"command reset restarts the report window");
            check(Run("watched","bad",ok:false).Contains("Expected"),"reject unknown watched arguments");
            host.WatchedAttributes.MarkPathDirty("stats");
            runtime.Schedule.Dispatch(now=6200);
            check(log.Count==2 && log[1].Contains("stats | 1") && log[1].Contains("n/a"),"zero threshold logs nondeferrable stats");
        }
        report(system)=null;
        check(!Installed() && runtime.Schedule.Count==0,"profiling disposal unpatches and cancels deadline");
        now=0;
        check(Run("list","#42",user,false).Contains("only yourself"),"restrict remote inspection");
        check(Run("applyjson",json,ok:false).Contains("off") && runtime.Inspect(host).Length==0,"testing disabled");
        using (var hooks = new GameHooks(runtime,()=>now))
        {
            check(Run("patches").Contains("failed: 0") && Run("patches","smithing").Contains("startHitAction") &&
                Run("patches","missing",ok:false).Contains("Unknown"),"admin inspects installed group targets");
        }
        check(Run("types","aura:modifyEntityProperty").Contains("EnableEntityPropertyEffects") &&
            Run("types","test:count").Contains("Available") && Run("types","example:missing").Contains("NotRegistered") &&
            Run("types","all").Contains("Polling: True"),"administrative operation discovery");
        check(Run("preview","held",control,false).Contains("auraadmin"),"preview requires explicit Aura privilege");
        check(Run("preview","json "+json,ok:false).Contains("off") &&
            Run("preview","held",ok:false).Contains("active hotbar"),"only JSON previews need testing enabled");
        AccessTools.FieldRefAccess<AuraSystem,bool>("testingEnabled")(system)=true;
        check(Run("preview","json "+json).Contains("walkspeed") && runtime.Inspect(host).Length==0,
            "admin command previews without applying");
        check(Run("types").Contains("test:count") && Run("validatejson",json).Contains("test:stride") && runtime.Inspect(host).Length==0,
            "custom type discovery and validation without execution");
        foreach (var command in new[]{"validatejson","applyjson"})
        {
            var diagnostic=Run(command,"{code:'test:bad',operations:[{type:'aura:modifyHealth',value:'bad'}]}",ok:false);
            check(diagnostic.Contains("Provider: test") && diagnostic.Contains("operations[0].value") &&
                diagnostic.Contains("Received: \"bad\""),command+" reports structured validation details");
        }
        Run("applyjson",json+" extra",ok:false);
        Run("applyjson","{code:'test:bad',operations:[{type:'missing:op'}]}",ok:false);
        check(runtime.Inspect(host).Length==0,"invalid or trailing JSON has no side effects");
        Run("applyjson",json);
        var first=runtime.Inspect(host).Single();
        string id=first.CommandId.ToString();
        check(Run("list","",user).Contains("["+id+"]") && !Run("info",id,user).Contains("aura:test-") &&
            Run("info",id).Contains(first.Id) && Run("stats").Contains("walkspeed"),"short IDs, private details and actual contributions");
        Run("applyjson",json);
        check(runtime.Inspect(host).Single().CommandId==first.CommandId,"refresh retains command ID");
        Run("duration","add "+id+" -5s");
        Run("duration","multiply "+id+" 2");
        check(runtime.Schedule.First==50000,"signed command edits and scheduler");
        Run("duration","permanent "+id);
        check(runtime.Schedule.First==null,"remove command deadline");
        Run("duration","set "+id+" 0.5m");
        Run("duration","set "+id+" -1s",ok:false);
        check(runtime.Schedule.First==30000 && AuraSystem.ParseDuration("1gd",Calendar)==2880000,"duration units and negative set rejection");
        Run("remove",id);
        Run("applyjson",json);
        Run("remove",id,ok:false);
        check(runtime.Inspect(host).Length==1,"stale ID cannot remove another effect");
        Run("cleanse","buff,-test");
        check(runtime.Inspect(host).Length==1,"command cleanse exclusions");
        Run("cleanse","buff");
        check(runtime.Inspect(host).Length==0,"cleanse by tag");
        var grant=EffectSpec.Parse("""
        {code:'test:ward',tags:['ward'],duration:{type:'permanent'},conditions:[{any:[
          {source:'entityAttribute',key:'test.flag',equals:true},{source:'entityAttribute',key:'other',min:1}]}],
          operations:[{type:'aura:effectImmunity',tags:['ward','poison']}]}
        """);
        system.UpsertGrant(host,grant,"test:provider");
        id=runtime.Inspect(host).Single().CommandId.ToString();
        check(Run("conditions",id).Contains("FAIL") && Run("list").Contains("suppressed"),"explain suspended status");
        host.Attributes.GetOrAddTreeAttribute("test").SetBool("flag",true);
        system.NotifyAttributeChanged(host,"test");
        check(Run("attribute","entityAttribute test.flag").Contains("BoolAttribute") && Run("conditions",id).Contains("PASS") &&
            Run("resistances").Contains("poison") && Run("cycles").Contains("test:ward"),"attribute values, conditions, resistance and cycle inspection");
        Run("disable",id);
        check(Run("list").Contains("disabled"),"disable grant");
        Run("enable",id);
        Run("applyjson",json);
        Run("clear","code test:stride");
        check(runtime.Inspect(host).Single().Grant,"selective code clear");
        Run("clear","tag ward");
        check(runtime.Inspect(host).Length==0,"administrative clear bypasses dispellable");
        Run("applyjson",json);
        Run("clear","mod test");
        check(runtime.Inspect(host).Length==0 && Run("debug").EndsWith("on") && Run("debug").EndsWith("off"),"domain clear and debug toggle");

        var slot=new DummySlot(new ItemStack(new Item { Code=new("test:blade"),Attributes=JsonObject.FromJson("{heatResistant:true}") }));
        string Held(string args) => system.HeldCommand(slot,args,_=>host);
        Held("add oil "+json);
        Held("charges oil 2");
        Held("duration oil 1h");
        check(Held("").Contains("oil") && Held("collectible").Contains("heatResistant") &&
            Held("attributes").Contains("aura:stored") && system.Storage(slot).Get("oil")?.ExpiresAtMs==3600000,"held JSON, charges, timer and trees");
        Held("apply oil");
        check(system.Storage(slot).Get("oil")?.Charges==1 && runtime.Inspect(host).Length==1,"held application uses normal charge handling");
        Held("remove oil");
        Held("add "+json);
        Held("clear");
        Run("clear","all");
        check(system.Storage(slot).List().Length==0 && runtime.Inspect(host).Length==0,"independent held and recipient cleanup");
        check(Run("schedule").Contains("Timing off"),"no profiling by default");
        var timings=runtime.Schedule.Timing=new();
        var polling=EffectSpec.Parse("""
        {code:'test:poll',duration:{type:'permanent'},conditions:[{source:'altitude',min:0}],
         operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}
        """);
        system.ApplyDirect(host,polling,"poll");
        Run("applyjson",json);
        runtime.Schedule.Dispatch(now=2000);
        check(timings.Deadlines.Count==1 && timings.Polling.Count==1 && timings.Deadlines.Last>=0 &&
            Run("schedule").Contains("Recipient polls"),"separate deadline and polling samples");
        runtime.Schedule.Dispatch(now=30000);
        check(runtime.Inspect(host).Length==1 && timings.Deadlines.Count==2 && timings.Polling.Count==2,"mixed batch expires on time");
        check(Run("schedule","reset").Contains("no samples") && runtime.Schedule.Timing!.Deadlines.Count==0,"reset diagnostics");
        runtime.Schedule.Timing=null;
        runtime.Schedule.Dispatch(now+=2000);
        check(runtime.Schedule.First==now+2000,"disabling timing leaves polling running");
    }
}
