using Aura;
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
        var settings=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"assets/aura/config/imm.json")))["Configuration"]![1]!["Settings"]!;
        var labels=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"assets/aura/lang/en.json")));
        check(!config.EnableTestingCommands && !config.EnableTimingDiagnostics && config.NeedsDefaults &&
            !JsonConvert.DeserializeObject<ServerSettings>(JsonConvert.SerializeObject(config))!.NeedsDefaults &&
            new[]{"EnableTestingCommands","EnableTimingDiagnostics"}.All(k=>settings.Any(t=>(string?)t["Map"]==k &&
                (string?)t["Type"]=="Boolean" && labels[t["Label"]!.ToString().Split(':')[1]]!=null &&
                labels[t["Description"]!.ToString().Split(':')[1]]!=null)),"independent default-off testing and timing switches");
        var json=File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","command-test.json"));
        check(Run("list","",user).Contains("No effects") && Run("status","",control).Contains("Timing",StringComparison.OrdinalIgnoreCase),
            "player self-list and controller diagnostics");
        foreach(var cmd in new[]{"clear","held","duration","remove","enable","applyjson","status","debug","stats","attribute","conditions","schedule"})
            check(Run(cmd,"",user,false).Contains("auraadmin"),"restrict "+cmd);
        check(Run("list","#42",user,false).Contains("only yourself"),"restrict remote inspection");
        check(Run("applyjson",json,ok:false).Contains("off") && runtime.Inspect(host).Length==0,"testing disabled");
        AccessTools.FieldRefAccess<AuraSystem,bool>("testingEnabled")(system)=true;
        check(Run("types").Contains("test:count") && Run("validatejson",json).Contains("test:stride") && runtime.Inspect(host).Length==0,
            "custom type discovery and validation without execution");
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
