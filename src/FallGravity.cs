using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

internal static class FallGravity
{
    internal const string Key = "aura:fallGravity";

    internal static void Publish(Entity host, float factor = 1)
    {
        var attrs = host.WatchedAttributes;
        if (factor == 1)
        {
            if (attrs.HasAttribute(Key)) attrs.RemoveAttribute(Key);
        }
        else if (attrs.GetFloat(Key, 1) != factor) attrs.SetFloat(Key, factor);
    }

    internal static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PModuleGravity), nameof(PModuleGravity.DoApply)),
            prefix: new HarmonyMethod(typeof(FallGravity), nameof(BeforeGravity)) { priority = Priority.Last });

    // In both supported versions this module uses dt only for the vertical gravity increment.
    // Changing its local argument leaves the incoming velocity and all other modules untouched.
    private static void BeforeGravity(ref float __0, Entity __1, EntityPos __2, EntityControls __3)
    {
        if (__1.OnGround || __2.Motion.Y > 0 || __1.FeetInLiquid || __1.Swimming ||
            __3.IsClimbing || __3.IsFlying || __3.Gliding) return;
        __0 *= __1.WatchedAttributes.GetFloat(Key, 1);
    }
}
