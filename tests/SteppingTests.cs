using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

internal static class SteppingTests
{
    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var host = new EntityPlayer();
        var physics = new EntityBehaviorPlayerPhysics(host);
        var controls = new EntityControls { Forward = true, Sneak = true };
        var spec = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","high-step.json")));
        bool Apply(JObject json)
        {
            var def = catalog.Compile(new(json));
            return effects.Apply(host,def,def.Code,1,false);
        }
        void Verify(float original, float expected, double speed)
        {
            physics.StepHeight = original;
            Stepping.Begin(physics,controls,out var scope);
            check(Math.Abs(physics.StepHeight-expected)<1e-5 && Stepping.Adjust(1,physics)==speed,"height and speed in step");
            Stepping.End(physics,scope);
            check(physics.StepHeight==original && Stepping.Adjust(1,physics)==1,"restore external values");
        }
        check(new ServerSettings().EnableSteppingEffects && Apply(spec),"stepping defaults on");
        Verify(.6f,1.1f,1.5);
        Verify(1.2f,1.7f,1.5);
        controls.IsClimbing=true;
        Verify(.6f,.6f,1);
        controls.IsClimbing=false;
        var other=(JObject)spec.DeepClone();
        other["code"]="example:other";
        other["operations"]![0]!["operation"]="multiply";
        other["operations"]![0]!["value"]=2;
        check(Apply(other),"stack height and speed");
        Verify(.6f,2.2f,2);
        Verify(2,3.1251f,2);
        effects.SetStepping(false);
        Verify(.6f,.6f,1);
        check(!host.WatchedAttributes.HasAttribute(Stepping.Key) && effects.List(host,false).Length==0,"server setting clears modifiers");
        effects.SetStepping(true);
        Verify(.6f,2.2f,2);
        effects.Remove(host,"example:other");
        Verify(.6f,1.1f,1.5);
        foreach (var invalid in new[]{"{operation:'add'}","{value:0}","{value:-2}","{scaling:{source:'watchedAttribute',key:'aura:stepping.speed'}}"})
        {
            var copy=(JObject)spec.DeepClone();
            foreach(var p in JObject.Parse(invalid).Properties()) copy["operations"]![1]![p.Name]=p.Value;
            try { catalog.Compile(new(copy)); throw new Exception("Accepted "+invalid); }
            catch(ArgumentException) { check(true,"reject invalid stepping speed"); }
        }
        var creature = new EntityBehaviorControlledPhysics(host) { stepUpSpeed = .1f };
        Stepping.Begin(creature,controls,out var frame);
        check(Math.Abs(creature.stepUpSpeed-.15f)<1e-6,"creature speed");
        Stepping.End(creature,frame);
        check(creature.stepUpSpeed==.1f,"restore creature speed");
        effects.Remove(host,"example:high-step");
        var scaled = (JObject)spec.DeepClone();
        foreach (var op in scaled["operations"]!)
            op["scaling"]=JObject.Parse("{source:'watchedAttribute',key:'testStrength'}");
        host.WatchedAttributes.SetFloat("testStrength",.5f);
        check(Apply(scaled),"live step scaling");
        Verify(.6f,.85f,1.25);
        host.WatchedAttributes.SetFloat("testStrength",1);
        Verify(.6f,1.1f,1.5);
        var ward=JObject.Parse("""
        {code:'test:ward',duration:{type:'permanent'},operations:[{type:'aura:effectResistance',tags:['stepping'],magnitude:0.5}]}
        """);
        check(Apply(ward),"stepping resistance");
        Verify(.6f,.85f,1.25);
        effects.Remove(host,"test:ward");
        effects.Remove(host,"example:high-step");
        spec["operations"]![0]!["value"]=-2;
        spec["operations"]![1]!["value"]=.1;
        check(Apply(spec),"step penalties");
        Verify(.6f,0,.5);
        effects.Detach(host);
        check(!host.WatchedAttributes.HasAttribute(Stepping.Key),"clear on detach");
    }
}
