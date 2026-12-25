using Aura;
using Vintagestory.API.Common;
using Newtonsoft.Json.Linq;

internal static class AltitudeTests
{
    internal static void Run(Action<bool,string> check)
    {
        long now = 0;
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        var effects = new Effects(catalog, () => now, () => new(30,24,30,360), e => throw e, _ => {}, () => {});
        int height = 256, sea = 110, reads = 0;
        var blocks = SurvivalTests.Stub.Create<IBlockAccessor>(m =>
        {
            if (m != "get_MapSizeY") return null;
            reads++;
            return height;
        });
        var host = new TestHost { World = SurvivalTests.Stub.Create<IWorldAccessor>(m => m switch
        {
            "get_SeaLevel" => sea, "get_BlockAccessor" => blocks, _ => null
        }) };
        bool Near(double a, double b) => Math.Abs(a-b)<.00001;
        double Mining() => host.Stats.GetBlended("miningSpeedMul");
        double Speed() => host.Stats.GetBlended("walkspeed");
        void Tick(long time) { now=time; effects.Schedule.Dispatch(now); }
        var json=JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","deep-mining.json")));
        var mine=catalog.Compile(new(json));
        json["code"]="example:mountain";
        var op=(JObject)json["operations"]![0]!;
        op["stat"]="walkspeed";
        op["scaling"]=new JObject { ["source"]="altitude" };
        var high=catalog.Compile(new(json));
        host.Pos.Y=66.99;
        check(effects.Apply(host,mine,"mine",1,true) && Near(Mining(),1.25) && effects.Schedule.First==2000,
            "altitude uses whole blocks immediately with reverse scaling");
        effects.SetPolling(false);
        check(effects.Schedule.First==null && Near(Mining(),1),"switch immediately removes current bonus and poll");
        effects.SetPolling(true);
        check(effects.Schedule.First==2000 && Near(Mining(),1.25),"unchanged elevation reactivates after switch");
        Tick(400);
        check(effects.Apply(host,high,"high",1,true) && Near(Speed(),1),"second altitude effect");
        reads=0;
        Tick(2000);
        check(reads==0 && effects.Schedule.First==4000,"one shared poll skips unchanged blocks");
        host.Pos.Y=139;
        Tick(3999);
        check(Near(Mining(),1.25),"no early altitude updates");
        Tick(4000);
        check(reads==1 && Near(Speed(),1.1) && Near(Mining(),1),"one normalized height shared across effects");
        host.Pos.Y=300;
        Tick(17000);
        check(Near(Speed(),1.5) && reads==2 && effects.Schedule.First==19000,"clamped ceiling and no missed poll replay");
        host.Pos.Y=-2;
        Tick(19000);
        check(Near(Mining(),1.5) && Near(Speed(),1),"clamped bottom");
        host.Pos.Y=sea;
        Tick(21000);
        check(Near(Mining(),1) && Near(Speed(),1),"sea level baseline");
        effects.Enable(host,"mine",false);
        effects.Enable(host,"high",false);
        check(effects.Schedule.First==null,"disabled altitude operations release poll");
        height=512;
        sea=201;
        host.Pos.Y=356;
        effects.Enable(host,"high",true);
        check(Near(Speed(),1.25),"custom sea level and height used on activation");
        effects.Detach(host);
        check(effects.Schedule.First==null && Near(Speed(),1),"unload cancels altitude poll");
        json["duration"]=new JObject { ["type"]="time",["value"]=5,["unit"]="seconds" };
        var timed=catalog.Compile(new(json));
        effects.Apply(host,timed,"potion",1,false);
        effects.Detach(host);
        host.Pos.Y=511;
        effects.Restore(host,false);
        check(Near(Speed(),1.5) && effects.Schedule.First==23000,"restore resamples altitude");
        Tick(26000);
        check(effects.Schedule.First==null && Near(Speed(),1),"expiry releases altitude poll");
        effects.SetPolling(false);
        var mixed=timed.Spec.ToJson();
        ((JArray)mixed["operations"]!).Add(new JObject { ["type"]="aura:modifyStat", ["stat"]="miningSpeedMul", ["value"]=.2 });
        effects.Apply(host,catalog.Compile(new(mixed)),"mixed",1,false);
        check(Near(Speed(),1) && Near(Mining(),1.2) && effects.Schedule.First==31000,
            "off at application keeps unrelated modifier and deadline");
        effects.Detach(host);
        effects.Restore(host,false);
        check(Near(Speed(),1) && Near(Mining(),1.2) && effects.Schedule.First==31000,"off survives restore");
        host.Pos.Y=356;
        effects.SetPolling(true);
        check(Near(Speed(),1.25) && Near(Mining(),1.2) && effects.Schedule.First==28000,"switch reads new elevation");
        effects.SetPolling(false);
        Tick(31000);
        effects.SetPolling(true);
        check(Near(Speed(),1) && Near(Mining(),1) && effects.Schedule.First==null,"expiration while off remains final");
        var player = new EntityPlayer { World=host.World };
        var kept=mine.Spec.ToJson();
        kept["persistThroughDeath"]=true;
        player.Pos.Y=201;
        effects.Apply(player,catalog.Compile(new(kept)),"persistent",1,true);
        effects.DispelOnDeath(player);
        check(effects.Schedule.First==null,"persistent altitude poll suspended on death");
        player.Pos.Y=20;
        effects.ResumeAfterDeath(player);
        check(effects.Schedule.First==now+2000 && Near(player.Stats.GetBlended("miningSpeedMul"),1.5),
            "respawn immediately samples the new height");
        effects.Detach(player);
        player.Pos.Y=201;
        effects.Apply(player,mine,"lower",1,true);
        player.Pos.Y=356;
        effects.Apply(player,high,"upper",1,true);
        player.Pos.Y=201;
        Tick(now+2000);
        check(Near(player.Stats.GetBlended("walkspeed"),1) && effects.Positions.Count==1,
            "returning to previous height corrects mid-interval grant");
        player.Pos.X+=64;
        reads=0;
        Tick(now+2000);
        check(reads==0,"horizontal chunk crossing skips altitude work");
        player.Pos.Dimension++;
        Tick(now+2000);
        check(reads==1,"dimension changes refresh altitude at same height");
        effects.Detach(player);
        check(effects.Positions.Count==0 && effects.Schedule.First==null, "detach releases player tracker");
        sea=0;
        effects.Apply(host,mine,"invalid",1,false);
        check(Near(Mining(),1),"invalid sea level stays neutral");
        effects.Uninstall([host]);
        check(effects.Schedule.First==null,"uninstall cancels altitude poll");
        op["scaling"]!["key"]="y";
        try { catalog.Compile(new(json)); throw new Exception("altitude key accepted"); }
        catch (ArgumentException) { check(true,"altitude has no key"); }
    }
}
