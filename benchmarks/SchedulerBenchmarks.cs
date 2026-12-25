internal static partial class Bench
{
    private static void Scheduler()
    {
        var empty=new Schedule();
        Run("timer/empty",0,()=>empty.Dispatch(0),repeat:1000,target:.01);
        foreach (int count in new[]{100,1000,10000,100000})
        {
            var queue=new Schedule();
            var actions=Enumerable.Range(0,count).Select(i=>(Action<long>)(_=>sink+=i)).ToArray();
            void Load() { for(int i=0;i<count;i++) queue.Set(actions[i],1000000+i); }
            Load();
            Run("timer/idle",count,()=>queue.Dispatch(0),repeat:1000,target:count==100000?.05:null,units:1);
            Require(queue.Count==count && queue.DistinctTimes==count);
            if(count>=1000)
            {
                queue.Dispatch(2000000);
                Run("timer/staggered",count,()=>{
                    for(int i=0;i<count;i+=100) queue.Dispatch(1000099+i);
                },Load,()=>Require(queue.Count==0));
            }
        }
        foreach(int count in new[]{100,1000,10000}) Population(count);
    }

    private static void Population(int count)
    {
        var r=Runtime();
        var hosts=Enumerable.Range(0,count).Select(_=>new Host()).ToArray();
        var timed=Def(Example("command-test"));
        var pulse=Def("""
            {code:'bench:pulse',duration:{type:'permanent'},trigger:{type:'interval',unit:'seconds',value:1},
             operations:[{type:'bench:pulse'}]}
            """);
        void Load()
        {
            foreach(var host in hosts) Require(r.Apply(host,timed,"dose",1,false));
            Require(r.Schedule.Count==count);
        }
        void Clear()
        {
            foreach(var host in hosts) Require(r.RemoveMatching(host,static _=>true)==1);
        }
        Run("timer/expiration",count,()=>r.Schedule.Dispatch(now+=30000),Load,()=>Require(r.Schedule.Count==0),
            target:count==1000?10:null);
        Run("timer/bulk-clear",count,Clear,Load,()=>Require(r.Schedule.Count==0));
        Load();
        var ids=hosts.Select(h=>r.List(h,true).Single().Id).ToArray();
        Run("timer/duration-edit",count,()=>{
            for(int i=0;i<count;i++) Require(r.Edit(hosts[i],ids[i],new(Add:1)));
        });
        Clear();
        foreach(var host in hosts) Require(r.Apply(host,pulse,"pulse",1,false));
        Run("timer/periodic",count,()=>r.Schedule.Dispatch(now+=1000));
        Require(r.Schedule.Count==count && r.Schedule.First==now+1000);
        r.Clear();
    }
}
