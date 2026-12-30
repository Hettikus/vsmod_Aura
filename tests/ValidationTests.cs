using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;

internal static class ValidationTests
{
    private sealed class Custom : IAuraOperation
    {
        public void Configure(JObject settings, bool periodic)
        {
            if (settings["amount"]?.Type != JTokenType.Integer)
                throw AuraValidationException.ForField(settings,"amount","An integer");
        }
    }

    internal static void Run(Action<bool,string> check)
    {
        var api = new AuraSystem();
        var catalog = (Catalog)AccessTools.Field(typeof(AuraSystem),"catalog").GetValue(api)!;
        catalog.RegisterBuiltins();
        api.RegisterEffectType<Custom>("sample:custom");
        AuraValidationException Reject(string json, string? provider = null)
        {
            try { api.ValidateJson(json,provider); }
            catch (AuraValidationException ex) { return ex; }
            throw new Exception("Invalid effect accepted: "+json);
        }
        var nested = """
            {code:'test:coat',duration:{type:'permanent'},wearerEffects:[
              {code:'shared:gift',duration:{type:'permanent'},operations:[
                {type:'aura:emitLight'},
                {type:'aura:modifyStat',stat:'walkspeed',value:1,scaling:{source:'altitude',exponent:-2}}]}]}
            """;
        var error=Reject(nested,"provider");
        check(error.Provider=="provider" && error.EffectCode=="shared:gift" && error.OperationType=="aura:modifyStat" &&
            error.Path=="wearerEffects[0].operations[1].scaling.exponent" && error.Received=="-2" &&
            error.Expected.Contains("positive"),"nested validation details and explicit provider");
        check(Reject(nested.Replace("exponent:-2","fullEffectAt:0")).Path.EndsWith("scaling.fullEffectAt"),"equal endpoint path");
        check(Reject("{code:'test:x',duration:{type:'time',unit:'ticks',value:1},operations:[{}]}").Path=="duration.unit","duration unit path");
        var missing=Reject("{code:'test:x',operations:[{type:'aura:modifyHealth'}]}");
        check(missing.Provider=="test" && missing.Path=="operations[0].value" && missing.Received==null,"missing value diagnostic");
        check(Reject("{code:'test:x',operations:[{type:'aura:missing'}]}").Path=="operations[0].type","unknown type diagnostic");
        check(Reject("{code:'test:x',operations:[{type:'aura:modifyHealth',value:2}],conditions:[{any:[{source:'light',min:'x'}]}]}").Path==
            "conditions[0].any[0].min","condition group path");
        check(Reject("""
            {code:'test:x',duration:{type:'permanent'},presentation:{whileActive:[
              {type:'aura:highlightEntities',conditions:[{any:[{source:'stat',key:'walkspeed',min:0}]}]}]}}
            """).Path=="presentation.whileActive[0].conditions[0].any[0].source","nested highlight source diagnostic");
        check(Reject("{code:'test:x',presentation:{whileActive:[{type:'aura:tint',opacity:2}]}}").Path==
            "presentation.whileActive[0].opacity","early presentation path");
        check(Reject("{code:'test:x',code:'test:y'}","fixture").Provider=="fixture","syntax error provider");
        var custom="{code:'test:x',duration:{type:'permanent'},operations:[{type:'sample:custom',amount:3}]}";
        check(api.ValidateJson(custom).Code=="test:x" && Reject(custom.Replace(":3",":false")).Path=="operations[0].amount",
            "provider validation preserves custom fields");
    }
}
