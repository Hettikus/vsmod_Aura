using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

internal sealed partial class Effects
{
    internal const string ArrowBreakageStat = "arrowBreakageReduction";

    internal void ApplyArrowBreakage(IProjectile projectile)
    {
        if (Disabled || projectile.FiredBy is not {} shooter || projectile.ProjectileStack is not {} arrow)
            return;
        // 1.22 bows accept arrow-* items. 1.23 also accepts tagged ammunition.
        if (arrow.Item is not ItemArrow && projectile.WeaponStack?.Item is not ItemBow &&
            arrow.Collectible?.Code?.Path.StartsWith("arrow-", StringComparison.Ordinal) != true) return;

        // EntityStats starts at 1. The item contribution starts at zero.
        double bonus = shooter.Stats.GetBlended(ArrowBreakageStat) - 1d;
        if (arrow.Attributes?.HasAttribute(EffectStorage.Key) == true)
            bonus += ItemModifiers.Value(arrow, ArrowBreakageStat, 0, clock(), Generation, catalog);
        if (bonus == 0 || !double.IsFinite(bonus)) return;

        // VS has already converted breakage to survival. Preserve changes made by the launcher.
        projectile.DropOnImpactChance = (float)Math.Clamp(projectile.DropOnImpactChance + bonus, 0, 1);
    }
}
