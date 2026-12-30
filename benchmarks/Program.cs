global using Aura;
global using Newtonsoft.Json.Linq;
global using Vintagestory.API.Common;
global using Vintagestory.API.Common.Entities;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;

internal static partial class Bench
{
    internal sealed class Host : Entity { }
    private sealed class PulseOp : IAuraOperation
    {
        public void Configure(JObject settings,bool periodic) { }
        public void Pulse(EffectContext context) => sink++;
    }
    private static double sink;
    private static readonly Catalog Registry = new();
    private static long now;
    private static Effects Runtime() => new(Registry,()=>now,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
    private static Definition Def(string json) => Registry.Compile(EffectSpec.Parse(json));
    private static string Example(string name) => File.ReadAllText($"examples/specs/{name}.json");
    private static void Require(bool ok) { if (!ok) throw new Exception("Invalid workload: "+current); }
    private static string current="";
    private static readonly List<object> rows=[];
    private static readonly Process process=Process.GetCurrentProcess();
    [DllImport("libc", EntryPoint="clock_gettime")]
    private static extern int Clock(int id,out Timespec time);
    [StructLayout(LayoutKind.Sequential)]
    private struct Timespec { public long Seconds, Nanos; }
    private static double Cpu()
    {
        if (OperatingSystem.IsLinux() && Environment.Is64BitProcess && Clock(3,out var t)==0)
            return t.Seconds*1000+t.Nanos/1e6;
        return process.TotalProcessorTime.TotalMilliseconds;
    }

    // One sample is a complete batch. Setup and cleanup never contribute to the elapsed samples.
    private static double Run(string name,int size,Action action,Action? setup=null,Action? cleanup=null,
        int repeat=1,double? target=null,SimulatedServer? net=null,int? units=null,double? allocBaseline=null,
        Func<int>? statWrites=null, int minSamples=5)
    {
        current=name;
        void Batch() { for(int i=0;i<repeat;i++) action(); }
        setup?.Invoke(); net?.Reset();
        long first=Stopwatch.GetTimestamp();
        Batch();
        double cold=Stopwatch.GetElapsedTime(first).TotalMilliseconds/repeat;
        cleanup?.Invoke();
        var timer=Stopwatch.StartNew();
        for(int i=0;i<3 && timer.ElapsedMilliseconds<150;i++){setup?.Invoke();net?.Reset();Batch();cleanup?.Invoke();}
        double[] samples=new double[101];
#if AURA_PROFILE
        var breakdown = new PhaseSamples(samples.Length);
#endif
        int n=0;
        long allocated=0;
        double cpu=0;
        long retained=GC.GetTotalMemory(true);
        int[] gc=new int[3];
        timer.Restart();
        do
        {
            setup?.Invoke();
            net?.Reset();
            int gen0=GC.CollectionCount(0),gen1=GC.CollectionCount(1),gen2=GC.CollectionCount(2);
            double before=Cpu();
#if AURA_PROFILE
            Array.Clear(PhaseProbe.Totals);
#endif
            long baseline=GC.GetAllocatedBytesForCurrentThread();
            long start=Stopwatch.GetTimestamp();
            Batch();
            samples[n++]=Stopwatch.GetElapsedTime(start).TotalMilliseconds/repeat;
            allocated+=GC.GetAllocatedBytesForCurrentThread()-baseline;
            cpu+=Cpu()-before;
            gc[0]+=GC.CollectionCount(0)-gen0;
            gc[1]+=GC.CollectionCount(1)-gen1;
            gc[2]+=GC.CollectionCount(2)-gen2;
#if AURA_PROFILE
            breakdown.Record(n-1);
#endif
            cleanup?.Invoke();
        } while(n<samples.Length && (n<minSamples || timer.ElapsedMilliseconds<180));
        retained=GC.GetTotalMemory(true)-retained;
        Array.Sort(samples,0,n);
        double mean=samples.Take(n).Average();
        double P(double p)=>samples[(int)Math.Ceiling(n*p)-1];
        double alloc=(double)allocated/n/repeat;
        string status=target is null ? "" : target==0 ? alloc<=allocBaseline.GetValueOrDefault()?"ok":"warn" : P(.95)<=target?"ok":"warn";
        rows.Add(new {name,size,n,repeat,cold,mean,median=P(.5),p95=P(.95),p99=P(.99),max=P(1),
            cpu=cpu/n/repeat,allocated=alloc,retained,gc,throughput=(units??Math.Max(size,1))*1000/Math.Max(mean,1e-9),
#if AURA_PROFILE
            phases=breakdown.Summary(n),
#endif
            target,status,allocBaseline,statWrites=statWrites?.Invoke(),net=net==null?null:new {net.Calls,net.Deliveries,net.Bytes,net.HudCalls,net.CastCalls}});
        Console.WriteLine($"{name} {size} n={n} p95={P(.95):G4}ms {alloc:F0}B {status}");
        return alloc;
    }
    // Stage large populations as saved instances to avoid timing thousands of sequential grants.
    private static void Restore(Effects runtime,Entity host,Definition[] defs,long? end=null)
    {
        var root=host.Attributes.GetOrAddTreeAttribute("aura");
        root.SetInt("schemaVersion",1);
        var rows=root.GetOrAddTreeAttribute("instances");
        for(int i=0;i<defs.Length;i++)
        {
            string key=i.ToString();
            var row=rows.GetOrAddTreeAttribute(key);
            row.SetString("code",defs[i].Code); row.SetString("spec",defs[i].Spec.Json);
            row.SetString("source",key); row.SetInt("tier",1); row.SetLong("order",i+1);
            if(end.HasValue){row.SetLong("end",end.Value);row.SetLong("duration",end.Value-now);}
        }
        runtime.Restore(host,false);
        Require(runtime.List(host,true).Length==defs.Length);
    }

    public static void Main(string[] args)
    {
        Registry.RegisterBuiltins();
        Registry.Register<PulseOp>("bench:pulse");
        Registry.Register<PassiveOp>("bench:passive");
        Registry.Register<CountAction>("bench:count");
        Registry.CloseRegistration();
        var suites = new (string Name,Action Run)[]{
#if AURA_PROFILE
            ("profile", () => PopulationCases(true))
#else
            ("reactions",ReactionCases),("application",Application),("scaling",ScalingCases),("equipment",Equipment),("area",Areas),("emitter",EmitterRemoval),
            ("statcost", StatControls), ("population", ResistancePopulation), ("tagmatch", TagMatchCases), ("mix", MixCases), ("single", SingleCases),
            ("network",Network),("resistance",()=>Resistance(false)),("stress",()=>Resistance(true)),("scheduler",Scheduler),
            ("highlights",Highlights),("filters",FilterCases)
#endif
        };
        foreach(var suite in suites)
        {
            if(suite.Name=="stress" && args.Length==1) continue;
            if(args.Length>1 && !args.Skip(1).Contains(suite.Name)) continue;
            now=0;
            suite.Run();
            File.WriteAllText(args[0],JsonSerializer.Serialize(rows,new JsonSerializerOptions{WriteIndented=true}));
        }
        GC.KeepAlive(sink);
    }
}
