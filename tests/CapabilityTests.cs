using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

internal static class CapabilityTests
{
    private sealed class NeverConstruct : IAuraOperation
    {
        public NeverConstruct() => throw new Exception("discovery instantiated an operation");
        public void Configure(JObject settings, bool periodic) => throw new Exception("unexpected configuration");
    }

    internal static void Run(Action<bool,string> check)
    {
        var system = new AuraSystem();
        var catalog = (Catalog)AccessTools.Field(typeof(AuraSystem),"catalog").GetValue(system)!;
        catalog.RegisterBuiltins();
        int calls = 0;
        var state = OperationState.Available;
        system.RegisterEffectType<NeverConstruct>("sample:plain");
        system.RegisterEffectType<NeverConstruct>("sample:optional", () => { calls++; return state; });
        system.RegisterEffectType<NeverConstruct>("sample:fault", () => throw new InvalidOperationException());
        system.RegisterEffectType<NeverConstruct>("sample:recursive", () => system.GetOperationCapability("sample:recursive").State);
        catalog.CloseRegistration();
        var codes = system.GetRegisteredOperations();
        check(codes.SequenceEqual(codes.Order(StringComparer.Ordinal)) && codes.Contains("sample:optional") &&
            codes.Contains("aura:modifyStat") && calls==0,"registration discovery is ordered and skips provider callbacks");
        codes[0]="changed";
        check(!system.GetRegisteredOperations().Contains("changed") && !system.IsOperationRegistered("sample:Optional") &&
            system.GetOperationCapability("sample:missing").State==OperationState.NotRegistered,"registry snapshots and exact codes");
        check(system.IsOperationRegistered("sample:optional") && system.GetOperationCapability("sample:optional").State==OperationState.NotReady &&
            calls==0 && !system.IsPollingEnabled,"early queries distinguish registration from world readiness");
        var runtime = new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(system)=runtime;
        AccessTools.FieldRefAccess<AuraSystem,bool>("initialized")(system)=true;
        check(system.IsOperationAvailable("sample:plain") && system.IsOperationAvailable("sample:optional") &&
            calls==1,"provider status queried only on demand without constructing operations");
        state = OperationState.Disabled;
        check(system.GetOperationCapability("sample:optional") is {IsRegistered:true,IsEnabled:false,IsAvailable:false},
            "live provider switch");
        state = OperationState.Unavailable;
        check(system.GetOperationCapability("sample:optional") is {IsEnabled:true,IsAvailable:false},
            "provider dependency unavailable despite enabled configuration");
        var report = system.GetOperationCapabilities();
        check(report.Length==codes.Length && report.Single(c=>c.Code=="sample:fault").State==OperationState.Unavailable &&
            report.Single(c=>c.Code=="sample:recursive").State==OperationState.Unavailable &&
            report.Single(c=>c.Code=="aura:modifyStat").IsAvailable,"provider failures and recursive queries isolated");
        check(system.GetOperationCapability("aura:modifyEntityProperty") is {State:OperationState.Disabled,Reason:"EnableEntityPropertyEffects"} &&
            system.IsOperationEnabled("aura:actionSpeed") && system.IsPollingEnabled,"default server capabilities");
        runtime.SetEntityProperties(true);
        runtime.SetActionSpeed(false);
        runtime.SetClimbing(false,"");
        runtime.SetStepping(false);
        runtime.SetPolling(false);
        check(new[]{"stepHeight","stepUpSpeed","climbingSpeed","wallClimbing","actionSpeed"}.All(k=>
                !system.IsOperationEnabled("aura:"+k)) && system.IsOperationAvailable("aura:modifyEntityProperty")
                && system.IsOperationAvailable("aura:fallGravity") && system.IsOperationAvailable("aura:modifyStat")
                && !system.IsPollingEnabled,"capabilities follow live server switches independently");
        bool installed=false;
        var loader=SurvivalTests.Stub.Create<IModLoader>((method,args)=>method=="IsModEnabled" && (string?)args![0]=="prosequor" && installed);
        AccessTools.FieldRefAccess<AuraSystem,ICoreServerAPI>("server")(system)=
            SurvivalTests.Stub.Create<ICoreServerAPI>(m=>m=="get_ModLoader" ? loader : null);
        check(system.IsOperationAvailable("aura:nightVision") && system.GetOperationCapability("aura:nightVisionProsequor")
            is {IsEnabled:true,IsAvailable:false,ClientIntegration:"prosequor"},"optional vision dependency absent");
        installed=true;
        check(system.GetOperationCapability("aura:nightVisionProsequor") is {IsAvailable:true,ClientIntegration:"prosequor"},
            "optional vision reports server presence and client dependency");
        AccessTools.FieldRefAccess<AuraSystem,ICoreServerAPI>("server")(system)=null!;
        runtime.InitializeWorld(1,true);
        int before=calls;
        check(system.GetOperationCapabilities().All(c=>c.State==OperationState.Disabled) && calls==before &&
            runtime.Resume() && system.IsOperationAvailable("aura:modifyStat"),"uninstall disables all operations until resume");
        AccessTools.FieldRefAccess<AuraSystem,string>("startupPatchFailure")(system)="test patch failure";
        check(system.GetOperationCapability("aura:modifyStat") is {State:OperationState.NotReady,Reason:"test patch failure"},
            "startup rollback never reports a ready operation");
        system.Dispose();
        check(!system.IsOperationAvailable("sample:plain") && system.IsOperationRegistered("sample:plain"),
            "disposed server cannot report availability");
    }
}
