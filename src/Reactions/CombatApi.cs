using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.GameContent;

namespace Aura;

/// Snapshot of one server health resolution or death. Game objects are borrowed, read-only references.
public sealed class AuraCombatContext
{
    internal AuraCombatContext(Entity victim, EventData data, CombatFrame? frame, bool lethal, bool triggered, float? after)
    {
        Victim = victim;
        Attacker = data.Other;
        DamageSource = data.Source;
        DamageType = data.Source?.Type;
        SourceEntity = data.Source?.SourceEntity;
        RawDamage = DamageType == EnumDamageType.Heal ? 0 : data.Raw;
        Damage = DamageType == EnumDamageType.Heal ? 0 : data.Damage;
        HealthLost = data.Lost;
        Healing = data.Healing;
        HealthBefore = frame?.Before;
        HealthAfter = after;
        Weapon = data.WeaponStack;
        Armor = data.Armor;
        Blocked = frame?.Blocked == true;
        Deflected = frame?.Deflected == true;
        Lethal = lethal;
        IsTriggered = triggered;
    }

    public Entity Victim { get; }
    public Entity? Attacker { get; }
    public Entity? SourceEntity { get; }
    public DamageSource? DamageSource { get; }
    public EnumDamageType? DamageType { get; }
    public float RawDamage { get; }
    public float Damage { get; }
    public float HealthLost { get; }
    public float Healing { get; }
    public float? HealthBefore { get; }
    public float? HealthAfter { get; }
    public ItemStack? Weapon { get; }
    public ItemStack? Armor { get; }
    public bool Blocked { get; }
    public bool Deflected { get; }
    public bool Lethal { get; }
    public bool IsProjectile => SourceEntity is IProjectile;
    public bool IsTriggered { get; }
}

/// An action in a combat or healing reaction. Target follows the action's JSON target.
public interface IAuraCombatReaction : IAuraOperation
{
    void React(Entity target, float magnitudeFactor, AuraCombatContext combat);
}

public sealed partial class AuraSystem
{
    /// Server thread, including blocked hits and healing. A lethal hit can also raise EntityKilled.
    public event Action<AuraCombatContext> CombatResolved
    {
        add => catalog.Combat.Global += value;
        remove => catalog.Combat.Global -= value;
    }

    /// Server death notification, including deaths outside the health pipeline.
    public event Action<AuraCombatContext> EntityKilled
    {
        add => catalog.Kills.Global += value;
        remove => catalog.Kills.Global -= value;
    }

    /// Observe either side of a resolution until disposed or the participant unloads.
    public IDisposable SubscribeCombat(Entity participant, Action<AuraCombatContext> handler) =>
        catalog.Combat.Listen(participant,handler);

    public IDisposable SubscribeKill(Entity participant, Action<AuraCombatContext> handler) =>
        catalog.Kills.Listen(participant,handler);
}

internal sealed partial class Catalog
{
    internal readonly CombatSignal Combat = new(), Kills = new();
    internal bool HasCombatReactions { get; private set; }
}

internal sealed class CombatSignal
{
    internal Action<AuraCombatContext>? Global;
    private readonly Dictionary<Entity,Action<AuraCombatContext>> listeners = new(ReferenceEqualityComparer.Instance);
    internal bool Empty => Global == null && listeners.Count == 0;
    internal bool Observed(Entity victim, Entity? attacker) => Global != null ||
        listeners.Count != 0 && (listeners.ContainsKey(victim) || attacker != null && listeners.ContainsKey(attacker));

    internal IDisposable Listen(Entity participant, Action<AuraCombatContext> handler)
    {
        ArgumentNullException.ThrowIfNull(participant);
        ArgumentNullException.ThrowIfNull(handler);
        var subscription = new Subscription(this,participant,handler);
        listeners[participant] = listeners.GetValueOrDefault(participant) + subscription.Invoke;
        return subscription;
    }

    private sealed class Subscription(CombatSignal signal, Entity participant, Action<AuraCombatContext> callback) : IDisposable
    {
        private readonly WeakReference<Entity> host = new(participant);
        private Action<AuraCombatContext>? handler = callback;
        internal void Invoke(AuraCombatContext context) => handler?.Invoke(context);
        public void Dispose()
        {
            if (handler == null) return;
            handler = null;
            if (!host.TryGetTarget(out var entity) || !signal.listeners.TryGetValue(entity,out var handlers)) return;
            if (handlers - Invoke is {} next) signal.listeners[entity] = next;
            else signal.listeners.Remove(entity);
        }
    }

    internal void Forget(Entity host) => listeners.Remove(host);
    internal void Clear() { Global = null; listeners.Clear(); }

    internal void Publish(AuraCombatContext context, Action<Exception> error)
    {
        // Snapshot both sides before a provider can change subscriptions.
        var victim = listeners.GetValueOrDefault(context.Victim);
        var attacker = context.Attacker == null ? null : listeners.GetValueOrDefault(context.Attacker);
        Dispatch(Global);
        Dispatch(victim);
        Dispatch(attacker);

        void Dispatch(Action<AuraCombatContext>? handlers)
        {
            foreach (var callback in Delegate.EnumerateInvocationList(handlers))
            {
                try { callback(context); }
                catch (Exception ex) { error(ex); }
            }
        }
    }
}
