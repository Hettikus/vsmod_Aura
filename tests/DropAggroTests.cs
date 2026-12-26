using Aura;
using System.Runtime.CompilerServices;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

internal static class DropAggroTests
{
    // Use real VS task slots and StopTask. Skip world/pathfinding setup and replace animation cleanup.
    private sealed class Seek() : AiTaskSeekEntity(null!,null!,null!)
    {
        public override void FinishExecute(bool cancelled) { if (!cancelled) throw new Exception(); }
    }
    private sealed class Melee() : AiTaskMeleeAttack(null!,null!,null!)
    {
        public override void FinishExecute(bool cancelled) { if (!cancelled) throw new Exception(); }
    }
    private sealed class SeekR() : AiTaskSeekEntityR(null!,null!,null!)
    {
        public void Aim(Entity target) => targetEntity = target;
        public override void FinishExecute(bool cancelled) { if (!cancelled) throw new Exception(); }
    }
    private sealed class MeleeR() : AiTaskMeleeAttackR(null!,null!,null!)
    {
        public void Aim(Entity target) => targetEntity = target;
        public override void FinishExecute(bool cancelled) { if (!cancelled) throw new Exception(); }
    }
    private sealed class Mob : EntityAgent
    {
        public readonly EntityBehaviorTaskAI AI;
        public Mob(IWorldAccessor world)
        {
            World = world;
            AI = new(this);
        }
        public override T GetBehavior<T>() => (AI as T)!;
    }
    private static T Task<T>() => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    internal static void Run(Action<bool,string> check)
    {
        var catalog = new Catalog();
        catalog.RegisterBuiltins();
        catalog.RegisterTrigger("test:escape");
        catalog.CloseRegistration();
        var effects = new Effects(catalog,()=>0,()=>new(30,24,30,360),e=>throw e,_=>{},()=>{});
        var spec = EffectSpec.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"specs","drop-aggro.json")));
        var drop = catalog.Compile(spec);
        var profiler = new FrameProfilerUtil("test");
        var nearby = new List<Entity>();
        var callbacks = new Queue<Action<float>>();
        int queries = 0;
        float range = 0;
        var world = GameProxy.Make<IWorldAccessor>((name,args) =>
        {
            switch(name)
            {
                case "get_Side": return EnumAppSide.Server;
                case "get_FrameProfiler": return profiler;
                case "GetEntitiesAround":
                    queries++;
                    range = (float)args![1]!;
                    if (range != (float)args[2]!) throw new Exception("inconsistent query range");
                    var filter = (ActionConsumable<Entity>)args[3]!;
                    return nearby.Where(e => filter(e)).ToArray();
                case "RegisterCallback": callbacks.Enqueue((Action<float>)args![0]!); return 1L;
                default: return null;
            }
        });
        var host = new EntityPlayer { World = world };
        var other = new EntityPlayer { World = world };
        var mob = new Mob(world);
        var slots = mob.AI.TaskManager.ActiveTasksBySlot;
        int stops = 0;
        mob.AI.TaskManager.OnTaskStopped += _ => stops++;
        nearby.AddRange([host,other,mob]);
        var bottle = new EffectStorage(effects,new TreeAttribute(),new("item","test:bottle"),()=>{},_=>{},null);
        bottle.Add("smoke",spec,2);
        check(!bottle.Apply("smoke",host,"dose") && bottle.Get("smoke")?.Charges==2,
            "empty aggro drop preserves item dose");
        var seek = Task<Seek>(); seek.targetEntity = host;
        var melee = Task<Melee>(); melee.targetEntity = host;
        var seekR = Task<SeekR>(); seekR.Aim(host);
        var meleeR = Task<MeleeR>(); meleeR.Aim(host);
        var unrelated = Task<Seek>(); unrelated.targetEntity = other;
        var flee = Task<AiTaskFleeEntity>(); flee.targetEntity = host;
        slots[0]=unrelated; slots[1]=seek; slots[2]=melee; slots[3]=seekR; slots[4]=meleeR; slots[5]=flee;
        var preview = effects.Preview(host,drop,"dose",1,false,true);
        check(preview.CanApply && preview.Values.Single().Value==20 && stops==0 && callbacks.Count==0,
            "aggro preview inspects active tasks without stopping them");
        queries = 0;
        check(bottle.Apply("smoke",host,"dose") && bottle.Get("smoke")?.Charges==1 && queries==1 &&
            range==20 && stops==4 && ReferenceEquals(slots[0],unrelated) && ReferenceEquals(slots[5],flee),
            "one aggro scan stops matching legacy and refactored slots only");
        check(effects.List(host,true).Length==0 && effects.Schedule.First==null && callbacks.Count==0 &&
            host.Stats.GetBlended("animalSeekingRange")==1,"aggro drop adds no stealth, timer or status");
        slots[1]=seek;
        mob.Pos.Dimension=1;
        bool Apply() => effects.Apply(host,drop,"instant",1,false);
        check(!Apply(),"aggro ignores other dimensions");
        mob.Pos.Dimension=0;
        mob.Pos.SetPos(12,16,1);
        check(!Apply(),"aggro uses spherical radius");
        mob.Pos.Z=0;
        mob.Alive=false;
        check(!Apply(),"aggro ignores dead creatures");
        mob.Alive=true;
        check(Apply() && stops==5,"aggro includes exact radius boundary");
        mob.Pos.SetPos(0,0,0);
        slots[1]=seek; slots[2]=melee; slots[3]=seekR;
        var rule = catalog.Compile(EffectSpec.Parse("""
            {code:'test:smoke',duration:{type:'permanent'},trigger:{type:'test:escape'},
             operations:[{type:'aura:dropAggro',radius:8}]}
            """));
        check(effects.Apply(host,rule,"reaction",1,false) && effects.Fire(host,"test:escape",new())==1 &&
            callbacks.Count==1 && stops==5 && range==8,"reaction queues a single interruption after task execution");
        seek.targetEntity=other;
        slots[2]=meleeR;
        callbacks.Dequeue()(0);
        check(stops==6 && slots[1]==seek && slots[2]==meleeR && slots[3]==null,
            "queued interruption skips retargeted and replaced tasks");
        effects.Detach(host);
    }
}
