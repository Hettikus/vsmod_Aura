using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

[Flags]
internal enum MovementState
{
    Sneaking = 1, Sprinting = 2, Walking = 4, Moving = 8, Swimming = 16, Climbing = 32,
    Flying = 64, Gliding = 128, Falling = 256, OnGround = 512, Mounted = 1024, Sitting = 2048
}

internal static class MovementConditions
{
    internal static MovementState Key(JObject obj) => (obj["key"] as JValue)?.Value switch
    {
        "sneaking" => MovementState.Sneaking,
        "sprinting" => MovementState.Sprinting,
        "walking" => MovementState.Walking,
        "moving" => MovementState.Moving,
        "swimming" => MovementState.Swimming,
        "climbing" => MovementState.Climbing,
        "flying" => MovementState.Flying,
        "gliding" => MovementState.Gliding,
        "falling" => MovementState.Falling,
        "onGround" => MovementState.OnGround,
        "mounted" => MovementState.Mounted,
        "sitting" => MovementState.Sitting,
        _ => throw AuraValidationException.ForField(obj, "key", "A supported movement state")
    };

    internal static MovementState Mask(Condition[] conditions)
    {
        MovementState mask = 0;
        foreach (var condition in conditions) mask |= condition.MovementMask;
        return mask;
    }

    // VS fills CurrentControls for client animations. Server controls and motion
    // distinguish holding a direction against a wall from actual displacement.
    internal static MovementState Read(EntityAgent host)
    {
        var controls = host.ServerControls;
        var motion = host.Pos.Motion;
        MovementState state = 0;
        if (motion.LengthSq() > 0.00001) state |= MovementState.Moving;
        if (host.OnGround) state |= MovementState.OnGround;
        if (host.MountedOn != null) return state | MovementState.Mounted;
        if (controls.FloorSitting) return state | MovementState.Sitting;
        if (host.Swimming) state |= MovementState.Swimming;
        if (controls.IsClimbing) state |= MovementState.Climbing;
        if (controls.Gliding) state |= MovementState.Gliding;
        else if (controls.IsFlying || host is EntityPlayer { Player.WorldData.FreeMove: true })
            state |= MovementState.Flying;
        if ((state & (MovementState.Swimming | MovementState.Climbing | MovementState.Flying | MovementState.Gliding)) != 0)
            return state;
        if (!host.OnGround && !host.FeetInLiquid && motion.Y < -0.05) state |= MovementState.Falling;
        if (controls.Sneak) state |= MovementState.Sneaking;
        else if (controls.TriesToMove)
        {
            if (controls.Sprint) state |= MovementState.Sprinting;
            else if (host.OnGround && motion.X * motion.X + motion.Z * motion.Z > 0.00001)
                state |= MovementState.Walking;
        }
        return state;
    }
}

internal sealed partial class Effects
{
    // The position tracker shares one deadline with other inputs on this host.
    // Sample even when the block position stays fixed, e.g. a crouch in place.
    private sealed class MovementWatch : IDisposable
    {
        private readonly Effects runtime;
        private readonly EntityAgent host;
        private readonly PositionTracker.Subscription listener;
        private Effect[] members = [];
        private MovementState pending;
        internal MovementState Last { get; private set; }

        internal MovementWatch(Effects runtime, EntityAgent host, long now)
        {
            this.runtime = runtime;
            this.host = host;
            Last = MovementConditions.Read(host);
            listener = runtime.Positions.Subscribe(host, now, 100, PositionChange.None, Sample);
            listener.EverySample = true;
        }

        internal void Add(Effect effect, bool restoring)
        {
            // A new grant samples immediately. It may see a change and reversal
            // between successive scheduled samples that older grants never saw.
            if (!restoring && effect.Environment is {} sample)
            {
                var initial = members.Length == 0 ? Last : MovementConditions.Read(host);
                pending |= (Last ^ initial) & effect.Definition.MovementMask;
                sample.Movement = initial;
            }
            members = [..members, effect];
        }

        internal bool Remove(Effect effect)
        {
            members = Array.FindAll(members, e => e != effect);
            return members.Length == 0;
        }

        private void Sample(long now, BlockPosition position, PositionChange changes)
        {
            var current = MovementConditions.Read(host);
            var changed = (Last ^ current) | pending;
            Last = current;
            pending = 0;
            if (changed == 0) return;
            // Membership changes replace the array. Rechecks may remove other grants.
            foreach (var effect in members)
            {
                if (listener.Removed) break;
                if ((changed & effect.Definition.MovementMask) == 0 || effect.Environment == null) continue;
                effect.Environment.Movement = current;
                runtime.Recheck(effect);
            }
        }

        public void Dispose() => listener.Dispose();
    }
}
