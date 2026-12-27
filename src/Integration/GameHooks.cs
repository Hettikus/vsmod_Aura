using HarmonyLib;
using Vintagestory.API.Client;
using System.Reflection;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace Aura;

// Harmony patches are shared by both sides in single player. Resolve the side from
// the owning collectible, never from the current thread or the attacking entity.
internal sealed partial class GameHooks : IDisposable
{
    internal static PatchGroups Patches { get; private set; } = new();
    private static readonly object gate = new();
    private static readonly Lazy<AccessTools.FieldRef<CollectibleObject, ICoreAPI>> Api =
        new(() => AccessTools.FieldRefAccess<CollectibleObject, ICoreAPI>("api"));
    private static readonly MethodInfo clone = AccessTools.DeclaredMethod(typeof(object), "MemberwiseClone");
    private static GameHooks? server, client;
    internal static Effects? ServerRuntime => server?.runtime;
    internal static bool UseVelocityFallDamage => server?.runtime is { Disabled: false, VelocityFallDamage: true };
    private readonly Effects? runtime;
    private readonly System.Func<long> clock;
    internal System.Func<HudConfig?>? TooltipSettings;
    internal StatusHud? Hud;
    internal long ClientGeneration = -1;
    private long Generation => runtime?.Generation ?? ClientGeneration;

    internal GameHooks(Effects? runtime, System.Func<long> clock, PatchGroups? groups = null)
    {
        this.runtime = runtime;
        this.clock = clock;
        lock (gate)
        {
            if (server == null && client == null)
            {
                Patches = groups ?? new();
                ItemModifiers.ResetCache();
                try { Patch(Patches); }
                catch { Patches.Remove(); throw; }
            }
            if (runtime == null) client = this;
            else server = this;
        }
    }

    private static void AfterRenderInfo(ItemStack __1,ref ItemRenderInfo __3)
    {
        if (client?.Hud is not {} hud || !hud.Config.EnableContinuousEffects || __3?.ModelRef==null ||
            __1?.Item==null || __1.Attributes?.HasAttribute(EffectStorage.Key)!=true) return;
        hud.ApplyAppearance(__1,__3);
    }

    private static void AfterHeld(EntityShapeRenderer __instance,bool __1,ItemStack __2,ItemRenderInfo __4,
        EntityAgent ___eagent,Matrixf ___ItemModelMat)
    {
        if (__1 || client?.Hud is not {} hud || !hud.Config.EnableContinuousEffects ||
            hud.Config.ContinuousParticleBudget==0 || __4?.ModelRef==null || __4.Transform==null ||
            ___ItemModelMat==null || ___eagent==null || __2?.Item==null ||
            __2.Attributes?.HasAttribute(EffectStorage.Key)!=true) return;
        hud.Held(___eagent,__2,___ItemModelMat,__instance);
    }

    private static void Patch(PatchGroups groups)
    {
        var item = typeof(CollectibleObject);
        var wearable = typeof(CollectibleBehaviorWearable);
        static void Hook(Harmony h, Type type, string name, string? after, string? before = null)
        {
            var target = AccessTools.DeclaredMethod(type, name) ?? throw new MissingMethodException(type.FullName, name);
            h.Patch(target, prefix: before == null ? null : new HarmonyMethod(typeof(GameHooks), before),
                postfix: after == null ? null : new HarmonyMethod(typeof(GameHooks), after));
        }
        void Damage(Harmony h, string? after, string before)
        {
            Hook(h, item, nameof(CollectibleObject.DamageItem), after, before);
            if (wearable.Assembly.GetType("Vintagestory.GameContent.CollectibleBehaviorCombinedArmor") is {} armor)
                Hook(h, armor, "DamageArmor", after, before);
        }
        void Wearable(Action<Type> patch)
        {
            patch(wearable);
            if (wearable.Assembly.GetType("Vintagestory.GameContent.CollectibleBehaviorCombinedStats") is {} stats)
                patch(stats);
        }
        groups.Install("deflection", h =>
        {
            IncomingHit.Patch(h);
            Damage(h, null, nameof(IdentifyArmor));
        });
        groups.Install("reactions",CombatFrame.Patch);
        groups.Install("shieldreaction",CombatFrame.PatchShield);
        groups.Install("heldparticles", h =>
        {
            var render = AccessTools.GetDeclaredMethods(typeof(EntityShapeRenderer))
                .Single(m => m.Name=="RenderItem" && m.GetParameters().Length==5);
            h.Patch(render,postfix:new HarmonyMethod(typeof(GameHooks),nameof(AfterHeld)));
        });
        groups.Install("itemappearance", h => h.Patch(AccessTools.DeclaredMethod(item,nameof(CollectibleObject.OnBeforeRender)),
            postfix:new HarmonyMethod(typeof(GameHooks),nameof(AfterRenderInfo)) { priority=Priority.Last }));
        groups.Install("mapvisibility", MapVisibility.Patch);
        groups.Install("lighting", EntityModifiers.PatchLighting);
        groups.Install("blocklighting", BlockLighting.Patch);
        groups.Install("oxygen", EntityModifiers.PatchOxygen);
        groups.Install("stability", EntityModifiers.PatchStability);
        groups.Install("smithing", SmithingSpeed.Patch);
        groups.Install("stepping", Stepping.Patch);
        groups.Install("climbing", Climbing.Patch);
        groups.Install("groundmovement", GroundMovement.Patch);
        groups.Install("fallgravity", FallGravity.Patch);
        groups.Install("falldamage", h => h.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorHealth), nameof(EntityBehaviorHealth.OnFallToGround)),
            prefix: new HarmonyMethod(typeof(FallDamage), nameof(FallDamage.BeforeLanding))));
        groups.Install("regeneration", h => h.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorHealth), "ApplyRegenAndHunger"),
            prefix: new HarmonyMethod(typeof(GameHooks), nameof(BeforeRegen)),
            finalizer: new HarmonyMethod(typeof(GameHooks), nameof(AfterRegen))));
        groups.Install("hotitems", h => h.Patch(AccessTools.DeclaredMethod(typeof(InventoryBase), nameof(InventoryBase.DropSlotIfHot)),
            prefix: new HarmonyMethod(typeof(GameHooks), nameof(BeforeDropSlotIfHot)) { priority = Priority.Last }));
        // Resolve the private side accessor inside each dependent group. A changed field
        // must never prevent unrelated hooks from initializing.
        void StackGroup(string name, Action<Harmony> install) => groups.Install(name, h =>
        {
            _ = Api.Value;
            install(h);
        });
        StackGroup("itemstats", h =>
        {
            Hook(h,item, nameof(CollectibleObject.GetAttackPower), nameof(Attack));
            Hook(h,item, nameof(CollectibleObject.GetAttackRange), nameof(Range));
            Hook(h,item, nameof(CollectibleObject.GetMiningSpeed), nameof(Mine));
            Hook(h,item, nameof(CollectibleObject.GetToolTier), nameof(Tier));
            Hook(h,item, nameof(CollectibleObject.GetMaxDurability), nameof(Maximum));
            if (item.GetMethod("GetKnockbackStrength", [typeof(ItemStack)]) is {} knockback)
                h.Patch(knockback, postfix:new HarmonyMethod(typeof(GameHooks),nameof(Knockback)));
        });
        StackGroup("wearablestats", h => Wearable(type =>
        {
            Hook(h,type, nameof(CollectibleBehaviorWearable.GetStatModifiers), nameof(WearableStats));
            Hook(h,type, nameof(CollectibleBehaviorWearable.GetMaxWarmth), nameof(Warmth));
        }));
        StackGroup("armorstep", h => Wearable(type =>
            Hook(h,type, nameof(CollectibleBehaviorWearable.GetFootStepSounds), nameof(ArmorSounds))));
        StackGroup("durability", h =>
        {
            Damage(h, nameof(AfterDamage), nameof(BeforeDamage));
            Hook(h,wearable, nameof(CollectibleBehaviorWearable.ChangeCondition), nameof(AfterCondition), nameof(BeforeCondition));
        });
        groups.Install("tooltips", h => Hook(h,typeof(ItemSlot), nameof(ItemSlot.GetStackDescription), nameof(Describe)));
        StackGroup("inventory", h => Hook(h,typeof(ItemSlot), nameof(ItemSlot.MarkDirty), nameof(Dirty)));
    }

    private static void IdentifyArmor(ItemSlot __2) => IncomingHit.Wear(__2);

    private static void Describe(ItemSlot __instance, Vintagestory.API.Client.IClientWorldAccessor __0, ref string __result)
    {
        if (client is not {} hooks || __instance.Itemstack?.Attributes?.GetTreeAttribute(EffectStorage.Key) is not {} root ||
            hooks.TooltipSettings?.Invoke() is not { ShowItemTooltips: true } config) return;
        var c = __0?.Calendar;
        Calendar calendar = c == null ? new(1,24,30,360) :
            new(c.SpeedOfTime * c.CalendarSpeedMul, c.HoursPerDay, c.DaysPerMonth, c.DaysPerYear);
        __result = ItemTooltips.Append(__result, root, hooks.ClientGeneration, hooks.clock(), config, calendar,
            static key =>
            {
                string text = Vintagestory.API.Config.Lang.GetUnformatted(key);
                return text == key ? null : text;
            },__instance.Itemstack.StackSize);
    }

    // Both supported versions multiply HP gain and the corresponding hunger cost
    // by this interval. Restore it even on exceptions, before the next health task.
    private static void BeforeRegen(EntityBehaviorHealth __instance, ref float ___secondsSinceLastUpdate,
        out float? __state)
    {
        __state = null;
        if (server?.runtime is not { Disabled: false } runtime) return;
        float multiplier = runtime.Modifiers.Regeneration(__instance.entity);
        if (multiplier == 1) return;
        __state = ___secondsSinceLastUpdate;
        ___secondsSinceLastUpdate *= multiplier;
    }

    private static void AfterRegen(ref float ___secondsSinceLastUpdate, float? __state)
    {
        if (__state.HasValue) ___secondsSinceLastUpdate = __state.Value;
    }

    // Match vanilla's slot inventory check. Leave temperature, damage and drops
    // entirely to vanilla unless this player has the corresponding permission.
    private static bool BeforeDropSlotIfHot(InventoryBase __instance, ItemSlot __0, IPlayer? __1)
    {
        if (__instance.Api?.Side != EnumAppSide.Server || __0 == null || __0.Empty ||
            server?.runtime is not { Disabled: false } runtime || __1?.Entity is not {} player) return true;
        return !runtime.Modifiers.AllowsHotItem(player, __0.Inventory?.ClassName == "craftinggrid");
    }

    private static GameHooks? For(ItemStack? stack)
    {
        if (stack?.Attributes?.HasAttribute(EffectStorage.Key) != true || stack.Collectible == null) return null;
        var hooks = Api.Value(stack.Collectible)?.Side == EnumAppSide.Client ? client : server;
        return hooks?.runtime?.Disabled == true ? null : hooks;
    }

    private static void Dirty(ItemSlot __instance)
    {
        if (__instance.Itemstack is {} stack) For(stack)?.runtime?.RefreshItem(stack);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (server == this) server = null;
            if (client == this) client = null;
            if (server == null && client == null)
            {
                Patches.Remove();
                Patches = new();
                ItemModifiers.ResetCache();
            }
        }
    }
}
