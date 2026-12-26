using Vintagestory.GameContent;

internal static partial class Bench
{
    // Use the same health path as the functional reaction tests. Keep each hit
    // below the hurt-animation threshold and reset HP outside the timed batch.
    private sealed class Combatant : EntityAgent
    {
        internal readonly EntityBehaviorHealth Hp;
        internal int Calls;
        internal Combatant()
        {
            World = GameProxy.Make<IWorldAccessor>((name,_) => name == "get_Side" ? EnumAppSide.Server : null);
            Properties = new EntityProperties();
            WatchedAttributes.GetOrAddTreeAttribute("health").SetFloat("basemaxhealth",1024);
            Hp = new(this) { MaxHealth=1024, Health=512 };
        }
        public override T GetBehavior<T>() => (Hp as T)!;
        public override void OnHurt(DamageSource source, float damage) { }
        public override void PlayEntitySound(string code, IPlayer dualCallByPlayer = null!) { }
        public override bool ReceiveDamage(DamageSource source, float damage)
        {
            Hp.OnEntityReceiveDamage(source,ref damage);
            return damage > 0;
        }
    }

    private sealed class CountAction : IInstantOperation
    {
        public void Configure(JObject settings,bool periodic) { }
        public bool CanApply(Entity host) => true;
        public void ApplyOnce(Entity host,float magnitudeFactor) => ((Combatant)host).Calls++;
    }

    private sealed class Duel
    {
        internal readonly Combatant Attacker = new(), Victim = new();
        private readonly DamageSource source;
        internal Duel() => source = new() { Source=EnumDamageSource.Entity, SourceEntity=Attacker,
            Type=EnumDamageType.PiercingAttack };
        internal void Hit() => Victim.ReceiveDamage(source,1);
        internal void Reset()
        {
            Attacker.Hp.Health = Victim.Hp.Health = 512;
            Attacker.Calls = Victim.Calls = 0;
        }
        internal void Check(int hits, int payouts=0, float net=0, bool deflect=false)
        {
            Require(Victim.Hp.Health == 512 - (deflect ? 0 : hits) && Victim.Calls == hits*payouts &&
                Math.Abs(Attacker.Hp.Health - (512 + hits*net)) < 0.005f);
        }
    }

    private static Definition Counter(int id, string kind="onDamageReceived", string filters="", string extra="") =>
        Def($$"""
            {code:'bench:listener{{id}}',duration:{type:'permanent'},{{extra}}
             trigger:{type:'{{kind}}'{{filters}}},operations:[{type:'bench:count'}]}
            """);

    private static void ReactionCases()
    {
        var runtime = Runtime();
        void Give(Entity host,Definition def) => Require(runtime.Apply(host,def,def.Code,1,false));
        // Use the same driver for every control. One reported unit is one hit.
        const int repeats = 64;
        void Hits(string name, Duel pair, int listeners=0, int payouts=0, float net=0, bool deflect=false)
        {
            Run("reactions/"+name,listeners,pair.Hit,pair.Reset,
                () => pair.Check(repeats,payouts,net,deflect),repeat:repeats,units:1,minSamples:21);
            runtime.Clear();
        }
        Hits("vanilla",new());
        using var hooks = new GameHooks(runtime,()=>now);
        Require(GameHooks.Patches.Describe("").Contains("failed: 0"));
        Hits("hooks-empty",new());
        Give(new Combatant(),Counter(0));
        Hits("other-host",new());
        var pair = new Duel();
        Give(pair.Victim,Counter(0,"onKill"));
        Hits("other-event",pair,1);

        foreach (int n in new[]{1,10,50})
        {
            pair = new();
            for (int i=0;i<n;i++) Give(pair.Victim,Counter(i,filters:",attackType:'projectile'"));
            Hits("filter-miss",pair,n);
        }
        pair = new();
        Give(pair.Victim,Counter(0,filters:",cooldown:{value:10,unit:'seconds'}"));
        pair.Hit();
        Require(pair.Victim.Calls==1 && runtime.List(pair.Victim,false).Single().CooldownRemainingMs==10000);
        Hits("cooldown-skip",pair,1);
        pair = new();
        Give(pair.Victim,Counter(0,filters:",chance:0"));
        Hits("roll-failed",pair,1);

        foreach (int n in new[]{1,10})
        {
            pair = new();
            for (int i=0;i<n;i++) Give(pair.Victim,Counter(i));
            Hits("counter",pair,n,payouts:n);
        }
        pair = new();
        Give(pair.Victim,Def("""
            {code:'bench:deflect',duration:{type:'permanent'},trigger:{type:'onHitReceived'},
             operations:[{type:'aura:deflect'}]}
            """));
        Hits("deflect",pair,1,deflect:true);

        var vamp = Def(Example("vampirism"));
        var thorns = Def("""
            {code:'bench:thorns',duration:{type:'permanent'},trigger:{type:'onDamageReceived',attackType:'melee'},
             operations:[{type:'aura:modifyHealth',target:'attacker',damageTypes:['PiercingAttack'],
                          valueFrom:{source:'event.damage',multiplier:-0.25}}]}
            """);
        pair = new();
        Give(pair.Attacker,vamp);
        Hits("lifesteal",pair,1,net:0.15f);
        pair = new();
        Give(pair.Victim,thorns);
        Hits("thorns",pair,1,net:-0.25f);
        pair = new();
        Give(pair.Attacker,vamp);
        Give(pair.Victim,thorns);
        Hits("both",pair,2,net:-0.10f);

        // Separate real persistence costs from the charge-free counter case.
        foreach (int chance in new[]{0,1})
        {
            var rule=Counter(0,filters:$",chance:{chance},cooldown:{{value:10,unit:'seconds'}}",extra:"charges:5,");
            Run("reactions/charged-roll-"+chance,1,()=>pair.Hit(),()=>
            {
                pair=new();
                Give(pair.Victim,rule);
            },()=>
            {
                pair.Check(1,chance);
                Require(runtime.List(pair.Victim,false).Single() is {RemainingCharges:4,CooldownRemainingMs:10000});
                runtime.Clear();
            },minSamples:21);
        }

        CoatingHits(runtime);
        ReactionTransitions(runtime);
        CombatPopulation(runtime,vamp,thorns);
        Require(runtime.Schedule.Count==0);
    }

    private static void CoatingHits(Effects runtime)
    {
        var parent = Def(Example("poisoned-blade"));
        var listener = Registry.Compile(parent.WearerEffects.Single());
        var sword = new Item { Code=new("bench:sword"), Durability=100 };
        Duel pair = null!;
        EffectStorage store = null!;
        foreach (var (name,prior) in new[]{("fresh",0),("refresh",1),("last-charge",4)})
        {
            Run("reactions/poison-"+name,1,()=>pair.Hit(),()=>
            {
                pair = new();
                var stack = new ItemStack(sword);
                var origin = new EffectOrigin("item","bench:sword");
                store = new(runtime,stack.Attributes,origin,()=>{},_=>{},null,stack);
                store.Set(new("oil",parent.Spec));
                var link = new StorageLink(stack.Attributes,"oil",null,stack,()=>{},true);
                Require(runtime.Apply(pair.Attacker,listener,"oil",1,true,origin,link));
                for (int i=0;i<prior;i++) pair.Hit();
                Require(runtime.List(pair.Attacker,true).Single().RemainingCharges==5-prior);
                now+=100;
            },()=>
            {
                pair.Check(prior+1);
                var applied = runtime.List(pair.Victim,false).Single();
                Require(applied.Code=="example:poison" && applied.RemainingMs==10000 && runtime.Schedule.Count==1);
                var left = runtime.List(pair.Attacker,true);
                Require(prior==4 ? left.Length==0 && store.Get("oil")==null :
                    left.Single().RemainingCharges==4-prior && store.Get("oil")!=null);
                runtime.Clear();
            },minSamples:21);
        }
    }

    private static void ReactionTransitions(Effects runtime)
    {
        var edge=Def("""
            {code:'bench:edge',duration:{type:'permanent'},conditions:[{source:'healthPercent',max:20}],
             trigger:{type:'onConditionMet'},operations:[{type:'bench:count'}]}
            """);
        foreach (bool cross in new[]{false,true})
        {
            var host=new Combatant();
            Require(runtime.Apply(host,edge,"edge",1,false));
            Run("reactions/condition-"+(cross?"cross":"stay"),1,()=>host.Hp.Health=cross?200:250,
                ()=>{host.Hp.Health=512;host.Calls=0;},()=>Require(host.Calls==(cross?1:0)),minSamples:21);
            runtime.Clear();
        }

        var brew=JObject.Parse(Example("berserker"));
        foreach (bool follow in new[]{false,true})
        {
            var data=(JObject)brew.DeepClone();
            if (!follow) ((JArray)data["reactions"]!).RemoveAt(1);
            var def=Registry.Compile(new(data));
            var host=new Combatant();
            Run("reactions/expire-"+(follow?"child":"only"),1,()=>runtime.Schedule.Dispatch(now+=60000),
                ()=>Require(runtime.Apply(host,def,"brew",1,false)),()=>
                {
                    var all=runtime.List(host,false);
                    Require(follow ? all.Single().Code=="example:exhaustion" && runtime.Schedule.First==now+30000 :
                        all.Length==0 && runtime.Schedule.First==null);
                    if (follow) Require(runtime.RemoveInstance(host,all.Single().Id));
                },minSamples:21);
            runtime.Clear();
        }
    }

    private static void CombatPopulation(Effects runtime,Definition vamp,Definition thorns)
    {
        var passive=Enumerable.Range(0,9).Select(i=>Def($$"""
            {code:'bench:filler{{i}}',duration:{type:'permanent'},operations:[{type:'bench:passive'}]}
            """)).ToArray();
        foreach (bool match in new[]{false,true})
        {
            Definition WithFilter(Definition def)
            {
                var data=def.Spec.ToJson();
                data["trigger"]!["attackType"]=match?"melee":"projectile";
                return Registry.Compile(new(data));
            }
            var outgoing=passive.Append(WithFilter(vamp)).ToArray();
            var incoming=passive.Append(WithFilter(thorns)).ToArray();
            var pairs=Enumerable.Range(0,100).Select(_=>new Duel()).ToArray();
            foreach (var pair in pairs)
            {
                Restore(runtime,pair.Attacker,outgoing);
                Restore(runtime,pair.Victim,incoming);
            }
            Run("reactions/population-"+(match?"hit":"miss"),pairs.Length,
                ()=>{foreach (var pair in pairs) pair.Hit();},
                ()=>{foreach (var pair in pairs) pair.Reset();},
                ()=>{foreach (var pair in pairs) pair.Check(1,net:match?-0.10f:0);},minSamples:21);
            runtime.Clear();
        }
    }
}
