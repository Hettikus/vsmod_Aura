using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

internal static class CombatApiTests
{
    internal sealed class ReactionProbe : IAuraCombatReaction
    {
        internal static (Entity Target,AuraCombatContext Hit)? Last;
        public void Configure(JObject settings,bool periodic)
        {
            if (periodic || settings.Count != 1) throw new ArgumentException("Unexpected settings");
        }
        public void React(Entity target,float factor,AuraCombatContext context) => Last=(target,context);
    }

    internal static void Run(Action<bool,string> check)
    {
        using var sim = new SimulatedServer();
        var aura = sim.System;
        aura.RegisterEffectType<ReactionProbe>("example:credit");
        var victim = new ReactionTests.Fighter();
        var attacker = new ReactionTests.Fighter();
        var other = new ReactionTests.Fighter();
        var source = new DamageSource { Type=EnumDamageType.PiercingAttack, SourceEntity=attacker };
        var runtime = sim.Runtime;
        using var hooks = new GameHooks(runtime,()=>sim.Time);
        check(runtime.ObserveCombat(victim.Hp,source,2)==null,"no listeners still skips combat tracking");
        List<AuraCombatContext> scoped=[],all=[],kills=[];
        var watch = aura.SubscribeCombat(attacker,scoped.Add);
        check(runtime.ObserveCombat(victim.Hp,new() {SourceEntity=other},2)==null,
            "scoped subscription skips unrelated actors");
        victim.Hp.onDamaged += (amount,damage)=>damage.Type==EnumDamageType.Heal ? amount : amount/2;
        victim.ReceiveDamage(source,2);
        check(scoped.Single() is { RawDamage:2, Damage:1, HealthLost:1, HealthBefore:20, HealthAfter:19,
            DamageType:EnumDamageType.PiercingAttack, Lethal:false, IsProjectile:false, IsTriggered:false }
            && scoped[0].Victim==victim && scoped[0].Attacker==attacker && scoped[0].SourceEntity==attacker,
            "scoped observer sees a complete hit without any Aura effects");
        watch.Dispose();
        watch.Dispose();
        check(runtime.ObserveCombat(victim.Hp,source,2)==null,"disposing final subscription restores fast path");
        aura.CombatResolved += all.Add;
        aura.EntityKilled += kills.Add;
        using var receive = aura.SubscribeCombat(victim,scoped.Add);
        var probe=EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","combat-credit.json")));
        check(runtime.Apply(attacker,sim.Registry.Compile(probe),"test",1,false),"custom combat reaction registered");
        victim.ReceiveDamage(source,2);
        check(scoped.Count==2 && ReferenceEquals(scoped[^1],all.Single()) &&
            ReactionProbe.Last is {} r && r.Target==victim && ReferenceEquals(r.Hit,all.Single()),
            "scoped, global and custom reaction share one hit context");
        ReactionProbe.Last=null;
        victim.ReceiveDamage(new() { Type=EnumDamageType.Heal },1);
        check(all[^1] is { Damage:0, HealthLost:0, Healing:1 },"healing is separated from outgoing damage");
        var block = runtime.ObserveCombat(victim.Hp,source,4)!;
        block.Blocked=block.Deflected=true;
        runtime.AfterDamage(block,0,victim.Hp.Health);
        check(all[^1] is { Blocked:true, Deflected:true, HealthLost:0 } && ReactionProbe.Last==null,
            "zero-damage contacts notify observers without firing damage rewards");
        int deathCount=0;
        using var death = aura.SubscribeKill(attacker,_=>deathCount++);
        runtime.CombatDeath(victim,source);
        runtime.CombatDeath(other,null);
        check(deathCount==1 && kills.Count==2 && kills[0] is { Lethal:true, HealthBefore:null, HealthAfter:null } &&
            kills[1].DamageSource==null && all.Count==3,"direct deaths have no synthetic damage resolution");
        var reflect=sim.Registry.Compile(EffectSpec.Parse("""
          {code:'test:reflect',duration:{type:'permanent'},trigger:{type:'onDamageReceived'},
           operations:[{type:'aura:modifyHealth',value:-1,target:'attacker'}]}
          """));
        runtime.Apply(victim,reflect,"reflect",1,false);
        victim.ReceiveDamage(source,2);
        check(all.Count==5 && all[^2].IsTriggered && !all[^1].IsTriggered,
            "nested reaction damage marked separately from original hit");
        var arrow = new EntityProjectile();
        other.ReceiveDamage(new() { SourceEntity=arrow, CauseEntity=attacker,
            Type=EnumDamageType.PiercingAttack, Source=EnumDamageSource.Player },1);
        check(all[^1].IsProjectile && all[^1].SourceEntity==arrow && all[^1].Attacker==attacker &&
            all[^1].Weapon==null && all[^1].Victim==other,"projectile context distinguishes immediate source and shooter");
        ReactionProbe.Last=null;
        aura.CombatResolved -= all.Add;
        aura.EntityKilled -= kills.Add;
        var errors = new List<Exception>();
        var signal = new CombatSignal();
        int received=0;
        signal.Global += _=>throw new InvalidOperationException("test");
        signal.Global += _=>received++;
        signal.Publish(all[0],errors.Add);
        check(errors.Count==1 && received==1,"one broken subscriber cannot block other providers");
        sim.Registry.Combat.Forget(victim);
        check(sim.Registry.Combat.Empty,"unloading a participant detaches scoped listeners");
        bool rejected=false;
        try { aura.Validate(EffectSpec.Parse("{code:'test:wrong',duration:{type:'permanent'},operations:[{type:'example:credit'}]}")); }
        catch (AuraValidationException) { rejected=true; }
        check(rejected,"combat-only actions cannot run as persistent entity operations");
    }
}
