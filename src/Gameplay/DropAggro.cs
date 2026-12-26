using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

// Interrupt active attacks once. Let the normal AI decide what to do next.
internal sealed class DropAggro : IAuraOperation
{
    internal float Radius { get; private set; } = 20;

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Properties().Any(p => p.Name is not ("type" or "radius")))
            throw new ArgumentException("dropAggro is instant and accepts only radius");
        if (settings["radius"] != null) Radius = Definition.Number(settings, "radius");
        if (Radius is <= 0 or > 128)
            throw AuraValidationException.ForField(settings, "radius", "A radius greater than zero and at most 128 blocks");
    }

    private static bool Targets(IAiTask? task, Entity host) => task switch
    {
        AiTaskBaseTargetable t when t is AiTaskSeekEntity or AiTaskMeleeAttack =>
            t.AggressiveTargeting && ReferenceEquals(t.TargetEntity, host),
        AiTaskBaseTargetableR t when t is AiTaskSeekEntityR or AiTaskMeleeAttackR =>
            t.AggressiveTargeting && ReferenceEquals(t.TargetEntity, host),
        _ => false
    };

    private readonly record struct Match(Entity Mob, AiTaskManager Manager, int Slot, IAiTask Task)
    {
        internal void Stop(Entity host)
        {
            // An earlier stop or a queued reaction can change a slot or its target.
            if (Mob.Alive && Mob.DespawnReason == null && Mob.Pos.Dimension == host.Pos.Dimension &&
                ReferenceEquals(Manager.ActiveTasksBySlot[Slot], Task) && Targets(Task, host))
                Manager.StopTask(Slot);
        }
    }

    private IEnumerable<Match> Matches(Entity host)
    {
        if (host is not EntityAgent { Alive: true } || host.World?.Side != EnumAppSide.Server) yield break;
        var center = host.Pos.XYZ;
        var nearby = host.World.GetEntitiesAround(center, Radius, Radius,
            static e => e is EntityAgent and not EntityPlayer && e.Alive);
        foreach (var mob in nearby)
        {
            if (mob == host || mob.DespawnReason != null || mob.Pos.Dimension != host.Pos.Dimension ||
                mob.Pos.SquareDistanceTo(center) > Radius * Radius ||
                mob.GetBehavior<EntityBehaviorTaskAI>()?.TaskManager is not {} manager) continue;
            var slots = manager.ActiveTasksBySlot;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] is {} task && Targets(task, host))
                    yield return new(mob, manager, i, task);
        }
    }

    internal bool CanApply(Entity host) => Matches(host).Any();

    internal bool TryApply(Entity host, bool reaction)
    {
        var matches = Matches(host).ToArray();
        if (matches.Length == 0) return false;

        // A hit reaction can run inside ContinueExecute. Finishing that task inline
        // risks a second FinishExecute when the manager resumes its current tick.
        void Stop()
        {
            foreach (var match in matches) match.Stop(host);
        }
        if (reaction) host.World.RegisterCallback(_ => Stop(), 0);
        else Stop();
        return true;
    }
}
