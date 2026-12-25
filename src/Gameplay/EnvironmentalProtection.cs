using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace Aura;

// One subscription per active contribution. Compiled operations can be shared by links.
internal abstract class Protection : IAuraOperation
{
    private readonly Dictionary<string, Action> subscriptions = new();
    public virtual void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("Protection requires whileEnabled and only an operation type");
    }

    internal abstract bool Supports(Entity host);
    protected abstract Action Subscribe(Entity host, float magnitude, bool equipment);

    public void Activate(EffectContext context)
    {
        if (!subscriptions.ContainsKey(context.Key))
            subscriptions.Add(context.Key, Subscribe(context.Host, context.MagnitudeFactor, context.Equipment));
    }

    public void Deactivate(EffectContext context)
    {
        if (subscriptions.Remove(context.Key, out var unsubscribe)) unsubscribe();
    }
}

// Resolve the active set once so opposite effects never fight over the oxygen listener.
internal sealed class OxygenDeprivation : IAuraOperation
{
    private const string Key = "aura:airless";

    public void Configure(JObject settings, bool periodic)
    {
        if (periodic || settings.Count != 1)
            throw new ArgumentException("oxygenDeprivation takes only its type and requires whileEnabled");
    }

    private static bool Exempt(Entity host) => host is EntityPlayer player &&
        player.Player?.WorldData?.CurrentGameMode is EnumGameMode.Creative or EnumGameMode.Spectator;

    // Vanilla rechecks the surroundings on both sides. Leave the reserve,
    // depletion, recovery and suffocation damage entirely to the game.
    internal static void BeforeSetAir(EntityBehaviorBreathe __instance, ref bool __0)
    {
        if (__0 && __instance.entity.WatchedAttributes.GetBool(Key) && !Exempt(__instance.entity))
            __0 = false;
    }

    internal static void Sync(Entity host, bool deprived, bool water)
    {
        var attrs = host.WatchedAttributes;
        bool block = deprived && !water;
        if (attrs.GetBool(Key) == block) return;
        if (block) attrs.SetBool(Key, true);
        else attrs.RemoveAttribute(Key);
        if (host.GetBehavior<EntityBehaviorBreathe>() is not {} breath) return;
        if (block)
        {
            if (!Exempt(host)) breath.HasAir = false;
        }
        else if (host is not EntityPlayer player || player.Player?.WorldData != null)
        {
            breath.Check();
            if (water) WaterBreathing.SupplyAir(host, breath);
        }
    }
}

internal sealed class WaterBreathing : Protection
{
    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorBreathe>() != null;

    // Match the eye position and liquid surface test in EntityBehaviorBreathe.Check.
    private static bool Submerged(Entity host)
    {
        var p = host.Pos;
        double y = p.Y + (host.Swimming ? host.Properties.SwimmingEyeHeight : host.Properties.EyeHeight);
        var pos = new BlockPos((int)(p.X + host.LocalEyePos.X), (int)y,
            (int)(p.Z + host.LocalEyePos.Z), p.Dimension);
        var block = host.World.BlockAccessor.GetBlock(pos, BlockLayersAccess.FluidOrSolid);
        return block.IsLiquid() && block.BlockMaterial == EnumBlockMaterial.Water && block.LiquidLevel / 7f > y % 1;
    }

    internal static void SupplyAir(Entity host, EntityBehaviorBreathe breath)
    {
        if (!breath.HasAir && Submerged(host)) breath.HasAir = true;
    }

    protected override Action Subscribe(Entity host, float magnitude, bool equipment)
    {
        var breath = host.GetBehavior<EntityBehaviorBreathe>()!;
        void Supply() => SupplyAir(host, breath);
        Supply();
        host.WatchedAttributes.RegisterModifiedListener("oxygen", Supply);
        return () =>
        {
            host.WatchedAttributes.UnregisterListener(Supply);
            // The vanilla player check requires an online player during teardown.
            if (host is not EntityPlayer player || host.World.PlayerByUid(player.PlayerUID)?.WorldData != null)
                breath.Check();
        };
    }
}

internal sealed class PreventFreezing : Protection
{
    internal override bool Supports(Entity host) => host.GetBehavior<EntityBehaviorBodyTemperature>() != null;

    internal static float FilterCold(float damage, DamageSource source) =>
        source.Source == EnumDamageSource.Weather && source.Type == EnumDamageType.Frost ? 0 : damage;

    protected override Action Subscribe(Entity host, float magnitude, bool equipment)
    {
        var temperature = host.GetBehavior<EntityBehaviorBodyTemperature>()!;
        var health = host.GetBehavior<EntityBehaviorHealth>();
        void Warm()
        {
            if (temperature.CurBodyTemperature < temperature.NormalBodyTemperature)
                temperature.CurBodyTemperature = temperature.NormalBodyTemperature;
        }
        Warm();
        host.WatchedAttributes.SetFloat("freezingEffectStrength", 0);
        host.WatchedAttributes.RegisterModifiedListener("bodyTemp", Warm);
        // Existing cold exposure can still deal damage before the next temperature update.
        if (health != null) health.onDamaged += FilterCold;
        return () =>
        {
            host.WatchedAttributes.UnregisterListener(Warm);
            if (health != null) health.onDamaged -= FilterCold;
        };
    }
}

internal sealed partial class EntityModifiers
{
    internal static void PatchOxygen(Harmony harmony)
    {
        harmony.Patch(AccessTools.PropertySetter(typeof(EntityBehaviorBreathe), nameof(EntityBehaviorBreathe.HasAir)),
            prefix: new HarmonyMethod(typeof(OxygenDeprivation), nameof(OxygenDeprivation.BeforeSetAir)));

    }
}
