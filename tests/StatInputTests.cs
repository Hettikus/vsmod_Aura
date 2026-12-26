using Aura;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

internal static class StatInputTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        catalog.CloseRegistration();
        long now = 0;
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new SurvivalTests.Subject();
        var watched = host.WatchedAttributes;
        int listeners = watched.OnModified.Count;
        Definition Def(string json) => catalog.Compile(EffectSpec.Parse(json));
        bool Near(string stat, double value) => Math.Abs(host.Stats.GetBlended(stat) - value) < 0.00001;
        void Tick() => runtime.Schedule.Dispatch(now += 1000);
        void Reject(string json, string message)
        {
            try { Def(json); }
            catch (AuraValidationException) { check(true,message); return; }
            throw new Exception(message);
        }
        var speed = Def(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "specs", "stat-speed.json")));
        var strength = Def("""
            {code:'test:strength',duration:{type:'permanent'},
             operations:[{type:'aura:modifyStat',stat:'strength',value:1,
                scaling:{source:'stat',key:'damageDealt',zeroEffectAt:1,fullEffectAt:2}}]}
            """);
        runtime.SetPolling(false);
        var preview = runtime.Preview(host,strength,"power",1,false,true);
        check(preview.Suppressed && watched.OnModified.Count == listeners && runtime.Schedule.Count==0,
            "preview treats a missing stat differently from the default multiplier without registering listeners");
        check(runtime.Apply(host,strength,"power",1,false).Suppressed &&
              runtime.Apply(host,speed,"speed",1,false,details:true).Details?.FailedConditionIndex==0 &&
              watched.OnModified.Count==listeners+1 && runtime.Schedule.Count==0,
            "missing scaling and condition inputs suppress both effects with one dormant listener");
        host.Stats.Set("damageDealt","skill",0.125f);
        host.Stats.Set("damageDealt","equipment",0.125f);
        runtime.Schedule.Dispatch(now=999);
        check(Near("walkspeed",1) && runtime.Schedule.Count==1 && runtime.Schedule.First==1000,
            "multiple stat contributions share a deferred deadline");
        runtime.Schedule.Dispatch(++now);
        check(Near("walkspeed",1.05) && Near("strength",1.25) && runtime.List(host,false).Length==2,
            "one blended value activates both effects with polling disabled");
        Tick();
        check(runtime.Schedule.Count==0, "stat output notifications settle without an ongoing timer");
        var old = runtime.Inspect(host).First(e=>e.Source=="speed").Stats;
        host.Stats.Set("other","bonus",1);
        Tick();
        check(runtime.Schedule.Count==0 && old==runtime.Inspect(host).First(e=>e.Source=="speed").Stats,
            "unrelated stat writes skip effect recalculation");
        host.Stats.Set("damageDealt","skill",0.375f);
        preview = runtime.Preview(host,speed,"speed",1,false,true);
        check(!preview.Suppressed && Math.Abs(preview.Values.Single().Value-0.1)<0.00001 && Near("walkspeed",1.05),
            "preview reads current stats without flushing pending updates");
        Tick();
        check(Near("walkspeed",1.1) && Near("strength",1.5),"both active scales update on stat changes");
        host.Stats.Set("damageDealt","skill",-0.5f);
        Tick();
        check(runtime.List(host,false).Length==1 && Near("walkspeed",1),"stat gate suppresses when below threshold");
        host.Stats.Remove("damageDealt","skill");
        host.Stats.Remove("damageDealt","equipment");
        Tick();
        check(runtime.List(host,false).Length==2 && Near("walkspeed",1),"existing category at base one is available");
        runtime.Detach(host);
        check(watched.OnModified.Count==listeners && runtime.Schedule.Count==0,"detach cancels stat work and listener");
        host.Stats.Set("damageDealt","skill",0.25f);
        runtime.Restore(host,false);
        check(Near("walkspeed",1.05) && Near("strength",1.25) && watched.OnModified.Count==listeners+1,
            "restored effects resample live inputs and share a listener");
        runtime.RemoveMatching(host,_=>true);

        var hp = host.Attach(new EntityBehaviorHealth(host));
        watched.GetOrAddTreeAttribute("health");
        hp.MaxHealth=32; hp.Health=12;
        var instant = Def("""
            {code:'test:heal',conditions:[{any:[{source:'stat',key:'custom.rate',min:1},
                {source:'stat',key:'absent',min:2,negate:true}]}],
             operations:[{type:'aura:modifyHealth',value:2}]}
            """);
        check(runtime.Preview(host,instant,"dose",1,false,true).Failure==ApplicationFailure.ConditionsFailed &&
              runtime.Apply(host,instant,"dose",1,false).Failure==ApplicationFailure.ConditionsFailed,
            "missing stat fails an instant condition even when negated");
        host.Stats.Set("custom.rate","skill",0);
        check(runtime.Apply(host,instant,"dose",1,false) && host.Last==(EnumDamageType.Heal,2f) &&
              watched.OnModified.Count==listeners, "instant stat key is literal and any branch can pass");
        var ratio = Def("""
            {code:'test:ratio',duration:{type:'time',unit:'seconds',value:5},
             operations:[{type:'aura:modifyStat',stat:'result',value:1,
              scaling:{source:'stat',key:'custom.rate',relativeTo:'den',zeroEffectAt:1,fullEffectAt:0,exponent:2}}]}
            """);
        host.Stats.Set("den","bonus",-1);
        check(runtime.Apply(host,ratio,"timed",1,false).Suppressed,"zero stat divisor suppresses the timer's operations");
        host.Stats.Set("den","bonus",1);
        Tick();
        check(Near("result",1.25) && runtime.List(host,false).Single().RemainingMs==4000,
            "positive divisor enables reverse power scaling without resetting duration");
        host.Stats.Set("den","bonus",-2);
        Tick();
        check(Near("result",1) && runtime.List(host,false).Length==0,"lost scaling input removes contribution");
        runtime.Schedule.Dispatch(now+=3000);
        check(runtime.List(host,true).Length==0 && watched.OnModified.Count==listeners && runtime.Schedule.Count==0,
            "suppressed stat-dependent duration expires and releases listener");

        Reject("""
            {code:'test:direct',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'a',
             value:1,scaling:{source:'stat',key:'a'}}]}
            ""","reject self scaling");
        Reject("""
            {code:'test:direct',duration:{type:'permanent'},conditions:[{all:[{source:'stat',key:'b',relativeTo:'a',min:0}]}],
             operations:[{type:'aura:modifyStat',stat:'a',value:1}]}
            ""","reject self reference through a nested condition divisor");
        Reject("""
            {code:'test:direct',duration:{type:'permanent'},conditions:[{source:'stat',key:'maxhealthExtraPoints',min:1}],
             operations:[{type:'aura:modifyMaxHealth',value:1}]}
            ""","max HP writes participate in cycle validation");

        Definition Link(string input,string output) => Def($$"""
            {code:'test:{{output}}',duration:{type:'permanent'},conditions:[{source:'stat',key:'{{input}}',min:1}],
             operations:[{type:'aura:modifyStat',stat:'{{output}}',value:0.25}]}
            """);
        host.Stats.Set("a","base",1);
        check(runtime.Apply(host,Link("a","b"),"ab",1,true) && runtime.Apply(host,Link("b","c"),"bc",1,true) &&
              Near("b",1.25) && Near("c",1.25),"acyclic chain activates");
        var close = Def("""
            {code:'test:a',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'a',
             value:0.5,scaling:{source:'stat',key:'c'}}]}
            """);
        preview = runtime.Preview(host,close,"ca",1,true,true);
        check(preview.Suppressed && preview.Result.SuppressedCount==2 && Near("b",1.25),
            "preview detects indirect cycle without suppressing live effects");
        check(runtime.Apply(host,close,"ca",1,true).Suppressed && runtime.List(host,false).Length==0 &&
            Effects.Cycles(runtime.Inspect(host)).Length==1 && Near("b",1) && Near("c",1),
            "mixed condition and scaling cycle is suppressed and visible to admins");
        Tick();
        check(runtime.Schedule.Count==0,"cyclic members stay dormant");
        check(runtime.Enable(host,"ca",false) && Near("b",1.25) && Near("c",1.25) &&
            Effects.Cycles(runtime.Inspect(host)).Length==0,"disabling one grant breaks a cycle");
        check(runtime.Enable(host,"ca",true) && runtime.List(host,false).Length==0 &&
              runtime.Remove(host,"ca") && runtime.List(host,false).Length==2,"removal restores cycle members");
        runtime.Clear();
        check(watched.OnModified.Count==listeners && runtime.Schedule.Count==0,"stat watches cleaned up on clear");
    }
}
