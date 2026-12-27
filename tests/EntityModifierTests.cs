using Aura;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal static class EntityModifierTests
{
    private sealed class HealthProbe : EntityBehaviorHealth
    {
        public HealthProbe(Entity entity) : base(entity) => HurtAnimationCode = null;
        public void PayTick()
        {
            timeSinceLastDoTTickSec = 1;
            ProcessDoTEffects(1);
        }
        protected override void ApplyHailDamage() { }
    }

    private sealed class Patient : Entity
    {
        internal readonly HealthProbe Hp;
        public Patient()
        {
            WatchedAttributes.GetOrAddTreeAttribute("health");
            Hp = new(this) { BaseMaxHealth = 100, MaxHealth = 100, Health = 10 };
        }
        public override T GetBehavior<T>() => (Hp as T)!;
        public override void PlayEntitySound(string type, IPlayer? dualCallByPlayer = null) { }
        public override void OnHurt(DamageSource source, float damage) { }
        public override bool ReceiveDamage(DamageSource source, float amount)
        {
            Hp.OnEntityReceiveDamage(source, ref amount);
            return true;
        }
    }

    private sealed class Survivor : EntityPlayer
    {
        internal HealthProbe Hp = null!;
        internal EntityBehaviorHunger? Hunger;
        public override T GetBehavior<T>() => (Hp as T ?? Hunger as T)!;
    }

    private sealed class Traveler : EntityPlayer
    {
        internal EntityBehaviorTemporalStabilityAffected Meter = null!;
        public override T GetBehavior<T>() => (Meter as T)!;
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        using var hooks = new GameHooks(effects, () => now);
        bool Near(double a, double b) => Math.Abs(a - b) < 0.00001;
        Definition Sample(string name, string? code = null, float? value = null)
        {
            var json = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "specs", name+".json"))).ToJson();
            if (code != null) json["code"]=code;
            if (value != null) json["operations"]![0]!["value"]=value.Value;
            return catalog.Compile(new(json));
        }
        var calendar = SurvivalTests.Stub.Create<IGameCalendar>(name => name switch
        {
            "get_TotalHours"=>10d, "get_SpeedOfTime"=>60f, "get_CalendarSpeedMul"=>.5f, _=>null
        });
        var world = SurvivalTests.Stub.Create<IWorldAccessor>(name => name switch
        {
            "get_ElapsedMilliseconds"=>now, "get_Side"=>EnumAppSide.Server,
            "get_Calendar"=>calendar, _=>null
        });
        var api = SurvivalTests.Stub.Create<ICoreAPI>(name => name=="get_World" ? world : null);
        var target = new Patient { World=world, Api=api };
        var hp = target.Hp;
        var heal = Sample("healing-multiplier");
        check(effects.Apply(target,heal,"curse",1,false),"healing debuff accepted");
        check(effects.Apply(target,Sample("recovery"),"pulse",1,false),"conditional healing pulse accepted");
        hp.Health = 49;
        effects.Schedule.Dispatch(now = 2000);
        check(Near(hp.Health,53) && effects.Count(target,"example:recovery") == 0,
            "pulse multiplied once and crossing threshold suspends");
        effects.Remove(target,"pulse");
        hp.Health = 10;
        var source = new DamageSource { Type=EnumDamageType.Heal, Source=EnumDamageSource.Internal };
        target.ReceiveDamage(source,10);
        check(Near(hp.Health,18),"instant healing multiplied once");
        target.ReceiveDamage(new DamageSource { Type=EnumDamageType.Heal, Source=EnumDamageSource.Internal,
            Duration=TimeSpan.FromSeconds(2), TicksPerDuration=2 },20);
        check(Near(hp.Health,18) && hp.ActiveDoTEffects.Count==1,"queued heal not multiplied at cast");
        now+=1000;
        hp.PayTick();
        check(Near(hp.Health,26),"timed heal paid at 80 percent");
        effects.Remove(target,"curse");
        now+=1000;
        hp.PayTick();
        check(Near(hp.Health,36),"timed heal reads live modifier");
        effects.Apply(target,heal,"curse",1,false);
        effects.Apply(target,Sample("healing-multiplier","example:boost",1.5f),"boost",1,false);
        target.ReceiveDamage(source,10);
        check(Near(hp.Health,48),"positive and negative healing modifiers multiply");
        check(Near(new AuraSystem().GetDamageMultiplier(target,EnumDamageType.Heal),1.2),"damage query shares healing modifiers");
        float injury=.25f;
        hp.OnEntityReceiveDamage(new DamageSource { Type=EnumDamageType.Injury, Source=EnumDamageSource.Internal },ref injury);
        check(Near(hp.Health,47.75),"damage unchanged");
        target.ReceiveDamage(new DamageSource { Type=EnumDamageType.Heal, Source=EnumDamageSource.Revive },50);
        check(Near(hp.Health,50),"revive unaffected");
        effects.Apply(target,Sample("healing-multiplier","example:block",0),"block",1,false);
        target.ReceiveDamage(source,10);
        check(Near(hp.Health,50),"zero multiplier blocks healing");
        hp.OnGameTick(1);
        check(Near(hp.Health,50.01),"passive regeneration bypasses healing modifiers");
        effects.Detach(target);
        effects.Restore(target,false);
        target.ReceiveDamage(source,10);
        check(Near(hp.Health,50.01),"healing contributions restored");
        now+=61000;
        effects.Schedule.Dispatch(now);
        target.ReceiveDamage(source,10);
        check(Near(hp.Health,60.01),"expiry releases healing callbacks");

        var fire = Sample("damage-resistance");
        var immune = Sample("damage-immunity");
        Definition Modifier(string id, float? resistance, params string[] types)
        {
            var json=(resistance == null ? immune : fire).Spec.ToJson();
            json["code"]="example:"+id;
            json["operations"]![0]!["damageTypes"]=new JArray(types);
            if (resistance.HasValue) json["operations"]![0]!["value"]=resistance.Value;
            return catalog.Compile(new(json));
        }
        void Hit(EnumDamageType type, float expected, string label)
        {
            hp.Health=50;
            target.ReceiveDamage(new DamageSource { Type=type, Source=EnumDamageSource.Internal },10);
            check(Near(hp.Health,expected),$"{label} (expected {expected}, got {hp.Health})");
        }
        effects.Apply(target,fire,"fire",1,false);
        effects.Apply(target,immune,"poison",1,false);
        var tagResistance = catalog.Compile(EffectSpec.Parse("""
        {code:'test:tag-resistance',duration:{type:'permanent'},operations:[
          {type:'aura:effectResistance',tags:['buff','debuff'],magnitude:0.5}]}
        """));
        effects.Apply(target,tagResistance,"tag-resistance",1,false);
        Hit(EnumDamageType.Fire,43.75f,"tag resistance weakens numeric fire resistance");
        Hit(EnumDamageType.Poison,50,"tag magnitude leaves immunity intact");
        effects.Apply(target,heal,"tag-curse",1,false);
        Hit(EnumDamageType.Heal,59,"0.8 healing multiplier scales around neutral 1");
        effects.Remove(target,"tag-curse");
        effects.Remove(target,"tag-resistance");
        var mixed=Sample("mixed-damage");
        hp.Health=50;
        check(effects.Apply(target,mixed,"mixed",1,false) && Near(hp.Health,47.5),
            "immunity loses to partial resistance and damage scales once");
        effects.Apply(target,Modifier("fragile",-1,"Fire"),"fragile",1,false);
        effects.Apply(target,Modifier("toxic",-2,"Poison"),"toxic",1,false);
        hp.Health=50;
        check(effects.Apply(target,mixed,"mixed",1,false) && Near(hp.Health,45),
            "stacked resistance and vulnerability compared with immunity");
        effects.Apply(target,Modifier("fireproof",null,"Fire"),"fireproof",1,false);
        check(effects.Apply(target,mixed,"mixed",1,false) && Near(hp.Health,45),
            "all listed types immune block the entire hit");
        effects.Remove(target,"fireproof");
        effects.Remove(target,"fragile");
        effects.Remove(target,"toxic");
        Hit(EnumDamageType.Fire,47.5f,"fire resistance");
        Hit(EnumDamageType.Heat,47.5f,"second damage type");
        Hit(EnumDamageType.Poison,50,"poison immunity");
        Hit(EnumDamageType.Injury,40,"unlisted damage passes through");
        effects.Apply(target,Modifier("weak",-.2f,"Fire","Fire","Heal","Poison"),"weak",1,false);
        Hit(EnumDamageType.Fire,47,"vulnerability multiplies resistance once per operation");
        Hit(EnumDamageType.Poison,50,"immunity wins over vulnerability");
        Hit(EnumDamageType.Heal,62,"negative Heal resistance increases healing");
        effects.Apply(target,heal,"curse",1,false);
        Hit(EnumDamageType.Heal,59.6f,"healing shorthand and Heal vulnerability combine once");
        effects.Apply(target,Modifier("noheal",null,"Heal","Tearing"),"noheal",1,false);
        Hit(EnumDamageType.Heal,50,"Heal immunity blocks treatment");
        target.ReceiveDamage(new DamageSource { Type=EnumDamageType.Heal, Source=EnumDamageSource.Revive },35);
        check(Near(hp.Health,35),"Heal immunity allows revival");
        effects.Detach(target);
        effects.Restore(target,false);
        Hit(EnumDamageType.Fire,47,"damage modifiers restored once");
        Hit(EnumDamageType.Heal,50,"Heal immunity restored");
        effects.Remove(target,"weak");
        effects.Remove(target,"noheal");
        effects.Apply(target,Modifier("noheal",null,"Heal","Tearing"),"noheal",1,true);
        check(effects.Enable(target,"noheal",false),"disable immunity grant");
        Hit(EnumDamageType.Heal,58,"disabling immunity restores healing multiplier");
        effects.Remove(target,"curse");
        effects.Apply(target,Modifier("reduce",.2f,"Heal"),"reduce",1,false);
        Hit(EnumDamageType.Heal,58,"Heal resistance equals healing multiplier");
        check(effects.Enable(target,"noheal",true),"enable immunity grant");
        foreach (var name in new[] {"Lava","Tearing"})
        {
            bool available=Enum.TryParse<EnumDamageType>(name,out var kind);
            Hit(available ? kind : (EnumDamageType)(name=="Lava" ? 16 : 15),
                available ? (name=="Lava" ? 47.5f : 50) : 40, name+" resolves only when present");
        }
        foreach (var id in new[]{"poison","fire","reduce","noheal"}) effects.Remove(target,id);
        Hit(EnumDamageType.Poison,40,"removal releases immunity");
        Hit(EnumDamageType.Fire,40,"removal releases resistance");
        // Flat reductions resolve once after damage delegates, independently of registration order.
        Definition Flat(string id, float amount, params string[] names)
        {
            var json = Sample("damage-reduction","test:"+id,amount).Spec.ToJson();
            json["operations"]![0]!["damageTypes"] = new JArray(names);
            return catalog.Compile(new(json));
        }
        var queries = new AuraSystem();
        var flat = Flat("flat",3,"Poison","Poison","Heal");
        var half = Modifier("half",.5f,"Fire","Heal");
        check(!effects.Apply(new Survivor(),flat,"flat",1,false),"flat reduction requires vanilla health");
        effects.Apply(target,flat,"flat",1,false);
        effects.Apply(target,half,"half",1,false);
        Hit(EnumDamageType.Poison,43,"flat protection counts duplicate names once");
        Hit(EnumDamageType.Heal,52,"flat Heal applies after percentage modifiers registered later");
        Hit(EnumDamageType.BluntAttack,40,"flat reduction respects type filters");
        check(queries.GetFlatDamageReduction(target,EnumDamageType.Poison)==3 &&
            queries.GetDamageMultiplier(target,EnumDamageType.Poison)==1 &&
            !queries.IsImmuneToDamage(target,EnumDamageType.Poison),"flat defense is separate from immunity and multipliers");
        var choices = new[]{EnumDamageType.Fire,EnumDamageType.Poison};
        check(queries.GetLeastResistedDamageTypeForAmount(target,4,choices)==EnumDamageType.Fire &&
            queries.GetLeastResistedDamageTypeForAmount(target,10,choices)==EnumDamageType.Poison &&
            queries.GetLeastResistedDamageTypeForAmount(target,6,choices)==EnumDamageType.Fire &&
            queries.GetLeastResistedDamageType(target,choices)==EnumDamageType.Poison,
            "amount-sensitive damage queries choose highest remaining HP with first-listed ties");
        hp.Health=50;
        check(effects.Apply(target,mixed,"large",1,false) && Near(hp.Health,43),"10 HP mixed hit selects poison and subtracts once");
        var small = catalog.Compile(EffectSpec.Parse("""
            {code:'test:small',operations:[{type:'aura:modifyHealthPercent',percent:-4,damageTypes:['Fire','Poison']}]}
            """));
        hp.Health=50;
        check(effects.Apply(target,small,"small",1,false) && Near(hp.Health,48),"4 percent mixed hit prefers fire at 100 maximum HP");
        effects.Apply(target,Flat("extra",8,"Poison","Heal"),"extra",1,false);
        Hit(EnumDamageType.Poison,50,"positive reductions stack and clamp damage to zero");
        Hit(EnumDamageType.Heal,50,"excess flat Heal reduction does not cause damage");
        target.ReceiveDamage(new DamageSource {Type=EnumDamageType.Heal,Source=EnumDamageSource.Revive},35);
        check(Near(hp.Health,35),"flat Heal reduction ignores revival");
        effects.Remove(target,"extra");
        effects.Apply(target,Flat("weak",-5,"Poison","Heal"),"weak-flat",1,false);
        Hit(EnumDamageType.Poison,38,"negative flat contributions add vulnerability");
        Hit(EnumDamageType.Heal,57,"negative Heal reduction adds to scaled healing");
        effects.Apply(target,immune,"poison",1,false);
        Hit(EnumDamageType.Poison,50,"flat vulnerability cannot undo immunity");
        effects.Remove(target,"poison");
        effects.Remove(target,"weak-flat");
        effects.Apply(target,tagResistance,"tag-resistance",1,false);
        Hit(EnumDamageType.Poison,41.5f,"tag resistance scales positive flat protection");
        var predicted=effects.Preview(target,Flat("negative",-5,"Poison"),"negative",1,false,true);
        check(predicted.Values.Single().Value==-2.5,"preview scales signed HP reduction");
        effects.Remove(target,"tag-resistance");
        effects.Remove(target,"half");
        hp.Health=10;
        target.ReceiveDamage(new DamageSource { Type=EnumDamageType.Heal, Source=EnumDamageSource.Internal,
            Duration=TimeSpan.FromSeconds(2), TicksPerDuration=2 },20);
        now+=1000;
        hp.PayTick();
        check(Near(hp.Health,17),"flat reduction applied once per healing payout");
        effects.Detach(target);
        check(queries.GetFlatDamageReduction(target,EnumDamageType.Heal)==0,"detach releases flat defense cache");
        effects.Restore(target,false);
        Hit(EnumDamageType.Poison,43,"restore rebuilds flat defense once");
        effects.Remove(target,"flat");
        check(queries.GetFlatDamageReduction(target,EnumDamageType.Heal)==0,"removing final flat defense restores baseline");
        now+=1000;
        hp.PayTick();
        check(Near(hp.Health,53),"next healing pulse reads current flat defense");
        effects.Apply(target,Sample("damage-reduction"),"shell",1,false);
        Hit(EnumDamageType.BluntAttack,42,"sample reduces physical damage by two");
        effects.Schedule.Dispatch(now+=61000);
        Hit(EnumDamageType.BluntAttack,40,"timed flat reduction expires cleanly");
        var glow=Sample("emit-light");
        check(effects.Apply(target,glow,"glow",1,false) &&
            target.LightHsv.SequenceEqual(new byte[] {7,7,10}),"emitted light getter");
        byte[] torch=[12,4,16];
        target.LightHsv=torch;
        check(target.LightHsv.SequenceEqual(ColorUtil.MergeLightHSV(torch,[7,7,10])) && torch[2]==16,"vanilla light preserved");
        effects.Detach(target);
        check(target.LightHsv==torch,"detach clears derived light");
        effects.Restore(target,false);
        check(target.LightHsv[2]==16 && target.LightHsv[0]!=12,"restore rebuilds light");
        now+=91000;
        effects.Schedule.Dispatch(now);
        check(target.LightHsv==torch,"expiry removes light");

        var regen = Sample("natural-regeneration");
        check(!effects.Apply(new SurvivalTests.Subject(),regen,"bad",1,false),"regeneration requires health");
        var animal = new Patient { World=world, Api=api };
        animal.WatchedAttributes.SetFloat("regenSpeed",2);
        check(effects.Apply(animal,regen,"regen",1,false),"natural regeneration applied");
        animal.Hp.OnGameTick(1);
        check(Near(animal.Hp.Health,10.03),"creature regenSpeed retained");
        effects.Apply(animal,Sample("natural-regeneration","example:slow",.5f),"slow",1,false);
        animal.Hp.OnGameTick(1);
        check(Near(animal.Hp.Health,10.045),"natural regeneration multipliers compound");
        effects.Apply(animal,Sample("natural-regeneration","example:stop",0),"stop",1,false);
        animal.Hp.OnGameTick(1);
        check(Near(animal.Hp.Health,10.045),"zero stops natural regeneration");
        animal.ReceiveDamage(new DamageSource { Type=EnumDamageType.Heal, Source=EnumDamageSource.Internal },1);
        check(Near(animal.Hp.Health,11.045),"zero regeneration permits treatment");
        effects.Remove(animal,"stop");
        effects.Remove(animal,"slow");
        effects.Detach(animal);
        check(effects.Modifiers.Regeneration(animal)==1,"detach clears regeneration");
        effects.Restore(animal,false);
        animal.Hp.OnGameTick(1);
        check(Near(animal.Hp.Health,11.075),"restore recalculates regeneration");

        var survivor = new Survivor();
        var config = new Vintagestory.API.Datastructures.TreeAttribute();
        config.SetString("playerHealthRegenSpeed","2");
        IPlayer? player = null;
        try
        {
            var data = SurvivalTests.Stub.Create<IWorldPlayerData>(m => m=="get_CurrentGameMode" ? EnumGameMode.Survival : null);
            player = SurvivalTests.Stub.Create<Vintagestory.API.Server.IServerPlayer>(m => m switch
            {
                "get_Entity"=>survivor, "get_WorldData"=>data, _=>null
            });
        }
        catch (TypeLoadException ex) when (ex.Message.Contains("IsInInteractionRangeOf")) { }
        survivor.World = SurvivalTests.Stub.Create<IWorldAccessor>(m => m switch
        {
            "get_ElapsedMilliseconds"=>now, "get_Side"=>EnumAppSide.Server,
            "get_Calendar"=>calendar, "get_Config"=>config, "PlayerByUid"=>player, _=>null
        });
        survivor.Api = SurvivalTests.Stub.Create<ICoreAPI>(m=>m=="get_World" ? survivor.World : null);
        survivor.WatchedAttributes.GetOrAddTreeAttribute("health");
        var health = survivor.Hp = new(survivor) { BaseMaxHealth=100, MaxHealth=100, Health=20 };
        check(effects.Apply(survivor,regen,"regen",1,false),"player regeneration applied");
        health.OnGameTick(1);
        check(Near(health.Health,20.03) && config.GetString("playerHealthRegenSpeed")=="2",
            "world regeneration speed compounded without changing config");
        // 1.22's internal IPlayer member prevents a DispatchProxy for the survival mode check.
        if (player != null)
        {
            var hunger = survivor.Hunger = new(survivor);
            AccessTools.FieldRefAccess<EntityBehaviorHunger,Vintagestory.API.Datastructures.ITreeAttribute>("hungerTree")(hunger)
                = survivor.WatchedAttributes.GetOrAddTreeAttribute("hunger");
            hunger.MaxSaturation = 1000;
            hunger.Saturation = 1000;
            health.OnGameTick(1);
            check(Near(health.Health,20.06) && Math.Abs(hunger.Saturation-997.75)<.001,
                "vanilla hunger cost rises with regeneration");
            survivor.Stats.Set("hungerrate","test",.25f);
            hunger.Saturation = 375;
            health.OnGameTick(1);
            check(Near(health.Health,20.075) && Math.Abs(hunger.Saturation-(375-1.125*1.25))<.001,
                "low satiety slows healing and hunger rate scales its cost");
            effects.Apply(survivor,Sample("natural-regeneration","example:stop",0),"stop",1,false);
            float before = hunger.Saturation;
            health.OnGameTick(1);
            check(Near(health.Health,20.075) && hunger.Saturation==before,"no regeneration cost at zero");
        }
        now+=60001;
        effects.Schedule.Dispatch(now);
        animal.Hp.OnGameTick(1);
        check(Near(animal.Hp.Health,11.095) && effects.Modifiers.Regeneration(survivor)==1,
            "regeneration expiry restores native rate");

        var traveler = new Traveler { World=world, Api=api };
        check(effects.Apply(traveler,glow,"lantern",1,false) &&
            traveler.LightHsv.SequenceEqual(new byte[] {7,7,10}),"player light uses merged vanilla getter");
        var dim = glow.Spec.ToJson();
        dim["code"]="example:ember";
        dim["operations"]![0]!["lightHSV"]=new JArray(2,5,6);
        effects.Apply(traveler,catalog.Compile(new(dim)),"ember",1,false);
        check(traveler.LightHsv.SequenceEqual(ColorUtil.MergeLightHSV([7,7,10],[2,5,6])),
            "two Aura lights merge without adding brightness");
        effects.Remove(traveler,"lantern");
        check(traveler.LightHsv.SequenceEqual(new byte[] {2,5,6}),"one light remains");
        effects.Remove(traveler,"ember");
        check(traveler.LightHsv==null,"last light clears on player");
        var white = Sample("default-light");
        check(effects.Apply(traveler,white,"white",1,false) &&
            traveler.LightHsv.SequenceEqual(new byte[] {0,0,10}),"omitted lightHSV emits default white");
        effects.Remove(traveler,"white");
        var dark = white.Spec.ToJson();
        dark["operations"]![0]!["lightHSV"]=new JArray(0,0,0);
        check(effects.Apply(traveler,catalog.Compile(new(dark)),"dark",1,false) &&
            traveler.LightHsv==null,"explicit zero brightness stays dark");
        effects.Remove(traveler,"dark");
        var stacking = Sample("stacking-light");
        foreach (var piece in new[] { "head", "body", "legs" })
            effects.Apply(traveler,stacking,piece,1,true);
        check(traveler.LightHsv.SequenceEqual(new byte[] {7,7,21}),"three identical additive lights");
        effects.Remove(traveler,"body");
        check(traveler.LightHsv.SequenceEqual(new byte[] {7,7,14}),"additive light removed");
        var boost = catalog.Compile(EffectSpec.Parse("""
          {code:'test:boost',duration:{type:'permanent'},operations:[{type:'aura:emitLight',operation:'add',value:20}]}
          """));
        effects.Apply(traveler,boost,"boost",1,true);
        check(traveler.LightHsv.SequenceEqual(new byte[] {7,7,31}),"brightness-only boost caps at 31 and preserves color");
        effects.Remove(traveler,"head");
        check(traveler.LightHsv.SequenceEqual(new byte[] {7,7,27}),"removal recalculates uncapped brightness");
        effects.Remove(traveler,"legs");
        check(traveler.LightHsv==null,"brightness boost alone stays dark");
        effects.Remove(traveler,"boost");
        var combined = catalog.Compile(EffectSpec.Parse("""
          {code:'test:mix',duration:{type:'permanent'},operations:[
            {type:'aura:emitLight',operation:'set',lightHSV:[0,0,9]},
            {type:'aura:emitLight',lightHSV:[0,0,6]},
            {type:'aura:emitLight',operation:'add'}]}
          """));
        effects.Apply(traveler,combined,"combined",1,true);
        check(traveler.LightHsv.SequenceEqual(new byte[] {0,0,19}),"brightest set plus default additive white");
        effects.Remove(traveler,"combined");
        byte[] Mix(params int[][] colors)
        {
            var mix = new LightMix();
            foreach(var color in colors)
            {
                var op = new EmitLight();
                op.Configure(new JObject { ["type"]="aura:emitLight", ["operation"]="add", ["lightHSV"]=new JArray(color) },false);
                mix.Include(op,1);
            }
            return mix.Resolve()!;
        }
        var wrap=Mix([0,7,8],[63,7,8]);
        check((wrap[0]==0 || wrap[0]==63) && wrap[1]==7 && wrap[2]==16,"red hue wraps around");
        var rgb=Mix([0,7,18],[21,7,6],[42,7,3]);
        check(rgb.SequenceEqual(Mix([42,7,3],[21,7,6],[0,7,18])) &&
            rgb[0]<10 && rgb[2]==27,"mixed colors weight brightness independently of order");
        var meter = traveler.Meter = new(traveler);
        AccessTools.FieldRefAccess<EntityBehaviorTemporalStabilityAffected,SystemTemporalStability>("tempStabilitySystem")(meter) = new();
        var drain = Sample("temporal-stability-drain");
        check(!effects.Apply(target,drain,"invalid",1,true),"temporal drain requires a player meter");
        check(effects.Apply(traveler,drain,"steady",1,true),"drain protection applied");
        void Tick(double velocity,double expected,string label)
        {
            meter.OwnStability=.5;
            meter.TempStabChangeVelocity=velocity;
            meter.OnGameTick(.1f);
            check(Near(meter.OwnStability,expected),label);
        }
        Tick(-8,.492,"environmental drain reduced");
        check(Near(meter.TempStabChangeVelocity,.8),"next velocity uses original input");
        Tick(8,.54,"recovery unchanged");
        double unmodifiedNextVelocity = meter.TempStabChangeVelocity;
        const string recoveryName = "temporal-stability-recovery";
        var recovery = Sample(recoveryName);
        check(!effects.Apply(target,recovery,"wrong-host",1,true) &&
            !effects.Apply(new Traveler {World=world,Api=api},recovery,"no-meter",1,true),
            "stability recovery requires a player with a meter");
        check(effects.Apply(traveler,recovery,"recover",1,true),"environmental recovery applied");
        Tick(8,.56,"positive changes accelerated with drain protection present");
        check(Near(meter.TempStabChangeVelocity,unmodifiedNextVelocity),"recovery restores original velocity before integration");
        meter.OwnStability+=.1;
        check(Near(meter.OwnStability,.66),"direct gains bypass environmental recovery");
        Tick(-8,.492,"recovery does not modify drain");
        Tick(0,.5,"no recovery from zero velocity");
        effects.Apply(traveler,Sample(recoveryName,"example:slower",.5f),"slower",1,true);
        Tick(8,.53,"recovery modifiers multiply");
        effects.Enable(traveler,"slower",false);
        Tick(8,.56,"disabled recovery excluded");
        effects.Remove(traveler,"slower");
        effects.Apply(traveler,tagResistance,"tag-resistance",1,false);
        Tick(8,.55,"resistance attenuates recovery around one");
        effects.Remove(traveler,"recover");
        var scaled = recovery.Spec.ToJson();
        scaled["operations"]![0]!["scaling"]=JObject.Parse("{source:'watchedAttribute',key:'focus'}");
        traveler.WatchedAttributes.SetDouble("focus",.5);
        var scaledRecovery = catalog.Compile(new(scaled));
        check(Near(effects.Preview(traveler,scaledRecovery,"scaled",1,true,true).Values.Single().Value,1.125),
            "preview combines scaling and resistance");
        effects.Apply(traveler,scaledRecovery,"scaled",1,true);
        Tick(8,.545,"live recovery matches preview");
        effects.SetActionSpeed(false);
        traveler.WatchedAttributes.SetDouble("focus",1);
        Tick(8,.55,"watched recovery refresh independent of action speed");
        effects.SetActionSpeed(true);
        effects.Remove(traveler,"tag-resistance");
        Tick(8,.56,"removing resistance restores full recovery");
        effects.Remove(traveler,"scaled");
        check(!traveler.WatchedAttributes.HasAttribute("aura:temporalRecovery"),"recovery key cleaned");
        Tick(8,.54,"removing recovery restores vanilla");
        scaled["operations"]![0]!["scaling"]=JObject.Parse("{source:'stackAttribute',key:'power'}");
        var potion = new ItemStack(new Item { Code=new("test:potion") });
        potion.Attributes.SetDouble("power",.5);
        var snapshot = effects.Sample(catalog.Compile(new(scaled)),potion)!;
        potion.Attributes.SetDouble("power",1);
        check(!snapshot.NeedsStack && effects.Apply(traveler,snapshot,"potion",1,true),"item recovery sampled");
        Tick(8,.55,"stack snapshot interpolates from one");
        effects.Remove(traveler,"potion");
        effects.Apply(traveler,Sample("temporal-stability-drain","example:second",.5f),"armor",1,true);
        Tick(-8,.496,"drain reductions multiply");
        meter.OwnStability-=.1;
        check(Near(meter.OwnStability,.396),"direct stability change unaffected");
        effects.Enable(traveler,"steady",false);
        Tick(-8,.495,"disabled drain bonus excluded");
        effects.Remove(traveler,"armor");
        Tick(-8,.49,"vanilla drain restored");

        var curse = Sample("temporal-stability-drain","example:curse",1.5f);
        check(effects.Apply(traveler,curse,"unstable",1,true),"increased drain accepted");
        Tick(-8,.485,"drain accelerates by 50 percent");
        Tick(8,.54,"increased drain leaves positive velocity alone");
        Tick(0,.5,"increased drain requires existing environmental loss");
        effects.Enable(traveler,"steady",true);
        Tick(-8,.488,"1.5 times drain stacks with 0.8 times protection");
        effects.Remove(traveler,"steady");
        effects.Remove(traveler,"unstable");
        check(!traveler.WatchedAttributes.HasAttribute("aura:temporalDrain"),"last drain source removed");

        var exposure = Sample("temporal-stability-drain-scaled");
        traveler.WatchedAttributes.SetDouble("exampleExposure",.5);
        effects.Apply(traveler,tagResistance,"tag-resistance",1,false);
        check(Near(effects.Preview(traveler,exposure,"exposure",1,true,true).Values.Single().Value,1.25),
            "drain preview scales excess loss around one before resistance");
        check(effects.Apply(traveler,exposure,"exposure",1,true),"scaled drain applied");
        Tick(-8,.4875,"scaled drain matches preview");
        traveler.WatchedAttributes.SetDouble("exampleExposure",1);
        Tick(-8,.485,"watched drain updates at full exposure");
        effects.Remove(traveler,"tag-resistance");
        Tick(-8,.48,"removing resistance restores double drain");
        traveler.WatchedAttributes.SetDouble("exampleExposure",0);
        Tick(-8,.49,"zero exposure restores normal drain");
        check(!traveler.WatchedAttributes.HasAttribute("aura:temporalDrain"),"neutral drain leaves no override");
        effects.Remove(traveler,"exposure");
        foreach (var (spec,key,value) in new (Definition,string,JToken)[] {
            (immune,"value",1),(fire,"value",1.01),(fire,"damageTypes",new JArray()),
            (fire,"damageTypes",new JArray("fire")),(immune,"damageTypes",new JArray("1")),
            (immune,"damageTypes",new JArray(1)),(fire,"damageTypes",new JArray("Fire, Heat")),
            (drain,"scaling",JObject.Parse("{source:'watchedAttribute',key:'aura:temporalDrain'}")),
            (drain,"scaling",JObject.Parse("{source:'watchedAttribute',key:'temporalStability',relativeTo:'aura:temporalRecovery'}")),
            (white,"operation","multiply"),(white,"value",5),(stacking,"value",5),
            (boost,"value",-1),(boost,"value",32),(boost,"value",1.5),
            (white,"lightHSV",JValue.CreateNull()),(white,"lightHsv",new JArray(0,0,10)),
            (glow,"lightHSV",new JArray(64,7,10)),(glow,"lightHSV",new JArray(2,8,1)),
            (glow,"lightHSV",new JArray(1,2,32)),(glow,"lightHSV",new JArray(1,2)),
            (glow,"lightHSV",new JArray(1.5,2,3)),(heal,"value",-.2),(regen,"value",-.2),(drain,"value",-.2),(drain,"scaling",new JObject()) })
        {
            var data=spec.Spec.ToJson();
            data["operations"]![0]![key]=value;
            try { catalog.Compile(new(data)); throw new Exception("Invalid modifier accepted"); }
            catch (ArgumentException) { check(true,"invalid modifier rejected"); }
        }
        effects.Apply(traveler,Sample("temporal-stability-drain","example:immune",0),"immune",1,true);
        Tick(-8,.5,"zero drain leaves stability unchanged");
        effects.Apply(traveler,Sample(recoveryName,"example:blocked",0),"blocked",1,true);
        Tick(8,.5,"zero recovery blocks positive changes");
        effects.Uninstall([traveler,target]);
        Tick(8,.54,"uninstall resets recovery");
        Tick(-8,.49,"uninstall resets drain");
        effects.Clear();
    }
}
