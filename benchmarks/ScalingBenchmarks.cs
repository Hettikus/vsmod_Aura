using Vintagestory.GameContent;
using Vintagestory.API.Datastructures;

internal static partial class Bench
{
    private sealed class GaugeHost : Entity
    {
        internal Gauge? Meter;
        public override EntityBehavior? GetBehavior(string name)=>name=="meter"?Meter:null;
    }
    private sealed class Gauge(Entity entity) : EntityBehavior(entity)
    {
        internal double Current=.5;
        public double Level=>Current;
        public override string PropertyName()=>"meter";
    }
    private static void ScalingCases()
    {
        var blocks=GameProxy.Make<IBlockAccessor>((name,_)=>name switch {
            "get_MapSizeY"=>256,"GetLightLevel"=>5,"GetClimateAt"=>new ClimateCondition{Temperature=3},_=>null });
        var world=GameProxy.Make<IWorldAccessor>((name,_)=>name switch {
            "get_SeaLevel"=>110,"get_BlockAccessor"=>blocks,_=>null });
        var altitude=Def(Example("deep-mining"));
        var env=Def("""
          {code:'bench:climate',duration:{type:'permanent'},conditions:[{source:'light',min:0},{source:'temperature',min:-5}],
           operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}
          """);
        var scale=Def("""
          {code:'bench:watch',duration:{type:'permanent'},stacking:{sameEffect:99},operations:[
           {type:'aura:modifyStat',stat:'walkspeed',value:0.1,scaling:{source:'watchedAttribute',key:'bench'}}]}
          """);
        var fixedBonus=Def("{code:'bench:fixed',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}");
        foreach(int n in new[]{10,50,100,500})
        {
            var hosts=Enumerable.Range(0,n).Select(_=>new Host{World=world}).ToArray();
            var r=Runtime();
            void Load(Definition def) { foreach(var h in hosts) Require(r.Apply(h,def,"one",1,true)); }
            void Unload() { foreach(var h in hosts) Require(r.Remove(h,"one")); }
            void Tick()=>r.Schedule.Dispatch(now+=2000);
            Load(fixedBonus);
            Require(r.Schedule.Count==0);
            Run("scale/fixed-idle",n,Tick,repeat:500,units:1);
            Unload();
            Load(altitude);
            Require(r.Schedule.Count==n);
            Run("poll/altitude-stationary",n,Tick,target:n==100?1:null);
            Run("poll/altitude-changing",n,()=>{foreach(var h in hosts) h.Pos.Y=h.Pos.Y==60?80:60; Tick();});
            Unload();
            Load(env);
            Require(r.Schedule.Count==n);
            Run("poll/light-temperature",n,Tick);
            Unload();
            int state=0;
            void Write(){float next=(++state%2)*.5f; foreach(var h in hosts) h.WatchedAttributes.SetFloat("bench",next);}
            Load(scale);
            Run("scale/watched",n,Write);
            Run("scale/watched-burst",n,()=>{for(int j=0;j<20;j++) Write();},units:n*20);
            Unload();
            External(n,false);
            External(n,true);
        }
        var runtime=Runtime();
        var single=new Host();
        Restore(runtime,single,Enumerable.Repeat(scale,100).ToArray());
        int count=0;
        Run("scale/watched-one-host",100,()=>single.WatchedAttributes.SetFloat("bench",++count%2));
        runtime.Clear();
        WatchedPopulation(false);
        WatchedPopulation(true);
        foreach(var p in new[]{1d,2,3,.5,1.75})
        {
            var curve=Scaling.Read(new JObject{["source"]="altitude",["exponent"]=p})!;
            Run("scale/power-"+p,10000,()=>{double sum=0; for(int i=0;i<10000;i++) sum+=curve.Normalize(i*.0001); sink=sum;});
        }
    }

    private static void WatchedPopulation(bool stability)
    {
        const int recipients = 200, perHost = 10;
        var runtime = Runtime();
        var effect = stability ? Def("""
            {code:'bench:stability',duration:{type:'permanent'},stacking:{sameEffect:9},operations:[
             {type:'aura:modifyStat',stat:'walkspeed',value:0.01,scaling:{source:'watchedAttribute',
              key:'temporalStability'}}]}
            """) : Def("""
            {code:'bench:satiety',duration:{type:'permanent'},stacking:{sameEffect:9},operations:[
             {type:'aura:modifyStat',stat:'walkspeed',value:0.01,scaling:{source:'watchedAttribute',
              key:'hunger.currentsaturation',relativeTo:'hunger.maxsaturation'}}]}
            """);
        var hosts = Enumerable.Range(0, recipients).Select(_ => new Host()).ToArray();
        var trees = hosts.Select(h => h.WatchedAttributes.GetOrAddTreeAttribute("hunger")).ToArray();
        var defs = Enumerable.Repeat(effect, perHost).ToArray();
        for (int i = 0; i < recipients; i++)
        {
            trees[i].SetFloat("maxsaturation", 1500f);
            trees[i].SetFloat("currentsaturation", 1500f);
            hosts[i].WatchedAttributes.SetDouble("temporalStability", 1);
            Restore(runtime, hosts[i], defs);
        }

        bool full = true;
        string[] nutrients = ["fruitLevel","grainLevel","dairyLevel","proteinLevel","vegetableLevel"];
        void Write(bool burst)
        {
            full = !full;
            for (int i = 0; i < recipients; i++)
            {
                var watched = hosts[i].WatchedAttributes;
                if (stability)
                {
                    for (int step = 1; step <= 30; step++)
                        watched.SetDouble("temporalStability", full ? 0.5 + step / 60d : 1 - step / 60d);
                    continue;
                }
                if (burst)
                    foreach (string key in nutrients)
                    {
                        trees[i].SetFloat(key, full ? 300f : 299f);
                        watched.MarkPathDirty("hunger");
                    }
                trees[i].SetFloat("currentsaturation", full ? 1500f : 750f);
                watched.MarkPathDirty("hunger");
            }
            runtime.Schedule.Dispatch(now += 1000);
        }
        void Verify()
        {
            Require(runtime.Schedule.Count == 0);
            float expected = full ? 1.10f : 1.05f;
            foreach (var host in hosts)
                Require(Math.Abs(host.Stats.GetBlended("walkspeed") - expected) < 0.00001f);
        }
        foreach (var mode in new[] { "immediate", "deferred" })
        {
            runtime.SetDeferredWatchedAttributes(mode == "immediate" ? "" : ServerSettings.DefaultDeferredRoots);
            if (stability)
                Run("scale/stability-30-" + mode, recipients, () => Write(true), cleanup: Verify);
            else
            {
                Run("scale/hunger-single-" + mode, recipients, () => Write(false), cleanup: Verify);
                Run("scale/hunger-six-" + mode, recipients, () => Write(true), cleanup: Verify);
            }
        }
        runtime.Clear();
    }

    private static void External(int n,bool events)
    {
        var registry=new Catalog(); registry.RegisterBuiltins();
        Action? signal=null;
        if(events) registry.RegisterNumericNotifications("meter:Level",(_,dirty)=>{signal+=dirty;return ()=>signal-=dirty;});
        var r=new Effects(registry,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var def=registry.Compile(EffectSpec.Parse("""
          {code:'bench:meter',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'walkspeed',
           scaling:{source:'external',key:'meter:Level'},value:0.2}]}
          """));
        var hosts=Enumerable.Range(0,n).Select(_=>new GaugeHost()).ToArray();
        foreach(var h in hosts){h.Meter=new(h);Require(r.Apply(h,def,"meter",1,true));}
        void Tick()=>r.Schedule.Dispatch(now+=2000);
        if(!events) Run("poll/external",n,Tick);
        else
        {
            Require(signal!=null);
            void Burst(){
                for(int i=0;i<10;i++){foreach(var h in hosts) h.Meter!.Current=i*.1; signal!();}
                Tick();
            }
            Run("scale/external-deferred",n,Burst,units:n*10);
            r.SetDeferExternal(false);
            Run("scale/external-immediate",n,Burst,units:n*10);
        }
        r.Clear();
        Require(signal==null);
    }
}
