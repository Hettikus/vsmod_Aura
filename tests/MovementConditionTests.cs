using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

internal static class MovementConditionTests
{
    private sealed class Rider : EntityPlayer
    {
        internal void Mount() => MountedOn = GameProxy.Make<IMountableSeat>((_,_) => null);
    }

    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var runtime = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        var host = new Rider();
        var controls = host.ServerControls;
        void Tick(int ms) => runtime.Schedule.Dispatch(now += ms);
        float Speed() => host.Stats.GetBlended("walkspeed");
        Definition Gate(string name, string conditions)
        {
            var data = JObject.Parse("""
                {duration:{type:'permanent'},operations:[{type:'aura:modifyStat',stat:'walkspeed',value:1}]}
                """);
            data["code"] = "test:" + name;
            data["conditions"] = JArray.Parse(conditions);
            return catalog.Compile(new(data));
        }
        bool Is(string key) => Gate("probe", "[{source:'movement',key:'" + key + "',value:true}]")
            .Conditions[0].Test(host,null,new EnvironmentSample());

        host.OnGround = true;
        controls.Forward = true;
        controls.Sprint = true;
        check(Is("onGround") && Is("sprinting") && !Is("moving"), "sprint intent against an obstacle");
        host.Pos.Motion.X = .02;
        controls.Sprint = false;
        check(Is("walking") && Is("moving"), "actual horizontal walking");
        controls.Sneak = true;
        check(Is("sneaking") && !Is("walking"), "crouch takes precedence over walking");
        controls.FloorSitting = true;
        check(Is("sitting") && !Is("sneaking"), "floor sitting excludes crouch");
        controls.FloorSitting = false;
        host.OnGround = false;
        host.Pos.Motion.Set(0,-.1,0);
        check(Is("falling") && Is("moving"), "falling includes vertical motion");
        host.FeetInLiquid = true;
        check(!Is("falling"), "feet in liquid stop falling");
        host.FeetInLiquid = false;
        host.Swimming = true;
        check(Is("swimming") && !Is("sneaking") && !Is("falling"), "diving with sneak is swimming");
        host.Swimming = false;
        controls.IsClimbing = true;
        check(Is("climbing") && !Is("sneaking") && !Is("falling"), "ladder descent is climbing");
        controls.IsClimbing = false;
        controls.IsFlying = true;
        check(Is("flying") && !Is("falling"), "flying descent excludes falling");
        controls.Gliding = true;
        check(!Is("flying") && Is("gliding") && !Is("falling"), "glide has its own mode");
        controls.IsFlying = controls.Gliding = controls.Forward = controls.Sneak = false;
        host.OnGround = true;
        host.Pos.Motion.Set(0,0,0);

        var still = Gate("still", """
            [{all:[{source:'movement',key:'sneaking',value:true},
                   {source:'movement',key:'moving',value:true,negate:true}]}]
            """);
        check(runtime.Preview(host,still,"still",1,true,true).Suppressed && runtime.Schedule.First == null,
            "movement preview samples without subscribing");
        var result = runtime.Apply(host,still,"still",1,true);
        check(result.Success && result.Suppressed && runtime.Schedule.First == 100, "initially suppressed crouch grant");
        controls.Sneak = true;
        Tick(99);
        check(Speed() == 1, "stationary crouch waits for its sample");
        Tick(1);
        check(Speed() == 2, "crouching in the same block opens the gate");
        host.Pos.Motion.X = .02;
        Tick(100);
        check(Speed() == 1, "moving closes a stationary crouch gate");
        host.Pos.Motion.X = 0;
        Tick(300);
        check(Speed() == 2 && runtime.List(host,false).Single().Id == result.InstanceId && runtime.Schedule.First == now + 100,
            "movement skips missed samples and reuses the same instance");
        controls.Sneak = false;
        var standing = Gate("standing","[{source:'movement',key:'sneaking',value:false}]");
        check(runtime.Apply(host,standing,"stand",1,true) && Speed() == 3 && runtime.Schedule.Count == 1,
            "a second grant samples current controls and shares the recipient deadline");
        controls.Sneak = true;
        Tick(100);
        check(Speed() == 2, "correct a mid-window grant when controls reverted before sampling");
        runtime.Remove(host,"stand");
        check(runtime.Enable(host,"still",false) && runtime.Schedule.First == null, "disabled grants release movement tracking");
        check(runtime.Enable(host,"still",true) && Speed() == 2, "re-enabling samples current stance");
        runtime.Remove(host,"still");

        var mixed = Gate("mixed","""
            [{any:[{source:'movement',key:'sneaking',value:false},{source:'watchedAttribute',key:'override',equals:true}]}]
            """);
        check(runtime.Apply(host,mixed,"mixed",1,true) && Speed() == 1, "negative movement condition");
        runtime.SetPolling(false);
        controls.Sneak = false;
        check(runtime.Schedule.First == null && Speed() == 1, "polling off fails closed for negative movement");
        host.WatchedAttributes.SetBool("override",true);
        check(Speed() == 2, "non-polled alternative stays live");
        host.WatchedAttributes.SetBool("override",false);
        var instant = catalog.Compile(new(JObject.Parse("""
            {code:'test:instant',conditions:[{source:'movement',key:'sneaking',value:false}],
             operations:[{type:'aura:modifyWatchedAttribute',key:'test:counter',operation:'add',value:1}]}
            """)));
        host.WatchedAttributes.SetInt("test:counter",0);
        check(runtime.Apply(host,instant,"instant",1,false) && runtime.Schedule.First == null, "instant reads movement with polling off");
        controls.Sneak = true;
        check(runtime.Apply(host,instant,"instant",1,false).Failure == ApplicationFailure.ConditionsFailed,
            "instant rejects false stance");
        controls.Sneak = false;
        runtime.SetPolling(true);
        check(Speed() == 2 && runtime.Schedule.First == now+100, "server switch resumes with fresh controls");
        runtime.Detach(host);
        check(runtime.Positions.Count == 0 && runtime.Schedule.Count == 0, "detach releases movement tracking");

        var animal = new EntityAgent();
        int reads = 0;
        var blocks = SurvivalTests.Stub.Create<IBlockAccessor>(method =>
        {
            if (method != "GetLightLevel") return null;
            reads++;
            return 7;
        });
        animal.World = SurvivalTests.Stub.Create<IWorldAccessor>(m => m == "get_BlockAccessor" ? blocks : null);
        var both = Gate("both","[{source:'light',min:5},{source:'movement',key:'sneaking',value:true}]");
        check(runtime.Apply(animal,both,"both",1,true) && reads == 1, "creature mixing slow and fast inputs");
        animal.ServerControls.Sneak = true;
        Tick(100);
        check(runtime.List(animal,false).Length == 1 && reads == 1, "movement reuses the light reading");
        Tick(1900);
        check(reads == 2 && runtime.Schedule.Count == 1, "independent light cadence on a shared deadline");
        animal.ServerControls.Sneak = false;
        Tick(100);
        check(runtime.List(animal,false).Length == 0 && reads == 2, "movement still live after a slow sample");
        runtime.Remove(animal,"both");
        check(runtime.Schedule.Count == 0 && !standing.Conditions[0].Test(new TestHost(),null,new EnvironmentSample()),
            "no tracking left and missing controls fail closed");

        var timed = still.Spec.ToJson();
        timed["duration"] = JObject.Parse("{type:'time',unit:'milliseconds',value:250}");
        runtime.Apply(host,catalog.Compile(new(timed)),"timer",1,false);
        Tick(250);
        check(runtime.List(host,true).Length == 0 && runtime.Schedule.Count == 0, "suppression preserves the original expiry");
        var keep = standing.Spec.ToJson();
        keep["persistThroughDeath"] = true;
        runtime.Apply(host,catalog.Compile(new(keep)),"keep",1,true);
        runtime.DispelOnDeath(host);
        check(runtime.Schedule.First == null, "death suspends persistent movement sampling");
        controls.Sneak = true;
        runtime.ResumeAfterDeath(host);
        check(runtime.List(host,false).Length == 0 && runtime.Schedule.First == now+100, "respawn resamples stance");
        runtime.Remove(host,"keep");
        var transition = catalog.Compile(new(JObject.Parse("""
            {code:'test:transition',duration:{type:'permanent'},
             conditions:[{source:'movement',key:'sneaking',value:true}],
             reactions:[
               {trigger:{type:'onConditionMet'},operations:[{type:'aura:modifyWatchedAttribute',key:'test:counter',operation:'add',value:1}]},
               {trigger:{type:'onConditionLost'},operations:[{type:'aura:modifyWatchedAttribute',key:'test:counter',operation:'add',value:10}]}
             ]}
            """)));
        host.WatchedAttributes.SetInt("test:counter",0);
        controls.Sneak = false;
        runtime.Apply(host,transition,"edge",1,true);
        controls.Sneak = true;
        Tick(100);
        Tick(100);
        host.Pos.Motion.X = .02;
        Tick(100);
        check(host.WatchedAttributes.GetInt("test:counter") == 1, "one stance entry, no repeats on unrelated motion");
        controls.Sneak = false;
        Tick(100);
        check(host.WatchedAttributes.GetInt("test:counter") == 11, "stance exit runs onConditionLost once");
        runtime.Remove(host,"edge");
        var item = standing.Spec.ToJson();
        item["operations"] = JArray.Parse("[{type:'aura:modifyItemStat',stat:'attackPower',operation:'add',value:2}]");
        try { catalog.Compile(new(item)); throw new Exception("Movement accepted on an item"); }
        catch (AuraValidationException) { check(true, "item operations require a wearer child for movement conditions"); }
        host.Mount();
        controls.Sneak = true;
        check(Is("mounted") && !Is("sneaking"), "mounted rider has a separate mode");
    }
}
