internal static partial class Bench
{
    private static void Network()
    {
        foreach(int n in new[]{1,10,100})
        {
            using var sim=new SimulatedServer();
            var timed=sim.Registry.Compile(EffectSpec.Parse("""
                {code:'bench:buff',duration:{type:'time',unit:'seconds',value:1},stacking:{sameEffect:99},tags:['buff'],
                 operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.01}]}
                """));
            void Apply(){
                for(int i=0;i<n;i++) Require(sim.Runtime.Apply(sim.Player,timed,"dose",1,false));
            }
            void Clear(){sim.System.RemoveAll(sim.Player);sim.Flush();}
            Run("network/hud-burst",n,()=>{Apply();sim.Flush();Require(sim.HudCalls==1);},
                setup:Clear,net:sim);
            Clear();
            Run("network/hud-expire",n,()=>{sim.Runtime.Schedule.Dispatch(sim.Time+=1000);sim.Flush();Require(sim.HudCalls==1);},
                setup:()=>{Apply();sim.Flush();},net:sim);
            var grant=sim.Registry.Compile(EffectSpec.Parse(Example("effect-resistance")));
            Run("network/gear-refresh",n,()=>{
                for(int i=0;i<n;i++){
                    Require(sim.Runtime.Apply(sim.Player,grant,"gear",1,true));
                    Require(sim.Runtime.Remove(sim.Player,"gear"));
                }
                sim.Flush();Require(sim.HudCalls==1);
            },net:sim);
            using var observers=new SimulatedServer(n);
            var cast=observers.Registry.Compile(EffectSpec.Parse("""
              {code:'bench:flash',operations:[{type:'aura:modifyWatchedAttribute',key:'bench:trigger',operation:'add',value:1}],
               presentation:{onCast:[{type:'aura:particles',shape:'ring'},{type:'aura:sound',sound:'bench:sounds/cast'}]}}
              """));
            Run("network/visual-sound",n,()=>{
                observers.Player.WatchedAttributes.SetFloat("bench:trigger",0);
                Require(observers.Runtime.Apply(observers.Player,cast,"cast",1,false));
                observers.Flush();
                Require(observers.Deliveries==n+1 && observers.CastCalls==2);
            },net:observers);
        }
    }
}
