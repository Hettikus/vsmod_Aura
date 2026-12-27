using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

// The vanilla health method wraps the delegate pipeline and the HP write. A frame belongs to
// exactly one call, even if an unrelated mod starts another damage event inside a delegate.
internal sealed class CombatFrame
{
    [ThreadStatic] private static CombatFrame? current;
    internal static CombatFrame? For(Entity host, DamageSource source) =>
        current?.Host == host && current.Source == source ? current : null;

    internal required Entity Host;
    internal required DamageSource Source;
    internal required Effects Runtime;
    internal Entity? Attacker;
    internal float Before, Raw, Damage;
    internal ItemStack? Armor, Weapon;
    internal ItemSlot? Slot;
    internal bool Blocked, Deflected, Resolved, Lethal, Triggered;
    internal EventData Data(Entity? other, float damage, float health) =>
        new(other,Source,Raw,damage,Math.Clamp(Before-health,0,Math.Max(0,Before)),Math.Max(0,health-Before),
            Armor:Armor,Weapon:Slot,WeaponStack:Weapon);

    internal static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorHealth),nameof(EntityBehaviorHealth.OnEntityReceiveDamage)),
            prefix:new HarmonyMethod(typeof(CombatFrame),nameof(Begin)),
            postfix:new HarmonyMethod(typeof(CombatFrame),nameof(End)),
            finalizer:new HarmonyMethod(typeof(CombatFrame),nameof(Restore)));

    internal static void PatchShield(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ModSystemWearableStats),"applyShieldProtection"),
            postfix:new HarmonyMethod(typeof(CombatFrame),nameof(Shield)));

    private static void Shield(IPlayer __0, float __1, DamageSource __2, float __result)
    {
        if (__result < __1 && current is {} frame && frame.Host == __0.Entity && frame.Source == __2)
            frame.Blocked = true;
    }

    private static void Begin(EntityBehaviorHealth __instance, DamageSource __0, float __1, out CombatFrame? __state)
    {
        __state = current;
        current = GameHooks.ServerRuntime?.ObserveCombat(__instance,__0,__1);
    }
    private static void Restore(CombatFrame? __state) => current = __state;

    internal static void Wear(ItemSlot slot)
    {
        if (current != null) current.Armor = slot.Itemstack;
    }

    internal static void ResolvedDamage(DamageSource source, float damage, bool deflected)
    {
        if (current is not {} frame || frame.Source != source) return;
        frame.Deflected = deflected;
        frame.Resolved = true;
        frame.Damage = damage;
    }

    private static void End(EntityBehaviorHealth __instance, float __1, CombatFrame? __state)
    {
        var frame = current;
        current = __state;
        if (frame is not { Resolved:true }) return;
        // Condition callbacks can heal during the HP write. A subsequent heal must
        // not erase the damage event or change the amount available to lifesteal.
        float hp = frame.Source.Type == EnumDamageType.Heal ? __instance.Health : Math.Max(0,frame.Before - __1);
        frame.Runtime.AfterDamage(frame,__1,hp,__instance.Health);
    }
}

internal sealed partial class Effects
{
    private bool notifyingCombat;

    private void PublishCombat(CombatSignal signal, AuraCombatContext? context)
    {
        if (context == null || signal.Empty || notifyingCombat || Disabled) return;
        notifyingCombat = true;
        try { signal.Publish(context,error); }
        finally { notifyingCombat = false; }
    }

    internal CombatFrame? ObserveCombat(EntityBehaviorHealth health, DamageSource source, float amount)
    {
        if (Disabled || (eventIndex.Count == 0 && catalog.Combat.Empty && catalog.Kills.Empty) ||
            source == null || !(amount > 0) || source.Source == EnumDamageSource.Revive ||
            health.entity.World?.Side == EnumAppSide.Client) return null;
        var target = health.entity;
        var attacker = source.GetCauseEntity();
        if (attacker == target || attacker is IProjectile) attacker = null;
        if (!eventIndex.ContainsKey(target) && (attacker == null || !eventIndex.ContainsKey(attacker)) &&
            !catalog.Combat.Observed(target,attacker) && !catalog.Kills.Observed(target,attacker)) return null;
        var slot = source.SourceEntity is EntityAgent && attacker is EntityPlayer player && player.Player != null
            ? player.RightHandItemSlot : null;
        return new() { Runtime=this,Host=target,Source=source,Attacker=attacker,Before=health.Health,Raw=amount,
            Slot=slot,Weapon=slot?.Itemstack,Triggered=depth>0 };
    }

    internal void AfterDamage(CombatFrame frame, float amount, float hp, float? observedHealth = null)
    {
        var host = frame.Host;
        var attacker = frame.Attacker;
        var data = frame.Data(attacker,Math.Max(0,amount),hp);
        if (catalog.HasCombatReactions || catalog.Combat.Observed(host,attacker))
            data = data with { Combat = new(host,data,frame,frame.Lethal,frame.Triggered,observedHealth ?? hp) };
        if (frame.Source.Type == EnumDamageType.Heal)
        {
            if (data.Healing > 0) Fire(host,"onHealReceived",data);
            PublishCombat(catalog.Combat,data.Combat);
            return;
        }
        var dealt = data with { Other=host };
        if (attacker != null && frame.Source.SourceEntity is EntityAgent or IProjectile)
            Fire(attacker,"onAttack",dealt);
        if (frame.Blocked) Fire(host,"onBlock",data);
        if (frame.Deflected) Fire(host,"onDeflect",data);
        if (data.Lost > 0 && amount > 0)
        {
            Fire(host,"onDamageReceived",data);
            if (attacker != null) Fire(attacker,"onDamageDealt",dealt);
        }
        PublishCombat(catalog.Combat,data.Combat);
    }

    internal void CombatDeath(Entity host, DamageSource? cause)
    {
        if (Disabled) return;
        var frame = cause == null ? null : CombatFrame.For(host,cause);
        if (frame != null) frame.Lethal = true;
        if (eventIndex.Count == 0 && catalog.Kills.Empty) return;
        Entity? killer = cause?.GetCauseEntity();
        if (killer == host || killer is IProjectile) killer = null;
        var data = frame?.Data(killer,frame.Damage,0) ?? new EventData(killer,cause);
        if (catalog.HasCombatReactions || catalog.Kills.Observed(host,killer))
            data = data with { Combat = new(host,data,frame,true,frame?.Triggered ?? depth>0,frame == null ? null : 0) };
        Fire(host,"onDeath",data);
        if (killer != null) Fire(killer,"onKill",data with { Other=host });
        PublishCombat(catalog.Kills,data.Combat);
    }
}
