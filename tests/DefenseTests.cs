using Aura;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static class DefenseTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var changes = new List<EffectChange>();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, changes.Add, () => {});
        var host = new TestHost();
        var api = new AuraSystem();
        HarmonyLib.AccessTools.FieldRefAccess<AuraSystem,Effects>("runtime")(api) = runtime;
        Definition Sample(string name) => catalog.Compile(EffectSpec.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory,"specs","effect-"+name+".json"))));
        Definition Compile(string json) => catalog.Compile(EffectSpec.Parse(json));
        Definition Permanent(string name, string tags, string op) => Compile(
            "{code:'test:"+name+"',duration:{type:'permanent'},tags:["+tags+"],operations:["+op+"]}");
        Definition Defense(string name, string tags, string filter, string? values=null) => Permanent(name,tags,
            "{type:'aura:effect"+(values==null?"Immunity":"Resistance")+"',tags:["+filter+"]"+(values==null?"":","+values)+"}");
        bool Add(string source,Definition def,bool grant=false) => runtime.Apply(host,def,source,1,grant);
        EffectStatus Get(string source) => api.GetRetainedEffects(host).Single(s=>s.Source==source);
        bool Near(double a,double b) => Math.Abs(a-b)<0.00001;
        var immunity=Sample("immunity");
        var resistance=Sample("resistance");
        const string stat="{type:'aura:modifyStat',stat:'walkspeed',value:-0.2}";
        var timed=Compile("{code:'test:dose',tags:['poison','disease'],duration:{type:'time',unit:'seconds',value:60},operations:["+stat+"]}");
        var permanent=Permanent("curse","'poison'",stat);
        check(Add("dose",timed) && Near(host.Stats.GetBlended("walkspeed"),.8),"unresisted contribution");
        now=20000;
        check(Add("r",resistance) && Get("dose") is {RemainingMs:26667,BaseRemainingMs:40000,DurationRate:1.5}
            && Near(host.Stats.GetBlended("walkspeed"),.9),"dynamic magnitude and timer speed");
        check(api.GetEffectResistance(host,["poison"]) == new EffectResistanceInfo(false,.5,1.5) &&
            api.GetEffectResistance(host,"poison","ignoresResistance") == new EffectResistanceInfo(false,1,1) &&
            !api.IsImmuneToEffect(host,"poison"), "read-only effect resistance queries use live tag filters");
        var prediction = runtime.Preview(host,timed,"again",1,false,true);
        check(prediction is {CanApply:true,DurationRate:1.5,EffectiveDurationMs:40000,MagnitudeMultiplier:0.5}
            && Near(prediction.Values.Single().Value,-.1) && Get("dose").RemainingMs==26667,
            "current resistance predicts contribution and duration without refreshing");
        now+=10000;
        runtime.Remove(host,"r");
        check(Get("dose").RemainingMs==25000 && runtime.Schedule.First==now+25000,"recover unspent base duration");
        Add("r",resistance);
        var id=Get("dose").Id;
        for(int i=0;i<20;i++)
        {
            runtime.Remove(host,"r");
            Add("r",resistance);
        }
        check(Get("dose").BaseRemainingMs==25000,"repeated changes preserve fractional deadlines");
        check(api.SetDuration(host,id,60000) && api.AddDuration(host,id,30000) && api.MultiplyDuration(host,id,.5)
            && Get("dose") is {RemainingMs:30000,BaseRemainingMs:45000},"base time edits at adjusted speed");
        check(api.SetExpiration(host,id,now+20000) && Get("dose").BaseRemainingMs==30000,"absolute expiration stays exact");
        host.Attributes.GetTreeAttribute("aura").SetLong("checkpoint",now);
        runtime.Detach(host);
        now+=100000;
        runtime.Restore(host,true);
        check(Get("dose") is {RemainingMs:20000,BaseRemainingMs:30000} && Near(host.Stats.GetBlended("walkspeed"),.9),
            "offline restore does not apply resistance twice");
        Add("two",Defense("two","","'poison','disease'","magnitude:0.5"));
        check(Get("dose").MagnitudeFactor==.25f,"multiplicative sources and one contribution per matching operation");
        Add("third",Defense("third","","'disease'","duration:0.75"));
        check(Get("dose") is {MagnitudeFactor:0.25f,DurationRate:1.75},"strongest tag independently per channel");
        Add("ward",immunity,true);
        check(api.IsImmuneToEffect(host,"poison") && !api.IsImmuneToEffect(host,"poison","divine") &&
            api.GetEffectResistance(host,"poison","disease","ignoresImmunity") == new EffectResistanceInfo(false,.25,1.75),
            "immunity queries honor exclusions, bypass and strongest channels");
        check(api.GetEffect(host,id)==null && changes.Any(c=>c.Reason=="immune" && c.Status.Id==id),
            "new immunity discards existing timed dose");
        var storage = new EffectStorage(runtime,new TreeAttribute(),new("item","test:bottle"),()=>{},_=>{},null);
        storage.Add("dose",timed.Spec,2);
        check(storage.PreviewApply("dose",host,"dose").Failure==ApplicationFailure.Immune &&
            runtime.Preview(host,permanent,"curse",1,false,false) is {CanApply:true,Suppressed:true} &&
            storage.Get("dose")?.Charges==2,"preview distinguishes immune rejection from permanent suppression");
        check(storage.Apply("dose",host,"dose").Failure==ApplicationFailure.Immune && storage.Get("dose")?.Charges==2,"immune dose rejected before charge consumption");
        check(Add("curse",permanent) && Get("curse").IsImmuneSuppressed && runtime.Count(host,permanent.Code)==0,
            "permanent effect retained without a slot");
        storage.Add("link",permanent.Spec,lifetime:30,unit:"seconds");
        check(storage.Link("link",host,"armor") is {Success:true,Suppressed:true} && Get("armor") is {RemainingMs:30000,IsImmuneSuppressed:true},
            "immune equipment link retained");
        Add("other",Defense("other","","'poison'"));
        runtime.Enable(host,"ward",false);
        check(Get("curse").IsImmuneSuppressed,"independent immunity sources");
        runtime.Remove(host,"other");
        check(!Get("curse").IsSuppressed && Get("armor").IsSuppressed,"oldest permanent regains slot");
        runtime.Remove(host,"curse");
        check(Get("armor") is {StackCount:1,MagnitudeFactor:0.25f,DurationRate:1,RemainingMs:30000},
            "linked magnitude changes without editing source timer");
        runtime.Enable(host,"ward",true);
        check(Add("excluded",Permanent("excluded","'poison','divine'",stat)) && Get("excluded") is {StackCount:1,MagnitudeFactor:0.5f},
            "negative tag excludes only its own source");
        Add("piercing",Permanent("piercing","'poison','ignoresImmunity'",stat));
        check(Get("piercing") is {StackCount:1,MagnitudeFactor:0.25f},"immunity bypass preserves resistance");
        Add("both",Permanent("both","'poison','ignoresImmunity','ignoresResistance'",stat));
        check(Get("both") is {StackCount:1,MagnitudeFactor:1},"combined bypass");
        now+=30000;
        runtime.Schedule.Dispatch(now);
        check(!api.GetRetainedEffects(host).Any(s=>s.Source=="armor"),"immune link still expires");
        runtime.Detach(host);
        host=new TestHost();
        Add("a",Defense("a","'a'","'b','outside'"));
        Add("b",Defense("b","'b'","'c'"));
        Add("c",Defense("c","'c'","'a'"));
        Add("outside",Permanent("outside","'outside'",stat));
        check(api.GetActiveEffects(host).Length==3 && Get("outside").IsImmuneSuppressed,"Tarjan removes internal edges only");
        runtime.Remove(host,"c");
        check(Get("b").IsImmuneSuppressed,"cycle removal restores remaining edges");
        Add("self",Defense("self","'self'","'self'","magnitude:0.5"));
        check(Get("self").MagnitudeFactor==1,"ignore self-loop");
        Add("reduce",Defense("reduce","","'self'","magnitude:0.5"));
        Add("affected",Permanent("affected","'self'",stat));
        check(Get("affected").MagnitudeFactor==.375f,"external resistance scales cyclic provider and recipient");
        Add("vuln",Defense("vuln","","'poison'","magnitude:-0.5,duration:-0.5"));
        Add("dose",timed);
        check(Get("dose") is {MagnitudeFactor:1.5f,RemainingMs:120000},"unmatched tag does not cancel vulnerability");
        Add("vuln2",Defense("vuln2","","'poison'","duration:-0.5"));
        check(Get("dose") is {DurationRate:0.1,RemainingMs:600000},"timer slowdown floor");
        runtime.Detach(host);
        host=new TestHost();
        var grant=Permanent("glowing","'poison'","{type:'aura:emitLight',lightHSV:[12,5,20]}");
        Add("glowing",grant,true);
        Add("r",resistance);
        check(host.WatchedAttributes.GetBytes("aura:lightHSV").SequenceEqual(new byte[]{12,5,10}),
            "resistance only changes light brightness");
        runtime.Enable(host,"glowing",false);
        var grantId=Get("glowing").Id;
        check(api.SetDuration(host,grantId,15000) && Get("glowing").RemainingMs==10000,"disabled timer uses current resistance");
        runtime.Remove(host,"r");
        check(Get("glowing").RemainingMs==15000,"disabled grant loses removed resistance");
        runtime.Detach(host);
        host=new TestHost();
        Add("ward",immunity);
        var unique=Compile("{code:'test:protected',tags:['poison'],stacking:{magic:0},duration:{type:'permanent'},operations:["+stat+"]}");
        Add("protected",unique,true);
        check(runtime.TagCount(host,"magic")==0,"immune effect releases tag slot");
        var alternate=Compile("{code:'test:alternate',stacking:{magic:0},duration:{type:'permanent'},operations:["+stat+"]}");
        check(Add("alt",alternate) && !Get("alt").IsSuppressed && Get("protected").IsImmuneSuppressed,"other effect uses released capacity");
        runtime.Remove(host,"ward");
        check(!Get("protected").IsSuppressed && Get("alt").IsSuppressed,"immunity end restores original priority");
        runtime.Detach(host);
        host=new TestHost();
        var first = Defense("dynamic","","'poison'","magnitude:0.5");
        Add("dynamic",first,true);
        Add("curse",permanent,true);
        var curse = runtime.Inspect(host).Single(e => e.Source=="curse");
        var version = curse.ResponseVersion;
        check(version != null && Get("curse").MagnitudeFactor==.5f &&
            api.GetEffectResistance(host,"poison").MagnitudeMultiplier==.5, "graph resolves incoming and retained effects");
        Add("unrelated",Permanent("unrelated","'other'",stat));
        runtime.Remove(host,"unrelated");
        check(ReferenceEquals(version,curse.ResponseVersion),"ordinary additions and removals reuse the defense graph");
        Add("curse",Permanent("curse","'other'",stat),true);
        check(Get("curse").MagnitudeFactor==1 && ReferenceEquals(version,curse.ResponseVersion),
            "updated effect tags invalidate only that response");
        Add("dynamic",Defense("dynamic","","'other'","magnitude:0.25"),true);
        check(!ReferenceEquals(version,curse.ResponseVersion) && Get("curse").MagnitudeFactor==.75f &&
            api.GetEffectResistance(host,"poison").MagnitudeMultiplier==1,
            "changed provider with the same ID invalidates both profiles");
        Add("conditional",Defense("conditional","","'other','-buff'","magnitude:0.5,duration:-0.5"));
        Add("third",Defense("third","","'other'","magnitude:0.5"));
        check(api.GetEffectResistance(host,"other","other")==new EffectResistanceInfo(false,.1875,.5) &&
            api.GetEffectResistance(host,"other","buff")==new EffectResistanceInfo(false,.375,1) &&
            Get("curse").MagnitudeFactor==.1875f,"conditional and unconditional sources combine once per tag");
        runtime.Detach(host);
        host=new TestHost();
        var slotted = Compile("""
            {code:'test:slotted',stacking:{magic:0},duration:{type:'permanent'},
             operations:[{type:'aura:effectResistance',tags:['poison'],magnitude:0.5}]}
            """);
        Add("slotted",slotted,true);
        Add("curse",permanent,true);
        check(Get("curse").MagnitudeFactor==.5f && api.GetEffectResistance(host,"poison").MagnitudeMultiplier==.5,
            "slotted provider starts active");
        Add("alt",alternate,true);
        check(Get("slotted").IsSuppressed && Get("curse").MagnitudeFactor==1 &&
            api.GetEffectResistance(host,"poison").MagnitudeMultiplier==1,"stack suppression retires cached contribution");
        runtime.Remove(host,"alt");
        check(Get("curse").MagnitudeFactor==.5f && api.GetEffectResistance(host,"poison").MagnitudeMultiplier==.5,
            "restored provider contributes again");
        check(api.SetDuration(host,Get("slotted").Id,1000),"assign deadline to cached provider");
        now+=1001;
        check(api.GetEffectResistance(host,"poison").MagnitudeMultiplier==1,
            "live resistance excludes expired provider before deadline dispatch");
        runtime.Schedule.Dispatch(now);
        check(Get("curse").MagnitudeFactor==1,"deadline clears cached response");
        runtime.Detach(host);
        var patient=new SurvivalTests.Subject();
        var hp=patient.Attach(new EntityBehaviorHealth(patient));
        patient.WatchedAttributes.GetOrAddTreeAttribute("health");
        hp.MaxHealth=40; hp.Health=10;
        bool OnPatient(Definition d) => runtime.Apply(patient,d,d.Code,1,false);
        OnPatient(resistance);
        var instant=Compile("{code:'test:instant',tags:['poison'],operations:[{type:'aura:modifyHealth',value:10}]}");
        check(OnPatient(instant) && patient.Last.Item2==5,"instant positive scaled");
        var pulse=Compile("""
            {code:'test:pulse',tags:['poison'],duration:{type:'time',value:9,unit:'seconds'},
             trigger:{type:'interval',value:2,unit:'seconds'},operations:[{type:'aura:modifyHealthPercent',percent:-10}]}
            """);
        OnPatient(pulse);
        runtime.Schedule.Dispatch(now+=2000);
        check(patient.Last.Item2==2 && patient.Hits==2,"scaled negative percent pulse");
        now+=500;
        runtime.Remove(patient,resistance.Code);
        runtime.Schedule.Dispatch(now+=1500);
        check(patient.Last.Item2==4 && patient.Hits==3,"rate change preserves pulse phase");
        OnPatient(immunity);
        check(!OnPatient(instant) && patient.Hits==3,"immunity rejects instant");
        foreach (var bad in new[]{"","duration:1.2","magnitude:'x'","duration:0.2,value:1"})
        {
            bool refused=false;
            try { Defense("bad","","'x'",bad); } catch(ArgumentException) {refused=true;}
            check(refused,"reject invalid resistance "+bad);
        }
    }
}
