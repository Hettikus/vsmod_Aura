using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent;

namespace Aura;

internal sealed class Deflect : IAuraOperation
{
    public void Configure(JObject settings, bool periodic)
    {
        if (settings.Count != 1 || periodic) throw new ArgumentException("deflect takes no operation parameters");
    }
}

internal sealed record HitRule(string Attack, float Chance, Period? Cooldown, int? Charges, int Priority,
    float Minimum, float Maximum, List<EnumDamageType>? Types)
{
    internal static HitRule Read(JToken trigger, JToken? charges)
    {
        if (trigger is not JObject obj || obj.Properties().Any(p => p.Name is not
            ("type" or "attackType" or "chance" or "cooldown" or "priority" or "minimumDamage" or "maximumDamage" or "damageTypes")))
            throw AuraValidationException.At(trigger,"Supported onHitReceived fields");
        string attack = (string?)obj["attackType"] ?? "any";
        float Number(string key, float fallback) => obj[key] is {} token ? Definition.Number(token) : fallback;
        float min = Number("minimumDamage", 0), max = Number("maximumDamage", float.MaxValue), chance = Number("chance", 1);
        if (chance is < 0 or > 1) throw AuraValidationException.ForField(obj, "chance", "A probability from 0 to 1");
        if (charges != null && (charges.Type != JTokenType.Integer || !int.TryParse(charges.ToString(), out int count) || count <= 0))
            throw AuraValidationException.At(charges, "A positive integer charge count");
        if (attack is not ("any" or "melee" or "projectile") || min < 0 || max < min ||
            obj["priority"] is { Type: not JTokenType.Integer } ||
            obj["damageTypes"] is not (null or JArray { Count: > 0 }) ||
            obj["cooldown"] is not (null or JObject { Count: 2 }))
            throw AuraValidationException.At(trigger, "Valid attack filters, cooldown and priority");
        var types = obj["damageTypes"] is JArray names ? DamageModifier.ParseTypes(names) : null;
        if (types?.Contains(EnumDamageType.Heal) == true) throw new ArgumentException("Healing is not an attack");
        return new(attack, chance, obj["cooldown"] is {} cd ? Definition.ReadPeriod(cd) : null,
            (int?)charges, (int?)obj["priority"] ?? 0, min, max, types);
    }

    internal bool Matches(bool projectile, float damage, EnumDamageType type) =>
        (Attack == "any" || (Attack == "projectile") == projectile) &&
        damage >= Minimum && damage <= Maximum && (Types == null || Types.Contains(type));
}

// The item owns wearer budgets. A zero balance remains on the coating across unequip and transfer.
internal sealed class HitBudget
{
    internal static string ChildKey(int index) => "hit" + index;
    internal int Spent;
    internal long Until;
    internal long Interval;
    internal static ITreeAttribute? ItemRow(StorageLink? link) => link is { Wearer: true } ?
        link.Owner.GetTreeAttribute(EffectStorage.Key)?.GetTreeAttribute("effects")?.GetTreeAttribute(link.Id) : null;

    internal static HitBudget? Load(Definition def, ITreeAttribute? row, StorageLink? link, Func<Calendar> calendar)
    {
        if (def.Hit == null) return null;
        if (link?.Wearer == true) row = ItemRow(link)?.GetTreeAttribute(ChildKey(link.Child));
        return new() {
            Spent = row?.GetInt("spent") ?? 0, Until = row?.GetLong("cooldownUntil") ?? 0,
            Interval = row?.TryGetLong("cooldownMs") ?? def.Hit.Cooldown?.Resolve(calendar()) ?? 0
        };
    }

    internal void Write(ITreeAttribute row)
    {
        row.SetInt("spent", Spent);
        row.SetLong("cooldownUntil", Until);
        row.SetLong("cooldownMs", Interval);
    }
}

// Scope bookkeeping to the health delegate chain. Nested damage gets its own frame.
internal sealed class IncomingHit(Effects runtime, Entity host, DamageSource source, List<Effect> candidates)
{
    [ThreadStatic] private static IncomingHit? current;
    internal ItemStack? Armor;
    internal bool GearImmune, PersonalImmune;

    internal static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(EntityBehaviorHealth), "ApplyOnDamageDelegates"),
            prefix: new HarmonyMethod(typeof(IncomingHit), nameof(Begin)),
            postfix: new HarmonyMethod(typeof(IncomingHit), nameof(Finish)),
            finalizer: new HarmonyMethod(typeof(IncomingHit), nameof(Restore)));

    private static void Begin(EntityBehaviorHealth __instance, DamageSource __0, ref float __1, out IncomingHit? __state)
    {
        __state = current;
        current = GameHooks.ServerRuntime?.BeginHit(__instance.entity, __0, __1);
    }

    private static void Restore(IncomingHit? __state) => current = __state;

    private static void Finish(ref float __1, IncomingHit? __state)
    {
        var hit = current;
        current = __state;
        if (__1 > 0 && hit != null && hit.Resolve()) __1 = 0;
    }

    internal static void Wear(ItemSlot slot)
    {
        if (current != null && slot is ItemSlotCharacter { Type: EnumCharacterDressType.ArmorHead
            or EnumCharacterDressType.ArmorBody or EnumCharacterDressType.ArmorLegs })
            current.Armor = slot.Itemstack;
    }

    internal static bool Defer(Entity target, DamageSource damage, bool equipment) =>
        current?.Capture(target, damage, equipment) == true;

    private bool Capture(Entity target, DamageSource damage, bool equipment)
    {
        if (target != host || damage != source) return false;
        if (equipment) GearImmune = true;
        else PersonalImmune = true;
        return true;
    }

    internal bool Resolve()
    {
        if (GearImmune) return true;
        foreach (var e in candidates)
        {
            if (e.Link?.Worn == true)
            {
                if (Armor == null || !ReferenceEquals(e.Link.Stack, Armor)) continue;
            }
            else if (PersonalImmune) return true;
            if (runtime.Attempt(e)) return true;
        }
        return PersonalImmune;
    }
}

internal sealed partial class Effects
{
    // Build the ordered list when active effects change, never on a projectile's hot path.
    private readonly Dictionary<Entity, Effect[]> reactions = new();
    private void SyncHits(Entity host, Effect[] entries)
    {
        if (!Array.Exists(entries, static e => e.Definition.Hit != null && e.Count > 0))
        {
            reactions.Remove(host);
            return;
        }
        reactions[host] = entries.Where(e => e.Definition.Hit != null && e.Count > 0)
            .OrderByDescending(e => e.Link?.Worn == true)
            .ThenByDescending(e => e.Definition.Hit!.Priority).ThenBy(e => e.Order).ToArray();
    }

    internal IncomingHit? BeginHit(Entity host, DamageSource source, float damage)
    {
        if (Disabled || !(damage > 0) || source.Type == EnumDamageType.Heal || source.Duration > TimeSpan.Zero ||
            source.Source is not (EnumDamageSource.Player or EnumDamageSource.Entity) ||
            source.SourceEntity == null || host.World?.Side == EnumAppSide.Client || !reactions.TryGetValue(host, out var ordered)) return null;
        bool projectile = source.SourceEntity is IProjectile;
        if (!projectile && source.SourceEntity is not EntityAgent) return null;
        long now = Time;
        List<Effect>? list = null;
        foreach (var e in ordered)
            if (e.Definition.Hit is {} rule && e.Count > 0 && e.PausedAt == null && !e.Expired(now) &&
                e.Budget!.Until <= now && rule.Matches(projectile, damage, source.Type))
                (list ??= []).Add(e);
        return list == null ? null : new(this, host, source, list);
    }

    // Only inspect the parent on the last attempt. Suppressed and conditional
    // siblings still count, even when they have no active instance on this wearer.
    private static bool Exhausted(ITreeAttribute row)
    {
        var parent = JObject.Parse(row.GetString("spec")!);
        if (parent["operations"] is JArray { Count: > 0 } ||
            parent["wearerEffects"] is not JArray children) return false;
        for (int i = 0; i < children.Count; i++)
        {
            if ((int?)children[i]["charges"] is not int limit) return false;
            int spent = row.GetTreeAttribute(HitBudget.ChildKey(i))?.GetInt("spent") ?? 0;
            if (spent < limit) return false;
        }
        return true;
    }

    internal bool Attempt(Effect e)
    {
        long now = Time;
        if (!Present(e) || e.Count <= 0 || e.Expired(now) || e.PausedAt != null || e.ChargesLeft <= 0 ||
            e.Budget is not {} budget || budget.Until > now) return false;
        float chance = e.Definition.Hit!.Chance;
        bool success = chance >= 1 || (chance > 0 && Random.Shared.NextDouble() < chance);
        if (e.ChargesLeft != null) budget.Spent++;
        budget.Until = now + Math.Min(long.MaxValue - now, budget.Interval);
        var link = e.Link;
        bool changed = e.ChargesLeft != null || budget.Interval > 0;
        var row = changed ? HitBudget.ItemRow(link) : null;
        if (row != null) budget.Write(row.GetOrAddTreeAttribute(HitBudget.ChildKey(link!.Child)));
        var change = new EffectChange(e.Host, success ? "triggered" : "attempted", e.Snapshot(now));
        if (e.ChargesLeft == 0)
        {
            RemoveInstance(e.Host, e.Id, "depleted");
            // A provider may have replaced the coating in its depletion callback.
            if (row != null && ReferenceEquals(row, HitBudget.ItemRow(link)) && Exhausted(row))
                new EffectStorage(this, link!.Owner, e.Origin!, link.Dirty!, _ => {}, null, link.Stack).Remove(link.Id);
        }
        else if (changed) Store(e);
        if (row != null && ReferenceEquals(row, HitBudget.ItemRow(link))) link!.Dirty?.Invoke();
        notify(change);
        return success;
    }
}
