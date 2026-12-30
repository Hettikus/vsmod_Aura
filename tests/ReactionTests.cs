using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

internal static class ReactionTests
{
    internal sealed class Fighter : EntityAgent
    {
        internal readonly EntityBehaviorHealth Hp;
        internal Fighter()
        {
            World = GameProxy.Make<IWorldAccessor>((name,_)=>name=="get_Side" ? EnumAppSide.Server : null);
            Properties = new EntityProperties();
            WatchedAttributes.GetOrAddTreeAttribute("health").SetFloat("basemaxhealth",40);
            Hp = new(this) { MaxHealth=40, Health=20 };
            WatchedAttributes.SetFloat("counter",0);
        }
        public override T GetBehavior<T>() => (Hp as T)!;
        public override void OnHurt(DamageSource source, float damage) {}
        public override void PlayEntitySound(string code,IPlayer dualCallByPlayer = null!) {}
        public override bool ReceiveDamage(DamageSource source,float damage)
        {
            Hp.OnEntityReceiveDamage(source,ref damage);
            return damage > 0;
        }
        internal float Counter => WatchedAttributes.GetFloat("counter");
    }

    internal static void Run(Action<bool,string> check)
    {
        long now=100;
        var catalog=new Catalog();
        catalog.RegisterBuiltins();
        catalog.RegisterTrigger("test:drink");
        catalog.CloseRegistration();
        var runtime=new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        using var hooks=new GameHooks(runtime,()=>now);
        Definition Build(string json) => catalog.Compile(EffectSpec.Parse(json));
        Definition Sample(string name) => Build(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs",name+".json")));
        const string add = "{type:'aura:modifyWatchedAttribute',key:'counter',operation:'add',value:1}";
        bool Give(Entity target,string name,string rules,string extra="") => runtime.Apply(target,
            Build("{code:'test:"+name+"',duration:{type:'permanent'},"+extra+"reactions:["+rules+"]}"),name,1,false);
        string Rule(string name, string extra="", string op=add) => "{trigger:{type:'"+name+"'"+extra+"},operations:["+op+"]}";
        var slayer=new Fighter();
        var wild=new Fighter { Code=new("game:wolf-eurasian-adult-male") };
        var monster=new Fighter { Code=new("game:drifter-normal") };
        foreach (var target in new[]{wild,monster})
            target.Properties.Server=new([],new()){SpawnConditions=new(){Runtime=new(){Group="hostile"}}};
        var killingBlow=new DamageSource { SourceEntity=slayer,Source=EnumDamageSource.Entity,Type=EnumDamageType.BluntAttack };
        check(Give(slayer,"bounty",Rule("onKill",",spawnGroups:['hostile'],codes:['game:*'],excludedCodes:['*:wolf-*'],cooldown:{value:1,unit:'seconds'}"),"charges:2,"),
            "register spawn group kill reward");
        runtime.CombatDeath(wild,killingBlow);
        runtime.CombatDeath(new Fighter(),killingBlow);
        check(slayer.Counter==0 && runtime.List(slayer,true).Single().RemainingCharges==2,
            "excluded victim and unclassified victim preserve charges");
        runtime.CombatDeath(monster,killingBlow);
        runtime.CombatDeath(monster,killingBlow);
        check(slayer.Counter==1 && runtime.List(slayer,true).Single().RemainingCharges==1,
            "eligible victim alone starts cooldown and spends one charge");
        check(Give(slayer,"custom",Rule("test:drink",",excludedSpawnGroups:['hostile']")) &&
            runtime.Fire(slayer,"test:drink",default)==0 && runtime.Fire(slayer,"test:drink",new(wild))==0 &&
            runtime.Fire(slayer,"test:drink",new(new Fighter()))==1,"exclusion requires an actual participant");
        check(runtime.Apply(slayer,Build("{code:'test:monsterdefense',duration:{type:'permanent'},trigger:{type:'onHitReceived',spawnGroups:['hostile'],codes:['game:drifter-*'],conditions:[{source:'healthPercent',max:50}]},operations:[{type:'aura:deflect'}]}"),"ward",1,false),
            "register filtered deflection");
        var incoming=new DamageSource { SourceEntity=wild,Source=EnumDamageSource.Entity,Type=EnumDamageType.BluntAttack };
        check(runtime.BeginHit(slayer,incoming,1)==null,"deflection ignores excluded attacker");
        incoming.SourceEntity=monster;
        monster.Hp.Health=21;
        check(runtime.BeginHit(slayer,incoming,1)==null,"healthy attacker bypasses deflection");
        monster.Hp.Health=20;
        check(runtime.BeginHit(slayer,incoming,1)!=null,"deflection uses the attacker's live health");
        runtime.Detach(slayer);

        var watcher=new Fighter();
        var other=new Fighter();
        watcher.WatchedAttributes.SetBool("ready",true);
        check(Give(watcher,"observe",Rule("test:drink",",conditions:[{source:'watchedAttribute',key:'ready',equals:true}],cooldown:{value:1,unit:'seconds'}"),"charges:2,") &&
            runtime.Fire(watcher,"test:drink",default)==0 && runtime.Fire(watcher,"test:drink",new(other))==0 &&
            runtime.List(watcher,true).Single().RemainingCharges==2,"read the participant, never the owner's ready flag");
        other.WatchedAttributes.SetBool("ready",true);
        check(runtime.Fire(watcher,"test:drink",new(other))==1 && runtime.List(watcher,true).Single().RemainingCharges==1,
            "a rejected participant leaves the cooldown and charges untouched");
        check(Give(watcher,"medic",Rule("onHealReceived",",conditions:[{source:'watchedAttribute',key:'roles',containsAll:['healer','ally']}]")) &&
            runtime.Fire(watcher,"onHealReceived",new(other))==0,"healing filter rejects an absent array");
        other.WatchedAttributes.SetStringArray("roles",["ally","healer"]);
        check(runtime.Fire(watcher,"onHealReceived",new(other))==1,"healing filter reads the healer's watched array");
        runtime.Detach(watcher);

        var hunter=new Fighter();
        var prey=new Fighter();
        check(Give(hunter,"hunt",Rule("onAttack",",minGeneration:1,maxGeneration:2"),"charges:3,") &&
            runtime.Fire(hunter,"onAttack",default)==0 && runtime.Fire(hunter,"onAttack",new(prey))==0 &&
            runtime.List(hunter,true).Single().RemainingCharges==3,"missing opponent and out-of-range generation preserve attempts");
        foreach (int n in new[]{1,2,3})
        {
            prey.WatchedAttributes.SetInt("generation",n);
            check(runtime.Fire(hunter,"onAttack",new(prey))==(n<=2 ? 1 : 0),"inclusive generation bound "+n);
        }
        check(Give(hunter,"drinks",Rule("test:drink",",minGeneration:3")) &&
            runtime.Fire(hunter,"test:drink",default)==0 && runtime.Fire(hunter,"test:drink",new(prey))==1,
            "custom event checks other participant");
        check(runtime.Apply(hunter,Build("{code:'test:breedguard',duration:{type:'permanent'},trigger:{type:'onHitReceived',maxGeneration:1},operations:[{type:'aura:deflect'}]}"),"guard",1,false),
            "register generation-filtered deflection");
        var bite=new DamageSource {SourceEntity=prey,Source=EnumDamageSource.Entity,Type=EnumDamageType.PiercingAttack};
        check(runtime.BeginHit(hunter,bite,1)==null,"deflection ignores higher generation attacker");
        prey.WatchedAttributes.SetInt("generation",1);
        check(runtime.BeginHit(hunter,bite,1)!=null,"deflection includes upper generation boundary");
        var attacker=new Fighter();
        var victim=new Fighter();
        DamageSource attack=new() {SourceEntity=attacker,Source=EnumDamageSource.Entity,Type=EnumDamageType.PiercingAttack};
        check(runtime.Apply(attacker,Sample("vampirism"),"vamp",1,false) &&
              Give(victim,"thorns",Rule("onDamageReceived","","{type:'aura:modifyHealth',target:'attacker',valueFrom:{source:'event.damage',multiplier:-0.25}}")),
              "register outgoing and received reactions");
        victim.Hp.onDamaged += (amount,_)=>amount/2;
        victim.ReceiveDamage(attack,2);
        check(victim.Hp.Health==19 && Math.Abs(attacker.Hp.Health-19.9f)<0.0001,"vanilla delegates precede damage reactions and lifesteal");
        check(Give(attacker,"contact",Rule("onAttack")) && Give(victim,"deflected",Rule("onDeflect")) &&
              runtime.Apply(victim,Build("{code:'test:guard',duration:{type:'permanent'},trigger:{type:'onHitReceived'},operations:[{type:'aura:deflect'}]}"),"guard",1,false),
              "register contact and deflection");
        victim.ReceiveDamage(attack,2);
        check(victim.Counter==1 && attacker.Counter==1 && victim.Hp.Health==19 && Math.Abs(attacker.Hp.Health-19.9f)<0.0001,
              "deflection allows contact and deflect events but prevents damage reactions");
        runtime.Fire(attacker,"onDamageDealt",new(victim,attack,30,20,2));
        check(Math.Abs(attacker.Hp.Health-20.2f)<0.0001,"lifesteal excludes overkill");
        check(Give(victim,"heal",Rule("onHealReceived","","{type:'aura:modifyHealth',value:1}")),"register healing reaction");
        victim.ReceiveDamage(new(){Type=EnumDamageType.Heal},2);
        check(victim.Hp.Health==20.5f,"healing reaction does not re-trigger by default");
        victim.Hp.Health=40;
        victim.ReceiveDamage(new(){Type=EnumDamageType.Heal},2);
        check(victim.Hp.Health==40,"full health does not generate additional healing");
        runtime.Clear();

        var f=new Fighter();
        string conditions="conditions:[{source:'healthPercent',max:20}],";
        check(Give(f,"edge",Rule("onConditionMet",",cooldown:{value:5,unit:'seconds'}")+","+Rule("onConditionLost"),conditions) &&
              f.Counter==0,"condition initialization is silent");
        f.Hp.Health=8;
        f.Hp.Health=7;
        check(f.Counter==1,"condition entry fires once");
        f.Hp.Health=10;
        f.Hp.Health=7;
        check(f.Counter==2,"condition exit is eligible while false and entry respects cooldown");
        now+=5000;
        f.Hp.Health=9;
        f.Hp.Health=8;
        check(f.Counter==4,"entry re-arms after leaving condition");
        runtime.Remove(f,"edge");
        runtime.Clear();
        var potion=new Fighter();
        check(runtime.Apply(potion,Sample("berserker"),"a",1,false) &&
              runtime.Apply(potion,Sample("berserker"),"a",1,false) && runtime.List(potion,true).Length==1,
              "refresh without premature follow-up");
        runtime.CombatDeath(victim,new(){SourceEntity=potion});
        check(potion.Hp.Health==22,"kill reward");
        runtime.Schedule.Dispatch(now+=60000);
        check(runtime.List(potion,false).Single().Code=="example:exhaustion" && runtime.Schedule.First==now+30000,
              "expiration applies independent child through scheduler");
        runtime.Clear();
        check(Give(f,"charge",Rule("test:drink",",chance:0")+","+Rule("onDeplete"),"charges:1,") &&
              runtime.Fire(f,"test:drink",default)==0 && f.Counter==5 && runtime.List(f,true).Length==0,
              "failed last attempt still fires depletion exactly once");
        check(Give(f,"cleanse",Rule("onCleanse")+","+Rule("onRemove",",reasons:['expired']"),"dispellable:true,") &&
              runtime.Cleanse(f,new CleanseOperation())==1 && f.Counter==6,"cleanse filters removal reason");
        check(Give(f,"admin",Rule("onRemove",",reasons:['removed']")),"install removal handler");
        runtime.Administrative=true;
        runtime.Remove(f,"admin");
        runtime.Administrative=false;
        check(f.Counter==6,"administrative cleanup stays silent");
        string pair=Rule("test:drink",",cooldown:{value:1,unit:'seconds'}")+","+Rule("test:drink",",cooldown:{value:3,unit:'seconds'}");
        check(Give(f,"pair",pair,"charges:6,") && runtime.Fire(f,"test:drink",default)==2 &&
              runtime.List(f,true).Single().RemainingCharges==4,"multiple reaction slots share attempts");
        f.Attributes.GetTreeAttribute("aura")!.SetLong("checkpoint",now);
        runtime.Detach(f);
        now+=10000;
        runtime.Restore(f,true);
        now+=1000;
        check(runtime.Fire(f,"test:drink",default)==1 && runtime.List(f,true).Single().RemainingCharges==3,
              "independent cooldowns restored after offline pause");
        runtime.Clear();
        var initial=Build("{code:'test:apply',duration:{type:'time',value:1,unit:'seconds'},reactions:["+Rule("onApply")+"]}");
        check(runtime.Apply(f,initial,"apply",1,false) && f.Counter==10 &&
              runtime.Apply(f,initial,"apply",1,false) && f.Counter==10,"onApply skips timed refresh");
        check(Give(f,"first",Rule("onSuppress")+","+Rule("onResume"),"stacking:{testgroup:0},") &&
              Give(f,"second",Rule("onApply"),"stacking:{testgroup:0},") && f.Counter==12 &&
              runtime.Remove(f,"second") && f.Counter==13,"displacement and resumption each trigger once");
        foreach (var bad in new[]{
            Rule("onKill","","{type:'aura:modifyHealth',target:'attacker',value:1}"),
            Rule("onExpire","","{type:'aura:modifyHealth',valueFrom:{source:'event.damage',multiplier:1}}"),
            Rule("onKill","","{type:'aura:applyEffect',effect:{code:'test:bad',operations:[{type:'aura:missing'}]}}"),
            Rule("test:no"),Rule("onRemove"),Rule("onConditionMet")})
        {
            try { Give(f,"bad",bad); throw new Exception("Accepted invalid event "+bad); }
            catch (AuraValidationException) { }
        }
        check(true,"event types, condition requirements, contexts, targets and nested actions validated");
        runtime.Clear();
        var blade = Sample("poisoned-blade");
        var storageStack = new ItemStack(new Item { Code=new("test:blade"),Durability=100 });
        var storage = new EffectStorage(runtime,storageStack.Attributes,new("item","test:blade"),()=>{},_=>{},null,storageStack);
        storage.Set(new("oil",blade.Spec));
        var bladeDef = catalog.Compile(blade.WearerEffects.Single());
        var link = new StorageLink(storageStack.Attributes,"oil",null,storageStack,()=>{},true);
        var wielder = new Fighter();
        var enemy = new Fighter();
        var hit = new EventData(enemy,new DamageSource { SourceEntity=wielder,Type=EnumDamageType.PiercingAttack },3,3,3);
        check(runtime.Apply(wielder,bladeDef,"blade",1,true,null,link) && runtime.Fire(wielder,"onDamageDealt",hit)==1 &&
            runtime.List(wielder,true).Single().RemainingCharges==4 && runtime.List(enemy,false).Single().Code=="example:poison",
            "item owns attempts and poison is applied to victim");
        runtime.Detach(wielder);
        var buyer = new Fighter();
        check(runtime.Apply(buyer,bladeDef,"blade",1,true,null,link) && runtime.List(buyer,true).Single().RemainingCharges==4,
            "transferred weapon keeps its own remaining reaction attempts");
        for (int i=0;i<4;i++) runtime.Fire(buyer,"onDamageDealt",hit);
        check(storage.Get("oil")==null && runtime.List(enemy,false).Single().RemainingMs==10000,
            "last charge removes coating without removing victim poison");
        runtime.Clear();
        var loop = new Fighter();
        check(Give(loop,"loop",Rule("onHealReceived",",allowTriggered:true","{type:'aura:modifyHealth',value:1}")),
              "register recursive healing");
        loop.ReceiveDamage(new(){Type=EnumDamageType.Heal},1);
        check(loop.Hp.Health==22,"a reaction can execute only once per synchronous chain");
        runtime.Clear();
        var limited = new Fighter();
        runtime.MaxReactionDepth = 1;
        check(Give(limited,"limitedA",Rule("onHealReceived",",allowTriggered:true","{type:'aura:modifyHealth',value:1}")) &&
              Give(limited,"limitedB",Rule("onHealReceived",",allowTriggered:true")), "register depth guard listeners");
        limited.ReceiveDamage(new(){Type=EnumDamageType.Heal},1);
        check(limited.Counter==1 && limited.Hp.Health==22,"depth limit blocks nested listeners without dropping siblings");
        runtime.Clear();
        runtime.MaxReactionDepth=8;
        var observer = new Fighter();
        var shooter = new Fighter();
        check(Give(observer,"projectile",Rule("onDamageReceived",",attackType:'projectile'",
            "{type:'aura:modifyWatchedAttribute',key:'counter',operation:'add',value:1,target:'attacker'}")),
            "projectile listener registration");
        observer.ReceiveDamage(new(){SourceEntity=new EntityProjectile(),CauseEntity=shooter,Source=EnumDamageSource.Player,
            Type=EnumDamageType.PiercingAttack},1);
        check(shooter.Counter==1 && observer.Counter==0,"projectile resolves its shooter");
        check(Give(observer,"block",Rule("onBlock")) && Give(observer,"death",Rule("onDeath","",
            "{type:'aura:modifyWatchedAttribute',key:'counter',operation:'add',value:1,target:'killer'}")),
            "block and death listeners");
        var frame=runtime.ObserveCombat(observer.Hp,attack,1)!;
        frame.Blocked=true;
        runtime.AfterDamage(frame,0,observer.Hp.Health);
        runtime.CombatDeath(observer,new(){SourceEntity=shooter});
        check(observer.Counter==1 && shooter.Counter==2,"shield reduction and killer targeting");
        runtime.Clear();
        using var server=new SimulatedServer();
        server.System.RegisterTrigger("test:drink");
        server.Player.WatchedAttributes.SetFloat("counter",0);
        var custom=EffectSpec.Parse("{code:'test:custom',duration:{type:'permanent'},trigger:{type:'test:drink'},operations:["+add+"]}");
        check(server.System.ApplyDirect(server.Player,custom,"custom") &&
              server.System.FireTrigger(server.Player,"test:drink")==1 && server.Player.WatchedAttributes.GetFloat("counter")==1,
              "provider can register and fire custom event");
    }
}
