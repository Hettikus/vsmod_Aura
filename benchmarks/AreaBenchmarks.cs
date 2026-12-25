using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

internal static partial class Bench
{
    private static AreaEmitter Area(string shape,int x=31)
    {
        var data=(JObject)JObject.Parse(File.ReadAllText($"examples/areas/{shape}.json"))["entityBehaviors"]![0]!["properties"]!;
        return AreaEmitter.Parse(data,new BlockPos(x,10,8,0),"bench:emitter",256,Registry);
    }
    private static void EmitterRemoval()
    {
        foreach (int grants in new[] { 1, 5 })
        foreach (int count in new[] { 10, 50, 100, 200, 500 })
        {
            var runtime = Runtime();
            var data = JObject.Parse("{area:{shape:'cuboid',radius:[12,2,12]},targets:['creatures']}");
            var effects = new JArray();
            for (int i = 0; i < grants; i++)
                effects.Add(JObject.Parse($$"""
                    {code:'bench:area{{i}}',duration:{type:'permanent'},operations:[
                     {type:'aura:modifyStat',stat:'{{Categories[i]}}',value:0.1}]}
                    """));
            data["effects"] = effects;
            var area = AreaEmitter.Parse(data, new BlockPos(16, 10, 16, 0), "bench:emitter", 256, Registry);
            var creatures = new EntityAgent[count];
            int writes = 0;
            for (int i = 0; i < count; i++)
            {
                var creature = creatures[i] = new EntityAgent();
                creature.Pos.SetPos(4 + i % 25, 11, 4 + i / 25);
                creature.WatchedAttributes.RegisterModifiedListener("stats", () => writes++);
            }
            var tracker = new AreaTracker(runtime, () => now, () => {}, _ => null, _ => creatures, e => throw e);
            void Verify(bool present)
            {
                Require(area.Registered == present && area.Members.Count == (present ? count : 0) &&
                    runtime.Schedule.Count == (present ? 1 : 0) && writes == count * grants);
                foreach (var creature in creatures)
                {
                    var live = runtime.Inspect(creature);
                    Require(area.Members.Contains(creature) == present && live.Length == (present ? grants : 0));
                    for (int i = 0; i < grants; i++)
                    {
                        if (present) Require(live[i].Grant && live[i].Transient && live[i].Count == 1 &&
                            live[i].Source == area.Key(i));
                        Require(Math.Abs(creature.Stats.GetBlended(Categories[i]) - (present ? 1.1f : 1f)) < 0.00001);
                    }
                }
            }
            void Populate()
            {
                writes = 0;
                tracker.Add(area);
                runtime.Schedule.Dispatch(now += 1000);
                Verify(true);
                writes = 0;
            }

            // Block removal and chunk unload both call this same unregister path.
            Run($"emitter/remove-{grants}", count, () => tracker.Remove(area), Populate, () => Verify(false),
                units: count * grants, statWrites: () => writes, minSamples: 21);
            runtime.Clear();
        }
    }

    private static void Areas()
    {
        var r=Runtime();
        Room room=new(){Location=new Cuboidi(31,11,8,33,11,8),PosInRoom=[7],ExitCount=1};
        Entity[] creatures=[];
        var tracker=new AreaTracker(r,()=>now,()=>{},_=>room,_=>creatures,e=>throw e);
        void Tick(int ms)=>r.Schedule.Dispatch(now+=ms);
        foreach(int emitters in new[]{10,100,1000})
        {
            var sources=Enumerable.Range(0,emitters).Select(i=>Area("cuboid",31+64*i)).ToArray();
            foreach(var a in sources) tracker.Add(a);
            foreach(int n in new[]{10,50,100})
            {
                var players=Enumerable.Range(0,n).Select(_=>new EntityPlayer()).ToArray();
                foreach(var p in players){p.Pos.SetPos(-101,11,8);tracker.Join(p);}
                void Move(int x){foreach(var p in players)p.Pos.X=x;Tick(250);}
                Run($"area/far-{emitters}",n,()=>{Move(-100);Move(-101);},units:n*2);
                Run($"area/local-miss-{emitters}",n,()=>{Move(19);Move(20);},units:n*2);
                Require(sources[0].Members.Count==0);
                Move(31);
                Require(sources[0].Members.Count==n);
                Run($"area/stationary-{emitters}",n,()=>Tick(250));
                Run($"area/cross-{emitters}",n,()=>{Move(36);Move(31);},units:n*2);
                if(emitters==10 && n==10)
                {
                    var second=Area("cuboid",32);
                    tracker.Add(second);
                    Run("area/overlap",n,()=>{Move(38);Move(31);},units:n*2);
                    tracker.Remove(second);
                    Run("area/unload-reload",n,()=>{tracker.Remove(sources[0]);tracker.Add(sources[0]);});
                    var house=Area("room",33);
                    tracker.Add(house);Tick(500);
                    Require(house.Members.Count==n);
                    Run("area/room-invalidation",n,()=>{tracker.Invalidate(0,0);Tick(500);});
                    tracker.Remove(house);
                }
                foreach(var p in players) tracker.Exit(p);
                Require(sources[0].Members.Count==0 && r.Positions.Count==0);
            }
            foreach(var a in sources) tracker.Remove(a);
            // Each creature is a candidate for one column. The synthetic lookup has already
            // partitioned candidates, as a world spatial query would do.
            var columns=Enumerable.Range(0,emitters).Select(i=>Area("column",31+64*i)).ToArray();
            var buckets=new Dictionary<AreaEmitter,List<Entity>>();
            var scan=new AreaTracker(r,()=>now,()=>{},_=>null,a=>buckets[a],e=>throw e);
            foreach(var a in columns){buckets.Add(a,[]);scan.Add(a);}
            foreach(int n in new[]{100,1000,10000})
            {
                foreach(var list in buckets.Values) list.Clear();
                for(int i=0;i<n;i++)
                {
                    var c=new EntityAgent();
                    var a=columns[i%emitters];
                    c.Pos.SetPos(a.Center.X+(i<10?0:9),250,8);
                    buckets[a].Add(c);
                }
                foreach(var a in columns)
                    foreach(var member in a.Members.ToArray()) scan.Exit(member);
                Tick(1000);
                Require(columns.Sum(a=>a.Members.Count)==10);
                Run($"area/column-scan-{emitters}",n,()=>Tick(1000));
            }
            foreach(var a in columns) scan.Remove(a);
            Require(r.Schedule.Count==0);
        }
    }
}
