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
    float Minimum, float Maximum, List<EnumDamageType>? Types, EntityFilter? Participant=null, bool ConsumeHost=false)
{
    internal static HitRule Read(JToken trigger, JToken? charges, bool reaction = false, bool wearer = false)
    {
        if (trigger is not JObject obj || !reaction && obj.Properties().Any(p => p.Name is not
            ("type" or "attackType" or "chance" or "cooldown" or "priority" or "minimumDamage" or "maximumDamage" or "damageTypes" or "consumeHost") && !EntityFilter.IsField(p.Name)))
            throw AuraValidationException.At(trigger,"Supported onHitReceived fields");
        if (obj["consumeHost"] is { Type: not JTokenType.Boolean })
            throw AuraValidationException.ForField(obj,"consumeHost","A boolean");
        bool consume = (bool?)obj["consumeHost"] ?? false;
        if (consume && (!wearer || (string?)obj["type"] is "onApply" or "onExpire" or "onRemove" or "onDeplete" or "onCleanse"))
            throw AuraValidationException.ForField(obj,"consumeHost","A live item reaction inside wearerEffects");
        if (consume && charges != null)
            throw AuraValidationException.At(charges,"Omit charges when the item stack supplies the uses");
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
            (int?)charges, (int?)obj["priority"] ?? 0, min, max, types, EntityFilter.Read(obj),consume);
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
    private HitBudget[] others = [];
    internal HitBudget At(int index) => index == 0 ? this : others[index - 1];
    internal long LastDeadline => others.Length == 0 ? Until : Math.Max(Until,others.Max(b => b.Until));
    internal void Shift(long anchor, long elapsed)
    {
        if (Until > anchor) Until = checked(Until + elapsed);
        foreach (var b in others) b.Shift(anchor, elapsed);
    }
    internal static void ShiftSaved(ITreeAttribute row, long anchor, long elapsed)
    {
        if (row.GetLong("cooldownUntil") > anchor)
            row.SetLong("cooldownUntil", checked(row.GetLong("cooldownUntil") + elapsed));
        if (row.GetTreeAttribute("reactions") is {} extra)
            foreach (var (_,child) in extra)
                if (child is ITreeAttribute slot) ShiftSaved(slot,anchor,elapsed);
    }
    internal void Carry(HitBudget old, Definition previous, Definition next)
    {
        Spent = old.Spent;
        for (int i = 0; i <= Math.Min(others.Length,old.others.Length); i++)
        {
            At(i).Until = old.At(i).Until;
            if (previous.Rule(i).Cooldown == next.Rule(i).Cooldown) At(i).Interval = old.At(i).Interval;
        }
    }
    internal static ITreeAttribute? ItemRow(StorageLink? link) => link is { Wearer: true } ?
        link.Owner.GetTreeAttribute(EffectStorage.Key)?.GetTreeAttribute("effects")?.GetTreeAttribute(link.Id) : null;

    internal static HitBudget? Load(Definition def, ITreeAttribute? row, StorageLink? link, Func<Calendar> calendar)
    {
        if (def.RuleCount == 0) return null;
        if (link?.Wearer == true) row = ItemRow(link)?.GetTreeAttribute(ChildKey(link.Child));
        HitBudget Read(int index, ITreeAttribute? data) => new() {
            Spent = data?.GetInt("spent") ?? 0, Until = data?.GetLong("cooldownUntil") ?? 0,
            Interval = data?.TryGetLong("cooldownMs") ?? def.Rule(index).Cooldown?.Resolve(calendar()) ?? 0
        };
        var first = Read(0,row);
        if (def.RuleCount > 1)
        {
            first.others = new HitBudget[def.RuleCount - 1];
            for (int i=1;i<def.RuleCount;i++)
                first.others[i-1] = Read(i,row?.GetTreeAttribute("reactions")?.GetTreeAttribute(ChildKey(i)));
        }
        return first;
    }

    internal void Write(ITreeAttribute row)
    {
        if (others.Length > 0)
        {
            var slots = new TreeAttribute();
            for (int i=0;i<others.Length;i++) others[i].Write(slots.GetOrAddTreeAttribute(ChildKey(i+1)));
            row["reactions"] = slots;
        }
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
    internal bool GearImmune, PersonalImmune, Deflected;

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

    private static void Finish(EntityBehaviorHealth __instance, DamageSource __0, ref float __1, IncomingHit? __state)
    {
        var hit = current;
        current = __state;
        if (__1 > 0 && !(__0.Type == EnumDamageType.Heal && __0.Source == EnumDamageSource.Revive))
            __1 = DamageReduction.Adjust(__instance.entity, __0.Type, __1);
        if (__1 > 0 && hit != null && hit.Resolve()) __1 = 0;
        CombatFrame.ResolvedDamage(__0,__1,hit?.Deflected == true);
    }

    internal static void Wear(ItemSlot slot)
    {
        if (slot is ItemSlotCharacter { Type: EnumCharacterDressType.ArmorHead
            or EnumCharacterDressType.ArmorBody or EnumCharacterDressType.ArmorLegs })
        {
            if (current != null) current.Armor = slot.Itemstack;
            CombatFrame.Wear(slot);
        }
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
            if (runtime.Attempt(e)) return Deflected = true;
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
                e.Budget!.Until <= now && rule.Matches(projectile, damage, source.Type) &&
                (rule.Participant is not {} filter || source.GetCauseEntity() is {} other && other!=host &&
                    other is not IProjectile && filter.Matches(other)))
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

    private ItemSlot? ConsumptionSlot(Effect e)
    {
        if (e.Link is not { Wearer:true, Stack:{} stack } link ||
            !ReferenceEquals(link.Owner,stack.Attributes) || !worn.TryGetValue(stack,out var owner) ||
            link.Owner.GetTreeAttribute(EffectStorage.Key)?.GetLong("generation") != Generation ||
            HitBudget.ItemRow(link) is not {} row || row.GetLong("order") != link.Application ||
            !row.GetBool("enabled")) return null;
        return owner.Gear.ConsumableSlot(owner.Index,e,stack);
    }

    internal bool Attempt(Effect e, Reaction? reaction = null, bool transition = false)
    {
        long now = Time;
        if (!Present(e) || (!transition && e.Count <= 0) || e.Expired(now) || e.PausedAt != null || e.ChargesLeft <= 0 ||
            e.Budget is not {} budget) return false;
        int index = reaction == null ? 0 : reaction.Index + (e.Definition.Hit == null ? 0 : 1);
        var slot = budget.At(index);
        if (slot.Until > now) return false;
        var rule = e.Definition.Rule(index);
        var link = e.Link;
        var source = rule.ConsumeHost ? ConsumptionSlot(e) : null;
        if (rule.ConsumeHost && source == null) return false;
        float chance = rule.Chance;
        bool success = chance >= 1 || (chance > 0 && Random.Shared.NextDouble() < chance);
        // Reserve payment before running any actions. Taking the last item can
        // synchronously detach every effect on the stack, including this one.
        if (success && source != null && source.TakeOut(1) is not { StackSize:1 }) return false;
        if (e.ChargesLeft != null) budget.Spent++;
        slot.Until = now + Math.Min(long.MaxValue - now, slot.Interval);
        if (success && source != null)
        {
            if (slot.Interval > 0 && ReferenceEquals(source.Itemstack,link!.Stack) &&
                HitBudget.ItemRow(link) is {} parent && parent.GetLong("order") == link.Application)
                budget.Write(parent.GetOrAddTreeAttribute(HitBudget.ChildKey(link.Child)));
            source.MarkDirty();
            if (!ReferenceEquals(source.Itemstack,link!.Stack)) GearChanged(link.Stack);
            notify(new(e.Host,"triggered",e.Snapshot(now)));
            return true;
        }
        bool changed = e.ChargesLeft != null || slot.Interval > 0;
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
