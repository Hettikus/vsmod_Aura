using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

internal sealed partial class Effects
{
    internal bool VelocityFallDamage { get; set; } = true;
}

internal static class FallDamage
{
    // At 60 Hz downward speed follows v[n+1] = r * ((1 + .015/60) * v[n] + .37).
    // Freeze the reference at vanilla gravity, even when an effect changes the actual fall.
    private static readonly double Drag = Math.Pow(.983, 33d / 60);
    private static readonly double Ratio = Drag * (1 + .015 / 60);
    private static readonly double Terminal = .37 * Drag / (1 - Ratio);
    private const double Join = 39.8;
    private static readonly double LogScale = -Terminal / (60 * Math.Log(Ratio));
    private static readonly double Linear = -Ratio / (60 * (1 - Ratio)) + Ratio / 120;
    private static readonly double JoinSlope = LogScale / (Terminal - Join) + Linear;
    private static readonly double JoinHeight = Inverse(Join);

    // Invert the geometric velocity sequence and sum its travel. The landing sample is
    // from before the collision tick, so include half the next tick's displacement.
    private static double Inverse(double v) =>
        -LogScale * Math.Log(1 - v / Terminal) + Linear * v + .37 * Drag / 120;

    internal static double EquivalentHeight(double speed) =>
        speed <= 0 ? 0 : speed < Join ? Inverse(speed) : JoinHeight + (speed - Join) * JoinSlope;

    internal static void BeforeLanding(EntityBehaviorHealth __instance, ref Vec3d __0, double __1)
    {
        if (!GameHooks.UseVelocityFallDamage) return;
        var entity = __instance.entity;
        if (entity.World?.Side != EnumAppSide.Server || !entity.Properties.FallDamage ||
            entity is EntityAgent agent && agent.ServerControls.Gliding || !double.IsFinite(__1)) return;

        // Only change the argument of this health callback. Other behaviors receive
        // the original contact position. Vanilla retains its thresholds and damage pipeline.
        double height = EquivalentHeight(-60 * __1);
        __0 = new Vec3d(__0.X, entity.Pos.Y + height, __0.Z);
    }
}
