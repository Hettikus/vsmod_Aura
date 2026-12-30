using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

internal static partial class Bench
{
    // One viewer. Isolate the CPU stages that work without a running client.
    // The world query, frustum, shape renderer and GPU are deliberately absent.
    private static void Highlights()
    {
        foreach(int size in new[]{20,200,1000}) HighlightPopulation(size);
        HighlightSight();
    }

    private static void HighlightPopulation(int size)
    {
        var viewer=new EntityPlayer();
        var code=new AssetLocation("game:hare-adult");
        var groups=new Dictionary<AssetLocation,string>{{code,"passive"}};
        var animals=new EntityAgent[size];
        var distances=new double[size];
        for(int i=0;i<size;i++)
        {
            var animal=animals[i]=new EntityAgent {Code=code,EntityId=i+1};
            distances[i]=1+48.0*i/size;
            animal.Pos.SetPos(distances[i],0,0);
            var hp=animal.WatchedAttributes.GetOrAddTreeAttribute("health");
            hp.SetFloat("maxhealth",100);
            hp.SetFloat("currenthealth",i%2==0?80:40);
            animal.WatchedAttributes.GetOrAddTreeAttribute("tracking")["traits"]=new StringArrayAttribute(["wild","adult","prey"]);
        }

        // Real scans sort the candidate list once, regardless of layer count.
        var shuffled=animals.ToArray();
        new Random(41).Shuffle(shuffled);
        var nearby=new List<(Entity Entity,double D2)>(size);
        void Sort()
        {
            nearby.Clear();
            foreach(var e in shuffled)
            {
                var p=e.Pos;
                double x=p.X,y=p.InternalY,z=p.Z;
                nearby.Add((e,x*x+y*y+z*z));
            }
            nearby.Sort(static (a,b)=>a.D2.CompareTo(b.D2));
        }
        Run("highlights/distance-sort",size,Sort,cleanup:()=>
            Require(nearby.Count==size && nearby[0].Entity==animals[0] && nearby[^1].Entity==animals[^1]),
            minSamples:21,repeat:Math.Max(1,1000/size));

        // Inputs are already in nearest-first order. Use the actual compiled
        // predicates and per-layer cache, keeping sight checks separately measurable.
        static HighlightTargets.Entry Layer(string filter,int limit)
        {
            var settings=JObject.Parse($$"""
                {maxRange:50,maxTargets:{{limit}},spawnGroups:['passive'],codes:['game:hare-*'],maxGeneration:0{{filter}}}
                """);
            return new(HighlightLayer.Read(settings),"",0);
        }

        void Compare(string name,int limit,int expected,int visited,params string[] filters)
        {
            var layers=filters.Select(f=>Layer(f,limit)).ToArray();
            int matches=0, checks=0;
            void Select()
            {
                matches=checks=0;
                foreach(var entry in layers) entry.Used=0;
                for(int i=0;i<size && matches<limit;i++)
                {
                    checks++;
                    foreach(var entry in layers)
                    {
                        if(entry.Used>=entry.Layer.MaxTargets || entry.Layer.Gain(0,distances[i])<=0 ||
                            !entry.Matches(viewer,animals[i],groups)) continue;
                        entry.Used++;
                        matches++;
                        break;
                    }
                }
            }
            void Scan()
            {
                foreach(var entry in layers) entry.BeginScan();
                Select();
            }
            void Verify()=>Require(matches==expected && checks==visited);
            int repeat=Math.Max(1,2000/visited);
            Run("highlights/scan-"+name,size,Scan,cleanup:Verify,repeat:repeat,units:visited,minSamples:21);
            // The final scan left both matches and misses cached for the same entities.
            if(layers[0].Layer.Filter!.HasConditions)
                Run("highlights/frame-"+name,size,Select,cleanup:Verify,repeat:repeat,units:visited,minSamples:21);
        }

        const string half=",conditions:[{source:'healthPercent',max:50}]";
        const string miss=",conditions:[{source:'healthPercent',max:10}]";
        Compare("plain",24,Math.Min(24,size),Math.Min(24,size),"");
        Compare("all",24,Math.Min(24,size),Math.Min(24,size),",conditions:[{source:'healthPercent',max:100}]");
        Compare("triage",24,Math.Min(24,size),Math.Min(24,size),miss,half,",conditions:[{source:'healthPercent',min:51}]");
        Compare("group-miss",24,0,size,",excludedSpawnGroups:['passive']");
        foreach(int cap in new[]{24,64})
            Compare("wounded-"+cap,cap,Math.Min(cap,size/2),Math.Min(cap*2,size),half);
        Compare("none",24,0,size,miss);
        Compare("three-misses",24,0,size,miss,",conditions:[{source:'healthPercent',max:20}]",
            ",conditions:[{source:'healthPercent',max:30}]");
        Compare("nested-array-miss",24,0,size,"""
            ,conditions:[{any:[{source:'watchedAttribute',key:'tracking.marked',equals:true},
                {all:[{source:'watchedAttribute',key:'tracking.traits',containsAll:['wild','prey']},
                      {source:'healthPercent',max:10}]}]}]
            """);

        // Switch every animal between healthy and wounded outside the timer.
        // On each measured scan a different half should reach the first 24 slots.
        var switching=Layer(half,24);
        bool evens=false;
        int first=-1, selected=0;
        void FlipHealth()
        {
            evens=!evens;
            for(int i=0;i<size;i++)
            {
                var watched=animals[i].WatchedAttributes;
                watched.GetTreeAttribute("health")!.SetFloat("currenthealth",(i%2==0)==evens?40:80);
                watched.MarkPathDirty("health");
            }
        }
        void Rescan()
        {
            switching.BeginScan();
            selected=0;
            first=-1;
            for(int i=0;i<size && selected<24;i++)
            {
                if(switching.Layer.Gain(0,distances[i])<=0 || !switching.Matches(viewer,animals[i],groups)) continue;
                if(selected++==0) first=i;
            }
        }
        Run("highlights/scan-flipped-24",size,Rescan,FlipHealth,
            ()=>Require(first==(evens?0:1) && selected==Math.Min(size/2,24)),minSamples:21,units:1);
    }

    private static void HighlightSight()
    {
        var terrain=new SightTerrain();
        var tracer=new AABBIntersectionTest(terrain);
        var viewer=new EntityPlayer();
        viewer.Pos.SetPos(SightTerrain.X+.5,SightTerrain.Y,SightTerrain.Z+.5);
        viewer.LocalEyePos.Set(0,1.7,0);
        var layer=HighlightLayer.Read(JObject.Parse("{maxRange:256,occlusion:'vegetation',ignoreMaterials:['Leaves']}"));
        var entry=new HighlightTargets.Entry(layer,"",0);
        var animals=Enumerable.Range(1,4).Select(i=>new EntityAgent {EntityId=i}).ToArray();
        foreach(var animal in animals) animal.SetSelectionBox(1.2f,1);
        int visible=0;
        // The vegetation pass has a budget of four uncached targets per frame.
        void CheckSight()
        {
            visible=0;
            foreach(var animal in animals)
                if(HighlightTargets.ClearSight(tracer,entry.Blocks,viewer,animal)) visible++;
        }
        foreach(int distance in new[]{10,50,128})
        {
            foreach(var animal in animals)
                animal.Pos.SetPos(SightTerrain.X+distance+.5,SightTerrain.Y,SightTerrain.Z+.5+(animal.EntityId-2)*.15);
            foreach(string kind in new[]{"clear","foliage","wall"})
            {
                terrain.Foliage=kind!="clear";
                terrain.WallX=kind=="wall"?SightTerrain.X+distance-2:int.MaxValue;
                Run("highlights/sight-"+kind,distance,CheckSight,cleanup:()=>Require(visible==(kind=="wall"?0:4)),
                    repeat:4,units:4,minSamples:21);
            }
        }
    }
}
