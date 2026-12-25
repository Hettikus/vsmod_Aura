using Aura;
using Vintagestory.API.Datastructures;

internal static class DeferredScalingTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        long now = 0;
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        runtime.SetPolling(false);
        var def = catalog.Compile(EffectSpec.Parse("""
            {code:'test:defer',duration:{type:'permanent'},
             conditions:[{source:'temporalStability',min:0.1}],
             operations:[
              {type:'aura:modifyStat',stat:'first',value:1,scaling:{source:'watchedAttribute',key:'temporalStability'}},
              {type:'aura:modifyStat',stat:'second',value:1,scaling:{source:'watchedAttribute',key:'hunger.a'}},
              {type:'aura:modifyStat',stat:'third',value:1,scaling:{source:'watchedAttribute',key:'custom'}}]}
            """));
        var host = new SurvivalTests.Subject();
        var attrs = host.WatchedAttributes;
        var hunger = attrs.GetOrAddTreeAttribute("hunger");
        void Feed(float value) { hunger.SetFloat("a",value); attrs.MarkPathDirty("hunger"); }
        void Stability(double value) => attrs.SetDouble("temporalStability",value);
        bool Near(string stat,double value) => Math.Abs(host.Stats.GetBlended(stat)-value)<0.00001;
        Feed(.2f);
        Stability(.5);
        check(runtime.Apply(host,def,"one",1,true) && Near("first",1.5) && Near("second",1.2) &&
              runtime.Schedule.Count==0,"initial watched scaling is immediate without polling");
        int writes = 0;
        attrs.RegisterModifiedListener("stats",()=>writes++);
        Feed(.4f);
        now = 500;
        Feed(.6f);
        Stability(.7);
        check(writes==0 && runtime.Schedule.Count==1 && runtime.Schedule.First==1000,"dirty roots share one fixed deadline");
        attrs.SetFloat("custom",.8f);
        check(writes==1 && Near("third",1.8) && Near("first",1.5),"unlisted input remains immediate");
        runtime.Schedule.Dispatch(now=1000);
        check(writes==3 && Near("first",1.7) && Near("second",1.6) && runtime.Schedule.Count==0,
            "multiple roots use latest values and skip intermediate writes");
        Feed(.8f);
        Stability(0);
        check(Near("second",1) && runtime.Schedule.Count==0,"immediate condition suppresses pending update");
        Stability(.3);
        check(Near("first",1.3) && Near("second",1.8),"reactivation uses current values");
        Stability(.4);
        Feed(.2f);
        runtime.SetDeferredWatchedAttributes(" hunger, hunger , ,CUSTOM ");
        check(Near("first",1.4) && Near("second",1.8) && runtime.Schedule.First==2000,
            "live list change flushes only removed roots");
        attrs.SetFloat("custom",.1f);
        check(Near("third",1.1),"root matching is case sensitive");
        runtime.SetDeferredWatchedAttributes("");
        Feed(.4f);
        check(Near("second",1.4) && runtime.Schedule.Count==0,"empty list restores immediate scaling");
        runtime.SetDeferredWatchedAttributes("custom");
        attrs.SetFloat("custom",.5f);
        check(Near("third",1.1) && runtime.Schedule.Count==1,"custom roots use deferred scaling");
        int before = writes;
        attrs.SetFloat("custom",.6f);
        attrs.SetFloat("custom",.7f);
        runtime.Schedule.Dispatch(now=2000);
        check(writes==before+1 && Near("third",1.7) && runtime.Schedule.Count==0,
            "repeated single root refreshes once with the latest value");

        runtime.SetDeferredWatchedAttributes("hunger,custom,temporalStability");
        Feed(.6f);
        attrs.SetFloat("custom",.3f);
        Stability(.8);
        Feed(.7f);
        runtime.SetDeferredWatchedAttributes("custom");
        check(Near("first",1.8) && Near("second",1.7) && Near("third",1.7) && runtime.Schedule.First==3000,
            "three roots split into two immediate updates and one queued root");
        attrs.SetFloat("custom",.4f);
        runtime.SetDeferredWatchedAttributes("");
        check(Near("third",1.4) && runtime.Schedule.Count==0,
            "last queued root flushes immediately when removed from the configuration");

        runtime.SetDeferredWatchedAttributes("hunger,custom");
        bool queued = false;
        attrs.RegisterModifiedListener("stats", () =>
        {
            if (queued) return;
            queued = true;
            attrs.SetFloat("custom",.9f);
        });
        Feed(.2f);
        runtime.Schedule.Dispatch(now=3000);
        check(queued && Near("second",1.2) && Near("third",1.4) && runtime.Schedule.First==4000,
            "notification during a single-root flush starts a separate window");
        runtime.Schedule.Dispatch(now=4000);
        check(Near("third",1.9) && runtime.Schedule.Count==0,"next window retains the reentrant root");
        Feed(.5f);
        attrs.SetFloat("custom",.5f);
        runtime.Remove(host,"one");
        check(runtime.Schedule.Count==0 && Near("third",1),"removal cancels delayed work");
    }
}
