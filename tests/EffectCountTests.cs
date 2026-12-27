using Aura;

internal static class EffectCountTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        catalog.CloseRegistration();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        runtime.SetPolling(false);
        var host = new SurvivalTests.Subject();
        var watched = host.WatchedAttributes;
        int listeners = watched.OnModified.Count;
        Definition Def(string json) => catalog.Compile(EffectSpec.Parse(json));
        bool Near(string stat, double value) => Math.Abs(host.Stats.GetBlended(stat) - value) < 0.00001;
        void Clear() => runtime.RemoveMatching(host,_=>true);
        var bonus = Def(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","cornered.json")));
        var mark = Def("""
            {code:'test:mark',tags:['debuff','poison'],stacking:{sameEffect:2},duration:{type:'permanent'},
             operations:[{type:'aura:modifyStat',stat:'mark',value:1},{type:'aura:modifyStat',stat:'other',value:1}]}
            """);
        var blocker = Def("""
            {code:'example:exhausted',duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'other',value:1}]}
            """);
        var ward = Def("""
            {code:'test:ward',duration:{type:'permanent'},operations:[{type:'aura:effectImmunity',tags:['poison']}]}
            """);
        var other = new SurvivalTests.Subject();
        runtime.Apply(other,mark,"mark",1,true);
        check(runtime.Apply(host,bonus,"bonus",1,false,details:true).Details?.FailedConditionIndex==0 &&
            Near("damageDealt",1),"counts start at zero on a different recipient");
        check(runtime.Preview(host,mark,"first",1,false,true).Details?.ReactivatedIds.Count==1 &&
            Near("damageDealt",1),"preview predicts a count gate opening without writing a stat");
        runtime.Apply(host,mark,"first",1,false);
        check(Near("damageDealt",1.05) && runtime.TagCount(host,"debuff")==0,
            "two operations count once and descriptive tags do not require a stacking rule");
        runtime.Apply(host,mark,"second",1,false);
        check(Near("damageDealt",1.10) && runtime.Schedule.Count==0 && watched.OnModified.Count==listeners,
            "independent stacks update scaling with polling off and no scheduled samples or listeners");
        runtime.Detach(host);
        runtime.Restore(host,false);
        check(Near("damageDealt",1.10),"restore rebuilds the counts from active instances");
        runtime.Apply(host,blocker,"blocker",1,true);
        check(Near("damageDealt",1),"negated code blocks the bonus");
        runtime.Enable(host,"blocker",false);
        check(Near("damageDealt",1.10),"disabled blocker counts as absent");
        runtime.Apply(host,ward,"ward",1,true);
        check(Near("damageDealt",1) && runtime.Count(host,mark.Code)==0,"immune suppressed effects are absent");
        runtime.Remove(host,"ward");
        check(Near("damageDealt",1.10),"removing immunity restores the active stacks");
        var timed = Def("""
            {code:'test:brief',tags:['debuff'],duration:{type:'time',unit:'seconds',value:1},
             operations:[{type:'aura:modifyStat',stat:'other',value:1}]}
            """);
        runtime.Apply(host,timed,"brief",1,false);
        check(Near("damageDealt",1.15),"third tagged instance reaches full strength");
        runtime.Schedule.Dispatch(now+=1000);
        check(Near("damageDealt",1.10) && runtime.Schedule.Count==0,"expiry immediately changes strength");
        Clear();

        var edges = Def("""
            {code:'test:edge',duration:{type:'permanent'},
             conditions:[{any:[{source:'effectCount',key:'test:mark',min:2},
                               {source:'effectTagCount',key:'override',min:1}]}],
             reactions:[
               {trigger:{type:'onConditionMet'},operations:[{type:'aura:modifyWatchedAttribute',key:'test:hits',operation:'add',value:1}]},
               {trigger:{type:'onConditionLost'},operations:[{type:'aura:modifyWatchedAttribute',key:'test:hits',operation:'add',value:10}]}
             ]}
            """);
        var instant = Def("""
            {code:'test:once',conditions:[{source:'effectTagCount',key:'debuff',max:0}],
             operations:[{type:'aura:modifyWatchedAttribute',key:'test:hits',operation:'add',value:100}]}
            """);
        watched.SetInt("test:hits",0);
        runtime.Apply(host,edges,"edges",1,true);
        check(runtime.Apply(host,instant,"once",1,false) && watched.GetInt("test:hits")==100,
            "zero is a valid count for an instant condition");
        runtime.Apply(host,mark,"one",1,true);
        check(runtime.Apply(host,instant,"once",1,false).Failure==ApplicationFailure.ConditionsFailed &&
            watched.GetInt("test:hits")==100,"instant max fails with a matching effect");
        runtime.Apply(host,mark,"two",1,true);
        runtime.Apply(host,mark,"three",1,true);
        runtime.Remove(host,"one");
        check(watched.GetInt("test:hits")==101,"only the threshold crossing fires onConditionMet");
        runtime.Remove(host,"two");
        check(watched.GetInt("test:hits")==111,"dropping below two fires onConditionLost once");
        Clear();

        var twins = Def("""
            {code:'test:twins',stacking:{sameEffect:1},duration:{type:'permanent'},
             operations:[{type:'aura:modifyStat',stat:'twins',value:1,scaling:{source:'effectCount',key:'test:twins'}}]}
            """);
        runtime.Apply(host,twins,"left",1,true);
        check(Near("twins",1) && runtime.Preview(host,twins,"left",1,true,true).Values.Single().Value==0,
            "an updated grant excludes itself and its prior version");
        runtime.Apply(host,twins,"right",1,true);
        check(Near("twins",3) && Effects.Cycles(runtime.Inspect(host)).Length==0,
            "two stacks can safely scale from one another's presence");
        var observer = Def("""
            {code:'test:observer',duration:{type:'permanent'},conditions:[{source:'stat',key:'twins',min:2}],
             operations:[{type:'aura:modifyStat',stat:'observed',value:1}]}
            """);
        runtime.Apply(host,observer,"observer",1,true);
        check(Near("twins",3) && Near("observed",2) && Effects.Cycles(runtime.Inspect(host)).Length==0,
            "an independent stat reader does not turn mutual scaling into a loop");
        runtime.Remove(host,"observer");
        runtime.Remove(host,"right");
        check(Near("twins",1),"removing the other stack resets the scale");
        Clear();
        var feedback = Def("""
            {code:'test:feedback',duration:{type:'permanent'},
             operations:[{type:'aura:modifyStat',stat:'twins',value:1,scaling:{source:'effectCount',key:'test:observer'}}]}
            """);
        runtime.Apply(host,observer,"reader",1,true);
        runtime.Apply(host,feedback,"writer",1,true);
        check(Effects.Cycles(runtime.Inspect(host)).Length==1 && runtime.Count(host,feedback.Code)==0,
            "a counted effect reading the scaled stat forms a feedback loop");
        runtime.Remove(host,"reader");
        check(Effects.Cycles(runtime.Inspect(host)).Length==0 && runtime.Count(host,feedback.Code)==1,
            "removing the stat reader releases the writer");
        Clear();

        Definition Gate(string code,string input,string range) => Def($$"""
            {code:'test:{{code}}',duration:{type:'permanent'},conditions:[{source:'effectCount',key:'test:{{input}}',{{range}}}],
             operations:[{type:'aura:modifyStat',stat:'{{code}}',value:1}]}
            """);
        var a = Gate("a","b","max:0");
        var b = Gate("b","a","max:0");
        runtime.Apply(host,a,"a",1,true);
        check(runtime.Preview(host,b,"b",1,true,true).Suppressed && Near("a",2),"cyclic preview is read only");
        runtime.Apply(host,b,"b",1,true);
        check(Near("a",1) && Near("b",1) && Effects.Cycles(runtime.Inspect(host)).Length==1,
            "mutual exclusion is dormant and diagnosed without oscillation");
        runtime.Enable(host,"b",false);
        check(Near("a",2) && Effects.Cycles(runtime.Inspect(host)).Length==0,"breaking the cycle resumes its survivor");
        Clear();
        runtime.Apply(host,Gate("a","b","min:1"),"a",1,true);
        runtime.Apply(host,Gate("b","mark","min:1"),"b",1,true);
        runtime.Apply(host,mark,"mark",1,true);
        check(Near("a",2) && Near("b",2),"reverse application order follows a dependency chain");
        runtime.Remove(host,"mark");
        check(Near("a",1) && Near("b",1),"removal propagates through the entire chain");
        Clear();
        var conditionalWard = Def("""
            {code:'test:conditionalward',duration:{type:'permanent'},conditions:[{source:'effectCount',key:'example:exhausted',min:1}],
             operations:[{type:'aura:effectImmunity',tags:['poison']}]}
            """);
        runtime.Apply(host,conditionalWard,"ward",1,true);
        runtime.Apply(host,mark,"mark",1,true);
        check(Near("mark",2),"count-gated immunity starts inactive");
        runtime.Apply(host,blocker,"blocker",1,true);
        check(Near("mark",1),"newly eligible immunity reselects active effects");
        runtime.Remove(host,"blocker");
        check(Near("mark",2),"removing the required status releases the immune target");
        Clear();
        var circularWard = Def("""
            {code:'test:circularward',duration:{type:'permanent'},conditions:[{source:'effectTagCount',key:'poison',min:1}],
             operations:[{type:'aura:effectImmunity',tags:['poison']}]}
            """);
        runtime.Apply(host,circularWard,"ward",1,true);
        runtime.Apply(host,mark,"mark",1,true);
        check(Near("mark",2) && Effects.Cycles(runtime.Inspect(host)).Length==1,
            "a ward cannot suppress the very status it needs to activate");
        Clear();
        runtime.Clear();
    }
}
