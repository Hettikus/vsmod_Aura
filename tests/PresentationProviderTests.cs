using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

internal static class PresentationProviderTests
{
    private static readonly List<string> Calls=[];
    private sealed class Signal : IAuraEntityPresentation
    {
        private string color="";
        public void Configure(JObject settings) { color=(string)settings["color"]!; Calls.Add("read "+color); }
        public void Activate(EntityPresentationContext c) => Calls.Add($"start {c.Tier} {c.ElapsedMs}");
        public void Update(EntityPresentationContext c) => Calls.Add($"update {color} {c.Tier}");
        public void Deactivate(EntityPresentationContext c) => Calls.Add("stop");
        public void Dispose() => Calls.Add("dispose");
    }
    private sealed class Rotor : IAuraBlockPresentation
    {
        public void Configure(JObject settings) { }
        public void Activate(BlockPresentationContext c) => Calls.Add("block "+c.Host.Pos.X);
        public void Update(BlockPresentationContext c) => Calls.Add("charge");
        public void Deactivate(BlockPresentationContext c) => Calls.Add("unloaded");
        public void Dispose() => Calls.Add("disposed");
    }
    private sealed class Failing : IAuraEntityPresentation
    {
        public void Configure(JObject settings) { }
        public void Activate(EntityPresentationContext c) => throw new Exception("injected");
        public void Deactivate(EntityPresentationContext c) => throw new Exception("cleanup");
        public void Dispose() => Calls.Add("cleaned");
    }
    private sealed class Station : BlockEntity { }
    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }

    internal static void Run(Action<bool,string> check)
    {
        Calls.Clear();
        using var sim=new SimulatedServer();
        var aura=sim.System;
        var registry=sim.Registry.Presentations;
        aura.RegisterPresentation("example:signal",PresentationHost.Entity);
        aura.RegisterPresentation("example:wardAnimation",PresentationHost.Block,o=>{
            if ((double?)o["speed"] is not >0) throw new ArgumentException("Expected a positive speed");
        });
        aura.RegisterPresentation("example:broken",PresentationHost.Entity);
        aura.RegisterPresentation("example:missing",PresentationHost.Entity);
        check(Reject(()=>aura.RegisterPresentation("aura:signal",PresentationHost.Entity)) &&
            Reject(()=>aura.RegisterPresentation("example:signal",PresentationHost.Entity)) &&
            Reject(()=>aura.RegisterPresentationHandler<Rotor>("example:signal")) &&
            Reject(()=>aura.RegisterPresentationHandler<Signal>("test:unknown")),
            "custom presentation registry enforces namespace, duplicates and host kind");
        EffectSpec Sample(string name) => EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        var entity=Sample("entity-signal");
        var block=Sample("ward-animation");
        aura.Validate(entity);
        aura.Validate(block);
        check(Reject(()=>aura.Validate(EffectSpec.Parse(block.Json.Replace("wardAnimation","signal")))) &&
            Reject(()=>aura.Validate(EffectSpec.Parse(entity.Json.Replace("example:signal","test:absent")))) &&
            Reject(()=>aura.Validate(EffectSpec.Parse(block.Json.Replace("\"speed\":1","\"speed\":0")))),
            "server validates provider type, settings and target without client handlers");
        aura.RegisterPresentationHandler<Signal>("example:signal");
        aura.RegisterPresentationHandler<Rotor>("example:wardAnimation");
        aura.RegisterPresentationHandler<Failing>("example:broken");
        registry.Closed=true;
        check(Reject(()=>aura.RegisterPresentationHandler<Signal>("example:missing")),"late client registration rejected");
        sim.Time=1000;
        var player=sim.Player;
        check(aura.UpsertGrant(player,entity,"test:lamp",1),"custom-only visual grant activates");
        string Public()=>player.WatchedAttributes.GetString("aura:activeVisuals")
            ?? throw new InvalidOperationException("Expected active public visuals");
        PresentationSessions.Layer Decode(string json)
        {
            var layer=ProviderLayer.Decode(JObject.Parse(json));
            var provider=(ProviderLayer)layer.Visual;
            return new(provider.Identity!,provider,layer.Json);
        }
        var first=Decode(sim.Runtime.ClientSnapshot(player).Active.Single());
        check(first==Decode(JArray.Parse(Public()).Single().ToString()) && first.Identity.Started==1000,
            "private and public layers share an instance identity and activation time");
        var messages=new List<string>();
        var sessions=new PresentationSessions(null!,registry,()=>player,messages.Add);
        sessions.Sync(player,[first],1250,50);
        sessions.Sync(player,[first],1300,50);
        check(Calls.SequenceEqual(["read #00ff00","start 1 250"]),"unchanged snapshots do no work and late observers resume phase");
        sim.Time=1400;
        var changed=EffectSpec.Parse(entity.Json.Replace("#00ff00","#ff0000"));
        check(aura.UpsertGrant(player,changed,"test:lamp",2),"provider parameters can change on an existing grant");
        var second=Decode(sim.Runtime.ClientSnapshot(player).Active.Single());
        sessions.Sync(player,[second],1400,50);
        check(second.Identity.Id==first.Identity.Id && Calls.SequenceEqual(["read #00ff00","start 1 250","read #ff0000","update #ff0000 2"]),
            $"same identity updates settings and tier without a renderer restart ({string.Join(',',Calls)}, tier {second.Identity.Tier})");
        sessions.Notify(player,1450);
        check(Calls[^1]=="update #ff0000 2" && Calls.Count==5,"explicit provider notification updates only active layers");
        sessions.Sync(player,[],1500,50);
        sessions.Forget(player,1500);
        check(Calls.TakeLast(2).SequenceEqual(["stop","dispose"]) && Calls.Count==7,"loss of visibility releases a handler once");
        var broken=new PresentationSessions.Layer(new("2","test:bad",1,1000),new("example:broken","nearby",null),"{}");
        var missing=new PresentationSessions.Layer(new("3","test:missing",2,1000),new("example:missing","nearby",null),"{}");
        Calls.Clear();
        sessions.Sync(player,[broken,missing,first],1700,50);
        sessions.Sync(player,[broken,missing,first],1750,50);
        check(messages.Count==2 && Calls.SequenceEqual(["cleaned","read #00ff00","start 1 700"]),
            "missing and broken presentation handlers log once and preserve other layers");
        sessions.Clear(1800);
        Calls.Clear();
        var station=new Station { Pos=new BlockPos(4,0,0,0) };
        var layer=block.Continuous.Single();
        var rotor=new PresentationSessions.Layer(new("rotor",block.Code,0,0),(ProviderLayer)layer.Visual,layer.Json);
        player.Pos.SetPos(4,0,0);
        sessions.Sync(station,[rotor],2000,10);
        sessions.Notify(station,2050);
        player.Pos.SetPos(55,0,0);
        sessions.CheckRanges(2100,10);
        sessions.Notify(station,2100);
        player.Pos.SetPos(4,0,0);
        sessions.CheckRanges(2110,10);
        check(Calls.SequenceEqual(["block 4","charge","unloaded","disposed"]),"block range exit stops resources and skips hidden callbacks");
        sessions.CheckRanges(2400,10);
        sessions.Forget(station,2500);
        check(Calls.TakeLast(3).SequenceEqual(["block 4","unloaded","disposed"]),"range reentry creates a fresh session and unload cleans it");
    }
}
