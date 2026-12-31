using Aura;
using Newtonsoft.Json.Linq;
using ProtoBuf;
using System.Reflection;
using System.Runtime.CompilerServices;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using static Prosequor.Ability.CatEyesStation;

internal static class NightVisionTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new EntityPlayer();
        Definition Sample(string name) => catalog.Compile(EffectSpec.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "specs", "night-vision"+name+".json"))));
        var fixedVision = Sample("");
        var adaptive = Sample("-prosequor");
        check(!effects.Apply(new TestHost(), adaptive, "x", 1, false), "player-only vision");
        check(effects.Apply(host, fixedVision, "brew", 1, false) &&
            effects.Apply(host, adaptive, "talent", 1, true), "both kinds active");
        HudSnapshot Packet() => Serializer.DeepClone(effects.ClientSnapshot(host));
        var packet = Packet();
        check(packet.Items.Length == 2 && packet.PerceptionBonus == 2 && packet.Strength == .6f, "vision sync");
        MissingProsequor(check,packet);
        var ward=catalog.Compile(EffectSpec.Parse("""
        {code:'test:ward',duration:{type:'permanent'},operations:[
         {type:'aura:effectResistance',tags:['buff'],magnitude:0.5,duration:0.5}]}
        """));
        effects.Apply(host,ward,"ward",1,false);
        packet=Packet();
        check(packet.Strength==.3f && packet.VisionFactors.Single().Factor==.5f &&
            packet.Items.Single(i=>i.Code==fixedVision.Code).RemainingMs==60000,"resisted vision and actual HUD time");
        effects.Remove(host,"ward");
        var weak = fixedVision.Spec.ToJson();
        weak["code"] = "example:weak";
        weak["operations"]![0]!["strength"] = .2;
        weak["duration"]!["value"] = 180;
        check(effects.Apply(host, catalog.Compile(new(weak)), "other", 1, false) &&
            Packet().Strength == .6f, "strongest vanilla wins");
        now = 90000;
        check(Packet().Strength == .2f, "expiration restores weaker vision");
        effects.Enable(host, "talent", false);
        check(Packet().PerceptionBonus == null, "inactive bonus omitted");
        effects.Enable(host, "talent", true);
        check(Packet().PerceptionBonus == 2, "re-enable vision");
        effects.Remove(host, "talent");
        now = 180000;
        check(Packet().PerceptionBonus == null && Packet().Strength == 0, "clear both");
        check(Serializer.DeepClone(new HudSnapshot { PerceptionBonus=0 }).PerceptionBonus==0, "zero is active");
        foreach (var (per,bonus,steps) in new[] { (9,2,1), (12,2,1), (13,2,2), (18,-2,3),
            (17,1,5), (18,int.MaxValue,5), (10,int.MinValue,1) })
            check(NightVisionProsequor.Capacity(per,bonus)==steps/18f, $"PER {per} bonus {bonus}");
        foreach (var (op,key,num,periodic) in new (IAuraOperation,string,double,bool)[] {
            (new NightVision(),"strength",-1,false), (new NightVision(),"strength",1.01,false),
            (new NightVision(),"strength",.2,true), (new NightVisionProsequor(),"perceptionBonus",1.2,false) })
        {
            try { op.Configure(new JObject { ["type"]="test", [key]=num },periodic); throw new Exception("accepted invalid vision"); }
            catch (ArgumentException) { check(true,"invalid vision rejected"); }
        }

        // Exercise the real Harmony hook against a minimal public API fixture.
        // 1.22.7 IPlayer includes an internal abstract BlockPos overload that DispatchProxy cannot implement.
        if (typeof(IPlayer).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).Any(m => m.IsAbstract))
        {
            using var hook = new CatEyesBridge(typeof(ProgressStub), () => null, msg => throw new Exception(msg));
            hook.Bonus = 2;
            check(ResolveCapacity(null!) == .1f, "hook ignores missing client player");
            return;
        }
        var player = DispatchProxy.Create<IPlayer, PlayerStub>();
        var other = DispatchProxy.Create<IPlayer, PlayerStub>();
        using (var bridge = new CatEyesBridge(typeof(ProgressStub), () => player, msg => throw new Exception(msg)))
        {
            check(ResolveCapacity(player)==.1f,"no Aura bonus");
            bridge.Bonus = 2;
            check(ResolveCapacity(player)==1/18f && ResolveCapacity(other)==.1f,"local player only");
            ProgressStub.Score = 15;
            check(ResolveCapacity(player)==4/18f,"live perception");
            bridge.Bonus = -2;
            check(ResolveCapacity(player)==1/18f,"negative offset");
            ProgressStub.Score = null;
            check(ResolveCapacity(player)==.1f,"progress unavailable");
            ProgressStub.Score = 15;
        }
        check(ResolveCapacity(player)==.1f,"unpatch");
    }
    private static void MissingProsequor(Action<bool,string> check,HudSnapshot packet)
    {
        var loader=GameProxy.Make<IModLoader>((name,_)=>name=="IsModEnabled" ? true : null);
        var events=GameProxy.Make<IClientEventAPI>((_,_)=>null);
        var uniforms=new DefaultShaderUniforms();
        var render=GameProxy.Make<IRenderAPI>((name,_)=>name=="get_ShaderUniforms" ? uniforms : null);
        var warnings=new List<string>();
        var logger=GameProxy.Make<ILogger>((name,args)=>{
            if(name=="Warning") warnings.Add((string)args![0]!);
            return null;
        });
        var api=GameProxy.Make<ICoreClientAPI>((name,_)=>name switch {
            "get_ModLoader"=>loader, "get_Event"=>events, "get_Render"=>render, "get_Logger"=>logger, _=>null });
        using var renderer=new VisionRenderer(api);
        renderer.Receive(packet);
        renderer.OnRenderFrame(.01f,EnumRenderStage.Before);
        check(uniforms.NightVisionStrength==.6f && warnings.Count==1 && warnings[0].Contains("ProsequorModSystem"),
            "enabled Prosequor without its system leaves ordinary night vision active");
    }
}

public class PlayerStub : DispatchProxy
{
    protected override object? Invoke(MethodInfo? method, object?[]? args) => throw new NotSupportedException();
}

public class ProgressStub
{
    public static int? Score = 10;
    public static ProgressStub? GetProgress(IPlayer player) => Score.HasValue ? new() : null;
    public int GetAttribute(string id) => id=="perception" ? Score!.Value : throw new Exception(id);
}

namespace Prosequor.Ability
{
    public static class CatEyesStation
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static float ResolveCapacity(IPlayer player) => .1f;
    }
}
