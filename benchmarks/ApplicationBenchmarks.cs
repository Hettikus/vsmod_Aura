internal static partial class Bench
{
    private static void Application()
    {
        var runtime=Runtime();
        var host=new Host();
        string json=Example("command-test");
        var spec=EffectSpec.Parse(json);
        var def=Registry.Compile(spec);
        var provider=EffectSpec.Parse("{code:'bench:external',duration:{type:'permanent'},operations:[{type:'bench:pulse'}]}");
        Run("application/parse",1,()=>sink+=EffectSpec.Parse(json).Json.Length,repeat:50);
        Run("application/validate-compile",1,()=>sink+=Registry.Compile(spec).Operations.Length,repeat:50);
        Run("application/custom-compile",1,()=>sink+=Registry.Compile(provider).Operations.Length,repeat:50);
        Run("application/preview",1,()=>Require(runtime.Preview(host,def,"apply",1,false,false).CanApply),repeat:20);
        Run("application/reject",1,()=>Require(!runtime.Apply(host,def,"apply",1,true)),repeat:100);
        Run("application/apply",1,()=>Require(runtime.Apply(host,Registry.Compile(spec),"apply",1,false)),
            cleanup:()=>Require(runtime.Remove(host,"apply")),target:.1);
        Run("application/remove",1,()=>Require(runtime.Remove(host,"apply")),
            setup:()=>Require(runtime.Apply(host,def,"apply",1,false)),target:.1);
    }
}
