using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

internal static partial class Bench
{
    private static void FilterCases()
    {
        foreach(bool players in new[]{true,false})
        {
            StationaryFilters(players,"static",0);
            StationaryFilters(players,"steady",0);
            StationaryFilters(players,"change-10pct",20);
            StationaryFilters(players,"change-all",200);
            StationaryFilters(players,"miss",0,1);
            StationaryFilters(players,"miss",0,10);
        }

        // Match the reaction suite's driver. These rows include the real damage
        // hook and use the same zero-work payout for each successful listener.
        var runtime=Runtime();
        using var hooks=new GameHooks(runtime,()=>now);
        Require(GameHooks.Patches.Describe("").Contains("failed: 0"));
        foreach(int n in new[]{1,10,50})
        {
            void Hits(string name,string filter,int payouts)
            {
                var pair=new Duel();
                pair.Attacker.WatchedAttributes.GetOrAddTreeAttribute("tracking")["traits"]=
                    new StringArrayAttribute(["wild","adult","prey"]);
                for(int i=0;i<n;i++)
                {
                    var rule=Counter(i,filters:filter);
                    Require(runtime.Apply(pair.Victim,rule,rule.Code,1,false));
                }
                const int repeats=64;
                Run("filters/hit-"+name,n,pair.Hit,pair.Reset,()=>pair.Check(repeats,payouts),
                    repeat:repeats,units:1,minSamples:21);
                runtime.Clear();
            }
            Hits("plain","",n);
            Hits("match",",conditions:[{source:'healthPercent',max:50}]",n);
            Hits("miss",",conditions:[{source:'healthPercent',max:49}]",0);
            Hits("array",",conditions:[{source:'watchedAttribute',key:'tracking.traits',containsAll:['wild','prey']}]",n);
        }
    }

    private static void StationaryFilters(bool players,string kind,int changes,int missCount=0)
    {
        const int count=200;
        var runtime=Runtime();
        var hosts=new EntityAgent[count];
        int writes=0, interval=players?250:1000;
        var tracker=new AreaTracker(runtime,()=>now,()=>{},_=>null,_=>hosts,e=>throw e);
        var wounded=new bool[count];
        void SetHealth(int i,bool value)
        {
            wounded[i]=value;
            hosts[i].WatchedAttributes.GetOrAddTreeAttribute("health").SetFloat("currenthealth",value?40:80);
            hosts[i].WatchedAttributes.MarkPathDirty("health");
        }
        for(int i=0;i<count;i++)
        {
            var host=hosts[i]=players?new EntityPlayer():new EntityAgent();
            host.EntityId=i+1;
            host.Code=new AssetLocation(i%2==0?"bench:eligible":"bench:other");
            host.Pos.SetPos(6+i%20,11,11+i/20);
            host.WatchedAttributes.GetOrAddTreeAttribute("health").SetFloat("maxhealth",100);
            SetHealth(i,missCount==0 && i%2==0);
            host.WatchedAttributes.RegisterModifiedListener("stats",()=>writes++);
            if(host is EntityPlayer player) tracker.Join(player);
        }
        var areas=new AreaEmitter[Math.Max(1,missCount)];
        for(int i=0;i<areas.Length;i++)
        {
            var data=JObject.Parse("""
                {area:{shape:'cuboid',radius:[20,2,20]},effects:[{code:'bench:ward',duration:{type:'permanent'},
                  operations:[{type:'aura:modifyStat',stat:'walkspeed',value:0.1}]}]}
                """);
            data["targets"]=new JArray(players?"players":"creatures");
            if(kind=="static") data["codes"]=new JArray("bench:eligible");
            else data["conditions"]=JArray.Parse("[{source:'healthPercent',max:50}]");
            areas[i]=AreaEmitter.Parse(data,new BlockPos(16+i,10,16,0),"bench:ward",256,Registry);
            tracker.Add(areas[i]);
        }

        void Tick()=>runtime.Schedule.Dispatch(now+=interval);
        void Prepare()
        {
            // Flip equal numbers into and out of range. Writing and dirtying
            // vanilla health data is setup, only Aura's next sample is timed.
            for(int i=0;i<changes;i++) SetHealth(i,!wounded[i]);
            writes=0;
        }
        void Verify()
        {
            foreach(var area in areas)
                Require(area.Members.Count==(missCount==0?count/2:0));
            for(int i=0;i<count;i++)
                Require(areas[0].Members.Contains(hosts[i])==wounded[i] &&
                    Math.Abs(hosts[i].Stats.GetBlended("walkspeed")-(wounded[i]?1.1f:1f))<.00001);
        }
        Tick();
        Verify();
        string group=players?"players":"creatures";
        string suffix=missCount==0?kind:$"miss-{missCount}";
        Run($"filters/{group}-{suffix}",count,Tick,Prepare,Verify,
            minSamples:21,statWrites:()=>writes,units:count*areas.Length);
        foreach(var area in areas) tracker.Remove(area);
        Require(runtime.Schedule.Count==0 && runtime.Positions.Count==0);
        runtime.Clear();
    }
}
