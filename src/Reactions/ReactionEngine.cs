using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

namespace Aura;

public sealed partial class AuraSystem
{
    /// Register a provider-owned, qualified event during Start, before AssetsLoaded.
    public void RegisterTrigger(string code) => catalog.RegisterTrigger(code);

    /// Raise a registered event for one recipient on the server thread.
    public int FireTrigger(Entity host, string code, Entity? other = null, float value = 0)
    {
        if (!catalog.RegisteredTrigger(code) || !float.IsFinite(value)) throw new ArgumentException("Expected a registered event and finite value");
        EnsureOnline(host);
        return runtime.Fire(host,code,new(Other:other,Value:value));
    }
}

internal readonly record struct EventData(Entity? Other = null, DamageSource? Source = null, float Raw = 0,
    float Damage = 0, float Lost = 0, float Healing = 0, float Value = 0, ItemStack? Armor = null,
    ItemSlot? Weapon = null, ItemStack? WeaponStack = null, AuraCombatContext? Combat = null)
{
    internal float Read(string? input, Effect owner) => input switch
    {
        "event.rawDamage" => Raw, "event.damage" => Damage, "event.healthLost" => Lost,
        "event.healing" => Healing, "event.absorbedDamage" => Math.Max(0,Raw-Damage),
        "event.remainingCharges" => owner.RemainingUses ?? 0, "event.value" => Value, _ => 1
    };
}

internal sealed partial class Effects
{
    private readonly record struct Listener(Effect Owner, Reaction Rule);
    // Replace arrays as a unit. Event handlers may apply, cleanse or replace other effects.
    private readonly Dictionary<Entity,Dictionary<string,Listener[]>> eventIndex = new();
    private void SyncEvents(Entity host, Effect[] entries)
    {
        if (!Array.Exists(entries,e => e.Count > 0 && e.Definition.Reactions.Length > 0))
        {
            eventIndex.Remove(host);
            return;
        }
        var groups = entries.Where(e => e.Count > 0).SelectMany(e => e.Definition.Reactions
            .Where(r => !r.Terminal && r.Kind is not ("onApply" or "onConditionMet" or "onConditionLost" or "onSuppress" or "onResume"))
            .Select(r => new Listener(e,r))).GroupBy(l => l.Rule.Kind)
            .ToDictionary(g => g.Key,g => g.OrderByDescending(l => l.Rule.Filter.Priority).ThenBy(l => l.Owner.Order).ToArray());
        if (groups.Count > 0) eventIndex[host] = groups;
        else eventIndex.Remove(host);
    }

    private readonly HashSet<(string,int)> executed = new();
    private int depth, dispatches;
    private void EndDispatch()
    {
        if (--dispatches == 0) { executed.Clear(); warned = false; }
    }
    internal int MaxReactionDepth = 8;
    private bool warned;

    internal int Fire(Entity host, string kind, EventData data)
    {
        if (Disabled || !eventIndex.TryGetValue(host,out var map) || !map.TryGetValue(kind,out var listeners)) return 0;
        dispatches++;
        try { return DispatchListeners(listeners,kind,data); }
        finally { EndDispatch(); }
    }

    private int DispatchListeners(Listener[] listeners,string kind,EventData data)
    {
        int count = 0;
        foreach (var (e,rule) in listeners)
        {
            if (!Present(e) || e.Count == 0 || !ReferenceEquals(e.Definition.Reactions.ElementAtOrDefault(rule.Index),rule)) continue;
            if (rule.Filter.Participant?.Matches(data.Other)==false) continue;
            if (Reaction.Damage(kind))
            {
                if (kind is "onDamageReceived" or "onDeflect" && e.Link?.Worn == true &&
                    (data.Armor == null || !ReferenceEquals(e.Link.Stack,data.Armor))) continue;
                var filter = rule.Filter;
                if (filter.Attack == "melee" && data.Source?.SourceEntity is not EntityAgent ||
                    filter.Attack == "projectile" && data.Source?.SourceEntity is not IProjectile ||
                    data.Raw < filter.Minimum || data.Raw > filter.Maximum ||
                    filter.Types != null && (data.Source == null || !filter.Types.Contains(data.Source.Type))) continue;
            }
            if (TryReact(e,rule,data)) count++;
        }
        return count;
    }

    private bool TryReact(Effect e, Reaction rule, EventData data)
    {
        if (Disabled || Administrative || e.PausedAt != null || e.Definition.PatchFailure != null ||
            depth > 0 && !rule.AllowTriggered && (Reaction.Damage(rule.Kind) || rule.Kind=="onHealReceived")) return false;
        if (depth >= MaxReactionDepth)
        {
            if (!warned)
            {
                warned = true;
                e.Host.Api?.Logger.Warning("[Aura] Reaction depth limit reached at {0} ({1})",e.Definition.Code,rule.Kind);
            }
            return false;
        }
        bool available = false;
        foreach (var action in rule.Actions)
        {
            available = action.Target switch
            {
                "self" or "host" => true,
                "sourceItem" => data.WeaponStack != null && ReferenceEquals(data.WeaponStack,data.Weapon?.Itemstack),
                _ => data.Other != null
            };
            if (available) break;
        }
        if (!available) return false;
        if (!executed.Add((e.Id,rule.Index))) return false;
        depth++;
        try
        {
            // Terminal handlers run after removal. They cannot spend another attempt.
            if (rule.Terminal)
            {
                bool success = rule.Filter.Chance >= 1 || Random.Shared.NextDouble() < rule.Filter.Chance;
                notify(new(e.Host,success ? "triggered" : "attempted",e.Snapshot(clock())));
                if (!success) return false;
            }
            else if (!Attempt(e,rule,rule.Kind is "onConditionLost" or "onSuppress")) return false;
            foreach (var action in rule.Actions)
            {
                try { ExecuteAction(e, action, data); }
                catch (Exception ex) { error(ex); }
            }
            return true;
        }
        finally { depth--; }
    }

    private void ExecuteAction(Effect owner, ReactionAction action, EventData data)
    {
        if (action.Target == "sourceItem")
        {
            if (data.WeaponStack is not {} stack || data.Weapon is not {} slot || !ReferenceEquals(stack,slot.Itemstack)) return;
            var storage = new EffectStorage(this,stack.Attributes,new("item",stack.Collectible.Code.ToString()),
                () => slot.MarkDirty(),_ => {},null,stack);
            storage.TrySet(new(action.Child!.Code,action.Child));
            return;
        }
        var target = action.Target is "self" or "host" ? owner.Host : data.Other;
        if (target == null) return;
        if (action.Child is {} child)
        {
            Apply(target, catalog.Compile(child), "aura:reaction-" + Guid.NewGuid().ToString("N"),
                owner.Tier,false,owner.Origin);
            return;
        }
        float factor = Response.Scale(data.Read(action.Input,owner),owner.Response.Magnitude);
        switch (action.Instant)
        {
            case IAuraCombatReaction handler when data.Combat != null: handler.React(target,factor,data.Combat); break;
            case ModifyHealth hp when hp.CanApply(target): hp.ApplyReaction(target,factor,owner.Host); break;
            case ModifyHealthPercent percent when percent.CanApply(target): percent.ApplyReaction(target,factor,owner.Host); break;
            case IInstantOperation instant when instant.CanApply(target): instant.ApplyOnce(target,factor); break;
            case ModifyWatchedAttribute write: write.TryApply(target,factor); break;
            case DropAggro aggro: aggro.TryApply(target, true); break;
            case Teleport teleport: teleport.TryApply(target); break;
            case CleanseOperation cleanse: Cleanse(target,cleanse); break;
        }
    }

    private void Lifecycle(Effect e, string reason, bool removed = false)
    {
        if (e.Definition.Reactions.Length == 0) return;
        dispatches++;
        try
        {
            foreach (var rule in e.Definition.LifecycleRules)
            {
                if (removed ? !rule.MatchesRemoval(reason) : rule.Kind != reason) continue;
                if (!removed && (!Present(e) || e.Count == 0 && reason is not ("onSuppress" or "onConditionLost"))) continue;
                TryReact(e,rule,default);
            }
        }
        finally { EndDispatch(); }
    }

    // Watched callbacks can re-enter Balance. Publish only settled transitions.
    private readonly Dictionary<Entity,Dictionary<Effect,(bool Active,bool Meets,bool Reserved)>> transitions = new();
    private void TrackTransition(Effect e)
    {
        if (e.Definition.Reactions.Length == 0 || e.Limit == null) return;
        if (!transitions.TryGetValue(e.Host,out var batch)) transitions.Add(e.Host,batch = new());
        batch.TryAdd(e,(e.Count > 0,e.MeetsConditions,e.Reserved));
    }
    private void FlushTransitions(Entity host)
    {
        if (!transitions.Remove(host,out var batch)) return;
        foreach (var (e,old) in batch)
        {
            if (!Present(e) || !e.Enabled || e.Expired(clock())) continue;
            if (old.Meets != e.MeetsConditions && old.Reserved && e.Reserved)
                Lifecycle(e,e.MeetsConditions ? "onConditionMet" : "onConditionLost");
            if (old.Reserved != e.Reserved && (old.Active || e.Count > 0))
                Lifecycle(e,e.Reserved ? "onResume" : "onSuppress");
        }
    }
}
