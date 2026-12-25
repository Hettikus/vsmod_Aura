using Aura;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

internal static class FallGravityTests
{
    // Invoke the game's real module after Harmony has installed the patch.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static double Tick(PModule module, Entity host, EntityControls controls, double y)
    {
        host.Pos.Motion.Set(.17, y, -.21);
        module.DoApply(1f / 60, host, host.Pos, controls);
        if (host.Pos.Motion.X != .17 || host.Pos.Motion.Z != -.21) throw new Exception("Horizontal motion changed");
        return host.Pos.Motion.Y;
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        using var hooks = new ItemHooks(effects,()=>now);
        var player = new EntityPlayer();
        var controls = new EntityControls();
        var module = new PModuleGravity();
        const double falling = -.32;
        double Fall(double y = falling) => Tick(module,player,controls,y);
        bool Near(double a,double b) => Math.Abs(a-b)<1e-7;
        double delta = Fall()-falling, up = Fall(.1), start = Fall(0);
        check(delta < 0 && start < 0,"vanilla gravity baseline");
        var sample = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","feather-falling.json"));
        bool Apply(Entity target, string json)
        {
            var def=catalog.Compile(EffectSpec.Parse(json));
            return effects.Apply(target,def,def.Code,1,false);
        }
        string Spec(string code,string value) => "{code:'test:"+code+"',duration:{type:'permanent'},operations:[{type:'aura:fallGravity',value:"+value+"}]}";
        check(Apply(player,sample) && Near(Fall(),falling+delta*.5) && Near(Fall(0),start*.5),
            "halve new acceleration without halving accumulated velocity");
        check(Near(Fall(.1),up) && Near(player.Stats.GetBlended("fallDamageFactor"),.5),"preserve upward velocity with separate landing protection");
        foreach (var toggle in new Action<bool>[] { b=>player.OnGround=b, b=>controls.IsClimbing=b,
            b=>controls.IsFlying=b, b=>controls.Gliding=b, b=>player.Swimming=b, b=>player.FeetInLiquid=b })
        {
            toggle(true);
            var unmodified=new EntityPlayer { OnGround=player.OnGround, Swimming=player.Swimming, FeetInLiquid=player.FeetInLiquid };
            check(Near(Fall(),Tick(module,unmodified,controls,falling)),"skip non-falling movement mode");
            toggle(false);
        }
        effects.Schedule.Dispatch(now=60000);
        check(Near(Fall(),falling+delta) && Near(player.Stats.GetBlended("fallDamageFactor"),1) &&
            !player.WatchedAttributes.HasAttribute(FallGravity.Key),"expire gravity and landing protection");
        effects.SetClimbing(false,"");
        effects.SetStepping(false);
        check(Apply(player,Spec("heavy","6")) && Near(Fall(),falling+3*delta),"upper limit and independent movement switches");
        check(Apply(player,Spec("light","0.25")) && Near(Fall(),falling+1.5*delta),"multiply before clamp");
        effects.Remove(player,"test:heavy");
        check(Apply(player,Spec("tiny","0.01")) && Near(Fall(),falling+.05*delta),"lower gravity limit");
        effects.Detach(player);
        check(Near(Fall(),falling+delta),"detach clears gravity");
        var creature = new TestHost();
        creature.WatchedAttributes.SetFloat("strength",.5f);
        check(Apply(creature,Spec("scaled","0.5,scaling:{source:'watchedAttribute',key:'strength'}")) &&
            Near(Tick(module,creature,controls,falling),falling+.75*delta),"creature gravity scales about one");
        creature.WatchedAttributes.SetFloat("strength",1);
        check(Near(Tick(module,creature,controls,falling),falling+.5*delta),"live gravity scaling");
        foreach (string invalid in new[]{"0","-1","1,operation:'add'","1,scaling:{source:'watchedAttribute',key:'aura:fallGravity'}"})
        {
            try { catalog.Compile(EffectSpec.Parse(Spec("bad",invalid))); throw new Exception("Invalid gravity accepted"); }
            catch (ArgumentException) { check(true,"reject invalid gravity"); }
        }
    }
}
