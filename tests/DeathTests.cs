using Aura;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;

internal static class DeathTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var changes = new List<EffectChange>();
        int arms = 0;
        catalog.Register<Probe>("test:count");
        long now = 100;
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360),
            e => throw e, changes.Add, () => arms++);
        var player = new EntityPlayer();
        var other = new EntityPlayer();
        EffectSpec Sample(string name) => EffectSpec.Parse(File.ReadAllText(
            Path.Combine(AppContext.BaseDirectory, "specs", name+".json")));
        EffectStorage View(ITreeAttribute owner, string kind) =>
            new(effects, owner, new(kind, "example:host"), () => {}, _ => {}, null);
        var stored = View(player.Attributes, "entity");
        var boots = View(new TreeAttribute(), "item");
        var bottle = View(new TreeAttribute(), "item");
        effects.DispelOnDeath(player);
        check(arms==0 && changes.Count==0,"death without effects does no scheduled work");

        var grant = catalog.Compile(Sample("night-vision-prosequor"));
        effects.Apply(player, grant, "unconfirmed", 1, true);
        effects.Detach(player);
        effects.Restore(player,true);
        boots.Add("buff",Sample("boots"));
        bottle.Add("brew",Sample("brew"));
        stored.Add("aura",Sample("night-vision-prosequor"));
        check(boots.Link("buff",player,"feet") && bottle.Apply("brew",player,"drink") &&
            stored.Link("aura",other,"from-player"),"equipment, potion and player-hosted link");
        effects.Apply(player,grant,"inactive",1,true);
        effects.Enable(player,"inactive",false);
        effects.Apply(player,grant,"first",1,true);
        effects.Apply(player,grant,"second",1,true);
        check(effects.List(player,true).Any(s=>s.IsSuppressed),"suppressed player grant before death");
        effects.Apply(player,catalog.Compile(Sample("emit-light")),"lamp",1,false);
        effects.Apply(other,catalog.Compile(Sample("night-vision")),"other",1,false);
        check(effects.Schedule.First==60100,"potion armed before death");
        arms=0;
        changes.Clear();
        effects.DispelOnDeath(player);
        check(arms==1 && effects.Schedule.First==90100,"one batch cancels only dead player's timers");
        check(effects.List(player,true).Single().Source=="feet" && boots.Get("buff")!=null &&
            bottle.Get("brew")!=null,"keep external hosts, dispel applied snapshot");
        check(effects.ClientSnapshot(player).PerceptionBonus==null &&
            !player.WatchedAttributes.HasAttribute("aura:lightHSV"),"clear light and vision including suppressed sources");
        check(stored.List().Length==0 && effects.List(other,true).Single().Source=="other",
            "remove outgoing links without clearing other players");
        check(changes.Count==6 && changes.All(c=>c.Reason=="death"),"death reasons include disabled and suppressed grants");
        check(player.Attributes.GetTreeAttribute("aura")!.GetTreeAttribute("instances")!.Count()==1,
            "dormant player record removed");
        effects.DispelOnDeath(player);
        check(arms==1 && changes.Count==6,"duplicate death is harmless");
        effects.Detach(player);
        effects.Restore(player,true);
        check(effects.List(player,true).Length==0 && boots.Link("buff",player,"feet") &&
            effects.List(player,true).Single().Source=="feet","reconnect cannot restore dispelled instances");
        check(effects.Apply(player,grant,"inactive",1,true) && effects.ClientSnapshot(player).PerceptionBonus==2,
            "provider can issue a fresh talent grant after respawn");
        effects.Clear();

        var protectedSpec = Sample("persistent-talent");
        var talent = catalog.Compile(protectedSpec);
        var kept = new EntityPlayer();
        var own = View(kept.Attributes,"entity");
        var pulse = catalog.Compile(EffectSpec.Parse("""
            {code:'test:protected',persistThroughDeath:true,
             trigger:{type:'interval',value:3,unit:'seconds'},
             duration:{type:'time',value:30,unit:'seconds'},operations:[{type:'test:count'}]}
            """));
        var dropped = Sample("brew").ToJson();
        dropped["persistThroughDeath"] = false;
        effects.Apply(kept,catalog.Compile(new(dropped)),"ordinary",1,false);
        effects.Apply(kept,pulse,"periodic",2,false);
        effects.Apply(kept,talent,"grant",3,true);
        effects.Apply(kept,talent,"disabled",1,true);
        effects.Enable(kept,"disabled",false);
        own.Add("permanent",protectedSpec,charges:3,lifetime:20000);
        own.Add("lost",Sample("boots"));
        check(own.Link("permanent",other,"link"),"player-owned persistent link");
        var before = effects.List(kept,true).Single(s=>s.Source=="grant");
        int pulses = Probe.Count;
        now+=1000;
        kept.Alive=false;
        effects.DispelOnDeath(kept);
        var keptStatuses = effects.List(kept,true);
        check(keptStatuses.Length==3 && keptStatuses.Single(s=>s.Source=="grant").Id==before.Id &&
            keptStatuses.Single(s=>s.Source=="grant").Tier==3 && !keptStatuses.Single(s=>s.Source=="disabled").Enabled,
            "persistent grant retains identity, tier and disabled state");
        check(keptStatuses.Single(s=>s.Source=="periodic") is { IsPaused:true, RemainingMs:29000 } &&
            effects.Schedule.First==null, "death suspends persistent timers");
        now+=50000;
        effects.DispelOnDeath(kept);
        effects.Schedule.Dispatch(now);
        check(Probe.Count==pulses && effects.ClientSnapshot(kept).Items.Single(s=>s.Code=="test:protected")
            is { Paused:true, RemainingMs:29000 }, "dead HUD and pulse phase frozen across duplicate death");
        check(own.List().Single() is { Id:"permanent", Charges:3 } &&
            effects.List(other,false).Single() is { IsPaused:true, RemainingMs:19000 },"stored flag protects linked timer and charges");
        kept.Alive=true;
        effects.ResumeAfterDeath(kept);
        effects.ResumeAfterDeath(kept);
        check(effects.Schedule.First==now+2000 && own.Get("permanent")!.ExpiresAtMs==now+19000,
            "resume once from remaining time");
        effects.Schedule.Dispatch(now+=2000);
        check(Probe.Count==pulses+1,"next pulse after respawn");
        kept.Alive=false;
        effects.DispelOnDeath(kept);
        now+=5000;
        kept.Attributes.GetTreeAttribute("aura")!.SetLong("checkpoint",now);
        effects.Detach(kept);
        now+=70000;
        effects.Restore(kept,true);
        check(effects.List(kept,true).Single() is { IsPaused:true, RemainingMs:27000 },
            "offline and death time overlap once");
        now+=10000;
        kept.Alive=true;
        effects.ResumeAfterDeath(kept);
        check(effects.Schedule.First==now+3000 && effects.List(kept,true).Single().RemainingMs==27000,
            "reconnected player resumes timer on respawn");
        check(effects.Apply(kept,talent,"disabled",1,true) && !effects.List(kept,true).Single(s=>s.Source=="disabled").Enabled,
            "dormant persistent grant keeps disabled state");
        effects.Schedule.Dispatch(now+=27000);
        check(!effects.List(kept,true).Any(s=>s.Source=="periodic") && own.Get("permanent")==null &&
            effects.List(other,true).Length==0, "preserved timers expire normally");
        dropped["persistThroughDeath"]="true";
        try { catalog.Compile(new(dropped)); throw new Exception("accepted non-boolean flag"); }
        catch (ArgumentException) { check(true,"death persistence requires boolean"); }
        effects.Clear();

    }
}
