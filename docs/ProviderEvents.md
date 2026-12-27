# Combat observers and custom presentations

These APIs require Aura 1.0.0-rc.8 or later. A provider can use either API independently. See the [combat observer API](../src/Reactions/CombatApi.cs), [client contracts](../src/Presentation/ProviderPresentation.cs) and [server integration scenario](../integration/Network.cs).

## Observe combat without applying an effect

Subscribe on the server thread. Use a scoped listener when you already track specific players or creatures. Keep the token for the lifetime of the tracked participant.

```csharp
private readonly Dictionary<Entity, IDisposable> guards = new();

void Track(Entity locust)
{
    if (!guards.ContainsKey(locust))
        guards.Add(locust, aura.SubscribeCombat(locust, OnCombat));
}

void Forget(Entity locust)
{
    if (guards.Remove(locust, out var watch)) watch.Dispose();
}
```

A subscription covers the entity as victim **or** responsible attacker. A creature that gets hit also receives a callback. Check the direction before awarding credit. The subscription ends when the entity unloads. Subscribe again when its replacement loads. Keep one subscription per guard.

For a combat log that needs every hit, use a global event instead. Remove global handlers when your mod stops.

```csharp
aura.CombatResolved += OnCombat;
aura.EntityKilled += OnKill;

// During cleanup
aura.CombatResolved -= OnCombat;
aura.EntityKilled -= OnKill;
```

`SubscribeKill(participant, callback)` is the scoped equivalent of `EntityKilled`. Subscribing both globally and by participant delivers both subscriptions. No Aura status needs to exist on either participant. Without subscribers or relevant Aura reactions the health hook skips building a combat frame.

### Example of hacked locust credit

This handler belongs in a provider with access to Prosequor's `Deed` API and its own `Controller` helper. `Controller` should verify the hacked creature code before reading its owner's UID.

```csharp
void OnCombat(AuraCombatContext hit)
{
    if (hit.HealthLost <= 0 || hit.Victim is not EntityAgent) return;
    if (Controller(hit.SourceEntity) is not string uid) return;
    if (hit.Victim == hit.SourceEntity || Controller(hit.Victim) == uid) return;
    if (hit.Victim is EntityPlayer player && player.PlayerUID == uid) return;

    Deed.Emit(server, uid, ["pc-clockworks-locust-hit"]);
}
```

A lethal hit earns one hit deed. Awarding another hit deed in the kill callback would double it. Keep the XP amount, ownership rules and friendly-fire policy in the provider. Disable the old hit-credit patch when migrating. This example requires positive HP loss. Vanilla's outer `ReceiveDamage` return value can differ if a later behavior changes the amount.

### Context and timing

| Member | Meaning |
| --- | --- |
| `Victim` | Recipient of damage or healing. |
| `Attacker` | Responsible entity from the cause, usually the shooter for a projectile. Null for self-damage, an unresolved projectile or an unidentified source. |
| `SourceEntity`, `IsProjectile` | Direct source and whether it implements the projectile interface. |
| `DamageSource`, `DamageType` | Vanilla source and damage type. A direct death may lack either. |
| `RawDamage`, `Damage` | Damage entering the health behavior and the resolved amount. Both are zero for healing. Resolved damage can exceed remaining HP. |
| `HealthLost`, `Healing` | Damage attributable to the hit, capped at starting HP, and positive HP gained through the healing path. A separate heal during a hit does not erase its damage credit. |
| `HealthBefore`, `HealthAfter` | HP at entry and when the health behavior returned. A death outside that path has no HP snapshot. |
| `Weapon`, `Armor` | Best-effort references to the player's main-hand weapon on a direct attack and the armor stack observed in the wear path. Either can be null. Projectile source weapons are not inferred. |
| `Blocked`, `Deflected` | Shield reduction observed by Aura and successful Aura deflection. Partial shield protection can still leave positive HP loss. |
| `Lethal` | The matching death was observed. Killing an entity later with a separate reaction is a separate event. |
| `IsTriggered` | The event started while an Aura reaction was executing. This flag cannot identify every action initiated by other mods. |

- `CombatResolved` runs after Aura's reactions for a resolved health call. It includes zero-damage contacts and healing. Check `HealthLost > 0` for HP damage or `Healing > 0` for effective healing. Misses, rejected attacks, revives and calls bypassing the vanilla health pipeline have no such callback. Each resolved damage event counts individually.
- Vanilla can report death before the health method returns. In that case `EntityKilled` arrives first. Calling `Die` directly can yield only the kill notification. Missing damage details should be treated as unknown, even when numeric members default to zero.
- These are synchronous observational callbacks. Numeric values are captured. Treat the referenced game objects as borrowed, avoid mutating the damage source and copy IDs or values for deferred use. Exceptions are logged per subscriber. A combat call started inside a public combat callback cannot recursively notify public combat listeners. Use normal Aura reactions for reactive damage.

## Read the same context from a JSON reaction

A provider can register a custom combat action in server `ModSystem.Start` with `aura.RegisterEffectType<Credit>("example:credit")`. See [combat-credit.json](../examples/specs/combat-credit.json). Implement `IAuraCombatReaction` with `Configure(JObject settings, bool periodic)` and `React(Entity target, float magnitudeFactor, AuraCombatContext combat)`. The first argument follows the action's target, while `combat.Victim` and `combat.Attacker` retain their original roles.

Only combat, death and healing reactions accept this action. Normal reaction filters, chance, charges, cooldown and recursion limits still apply. Use the global or scoped observer for passive tracking. The [reaction reference](Reactions.md) covers available triggers and targets.

## Register custom client presentations

Declare each type on both sides during `ModSystem.Start`. Register the C# handler on the client in the same method. The registry closes at `AssetsLoaded`. The two sides can share the names, target kinds and optional settings validators without sharing renderer dependencies.

```csharp
public override void Start(ICoreAPI api)
{
    var aura = api.ModLoader.GetModSystem<AuraSystem>()!;
    aura.RegisterPresentation("example:signal", PresentationHost.Entity);
    aura.RegisterPresentation("example:wardAnimation", PresentationHost.Block, settings =>
    {
        if (settings["speed"]?.Type is not (JTokenType.Integer or JTokenType.Float)
            || (double)settings["speed"]! <= 0)
            throw new ArgumentException("Expected a positive speed");
    });
    if (api.Side != EnumAppSide.Client) return;
    aura.RegisterPresentationHandler<Signal>("example:signal");
    aura.RegisterPresentationHandler<WardAnimation>("example:wardAnimation");
}
```

The example names refer to provider classes. Each needs a public parameterless constructor. A handler implements exactly one of `IAuraEntityPresentation` or `IAuraBlockPresentation`. Aura creates a separate instance per visible host, effect instance or storage ID, and layer index.

### Entity layer

Use [entity-signal.json](../examples/specs/entity-signal.json) as a standalone presentation or combine it with gameplay operations. `audience` defaults to `nearby`. Use `self` for only the affected player or `others` for observers. Public presentation data travels through the entity's watched attributes. Owner-only layers travel in the player's private status packet. Keep private data out of public settings.

### Block layer

Add [AuraStorage](AuraStorage.md#attach-storage-to-a-block) to an existing block entity. Store [ward-animation.json](../examples/specs/ward-animation.json) with a stable ID. A provider can update that entry when the ward starts or stops. A permanent placement preset is appropriate only if the ward is always active.

```json
{
  "code": "example:ward-active",
  "target": "block",
  "duration": { "type": "permanent" },
  "presentation": {
    "whileActive": [
      { "type": "example:wardAnimation", "animation": "rotate", "speed": 1.0, "rangeMultiplier": 1 }
    ]
  }
}
```

Clients select active block entries through the existing storage synchronization. A custom handler can work on a machine with a custom shape or renderer. The provider remains responsible for model selection, material variants, hiding the stationary rotor, pitch changes and mesh ownership. Block layers support only the nearby audience.

One approach is to let your block entity implement a small interface around its existing renderer. Here each layer owns its own handle. The renderer can use the elapsed time to start partway through an animation.

```csharp
public interface IWardDisplay
{
    IRotor StartRotor(string animation, float speed, long elapsedMs);
}

public interface IRotor : IDisposable
{
    void SetAnimation(string animation, float speed);
}

public sealed class WardAnimation : IAuraBlockPresentation
{
    private string animation = "rotate";
    private float speed;
    private IRotor? rotor;

    public void Configure(JObject settings)
    {
        animation = (string?)settings["animation"] ?? "rotate";
        speed = (float)settings["speed"]!;
    }

    public void Activate(BlockPresentationContext context)
    {
        if (context.Host is IWardDisplay ward)
            rotor = ward.StartRotor(animation, speed, context.ElapsedMs);
    }

    public void Update(BlockPresentationContext context) =>
        rotor?.SetAnimation(animation, speed);

    public void Deactivate(BlockPresentationContext context) => Dispose();

    public void Dispose()
    {
        var old = rotor;
        rotor = null;
        old?.Dispose();
    }
}
```

For an entity, implement `IAuraEntityPresentation` using the same structure with `EntityPresentationContext`. The [handler tests](../tests/PresentationProviderTests.cs) show both signatures, changed settings and cleanup. The [combat tests](../tests/CombatApiTests.cs) include a minimal `IAuraCombatReaction`.

### Lifecycle and resource ownership

| Method | When Aura calls it |
| --- | --- |
| `Configure(JObject settings)` | Before first activation and again if the provider JSON changes. Validate parameters and store settings here. |
| `Activate(context)` | Once per visible session. Create or register native renderers, animations or sounds here. |
| `Update(context)` | The same layer received changed settings or metadata, or the provider explicitly notified Aura. Identical snapshots do no work. |
| `Deactivate(context)` | The layer leaves visibility, including suppression, expiry, range exit, host removal or the continuous effects switch being disabled. |
| `Dispose()` | End of that session, including failed setup, asset reload and world exit. Release owned resources even if activation only partially completed. |

Use `EntityPresentationContext` or `BlockPresentationContext` for all three typed callbacks. Both include the client `Api`, actual `Host`, `Id`, effect `Code`, zero-based `LayerIndex` and elapsed milliseconds at the callback. Entity handlers also receive `Tier` and `StackCount`. A changed type or identity creates a new session. Keep layer order stable when updating settings.

Aura receives only visible layers for entities. On suppression it releases the handler. Resuming creates a fresh one. Use `ElapsedMs` for a late observer's initial animation or sound phase. Entity time starts at activation and can restart on restoration. Block time follows the stored entry through chunk reload. For precise machinery progress, use synchronized provider state.

- **Provider-owned data.** Call `aura.NotifyPresentationChanged(entity)` or `aura.NotifyPresentationChanged(blockEntity)` on the client main thread after your own synchronized state arrives. For example, notify after the displayed battery level changes. This does not send a packet or write to storage. Aura does not subscribe to arbitrary provider attributes.
- **Distance.** Omit `rangeMultiplier` to follow the host's loaded lifetime. A value from 0.01 to 10 opts into distance checks against the server's nearby range. The existing client presentation loop checks only these layers, at most every 250 ms of unpaused time. Returning to range creates a fresh session.
- **Performance.** No per-frame provider update is required. Register a native renderer or use a vanilla animation only while active. Make cleanup idempotent and avoid mutating Aura's storage from the client.
- **Client settings.** The existing `EnableContinuousEffects` setting also controls custom handlers. Disabling it releases active resources. Enabling it again reconstructs eligible presentations from current data. Provider-owned graphics and sounds must respect any additional client budgets or volume settings themselves.
- **Failures.** A missing or throwing handler is skipped and logged once per type until reset. Gameplay remains server-controlled. The provider must implement any graphics and sound behavior it requests.
- **Scope.** Custom handlers support only `presentation.whileActive` on entities and placed blocks. The `attachment` and `$aura` fields are reserved. Custom item and screen handlers are deferred. Existing built-in item appearances, fullscreen layers, particles and sounds remain available.
