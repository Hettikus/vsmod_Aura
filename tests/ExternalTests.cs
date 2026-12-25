using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common.Entities;

internal static class ExternalTests
{
    private sealed class Host : Entity
    {
        internal Probe? Behavior;
        public override EntityBehavior? GetBehavior(string name) => name == "thirst" ? Behavior : null;
    }

    private sealed class Probe(Entity entity) : EntityBehavior(entity)
    {
        public override string PropertyName() => "thirst";
        internal int Reads, MaxReads, Max = 100;
        internal float Current = 50;
        public float CurrentHydration { get { Reads++; return Current; } }
        public int MaxHydration { get { MaxReads++; return Max; } }
        public bool Flag => true;
        public static double Static => 1;
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var host = new Host();
        var probe = host.Behavior = new Probe(host);
        Action? signal = null;
        int listeners = 0;
        catalog.RegisterNumericNotifications("thirst:MaxHydration", (entity, dirty) =>
        {
            signal += dirty;
            listeners++;
            return () => { signal -= dirty; listeners--; };
        });
        catalog.CloseRegistration();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        void Tick() => runtime.Schedule.Dispatch(now += 2000);
        bool Stat(string name, double value) => Math.Abs(host.Stats.GetBlended(name) - value) < .00001;
        var data = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "specs", "external-scale.json")));
        var plain = catalog.Compile(new(data));
        runtime.Apply(host,plain,"plain",1,true);
        data["code"]="example:gated";
        data["operations"]![0]!["stat"]="miningSpeedMul";
        data["conditions"]=JArray.Parse("""
        [{any:[{source:"external",key:"thirst:CurrentHydration",relativeTo:"thirst:MaxHydration",min:0.4}]}]
        """);
        runtime.Apply(host,catalog.Compile(new(data)),"gate",1,true);
        check(Stat("walkspeed",1.05) && Stat("miningSpeedMul",1.05) && listeners==1 &&
            probe.Reads==1 && probe.MaxReads==1 && runtime.Schedule.Count==1,"shared initial external snapshot");
        probe.Current=25;
        Tick();
        check(Stat("walkspeed",1.025) && Stat("miningSpeedMul",1) && probe.Reads==2 && probe.MaxReads==1,
            "stationary external scaling and conditional suppression");
        probe.Max=50;
        signal!(); signal!(); signal!();
        check(probe.MaxReads==1,"external notifications are deferred");
        Tick();
        check(Stat("walkspeed",1.05) && Stat("miningSpeedMul",1.05) && probe.MaxReads==2 && probe.Reads==3,
            "one read per property after repeated notifications");
        probe.Max=100;
        signal!();
        runtime.SetDeferExternal(false);
        check(Stat("walkspeed",1.025) && Stat("miningSpeedMul",1) && probe.Reads==3 && probe.MaxReads==3,
            "switch to immediate flushes pending event without reading polled numerator");
        probe.Max=50;
        signal!();
        check(Stat("walkspeed",1.05) && Stat("miningSpeedMul",1.05) && probe.Reads==3 && probe.MaxReads==4,
            "immediate notification refreshes conditions and scaling with cached numerator");
        bool nested = false;
        host.WatchedAttributes.RegisterModifiedListener("stats", () =>
        {
            if (nested) return;
            nested = true;
            probe.Max=50;
            signal!();
        });
        probe.Max=60;
        signal!();
        check(nested && probe.MaxReads==5,"notification during stat application cannot reenter external processing");
        Tick();
        check(probe.MaxReads==6 && Stat("walkspeed",1.05),"nested notification survives until next sample");
        runtime.SetDeferExternal(true);
        signal!();
        check(probe.MaxReads==6 && listeners==1, "live switch restores deferred behavior without resubscribing");
        runtime.SetPolling(false);
        check(listeners==0 && runtime.Schedule.Count==0 && Stat("walkspeed",1) && Stat("miningSpeedMul",1),
            "external polling switch releases callbacks");
        probe.Current=50;
        runtime.SetPolling(true);
        check(listeners==1 && Stat("walkspeed",1.1) && Stat("miningSpeedMul",1.1),"external switch resamples");
        host.Pos.Y += 20;
        int maxReads = probe.MaxReads;
        Tick();
        check(probe.MaxReads == maxReads && Stat("walkspeed",1.1), "movement preserves clean external cache");
        runtime.Remove(host,"gate");
        probe.Max=0; signal!(); Tick();
        check(listeners==1 && Stat("walkspeed",1),"invalid external divisor gives zero and remaining subscriber survives");
        runtime.Detach(host);
        check(listeners==0 && runtime.Schedule.Count==0,"external detach releases subscriptions");
        var values = new ExternalValues(catalog,host,e=>throw e);
        string[] invalid = ["thirst:Flag","thirst:Static","thirst:Current","thirst:currentHydration","absent:CurrentHydration"];
        values.Acquire(invalid);
        check(invalid.All(k=>double.IsNaN(values.Get(k))),"external rejects fields, static, bool, missing behavior and wrong case");
        var instant = catalog.Compile(EffectSpec.Parse("""
        {"code":"example:external-once","conditions":[{"source":"external","key":"thirst:MaxHydration","min":1}],
         "operations":[{"type":"aura:modifyWatchedAttribute","key":"customValue","operation":"add","value":2}]}
        """));
        probe.Max=100;
        host.WatchedAttributes.SetFloat("customValue",1);
        check(runtime.Apply(host,instant,"instant",1,false) && listeners==0 && runtime.Schedule.Count==0,
            "instant external condition reads once without a subscription");
        host.Behavior=null;
        runtime.Apply(host,plain,"missing",1,true);
        check(Stat("walkspeed",1),"optional external behavior absent");
        runtime.Detach(host);
        try { catalog.RegisterNumericNotifications("thirst:Test",(_,_)=>null); throw new Exception("late source"); }
        catch (ArgumentException) { check(true,"late external registration rejected"); }
    }
}
