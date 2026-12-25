internal static partial class Bench
{
    private static void Resistance(bool stress)
    {
        foreach(int n in stress ? new[]{500,1000} : new[]{10,50,100,500,1000})
        {
            if(stress || n<=100) BalanceCases(n);
            if(stress) continue;
            GraphCases(n);
        }
    }

    private static void BalanceCases(int n)
    {
        foreach(var kind in new[]{"independent","shared-tag"})
        {
            var host=new Host();
            var r=Runtime();
            var defs=Enumerable.Range(0,n).Select(i=>Def("{code:'bench:c"+i+"',duration:{type:'time',unit:'hours',value:1},"+
                (kind=="shared-tag"?"stacking:{brew:"+n+"},":"")+
                "tags:['poison'],operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.0001}]}")).ToArray();
            var ward=Def(Example("effect-resistance"));
            Restore(r,host,defs,now+3600000);
            Require(r.List(host,false).Length==n);
            Run("balance/"+kind,n,()=>{
                Require(r.Apply(host,ward,"ward",1,true));
                Require(r.Remove(host,"ward"));
            });
            Require(r.Schedule.Count==n);
            Run("balance/clear-"+kind,n,()=>Require(r.RemoveMatching(host,static _=>true)==n),
                setup:()=>{if(r.Schedule.Count==0) Restore(r,host,defs,now+3600000);});
        }
    }

    private static void GraphCases(int n)
    {
        foreach(string kind in new[]{"resistance","immunity","cycle"})
        {
            var host=new Host();
            var nodes=Enumerable.Range(0,n).Select(i=>{
                var spec=EffectSpec.Parse(Example(kind=="immunity"?"effect-immunity":"effect-resistance")).ToJson();
                spec["code"]="bench:def"+i;
                if(kind=="cycle")
                {
                    spec["tags"]=new JArray("node"+i);
                    spec["operations"]![0]!["tags"]=new JArray("node"+((i+1)%n));
                }
                var def=Registry.Compile(new(spec));
                return new Effect{Id=i.ToString(),Source=def.Code,Host=host,Definition=def,Tier=1,
                    Grant=true,Enabled=true,MeetsConditions=true,Timer=new(null,null,null,null),Wake=null!};
            }).ToArray();
            Run("graph/"+kind,n,()=>{
                var graph=new DefenseGraph(nodes,false);
                sink+=graph.For(nodes[0]).Magnitude;
            });
        }
    }
}
