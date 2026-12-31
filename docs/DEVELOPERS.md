# Developing with Aura

See [combat observers and custom presentations](ProviderEvents.md) for per-entity subscriptions, combat reaction actions and lifecycle callbacks on client entities and placed blocks. These APIs and [custom item and block operations](HostOperations.md) require RC.8 or later. [Player voices](VisualsandSound.md#player-voices), [arrow breakage reduction](EffectTypes.md#arrow-breakage-reduction) and [watched entity filters](Reactions.md#watched-entity-conditions) require RC.9 or later.

[Aura Designer](https://hettikus.github.io/vsmod_Aura/) lets you edit examples or import an existing effect, check its structure and export JSON and an optional icon. See the [editor guide](../designer/README.md) for offline use.

Start with [Aura Sample](MinimalProvider.md) for a complete custom operation. For existing operations, see the [effect reference](EffectTypes.md), [examples](../examples/specs) and [validation guide](Validation.md). [Server responsibilities and costs](Server.md) cover deployment.

The optional [AuraTestProvider](AuraTestProvider.md) demonstrates [custom operation registration](../testprovider/Provider.cs), [stored and direct effects](../testprovider/Live.cs) and [55 presets](../testprovider/presets.json). Run `python3 testprovider/build.py` after building and packaging Aura. The provider and test kit are separate ZIPs in `dist`.

Aura manages effect state on the server and renders visuals on the client. Add `"aura": "1.0.0-rc.10"` to your mod's dependencies and reference Aura.dll, VintagestoryAPI.dll and Newtonsoft.Json.dll when compiling. Install the same Aura ZIP on server and clients. Use the server thread for every mutation. Register operation types in your server-side `Start` before assets load. Apply effects once the world and recipient are ready.

```csharp
using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

var aura = api.ModLoader.GetModSystem<AuraSystem>();
```

Your mod decides when crafting, drinking, equipping, unequipping and talent events occur. Aura handles the state transitions. You can construct a specification entirely in C# or parse an object supplied by your mod. There is no required JSON directory or registration step for an effect code.

## Version 1 contracts

See [compatibility and save policy](Contracts.md) and the [public API baseline](../contracts/public-api-v1.txt). The [compiled provider example](../examples/ProviderUsage.cs) uses the brew and talent specifications from this guide. Aura 0.5.77 retains the 0.5.75 provider signatures. Continue to require matching Aura builds on clients and server.

## Specification validation

Use the [JSON schema and validation guide](Validation.md) for editor completion, provider extensions, `ValidateJson(json, provider)` and `AuraValidationException`. Validation also runs as part of compilation. Catch errors when constructing or applying an effect.

## Application results

**For providers predating the bulk removal API**, recompile against the current library. Replace calls to `aura.Remove(target, source)` with [`aura.RemoveBySource(target, source)`](#bulk-removal). Use `> 0` for the previous boolean test.

`ApplyDirect`, `UpsertGrant`, `EffectStorage.Apply` and `EffectStorage.Link` now return `EffectApplicationResult`. The struct converts implicitly to `bool` through `Success`. Existing `if` checks still work after rebuilding. Review method-group delegates and callers that inferred a Boolean with `var`.

```csharp
var result = aura.ApplyDirect(player.Entity, brew, "example:dose", details: true);
if (result.Success)
{
    // The provider decides whether to consume the physical item.
    api.Logger.Debug("Aura outcome {0}, suppressed {1}", result.Outcome, result.Suppressed);
}
else if (result.Failure == ApplicationFailure.StackLimitReached)
{
    api.Logger.Debug("Blocked by {0}", result.Details?.BlockingStackTag ?? brew.Code);
}
```

| Call | What a successful result means |
|---|---|
| `ApplyDirect` or stored `Apply` | `Executed` for an instant operation, or `Applied`, `Refreshed` or `Stacked` for a lasting instance |
| `UpsertGrant` or stored `Link` | A new grant, a restored grant (`Restored`), a tier or specification change (`Updated`), or a repeated grant (`Unchanged`) |
| `UpsertGrant(..., tier: 0)` | `Removed` if present or `Unchanged` if already absent |
| `storage.TryAdd` or `storage.TrySet` | `Stored` for a new passive dose, `Applied` for an active item or block application, or `Updated` / `Unchanged` for storage edits |

`Outcome.None` means failure. Inspect `Failure` for reasons such as `Immune`, `ConditionsFailed`, `StackLimitReached`, `SourceConflict`, `NoCharges`, `NoApplicableEffect` or `DestinationUnavailable`. See [the complete enums](../src/Core/ApplicationResults.cs). A successful lasting application can have `Suppressed == true`. The effect is retained and can become active later. `InstanceId` identifies the retained instance or the storage key for storage writes. Instant executions have no retained instance.

`ReplacedCount` and `SuppressedCount` describe other entries displaced by the application. Refreshing an instance keeps its ID. Pass `details: true` on any of the six calls to request optional `Details` for that call. The server IMM **Debug** switch `EnableDetailedApplicationReports` requests details globally. It defaults to off. This setting adds no log or network messages. Details can be null when a call has no extra information. They can include `ReplacedIds`, `SuppressedIds`, `ReactivatedIds`, the zero-based top-level `FailedConditionIndex` or `BlockingStackTag` for a tag conflict. Use counts and failure codes for gameplay decisions even with diagnostics off.

```csharp
var storage = aura.Storage(slot);
var stored = storage.TryAdd("dose", healing, charges: 2);
if (stored)
{
    var applied = storage.Apply("dose", player.Entity, "example:drink");
    // A successful stored Apply spends one charge. A rejection refunds it.
}
```

Use `TrySet(new StoredEffect("dose", healing, Charges: 2))` to replace an existing entry. `TryAdd` rejects a duplicate key. The original `Add` and `Set` still throw for invalid storage requests. Malformed specifications still throw during parsing or compilation, including through the result-returning methods. Validate static definitions once when loading configuration. Calling `aura.Validate(spec)` immediately before every application compiles the specification twice.

### Custom instant rejection reasons

An instant operation can implement `IInstantRejectionReason` in place of `IInstantOperation`. Keep the usual `Configure`, `CanApply` and `ApplyOnce` methods. Add a method such as the following.

```csharp
public string? GetRejectionReason(Entity host) => "example:magical-exhaustion";
```

Aura calls this method only when that operation's `CanApply` returns false. It returns `Failure == ApplicationFailure.OperationRejected` and forwards the provider-qualified code in `CustomReason` even with diagnostics off. Keep the method side-effect free. The provider owns the code and its localization.

## Application previews

Preview on the server thread against an already loaded recipient. Use the same specification, source and tier that you will apply. A preview is an uncached prediction at the current simulation time. It does not reserve anything. Always use the actual [application result](#application-results) to decide whether to consume an item.

| Preview call | Corresponding action |
|---|---|
| `aura.PreviewDirect(target, spec, source, tier)` | `aura.ApplyDirect` |
| `aura.PreviewGrant(target, spec, source, tier)` | `aura.UpsertGrant`, including tier zero removal |
| `storage.PreviewApply(id, target, source, tier)` | Spend a stored dose with `storage.Apply` |
| `storage.PreviewLink(id, target, source, tier)` | Supply a linked grant with `storage.Link` |
| `storage.PreviewApplication(spec, id).Prediction` | Apply a modifier to this stack or placed block |

The four recipient methods default to tier 1. Item previews retain their existing `Replaced` and `Suppressed` ID arrays. Read `Prediction` for the common `EffectApplicationPreview`. Omit the storage ID to model a new independent coating. The item preview covers the item itself. Equipping it and granting its wearer effects is a separate action.

```csharp
var preview = aura.PreviewDirect(player.Entity, brew, "example:dose", details: true);
if (!preview.CanApply)
    api.Logger.Debug("Blocked by {0} {1}", preview.Failure, preview.CustomReason);
else if (!preview.IsComplete)
    api.Logger.Debug("Some checks require actual application");

foreach (var value in preview.Values)
    api.Logger.Debug("{0} {1} = {2}", value.Type, value.Parameter, value.Value);
```

- `CanApply` means the evaluated checks permit application. A partial prediction with `CanApply == true` still has unknowns. `Suppressed` means the incoming instance would be retained without contributing now.
- `Outcome`, `Failure`, `CustomReason`, `ReplacedCount`, `SuppressedCount` and `Details` use the application contract. Request `details: true` or enable server Debug reports for affected IDs, failed condition indices and blocking tags.
- `StackCount` and `StackLimit` describe the current same-code stack. `ResultingStackCount` estimates the active count after application. The incoming dose may itself grant more capacity.
- `MagnitudeMultiplier` and `DurationRate` use existing defenses. At 50% magnitude resistance and 50% duration resistance a 60-second +0.2 modifier predicts +0.1 and 40 seconds. `BaseDurationMs` and `EffectiveDurationMs` are null without a time budget. Linked storage keeps its own deadline at rate 1.
- `Values` lists individual contributions at current inputs. Healing and damage use HP before downstream game callbacks. A health pulse shows HP per pulse. Temperature previews report signed `degreesPerPulse` after magnitude resistance and the resolved `targetTemperature` in °C. The actual change depends on body temperature when the pulse runs. Multipliers are scaled around 1. Watched writes report the projected numerical attribute after clamping. The list excludes combined stat totals and future changes. Check suppression before displaying values as active bonuses.
- `Hit` gives chance, cooldown interval and remaining time in milliseconds, and remaining attempts. Previewing spends no charges, starts no cooldowns and rolls no dice.
- Aura uses the existing defense state. It marks predictions incomplete when the affected defense or capacity dependencies could change, when final vision depends on client perception, or when spawn resolution would require game logic. It never simulates a new resistance graph, activates an operation, schedules a timer, or installs a listener during preview. Invalid specifications still throw.

### Opting a custom operation into preview

Implement `IPreviewableOperation` alongside your usual operation interface. The operation still needs its regular execution methods. For example, a mana effect can return the amount after Aura resistance and its own rejection code.

```csharp
public OperationPrediction Preview(Entity target, int tier, float magnitudeMultiplier)
{
    if (IsExhausted(target))
        return new(false, Reason: "example:magical-exhaustion");
    return new(true, 5 * tier * magnitudeMultiplier, Parameter: "mana");
}
```

Keep `Configure`, preview methods and public property getters free of side effects. Aura calls the explicit preview method only. It skips custom `CanApply`, execution and activation callbacks. Without the interface, Aura checks its own rules and sets `IsComplete` to false for an otherwise eligible application. A provider can also return `IsComplete: false`.

## Continuous presentation

A private [creature highlight](VisualsandSound.md#creature-highlights) works on a timed or permanent status with `whileEnabled` and no operations. See [hunter vision](../examples/specs/hunter-vision.json). Use `minRange` inclusive and `maxRange` exclusive for adjacent bands. Highlights, participant events and area emitters share [entity filters](Reactions.md#entity-filters) for spawn groups, tags, code patterns, inclusive generation bounds and [watched values on each candidate](Reactions.md#watched-entity-conditions). See [wounded animals](../examples/specs/wounded-animals.json), [colored highlights](../examples/specs/hunter-groups.json) and [kill rewards](../examples/specs/hostile-kills.json).

A provider can publish a boolean mark on the server for highlights, event triggers and area emitters to share. For a nested value, mark the parent dirty after changing the child.

```cs
var tracking = entity.WatchedAttributes.GetOrAddTreeAttribute("tracker");
tracking.SetBool("marked", true);
entity.WatchedAttributes.MarkPathDirty("tracker");
```

Add `"conditions":[{"source":"watchedAttribute","key":"tracker.marked","equals":true}]` to the layer, trigger or emitter properties. Write the mark when it changes. A watched mark is visible to clients tracking that entity, so keep private data out of it. Visibility of the highlight itself still depends on the viewer's active layers.

Use [`presentation.whileActive`](VisualsandSound.md#continuous-presentations) for recurring particles, lasting screen layers and looping or repeated sounds. See [active halo](../examples/specs/active-halo.json) and [dripping spear](../examples/specs/dripping-spear.json). Static held items use [logical anchors](VisualsandSound.md#tool-anchors). [`aura:itemAppearance`](VisualsandSound.md#item-appearance) replaces textures and sets native face glow on active item modifiers. See the [gilded spear](../examples/specs/gilded-spear.json). Client IMM settings control ongoing playback, particles per second and LOD start distance.

## Cast presentation

See [Visuals and sound](VisualsandSound.md) for the full layer reference, particle patterns, sound parameters and examples.

Use [`aura:shader`](VisualsandSound.md#fullscreen-shaders) to control a built-in shader input or name a pair of GLSL assets from your client mod. The [screen shader example](../examples/specs/screen-shaders.json) uses the test provider’s ripple program. [`aura:animation`](VisualsandSound.md#character-animations) plays a model animation with optional frame-timed sounds.

Use [plane-cast.json](../examples/specs/plane-cast.json) for rising sparks. The [directional plane](VisualsandSound.md#directional-plane) can follow a recipient or body attachment, or stay at the cast location.

Use [translocator-streams.json](../examples/specs/translocator-streams.json) to play the [translocator warm-up](VisualsandSound.md#translocator-warm-up) at the cast location.

Use [golden-ring.json](../examples/specs/golden-ring.json) for [randomized particle counts, radii and starting heights](EffectTypes.md#cast-particles). Set `offset.y` for spawn height and `velocity.y` for subsequent vertical motion.

Add [presentation.onCast](EffectTypes.md#cast-presentation) to a direct entity effect or a stored dose. See [frost-cast.json](../examples/specs/frost-cast.json) and [texture sizing and aspect ratios](EffectTypes.md#fullscreen-texture-preparation). No extra provider packets or render callbacks are needed. Observers receive only eligible particles, animations and [sounds](EffectTypes.md#cast-sounds). See [splash-cast.json](../examples/specs/splash-cast.json) for a single cast with two ranges. Client settings can hide visuals independently of gameplay.

## Three different objects

| Object | Lifetime | Example |
|---|---|---|
| `EffectSpec` | Immutable data containing a logical code and operation settings | Seven points of healing |
| `StoredEffect` | Saved under a provider-selected ID. Item stat modifiers apply on the stack and entity effects await application or linking | A potion's contents |
| Applied instance | Owned by an entity target, reported as an `EffectStatus` snapshot | The timed benefit after drinking |

The stored ID is local to the holder. A source key identifies a provider on a target. The applied instance ID identifies one running or suppressed copy. Use a stable, distinct source for each equipment slot, talent or independently removable effect family. The logical code determines same-effect stacking. Two effects may use the same operation and modify the same stat while having unrelated logical codes.

### One effect or several?

Group modifiers into one effect when they should activate, expire and be removed together. For example, a pair of boots can grant one effect with three `aura:modifyStat` operations for `walkspeed`, `meleeWeaponsDamage` and `hungerrate`. Each operation can still use its own scaling formula.

| Property | One effect with three operations | Three effects with one operation each |
|---|---|---|
| Active effect instances on the wearer | 1 | 3 |
| Total operations | 3 | 3 |
| Vanilla stat writes on initial activation | 3 | 3 |
| Duration for independently applied effects | One shared timer | Separate timers possible |
| [Stacking rules](#stacking) | Shared | Configurable per effect |
| Tags and resistance matching | Shared | Configurable per effect |
| Scaling | Independent per operation | Independent per operation |
| [HUD icons](#status-bars) per matching bar when all are visible | 1 | 3 |

Grouping reduces the number of instances Aura manages. Vanilla still receives one write per modifier. Split the hunger penalty into its own effect if it should be suppressed independently of the two bonuses.

For [automatic wearer effects](#automatic-wearer-effects), each entry in `wearerEffects` grants one effect. Children of the same item effect share the parent’s lifetime. Use separate parent effects if the bonuses need different expiration times.

## A crafted brew

The following complete specification is [brew.json](../examples/specs/brew.json). You can also embed this object under a provider-owned property in an item, block or entity asset. Pass that property's JSON to `EffectSpec.Parse`. Aura does not scan arbitrary asset properties.

```json
{
  "code": "example:speed-brew",
  "tags": ["buff", "speed"],
  "duration": { "type": "time", "value": 60, "unit": "seconds" },
  "stacking": { "brew": 1, "sameEffect": 0 },
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.2 }
  ]
}
```

During crafting, copy the asset data and set the rolled values on the output. Here `output` is an ItemStack. Call `Add` once for a new product. Supply the actual owning slot's dirty callback if the stack is already in inventory.

```csharp
var data = EffectSpec.Parse(brewJson).ToJson();
data["operations"]![0]!["value"] = rolledSpeed;
data["stacking"]!["brew"] = hasBrewingTalent ? 1 : 0;
var brew = new EffectSpec(data);
aura.Validate(brew);
aura.Storage(output).Add("example:contents", brew);
```

When the player drinks one portion, use the actual portion. This example assumes the caller has already checked that a portion is available and the inventory transaction can succeed.

```csharp
var bottle = aura.Storage(portion);
bool accepted = bottle.Apply("example:contents", player.Entity, "example:drink-speed");
if (accepted)
{
    // Finish consuming the portion and mark its owning slot dirty.
}
```

`Apply` snapshots the current stored values. Removing the bottle leaves the applied effect intact. A rejected application has `Success == false`. Invalid configuration can throw during validation or application. Handle errors at your mod's input boundary. Aura never takes an inventory item. Charges live on the supplied stack, so split a single portion before changing per-item state in a multi-item stack.

### Crafted arrows

To reward a particular crafter, check their talent when creating the finished output on the server. Store the bonus on the produced `ItemStack` before it enters inventory. The crafter's mod chooses the value. Aura reads it once from the arrow consumed by the bow.

```csharp
// reinforcedJson contains the reinforced-arrows example. Use a fresh output stack.
if (crafterHasFletchingTalent)
{
    aura.Storage(output).Add("example:fletching", EffectSpec.Parse(reinforcedJson));
}
```

The [item spec](../examples/specs/reinforced-arrows.json) grants five percentage points of [arrow breakage reduction](EffectTypes.md#arrow-breakage-reduction) to any shooter using those arrows. The bonus follows ordinary splits and trades. Use the same storage ID for equivalent output. Stacks with different stored bonuses remain separate. Changing the crafter's talent later only affects new output. If a shooter should also have a personal bonus, grant [this entity spec](../examples/specs/arrow-recovery.json) separately.

## Normal-world recall

Use [`aura:teleport`](EffectTypes.md#teleport) with `destination` set to `spawn` or `lastDeath`. Apply once on the server. Use the return value for dose consumption. Vanilla completes movement asynchronously.

## Instant watched attribute changes

[Protein dose](../examples/specs/protein-dose.json) uses [`aura:modifyWatchedAttribute`](EffectTypes.md#modify-watched-attribute). Read the current value with `/aura attribute watchedAttribute hunger.proteinLevel`. The [vanilla path reference](EffectTypes.md#watched-attributes) identifies the owning behaviors. Only use this operation for a direct, one-time change that should remain after the effect ends. Automatic rollback could overwrite later gameplay changes.

For a custom attribute, initialize the value with its intended VS type before applying the specification.

```csharp
if (!player.WatchedAttributes.HasAttribute("example:focus"))
    player.WatchedAttributes.SetFloat("example:focus", 0f);
var focus = EffectSpec.Parse("""
    { "code": "example:focus-dose", "operations": [
        { "type": "aura:modifyWatchedAttribute", "key": "example:focus", "operation": "add", "value": 5 }
    ] }
    """);
bool changed = aura.ApplyDirect(player, focus, "example:focus-dose");
```

Check the [automatic limits](EffectTypes.md#automatic-watched-attribute-limits) for vanilla paths. A dose that reaches the cap succeeds if the value changes. Consume a provider-owned dose only if the call succeeds. Aura-managed storage handles its own charges.

## Fall gravity

Check the [server setting and formula tables](EffectTypes.md#velocity-based-fall-damage) before balancing feather falling. `EnableVelocityFallDamage` defaults to true and affects ordinary vanilla health landings across the server. It is independent of the gravity multiplier.

Use [`aura:fallGravity`](EffectTypes.md#fall-gravity) to adjust descent on players and creatures with controlled physics. [Feather falling](../examples/specs/feather-falling.json) also modifies landing damage. A multiplier of 0.5 halves gravity during descent while preserving accumulated momentum. Avoid promising a safe landing when the effect activates late.

## Climbing

Use [Wall climber](../examples/specs/wall-climber.json) to grant wall access and faster vertical travel together. Omit `aura:wallClimbing` for a ladder speed bonus alone. Omit `aura:climbingSpeed` to preserve the player's current speed. The [operation reference](EffectTypes.md#climbing) covers controls and the server's block exclusions. The vanilla `canClimbAnywhere` property independently grants unrestricted access.

## Stepping

Use [High step](../examples/specs/high-step.json) for a permanent grant or an equipment link. The [movement reference](EffectTypes.md#stepping) lists vanilla heights and speeds, stacking limits and the server switch. To give a player a one-block step without accelerating the ascent, keep just the height operation with `"value": 0.5`.

## Smithing speed

Use [actionSpeed](EffectTypes.md#action-speed) as a player operation. For a talent, pass the [Master smith specification](../examples/specs/master-smith.json) to `UpsertGrant(player, spec, "example:master-smith")`. For equipment, link the stored operation to its wielder. The bonus applies to the player's smithing while the link is active.

To try a short bonus with testing commands enabled, use the following command and swing a hand hammer at a workpiece before and after the timer expires.

```text
/aura applyjson {"code":"test:smith","tags":["buff"],"duration":{"type":"time","value":30,"unit":"seconds"},"operations":[{"type":"aura:actionSpeed","actions":["smithing"],"multiplier":1.5}]}
```

The server synchronizes only the resolved multiplier through the player's watched attributes. No separate packets are needed for individual swings. The same vanilla method starts anvil welding. Aura leaves combat and mining animations alone.

## Entity properties

Check the [server setting](Server.md#entity-property-switch) before designing a feature around [Sure-footed](../examples/specs/sure-footed.json) or [Climbing reach](../examples/specs/climbing-reach.json). A successful application can be suspended while the switch is off and can still spend a stored charge. Property-only effects retain their timers and stacking slots. A mixed effect keeps its other operations.

Fixed values are usually fine. Frequent changes can raise CPU and network load, especially with polling-based scaling such as weight changing with altitude. Prefer a fixed bonus. For networked properties the server publishes changed values in `aura:entityProperties`. Clients read the current overrides when an entity appears and restore fields that disappear. The two fall-damage fields stay server-side. Do not edit the watched tree directly. Concurrent changes to the same field by other mods are outside current compatibility guarantees.

## Character selection

Apply [character-selection.json](../examples/specs/character-selection.json) once on the server. On success, tell the player to run `.charsel`. Check the return value before consuming the item. Existing permission, including an admin grant, prevents another dose. Creative players already have access. Vanilla handles the confirmation and resets the permission. See [eligibility and lifetime](EffectTypes.md#character-selection).

## Watched attribute scaling

For a nested watched attribute, mark its top-level tree dirty after editing the value. The server [deferred list](Server.md#deferred-watched-attributes) applies to automatic scaling notifications for active effects. Default roots are `temporalStability` and `hunger`. Each notification from an unlisted root still recalculates the entire ratio using both current values, even if the other root is deferred. Activation conditions and initial sampling always see current values.

Use `NotifyAttributeChanged(entity, key)` for private entity attributes. This explicit refresh remains synchronous. Avoid calling it in addition to marking a watched root dirty, since it can bypass deferral.

## Blended entity stats

Use [`stat` inputs](EffectTypes.md#blended-stat-inputs) for `Entity.Stats` and [`external`](#external-numeric-sources) for public properties of entity behaviors. The [sample](../examples/specs/stat-speed.json) requires a registered `damageDealt` category. Providers can read stats from other mods without referencing their assemblies.

Use `Entity.Stats.Set` and `Remove` for contributions. They mark `stats` dirty. Registering a category alone or mutating the values directly can leave existing readers unaware until another notification. If necessary, mark `entity.WatchedAttributes.MarkPathDirty("stats")` after completing the changes. Removing the last bonus can leave a valid base category. For optional integrations, check whether the provider mod is loaded separately.

A preview can identify a stat cycle without altering any live effects. It reports an incomplete estimate when a loop affects the result. Previews do not simulate subsequent deferred changes. See [stat input tests](../tests/StatInputTests.cs).

## External numeric sources

Use the recipient behavior's exact `PropertyName()` and the public C# property name, separated by a colon. For example, `thirst:CurrentHydration` reads `entity.GetBehavior("thirst").CurrentHydration` on a behavior exposing that property. Aura splits at the last colon so a behavior name can contain a domain. Use the same syntax for the optional `relativeTo` divisor. See the [version-specific HoD examples](Compatibility.md) and [full JSON](../examples/specs/external-scale.json).

```json
{
  "source": "external",
  "key": "energy:Current",
  "relativeTo": "energy:Capacity",
  "min": 0.5
}
```

This condition passes at half capacity or higher. For scaling, replace `min` with `zeroEffectAt` and `fullEffectAt`. Use public, parameterless, side-effect-free instance getters returning ordinary numeric primitives or decimal. Private getters, fields, static properties, indexers, enumerations, nullable types and nested paths are unsupported. Choose inexpensive getters. Aura caches delegates by key and concrete behavior type. Missing or invalid values fail the condition and yield zero scale, including reverse scaling. A missing provider does not prevent JSON loading.

**Lasting effects use the shared two-second polling interval.** Each recipient shares one snapshot across scaling and conditions. Aura reads newly requested properties on activation, then samples each polled key once per cycle. Optional events mark a key dirty. By default, repeated notifications produce one read at the next sample. Changed inputs refresh dependent operations. The server polling switch covers both strategies. Instant conditions read a fresh snapshot once without subscribing.

### Optional change notifications

JSON works without registration. A provider with a reliable event can register an adapter in server-side `Start` before Aura closes registration in `AssetsLoaded`. For an example behavior named `energy` exposing a public numeric `Capacity` and an `Action` event `CapacityChanged`, use the following pattern.

```csharp
var aura = api.ModLoader.GetModSystem<AuraSystem>();
aura.RegisterNumericNotifications("energy:Capacity", (entity, invalidate) =>
{
    var energy = entity.GetBehavior<EnergyBehavior>();
    if (energy == null) return null;
    energy.CapacityChanged += invalidate;
    return () => energy.CapacityChanged -= invalidate;
});
```

Register once per exact key. Return null for recipients that need polling. Raise notifications on the server thread after changing the value. The server's [Defer external notifications](Server.md#defer-external-notifications) setting controls when Aura reads the property. With deferral off, a notification can synchronously update scaling and conditions. When a ratio combines an event-driven property with a polled property, Aura uses the most recent cached value of the polled property. Notify after the provider has finished updating related values. A notification raised while Aura is already refreshing or balancing that recipient remains pending for the next regular sample to prevent recursion. Aura calls the returned cleanup action when the last user releases that key or tracking stops. Use polling if the event misses changes. Each property in a ratio can use a different notification strategy.

## Conditional effects

Use [effect counts](EffectTypes.md#effect-counts) to make a condition or scaling curve depend on other active Aura effects. For example, [Cornered](../examples/specs/cornered.json) checks for debuffs and the absence of exhaustion. It scales its damage bonus from zero to three debuffs. No provider listener or timer is needed. The stacking API reports slot usage for stacking tags. `effectTagCount` instead counts individual active instances carrying a descriptive tag.

Use [attribute comparisons](EffectTypes.md#attribute-comparisons) for flags, strings, array membership and missing keys. [Scout stride](../examples/specs/scout-stride.json) checks a watched skill flag and a private stance. For a live update after writing the stance, call `aura.NotifyAttributeChanged(entity, "example:stance")`. Mark the `example:skills` watched parent dirty after changing a nested skill. [Tempered blade](../examples/specs/tempered-blade.json) reads the material from `collectibleAttribute` and the crafting marks from `stackAttribute`. The former reads the definition’s JSON attributes and the latter reads the current stack. Item conditions are sampled when consumed. Links reevaluate on slot notification.

For the [tempered blade](../examples/specs/tempered-blade.json) example, the collectible JSON includes `"attributes": { "example:smithing": { "material": "steel" } }`. Write the crafting marks on each stack through `ITreeAttribute`. This example uses `Vintagestory.API.Datastructures.StringArrayAttribute`.

```csharp
if (slot.Itemstack is {} stack)
{
    stack.Attributes["example:marks"] = new StringArrayAttribute(new[] { "forged", "tempered" });
    aura.NotifyAttributeChanged(slot);
}
```

The example requires `example:cracked` to be absent. Setting the flag to false still leaves the key present. Use `equals` for a stored flag and `exists` for presence.

Use [nested any and all groups](EffectTypes.md#condition-groups) to combine item, player and environmental conditions. [Cave diver](../examples/specs/cave-diver.json) grants speed to a bowyer, a submerged recipient or someone in a dark area with little skylight. For total ambient illumination use `light`. For sky exposure independent of time use `sunlight`. Neither requires combining light readings yourself. Player checks listen to `characterClass` and `extraTraits`. After calling `SetStringArray("extraTraits", codes)` or modifying the array in place, call `player.WatchedAttributes.MarkPathDirty("extraTraits")`. Vanilla does not notify listeners for this array setter automatically.

[Movement conditions](EffectTypes.md#movement-conditions) can gate a stat, reaction or active presentation. [Sneaking hunter](../examples/specs/sneaking-hunter.json) keeps a single permanent grant and activates hunter vision only while crouched and stationary. Use the same specification in a `wearerEffects` child for gear. Aura samples the recipient on the server every 100 ms and shares the subscription across effects. The [polling switch](Server.md#server-polling-switch) controls these checks.

## Health, stability and protection

[Gradual body temperature](EffectTypes.md#gradual-body-temperature) uses an interval trigger and the recipient's vanilla body temperature behavior. Use [warming](../examples/specs/body-warming.json) or [cooling](../examples/specs/body-cooling.json) for repeated changes. Use `preventFreezing` for a continuous floor. An instant `modifyWatchedAttribute` write to `bodyTemp.bodytemp` has no directional target.

Use [flat HP](../examples/specs/flat-health.json) or [percentage HP](../examples/specs/health-percent.json) for an instant dose. For periodic payouts add an interval and duration as in [Bleeding](../examples/specs/bleeding.json). [Recovery](../examples/specs/recovery.json) combines periodic healing with a live health threshold. See [condition inputs, units and notifications](EffectTypes.md#numerical-activation-conditions). Check the return of `Apply` before consuming a dose. A suspended lasting effect still counts as accepted and reserves capacity.

[Maximum HP bonuses](../examples/specs/vitality.json) add to `maxhealthExtraPoints`. Each independent percentage instance snapshots the current maximum including existing bonuses. Keep the grant source stable across tier updates and reconnects to retain the snapshot. Vanilla schedules recalculation.

A single instant effect can change one meter. Use a separate application for each instant action.

```csharp
var healing = EffectSpec.Parse("""
    {"code":"example:heal-quarter","operations":[{"type":"aura:modifyHealthPercent","percent":25}]}
    """);
bool accepted = aura.ApplyDirect(player.Entity, healing, "example:heal-dose");
```

Use [oxygen deprivation](../examples/specs/oxygen-deprivation.json) for a binary air cutoff. An active `aura:waterBreathing` counters it even on land. The target needs the vanilla breathing behavior. The game controls depletion and recovery. No additional polling is required.

See [health](../examples/specs/health-percent.json), [stability](../examples/specs/stability-percent.json), [water breathing](../examples/specs/water-breathing.json) and [freeze protection](../examples/specs/prevent-freezing.json) for complete inputs. The protections can share a timed or permanent effect with other continuous operations. Use a permanent spec for linked gear or a provider grant. See [survival operations](EffectTypes.md#survival-operations) for eligibility, units and expiry behavior.

## Continuous entity effects

For ordinary falls, use [`fallDamageFactor`](EffectTypes.md#choosing-fall-protection) alone. Reserve Gravity resistance or immunity for effects that should also affect void damage.

**Leave entity weight unchanged unless you understand all affected mechanics.** Weight can influence [AI target selection](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/AI/TasksRefactored/AiTaskBaseTargetable.cs#L382-L387) and, in [1.23 pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/Entity.cs#L944-L960), both incoming and outgoing knockback on qualifying hits. Changing weight for knockback resistance alone can alter which creatures target the entity. Use [entity property modifiers](EffectTypes.md#entity-property-modifiers) only on servers that have opted in. `modifyStat` cannot change `EntityProperties.Weight`.

Use [damage resistance](../examples/specs/damage-resistance.json) or [damage immunity](../examples/specs/damage-immunity.json) on the recipient. Supply `damageTypes` as an array of [vanilla names](EffectTypes.md#damage-resistance-and-immunity). Resistance uses `1 − value`. To increase incoming healing by 20%, use either `aura:damageResistance` with `"damageTypes":["Heal"],"value":-0.2` or `aura:healingMultiplier` with `"value":1.2`. Applying both would grant 44% more healing.

Use [natural regeneration](EffectTypes.md#natural-regeneration) for passive recovery. Store `{"type":"aura:naturalRegenMultiplier","value":1.5}` in a continuous effect. Vanilla already calculates the proportional saturation cost. Adding a separate `hungerrate` penalty increases that cost again and also affects ordinary hunger. See [fast recovery](../examples/specs/natural-regeneration.json).

Apply [reduced healing](../examples/specs/healing-multiplier.json) to the recipient. Each instant heal and each healing tick uses the multiplier active at payout. For a third-party healing spell use the vanilla health pipeline.

```csharp
var treatment = new DamageSource {
    Source = EnumDamageSource.Internal,
    Type = EnumDamageType.Heal,
    Duration = TimeSpan.FromSeconds(10),
    TicksPerDuration = 5
};
player.Entity.ReceiveDamage(treatment, 20f);
```

This schedules five 4 HP heals. Each tick under `value: 0.8` heals 3.2 HP before other modifiers and the maximum HP cap. Do not pre-scale the spell. Direct writes to `Health`, passive regeneration and revival bypass the modifier.

Use [steady mind](../examples/specs/temporal-stability-drain.json) as a grant or link to a player. For environmental gains, use [temporal stability recovery](EffectTypes.md#temporal-stability-recovery). Both operations multiply their respective Prosequor rates when present. [Lantern glow](../examples/specs/emit-light.json) is a timed entity effect. To use it on equipment, change the duration to permanent and use the [equipment link](#equipment-links) pattern. The entity emits light while the link contributes. These operations accept `whileEnabled` and can share one specification when the target supports them all.

## Hot items

Use [holding](../examples/specs/heat-resist-hold.json) and [crafting](../examples/specs/heat-resist-craft.json) as separate player grants or wearer effects with distinct codes. They work together with default stacking. For a talent upgrade, retain the original grant source and code and add the second operation to its `operations` array. [Hot item permissions](EffectTypes.md#heat-resistant-hands) bypass specific inventory checks. Fire immunity alone still allows forced drops. See the [0.5.77 migration](Contracts.md#hot-item-permissions-in-0577) for older specifications.

## Night vision

Apply [fixed night vision](../examples/specs/night-vision.json) to a player for a 90-second goggles effect. Use [adaptive night vision](../examples/specs/night-vision-prosequor.json) as a permanent grant and revoke it when the talent is lost. Set `perceptionBonus` to an integer, including zero. If your mod needs a fallback, choose the fixed operation when `api.ModLoader.IsModEnabled("prosequor")` is false. Including both operations activates both visuals when Prosequor is present.

See [night vision behavior and limits](EffectTypes.md#night-vision). Filtering a tag out of the HUD leaves its visuals active.

## Seven and ten points of healing

For damage, pass a negative flat value or percentage. Both health operations accept an optional `damageTypes` array. The [mixed damage sample](../examples/specs/mixed-damage.json) uses the [least resisted type](EffectTypes.md#choosing-damage-types) on each hit. Omit the field for `Injury`.

Use `aura:modifyHealth` for standard flat healing. [heal.json](../examples/specs/heal.json) demonstrates the separate custom operation used by the [test provider](../tests/SpecTests.cs).

```csharp
static EffectSpec Healing(float amount) => new(JObject.FromObject(new
{
    code = "example:heal",
    operations = new[] { new { type = "aura:modifyHealth", value = amount } }
}));

aura.Storage(firstPotion).Add("example:contents", Healing(7));
aura.Storage(secondPotion).Add("example:contents", Healing(10));
```

An omitted duration selects an instant action. The operation must implement `IInstantOperation`. Its `CanApply` runs before `ApplyOnce`. Instant actions leave no record, timer or HUD entry. Omit stacking. Descriptive tags are optional.

## Item modifiers

Use [flexibility.json](../examples/specs/flexibility.json) on eligible finished armor. The provider handles metal checks, coating application and oil consumption. Store item operations together on that stack. [Quiet armor](../examples/specs/quiet-armor.json) combines `aura:silentArmor` with `aura:modifyItemStat`. Keep entity operations in a separate specification. All five signed wearable modifiers and clothing warmth support `add` and `multiply`. See the [item keys and examples](EffectTypes.md#item-stat-modifiers).

```csharp
var armor = aura.Storage(slot);
var oil = EffectSpec.Parse(oilJson);
armor.Add("example:oil", oil);
double? remaining = armor.Get("example:oil")?.RemainingWear;
```

Use `Set(new StoredEffect("example:oil", oil))` to replace a coating in the same slot with a fresh wear budget. Use `Set(entry with { Enabled = false })` to preserve its remaining budget while disabled. Use `Remove(id)` for removal. A timed item modifier starts on storage and keeps a stored deadline across edits. Remove it and add it again for a fresh timer. Prefer the `ItemSlot` overload for equipped items so vanilla refreshes equipment. Pure item rows have no charges, entity application, player HUD or tier table.

### Item conflict resolution

Give different coatings different storage IDs. A write to the same ID replaces that row even if it is permanent. Set `"stacking": {"sameEffect": 0, "armor-oil": 0}` on each competing item spec for one coat per piece. The category name is provider-defined. Descriptive tags alone do not declare a limit.

When applying an enabled item modifier, newest entries win. A displaced **permanent** modifier stays suppressed until it fits again. A newly displaced **timed or wear-limited** modifier is removed, oldest first. To keep displaced temporary modifiers until their own expiry, set `"overflow": "suppress"` on the incoming spec. A decrease in an existing source’s capacity, toggling its enabled state and ordinary recalculation never delete competitors. Conditions reserve slots while false.

```csharp
var storage = aura.Storage(slot);
var preview = storage.PreviewApplication(oil, "example:frost");
if (preview.CanApply)
    storage.Set(new StoredEffect("example:frost", oil));
```

Read `preview.Replaced` and `preview.Suppressed` for storage IDs before committing. Omit the ID to preview an independent new entry. `CanApply(spec, id)` checks the same proposal. Invalid specifications raise validation errors. The preview does not reserve anything. Recheck before spending an ingredient if the stack may have changed.

`GetActiveEffects()`, `GetSuppressedEffects()`, `IsActive(id)` and `IsSuppressed(id)` on storage describe item or placed block modifiers. Disabled, expired and selected but condition-inactive entries belong to neither list. Use `List()` for all retained entries including consumables.

Active rows run oldest first, then in JSON order. The server schedules only the next timed item expiry per tracked character, hotbar or backpack slot. A stack outside those slots checks deadlines on read.

For [craftsmanship.json](../examples/specs/craftsmanship.json), write `slot.Itemstack.Attributes.SetFloat("craftsmanship", 75f)` before attaching the effect. After later changes use `aura.NotifyAttributeChanged(slot)`. For [rage.json](../examples/specs/rage.json) use a permanent grant and update its server attribute as follows.

```csharp
aura.UpsertGrant(player.Entity, EffectSpec.Parse(rageJson), "example:rage");
player.Entity.Attributes.SetFloat("rage", 60f);
aura.NotifyAttributeChanged(player.Entity, "rage");
```

For [nested attributes](EffectTypes.md#nested-attribute-paths) use the same path format for scaling and conditions. For example, `"key":"health.currenthealth","relativeTo":"health.maxhealth"` with `"source":"watchedAttribute"` returns 0.25 at 5 of 20 HP. See [Last stand](../examples/specs/last-stand.json). With custom attributes, notify Aura when either operand changes. A private entity notification for `"skills"`, `"skills.archery"` or `"skills.archery.level"` reaches a reader of `"skills.archery.level"`. When changing a watched subtree, mark its top-level parent dirty. A stored item application samples both item paths once. Links keep both live.

To use automatic watched notifications, change the source to `watchedAttribute` and call `player.Entity.WatchedAttributes.SetFloat("rage", 60f)`. Omit the manual notification. For custom wear paths bypassing vanilla, call `aura.NotifyItemWear(slot, actualLoss)` once after the change. Use positive durability points or a positive clothing condition delta. Never duplicate a vanilla damage or condition callback. For repairs just mark the slot dirty.

For reverse scaling, set `zeroEffectAt` higher than `fullEffectAt`. [Unstable Fury](../examples/specs/unstable-fury.json) uses 1 and 0 for temporal stability. For a bonus that starts below 80% durability and reaches full strength at 40%, use `"scaling": {"source":"durability","zeroEffectAt":0.8,"fullEffectAt":0.4}`. Equal endpoints are invalid.

Add `"exponent": 2` inside that same `scaling` object for [quadratic scaling](EffectTypes.md#power-scaling). At 60% durability, the above range gives 25% strength with this exponent. Every scaling source accepts a positive finite exponent. The default is 1. Previews, consumed item snapshots and live effects use the same calculation. Changing the exponent adds no polling, subscriptions or timers. See [Low Health Fury](../examples/specs/low-health-fury.json) for a watched health ratio.

[Altitude scaling](EffectTypes.md#altitude-scaling) is **polling-based**. Use `"scaling": {"source":"altitude","zeroEffectAt":0.1,"fullEffectAt":0.5}` on `aura:modifyStat` for a bonus that starts 10% of the way from sea level to the top and reaches full strength halfway up. See [Deep Mining](../examples/specs/deep-mining.json) for the reverse direction. Altitude conditions and scaling on the same recipient share a two-second sample. Aura tracks only subscribed players and other entities. It samples server positions and can miss a crossing that reverses between samples. A teleport is visible at the next sample. Environmental conditions continue to run even when the recipient stands still. The [server polling switch](Server.md#server-polling-switch) can disable these contributions without stopping the parent effect. The switch covers Aura-managed polling only. Provider callbacks and timers continue.

See [item stat keys, wear and scaling](EffectTypes.md#item-stat-modifiers) for the full input contract.

## Automatic wearer effects

Use [quiet-coating.json](../examples/specs/quiet-coating.json) for a single armor coating that silences the piece and reduces the wearer’s animal seeking range. On the server, store it once with `aura.Storage(slot).Set(new StoredEffect("example:quiet", spec))`. The item competes in the provider-defined `armor-oil` category with zero extra slots. Its `wearerEffects` entry allows two additional copies on the player. Three different coated pieces can therefore contribute 10% each. Use a distinct storage ID for each competing coating. See [item conflict resolution](#item-conflict-resolution).

The parent has a permanent, time or durability duration. Provide item `operations`, `wearerEffects` or both. For a wearer-only item, omit the parent operations.

```json
{
  "code": "example:luminous-clothes",
  "duration": { "type": "permanent" },
  "wearerEffects": [
    {
      "code": "example:light",
      "duration": { "type": "permanent" },
      "operations": [{ "type": "aura:emitLight" }]
    }
  ]
}
```

Each child is a permanent entity specification. Put HUD icons, tags, recipient exclusions, stacking and entity conditions on the child. Put host exclusions, wear, item conditions and item stacking on the parent. Child operations may read the linked stack. Instant actions, child lifetimes, child wear budgets and recursive grants are invalid. An interval on a permanent child may schedule pulses while equipped. A direct duration edit on a wearer link follows the parent’s storage deadline.

By default Aura watches equipped character clothing and armor slots for this bonus. Each selected parent with passing item conditions supplies one link per child, slot and storage ID. Removal, suppression, expiration, disabling, unequipping and death withdraw the grants. Aura checks the equipped items again on respawn or login. Item modifiers remain independent of wearer immunity. Use `aura.NotifyAttributeChanged(slot)` after direct stack attribute edits. Avoid also manually granting the same bonuses. For external hosts, use explicit links.

### Item activation

Set `activation` on the item parent alongside `wearerEffects`. It controls the player's grants. The parent's own item operations, expiry and wear budget remain attached to the stack. To give two bonuses different activation requirements, store separate parents. See [duelist.json](../examples/specs/duelist.json).

```json
{
  "code": "example:guarded-stance",
  "duration": { "type": "permanent" },
  "activation": { "location": "held", "hand": "main", "otherHandTags": ["shield"] },
  "wearerEffects": [
    {
      "code": "example:guarded",
      "tags": ["buff"],
      "duration": { "type": "permanent" },
      "operations": [{ "type": "aura:damageResistance", "damageTypes": ["PiercingAttack"], "value": 0.15 }]
    }
  ]
}
```

| Location | Slots that qualify |
|---|---|
| `equipped` (default when activation is omitted) | Character clothing and armor |
| `held` | Selected main hand or physical offhand |
| `hotbar` | Selected and unselected hotbar items, including the offhand |
| `backpack` | Backpack contents, excluding the bags themselves |
| `inventory` | All of the above plus equipped bags |

Skill slots, the mouse cursor, crafting grids, chests and external inventories are excluded. Each occupied slot supplies its own grant regardless of stack size. Ordinary stacking rules still apply. The server uses slot and active selection events. It rebuilds bindings on login and respawn and rechecks bag contents when bag capacity changes. There is no periodic inventory scan.

Use [`trigger.consumeHost`](Reactions.md#using-items-as-charges) inside a wearer child for one physical item per successful reaction. The [charm example](../examples/specs/last-chance-charm.json) uses the remaining stack quantity for its uses. Store the parent once per stack. Aura handles slot removal, so a provider must avoid charging the item again in its event handler. Providers still handle physical consumption when explicitly applying stored doses.

Only `held` accepts these additional fields.

| Field | Values |
|---|---|
| `hand` | `main`, `off`, `either` (default) or `both` |
| `otherHand` | `empty` or `occupied`. Omit to allow either. |
| `otherHandTags` | Nonempty list of collectible tags. At least one must match the opposite stack. This implies occupied. |

For a matched pair, `both` requires two distinct slots with the same full collectible code. Only the main item supplies the grant. For two different items use `main` or `off` with `otherHandTags`. The example assumes a provider has assigned the `shield` tag to the other collectible. Aura reads Vintage Story collectible tags through `GetTags(stack)`. Neither the item's name nor the tags of its effects imply a match. An empty opposite hand cannot satisfy a pair or tag requirement.

Moving an item may recreate its slot-specific grant. The storage deadline, cumulative wear, hit charges and cooldown follow the item. [Deflection](EffectTypes.md#hit-deflection) from a worn armor piece still requires a strike on that piece. An explicitly held or carried defense rolls in the personal stage after immunity. It spends the item's charges. Aura does not add durability damage to a held shield.

## Equipment links

> **Keep the timer on the object it affects.** Give the wearer a permanent bonus through `Link` and unlink it on unequip. For temporary changes to the equipment itself, use a timed item modifier. A timed entity spec cannot be linked directly. Avoid using a storage deadline to simulate a personal countdown. That deadline follows the item through transfers, continues while unequipped and is shared by every live link. Editing one linked timer changes the deadline for everyone.

For a separate timed status, call `Apply` on the intended recipient. A provider can keep a 30-minute coating on a sword and apply 15 seconds of poison to an enemy on hit. The enemy's poison then expires independently of the coating.

`aura:emitLight` illuminates the recipient entity or a [placed block](VisualsandSound.md#placed-blocks). Its optional `lightHSV` defaults to `[0, 0, 10]` (white). For [additive lighting](EffectTypes.md#emitted-light), set `"operation": "add"` on the light operation and allow enough copies on the wearer. See [stacking light](../examples/specs/stacking-light.json). Linking it to a wearer makes the wearer emit light. Aura currently has no operation for making an individual armor stack emit light on its own.

[condition.json](../examples/specs/condition.json) grants up to +0.1 walkspeed, with full strength at half durability. The same source works for clothing, armor and tools. Use a permanent or wear-limited entity effect. The provider owns equip and unequip events.

```csharp
var equipment = aura.Storage(slot);
const string id = "example:stride";
const string source = "example:feet";
// At creation only
equipment.Add(id, EffectSpec.Parse(conditionJson));
// On equip or provider reconfirmation
equipment.Link(id, player.Entity, source);
// On unequip
aura.Unlink(player.Entity, source);
```

`Set` preserves an existing link when the same permanent code changes values. Removing, disabling or replacing the stored code ends that link. Link again on re-enable. Reacquire views and reconfirm links after login, entity replacement or stack replacement. Unlink on removal or unloading of an external host. A linked effect can be suppressed and resume without losing ownership. A passive storage deadline also bounds the lifetime of a live link.

## Direct effects and talents

```csharp
aura.ApplyDirect(player.Entity, brew, "example:reward");
var talent = EffectSpec.Parse(talentJson);
aura.UpsertGrant(player.Entity, talent, "example:tolerance-skill", tier);
aura.SetEnabled(player.Entity, "example:tolerance-skill", false);
```

Use [talent.json](../examples/specs/talent.json) for the tiered example. A grant requires a permanent specification. Repeating the same grant is idempotent. Tier zero withdraws it. A disabled grant remains disabled through updates until explicitly enabled. Reconfirm grants after login. Direct permanent applications have no time limit and follow the death policy below.

## Player death

Use the optional **top-level boolean** `persistThroughDeath`. Omit it or use `false` for normal cleanup. Use `true` for effects such as [learned talents](../examples/specs/persistent-talent.json).

```json
{
  "code": "example:training",
  "persistThroughDeath": true,
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:modifyStat", "stat": "meleeWeaponsDamage", "value": 0.15 }
  ]
}
```

| Source | Omitted or false | True |
|---|---|---|
| Direct application or consumed potion snapshot | Dispelled on the dead player | Keeps its identity and remaining time |
| Grant directly on the player | Removed even if permanent | Keeps its tier and enabled state. Reconfirm after login as usual. |
| `aura.Storage(player.Entity)` | Entry removed and its live links end | Keeps the entry, charges and links |
| Item, block or another entity supplying a live link | Follows the external host | Same |
| Item modifiers and unused potions in inventory | Remain on their stacks | Same |
| Completed instant action | No reversal or replay | Same |

A preserved timer stops at death and continues from its remaining duration on respawn. This also freezes periodic pulses and their progress. The server counts overlapping offline and death time once. Continuous contributions stay attached. Stacking is reevaluated when other effects disappear, so a suppressed copy can become eligible. The flag grants no immunity to explicit removal, replacement, expiry or uninstall.

Inspect `status.Spec.PersistThroughDeath` and `status.IsPaused`. The latter describes a suspended clock. `Changed` reports `death` for a removed live instance, `deathPaused` for a paused timer and `deathResumed` for a timer resumed in memory. A permanent effect without scheduled work needs no pause notification. Dormant records and stored specifications have no live callbacks.

The server uses the player's saved rows, active effects and outgoing link index. It does not poll players or scan inventories.

## Area emitters

[Stationary area emitters](AreaEmitters.md) accept complete permanent specifications in a block entity behavior. Use the [cuboid](../examples/areas/cuboid.json), [column](../examples/areas/column.json) or [room](../examples/areas/room.json) example as a starting point.

## Host storage

For an operation that acts directly on an item stack or placed block, see [Custom host operations](HostOperations.md). Register `IAuraItemOperation` or `IAuraBlockOperation` in server `Start`. Use `storage.Evaluate(type, baseValue)` where your mod calculates the result. Typed activation and deactivation callbacks are optional.

See [AuraStorage](AuraStorage.md) for block JSON, charged interactions, linked grants and cleanup on unload.

| API | Persistence and responsibilities |
|---|---|
| `aura.Storage(slot, hostTags)` | Uses the current stack and calls `slot.MarkDirty()` on writes. |
| `aura.Storage(stack, markDirty, hostTags)` | ItemStack attributes. Supply a callback and relevant host tags when needed. |
| `aura.Storage(entity)` | Entity attributes. Uses the entity tag registry unless you supply tags. |
| `aura.Storage(blockEntity, hostTags)` | Add `"entityBehaviors": [{"name": "AuraStorage"}]` to a block with a block entity. Writes through its behavior and marks the block entity dirty. |

Call `List()`, `Get(id)`, `Add(id, spec)`, `Set(stored)` or `Remove(id)` on a view. For a stored entity effect, `storage.Add("example:dose", spec, charges: 10, lifetime: 30, unit: "minutes")` creates ten uses with a shared deadline. Each accepted snapshot spends one charge. Links do not spend charges. Unlinked storage expires lazily on access. `ExpiresAtMs` is an absolute Aura world-clock value. Use `aura.NowMs` for comparisons. Storage time and the duration starting at application are independent. Player applied timers freeze offline. Item and block storage deadlines use world time even while unloaded.

The tree key is `aura:stored`. Ordinary splits copy the tree. For identical doses, use the same storage ID and matching state, including charges and deadlines. Vanilla compares the stored attributes and enforces its usual stack limits. Aura does no averaging.

`EffectSpec` writes compact JSON with recursively sorted object keys and string lists named `tags`, `excludedHostTags`, `excludedTargetTags` or `otherHandTags` in ordinal order. Use these names only for unordered tags. Whole numbers such as `10.0` serialize as `10` within the safe integer range. All other arrays retain their order, including operations, conditions and presentation layers. Explicit defaults and omitted fields remain distinct. Existing item records keep their previous representation until rewritten.

## Stacking

```json
{
  "code": "example:tonic",
  "tags": ["buff", "regeneration"],
  "duration": { "type": "time", "value": 2, "unit": "minutes" },
  "stacking": { "sameEffect": 1, "brew": 2, "example:tonic": 0 },
  "overflow": "reject",
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.1 },
    { "type": "aura:modifyStat", "stat": "meleeWeaponsDamage", "value": -0.05 }
  ]
}
```

Every persistent effect has an implicit `sameEffect` slot even if `stacking` is absent. Other keys opt into categories. Values are nonnegative integer **bonuses**. Each limit starts at one, adds the largest participating instance bonus and adds recipient modifiers, with a minimum of one. The incoming candidate participates. Only active instances contribute to observable capacity. No gameplay categories are predefined.

The tonic permits two copies of its own code, three distinct brew codes and one distinct tonic code. All constraints apply together. Its descriptive tags never occupy slots. A plain name such as `brew` is shared across mods. Qualify private categories. Both operations share one instance, deadline and stacking decision.

| Incoming policy | Result when full |
|---|---|
| Omitted | Refresh the shortest same-code timer or replace the oldest conflicting category member. |
| `refresh` | Same as the default. |
| `reject` | Fail before replacing any existing instance. |
| `replaceOldest`, `replaceNewest`, `replaceShortest` | Select by application order or remaining time. Category eviction releases all participating copies of the chosen code. |
| `replaceWeakest` | Select the lowest existing numeric rating. Set `comparisonValue` on all participants to make them comparable. |
| `suppress` | Keep excess instances waiting for a slot. |

A displaced permanent effect keeps its provider and can resume. If capacity falls, excess instances are suppressed and timed deadlines keep advancing. Suppressed effects do not pulse or contribute stats. Use `SetTagLimitModifier(target, "brew", source, bonus)` or `SetStackLimitModifier(target, code, source, bonus)` for a signed recipient bonus. Zero removes that provider's bonus. Reapply direct modifiers after login. Avoid counting the same talent twice.

## Registering player shape parts

In your mod's `Start`, register an exact group of element names before server `AssetsLoaded`. Use a stable key in your own namespace.

```csharp
if (api.Side == EnumAppSide.Server)
{
    var aura = api.ModLoader.GetModSystem<AuraSystem>();
    aura.RegisterPlayerShapePart("wings:feathers", "LeftWing", "RightWing");
}
```

```json
{ "type": "aura:hidePlayerShape", "parts": ["wings:feathers", "tag"] }
```

Use the case-sensitive element names in the assembled player shape, including any prefixes applied by the model or wearable loader. Each match hides that element and its entire subtree. Choose specific names to avoid hiding unrelated children. Missing elements on another model have no effect. Unknown logical keys fail effect validation. Duplicate registrations and registrations with no names are rejected.

The server resolves keys to names, unions overlapping groups and sends a single watched snapshot only when the result changes. Reserved built-ins use fixed mask bits. Custom parts require no bit allocation, client registration or new operation class. Clients rebuild a remote player's mesh for geometry changes. Held items and overhead tags use draw checks. Independent renderers are outside this API. See [player visibility](EffectTypes.md#player-visibility).

## Operation discovery

Use this server API to decide which operations your mod can offer. Pass the exact, case-sensitive operation type from an `operations` entry, such as `aura:stepHeight`. One brew can use several operations. Its effect code, an instance ID and a tag are separate identifiers.

```csharp
var aura = api.ModLoader.GetModSystem<AuraSystem>();
var capability = aura.GetOperationCapability("aura:stepHeight");
if (capability.IsAvailable)
{
    // Offer the stepping variant of your item.
}
else
{
    api.Logger.Debug("Step height {0}, reason {1}", capability.State, capability.Reason);
}
```

| Member | Result |
|---|---|
| `GetRegisteredOperations()` | A sorted snapshot of codes, including extensions. No provider checks run. |
| `IsOperationRegistered(code)` | An exact registry lookup. |
| `GetOperationCapability(code)` | One snapshot with `Code`, `State`, optional `Reason`, optional `ClientIntegration` and the three flags below. |
| `IsOperationEnabled(code)` | Whether server and provider settings permit the operation. A missing dependency can still prevent use. |
| `IsOperationAvailable(code)` | Whether the server is ready and all known operation-wide checks pass. |
| `GetOperationCapabilities()` | Sorted snapshots of every registered operation. Calls each applicable provider check. |
| `IsPollingEnabled` | Server polling availability for inputs such as altitude or environmental light. |

| State | Registered | Enabled | Available | Example |
|---|---|---|---|---|
| `NotRegistered` | No | No | No | An optional provider never registered its type |
| `NotReady` | Yes | No | No | World startup is incomplete or Aura has been disposed |
| `Disabled` | Yes | No | No | `EnableSteppingEffects` is off or Aura has been uninstalled from the world |
| `Unavailable` | Yes | Yes | No | A required integration is missing or the provider's check failed |
| `PartiallyAvailable` | Yes | Yes | No | Only some item stats or visibility parts work. Query the specific operation below. |
| `Available` | Yes | Yes | Yes | The server knows of no operation-wide blocker |

Use the enum for branching. `Reason` is a diagnostic string that can include the blocking setting. Look up one snapshot when you need several flags. Run queries on the server thread. Registration takes place during startup and closes in server `AssetsLoaded`. Check availability once the world is running. Recheck when making a decision because server configuration and provider state can change. Aura adds no polling, client traffic or effect instances for discovery.

| Server switch | Operation codes in the `aura` domain |
|---|---|
| `EnableEntityPropertyEffects` | `modifyEntityProperty` |
| `EnableActionSpeedEffects` | `actionSpeed` |
| `EnableSteppingEffects` | `stepHeight`, `stepUpSpeed` |
| `EnableClimbingEffects` | `wallClimbing`, `climbingSpeed` |

`EnablePollingEffects` affects individual inputs. A fixed `modifyStat` remains usable when polling is off. The landing damage formula switch leaves `fallGravity` available. `nightVisionProsequor` checks whether Prosequor is enabled on the server and reports `ClientIntegration = "prosequor"`. The server cannot verify a remote client's Cat Eyes bridge. Vanilla `nightVision` has no such dependency.

Discovery describes a type. Use `Validate` for the specification, [preview](#application-previews) for a particular recipient and [the returned result](#application-results) for the actual outcome. An operation-wide check cannot guarantee a particular item stat, target, external property, client renderer or mod interaction.

For `modifyItemStat` and `hidePlayerShape`, pass a complete operation object to check the selected stat or visibility parts. A type-wide `IsOperationAvailable` returns false for partial availability. Other operation types use the object's `type` for discovery. A duration or wearer effect can introduce additional requirements, so use preview to check the whole application.

```csharp
var operation = JObject.Parse("""
    {"type":"aura:modifyItemStat","stat":"walkSpeed","operation":"multiply","value":0.75}
    """);
OperationCapability capability = aura.GetOperationCapability(operation);
bool usable = capability.IsAvailable; // Equivalent to aura.IsOperationAvailable(operation)
```

On 1.22.8 the missing vanilla knockback getter makes the type partially available even with every patch installed. On 1.23.0-pre.4 the getter is present.

### Reporting custom operation availability

Standard registration assumes availability while Aura is running. Supply an optional callback when the provider owns additional settings or dependencies.

```csharp
aura.RegisterEffectType<RestoreMana>("example:restoreMana", () =>
{
    if (!settings.EnableMana) return OperationState.Disabled;
    return manaService == null ? OperationState.Unavailable : OperationState.Available;
});
```

The callback runs synchronously on discovery. Keep it cheap and free of mutations. Exceptions, invalid states and recursive checks yield `Unavailable` for the affected query. The callback is advisory. Your operation still owns its runtime checks. Aura never constructs the operation or calls its gameplay callbacks to discover availability.

## Operation contract

Call `aura.RegisterEffectType<MyOperation>("mymod:operation")` in server-side `Start`. The class must have a public parameterless constructor. See [Operations.cs](../src/Core/Operations.cs). Validate settings in `Configure(JObject settings, bool periodic)`. Keep configuration side-effect free because it can run during storage, validation and restore. Store per-target state using `context.Key`. Each operation receives its own stable key. The target is `context.Host` in the existing operation interface. For stored applications, `context.Origin` describes the holder.

| Kind | Configuration | Implementation |
|---|---|---|
| Instant | Omit duration or specify `{"type":"instant"}` | One `IInstantOperation` with `CanApply` and `ApplyOnce` |
| Continuous | Timed, permanent or wear-limited equipment duration, optional `{"type":"whileEnabled"}` trigger | Implement `IAuraOperation.Activate` and undo only your own contribution in `Deactivate` |
| [Event reactions](Reactions.md) | Combat, lifecycle, condition edges or a registered provider event | Use instant actions or `aura:applyEffect`. See [vampirism](../examples/specs/vampirism.json), [poisoned blade](../examples/specs/poisoned-blade.json) and [berserker](../examples/specs/berserker.json). |
| Incoming attack | [Hit deflection](EffectTypes.md#hit-deflection) with `onHitReceived` | Use `aura:deflect` alone. See [talent](../examples/specs/arrow-catch.json) and [armor](../examples/specs/deflecting-armor.json). |
| Periodic | Timed, permanent or wear-limited equipment duration and `"trigger":{"type":"interval","value":3,"unit":"seconds"}` | Handle `Pulse`. Missed intervals use `skip`. |

A timed duration uses `type: time` with a positive value and unit. Units are `milliseconds`, `seconds`, `minutes`, `hours`, `gameHours`, `gameDays`, `gameMonths` and `gameYears`. Calendar periods resolve once when their timer starts. A permanent duration is `{"type":"permanent"}`.

See [all 28 vanilla stat keys with example values](EffectTypes.md#vanilla-stat-keys) for `aura:modifyStat`.

The entity stat and capacity operations are `aura:modifyStat` and `aura:modifyStackLimit`. Both accept `value` or `valueByTier`. Stat contributions use addition. Limit modifiers accept integer values and either `scope: sameType` with `tag` or `scope: sameEffect` with `effect`. Give capacity providers their own code and omit their stacking dictionary to avoid circular dependencies.

Optional top-level fields include [`dispellable`](#cleansing) (boolean, defaults by duration and origin), [`persistThroughDeath`](#player-death) (boolean, default false), `icon` (asset path), [`iconUV`](#status-bars) (pixel rectangle), `excludedHostTags` and `excludedTargetTags` (arrays). Host exclusions are checked by the storage API. Entity target exclusions use entity tags. Item modifiers check both exclusion lists against the supplied host tags. The HUD displays the supplied icon when the effect matches a bar filter. Your provider controls eligibility. Aura resolves the configured scaling sources and wear budgets.

## Item tooltips

Aura appends a section for each live stored effect when Vintage Story builds a standard item slot description. A provider only needs to store an effect on the stack. For example, store [Oil of Flexibility](../examples/specs/flexibility.json) on a finished piece of armor.

```csharp
aura.Storage(slot).Add("oil", spec);
```

With 87 points of wear left, the English description shows the effect name, **Wear remaining 87**, **Walking speed ×0.75** and **Durability loss ×1.3**. The first multiplier applies to the armor's own walking speed modifier. A walking speed penalty of −0.20 becomes −0.15.

Armor and weapon tooltips keep the vanilla durability line. Stored application charges appear on the effect itself. Each charged `wearerEffects` entry shows its own remaining attempts, even with a custom description. For example, change the parent duration in [deflecting armor](../examples/specs/deflecting-armor.json) to `{"type":"durability","fraction":0.1}`. On a 1,000-durability item after 13 points of wear and two attempts, the tooltip includes both lines.

```text
Wear remaining 87
While equipped: Armor deflection · Charges 1
```

A [deflection-only coating](EffectTypes.md#hit-deflection) disappears from the tooltip on its last attempt. A spent reaction shows **Charges 0** only when another effect keeps the coating in place. Unlimited reactions omit the counter. This display does not grant weapons an armor interception ability.

For a consumable, **Lasts** describes the effect after application. **Storage expires in** describes a separate deadline on the item. Item-only modifiers show **Remaining** when timed. Timers use hours, minutes and seconds and follow the client's `UseGameTime` setting. They refresh when the game requests the description. The client also shows available charges, pulse interval, paused or disabled state and whether conditions apply.

Numbers describe the stored operations. Signed amounts are additions in the stat's own units, × indicates a multiplier and % indicates a percentage. Scaling shows the base value and source. Conditions, stacking, tier selection and recipient defenses can change the eventual result. A stored entry does not guarantee activation. Aura reads synchronized stack data without consuming charges, recompiling operations or asking the server for a preview.

### Provider localization

For effect code `example:flexibility`, add optional keys in `assets/example/lang/en.json` and corresponding language files.

```json
{
  "aura-effect-flexibility": "Oil of Flexibility",
  "aura-description-flexibility": "Reduces the speed penalty of this armor at the cost of faster wear.",
  "aura-operation-restoreHealth": "Restore health"
}
```

- `aura-effect-<path>` supplies the title. Without it Aura splits the effect code path into words.
- `aura-description-<path>` replaces the generated operation lines while keeping timers, charges and wear. Omit it to preserve the rolled numbers of individual items. This text is static for that effect code.
- `aura-operation-<path>` in the operation owner's domain supplies a label for a custom operation such as `example:restoreHealth`. Aura cannot infer the meaning of arbitrary custom parameters.

Players can disable all Aura item sections in **IMM → HUD and tooltips → Show item effect tooltips** or set `"ShowItemTooltips": false` in [aura-hud.json](../examples/hud/aura-hud.json). The default is true. This setting leaves the status bars, other mods' descriptions and gameplay intact. Custom interfaces that bypass the standard slot description and effects created only at consumption time have no automatic preview.

## Status bars

**IMM → HUD and tooltips → Show effect notifications** enables private, localized chat messages on this client. The default is `"ShowEffectNotifications": false` in [aura-hud.json](../examples/hud/aura-hud.json). The first snapshot establishes the current status list silently. Following snapshots announce gains, losses and changes in active stack count by effect code, including effects hidden by the bar filters. Conditional activation and suppression can cause a gain or loss. Timer refreshes, charge changes and instant actions produce no messages. Aura uses the existing HUD packets.

Release the mouse cursor and hover over an active icon. The client shows the localized title and provider description, base operation values for the active tier, conditions, counters, duration and the origin code when supplied. A custom operation uses its localized name. Provide a description for custom parameters. Numbers exclude scaling and resistance adjustments. The tooltip uses the private status snapshot, never requests details on hover and leaves mouse input with the game. The item tooltip toggle only affects inventory descriptions.

Provide descriptive tags and a client-accessible PNG on the specification. A provider with server-only C# code can distribute its art separately. The private status packet includes display fields and the active night vision settings. Each active copy is drawn independently.

```json
{
  "code": "example:diving",
  "tags": ["buff", "water"],
  "icon": "example:textures/effects/status-sheet.png",
  "iconUV": [32, 0, 64, 32],
  "duration": { "type": "time", "value": 20, "unit": "minutes" },
  "operations": [{ "type": "aura:waterBreathing" }]
}
```

Omit `iconUV` to draw the entire PNG. For a sprite sheet, set `iconUV` to `[left, top, right, bottom]` in whole pixels from the top-left corner. Right and bottom are exclusive. The example selects the second 32×32 tile in the top row. The HUD fits the selected region into the icon square and preserves its proportions.

For a 10×10 icon in the top left of a 12×12 PNG, use `"iconUV": [0, 0, 10, 10]`. Choose PNG dimensions divisible by four and leave padding between sprites to reduce mipmap bleed. The crop itself can have any positive dimensions. The server rejects malformed rectangles, negative coordinates and crops without an `icon`. If a crop extends outside the PNG, the client logs a warning once per cached region and shows the full [question mark](../assets/aura/textures/effects/question.png). An omitted, missing or unreadable icon uses the same fallback.

The client reads [aura-hud.json](../examples/hud/aura-hud.json) from ModConfig. [IMM](https://mods.vintagestory.at/show/mod/66824) edits `Filters.Buffs` and `Filters.Debuffs` as client-side strings. A positive tag must match. A tag prefixed with `-` vetoes that bar even if another tag matches. Each instance appears in its first matching bar. Unmatched entries are hidden. The list can be empty.

The top-level boolean `UseGameTime` defaults to `true`. IMM exposes it as **Show timers in game time**. Once per second the client converts the remaining unpaused milliseconds to game time using the current `SpeedOfTime × CalendarSpeedMul`. If the rate is unavailable, nonpositive or nonfinite, the HUD falls back to real time. Set the switch to `false` for real time at any calendar speed. Both modes round up to whole minutes. Calendar speed changes can shift a displayed estimate while the server keeps the original deadline. All bars share this setting.

| Bar setting | Meaning |
|---|---|
| `Filter` | Name in the top-level `Filters` dictionary. Each value is comma-separated text. |
| `Anchor` | `minimap` uses the left edge of an open upper-right minimap, otherwise the right screen edge. `left` and `right` use the corresponding screen edges. |
| `StartX` | Signed horizontal offset from the anchor. Leftward bars align their first icon's right edge here. Other directions align its left edge. |
| `StartY` | Offset down from the top of the screen or the bottom of the previous bar. |
| `FollowPrevious` | When true, use the previous bar's bottom, including wrapped rows. A bar reserves at least one row so the default debuff line stays in place. |
| `Growth` | `left`, `right`, `up` or `down`. Horizontal bars wrap downward. Vertical bars wrap rightward. |
| `IconSize`, `TextSize` | GUI units. Defaults are 40 and 13. Icons cap at 64 physical pixels. The standard VS font scales down for long timers. |
| `WrapCount`, `Gap` | Icons per row or column and spacing in GUI units. Defaults are 10 and 4. |

For a third bar, add `"Talents": "talent"` to `Filters` and append `{"Filter":"Talents","FollowPrevious":true,"StartY":4}` to `Bars`. To keep talents out of earlier bars, add `-talent` to those filters. Additional bars use the file directly. IMM's [descriptor](../assets/aura/config/imm.json) declares the client timer switch, both default filter strings and the separate server polling switch.

## Cleansing

Call `AuraSystem.Cleanse` on the server for the number removed. The following calls are independent alternatives.

```csharp
int removed = aura.Cleanse(player.Entity, tags: ["poison", "-buff"], count: 3);
```

```csharp
int removed = aura.Cleanse(player.Entity);
```

For a conditional dose, pass the [antidote spec](../examples/specs/antidote.json) to `ApplyDirect` or store it and use `storage.Apply`. Both report `NoApplicableEffect` if no eligible instance changed or was removed. Consume the item only on success. Aura handles charges on the stored entry. Each removed instance raises `Changed` with reason `cleansed`. A successful instant operation also emits `instant`.

Use [selection and protection rules](EffectTypes.md#cleansing) to choose which effects are eligible. `status.Spec.Dispellable ?? (!status.IsGrant && status.RemainingMs.HasValue)` resolves the default for an applied status. Explicit provider removal, death and uninstall retain their own rules.

### Editing magnitude

Use [partial cleansing](EffectTypes.md#partial-cleansing) to apply tag filters, the dispel policy and a count limit. The result counts distinct changed or removed instances. Fractions are in [0, 1]. Both default to zero, so an empty call changes nothing.

```csharp
int changed = aura.PartialCleanse(player.Entity, magnitudeReduction: 0.5,
    durationReduction: 0.25, tags: ["poison", "-buff"], count: 2);
```

For direct provider control, use an applied instance ID from `GetRetainedEffects`. These calls are independent examples.

```csharp
aura.MultiplyMagnitude(host, id, 0.5); // halve the current multiplier
aura.SetMagnitude(host, id, 1.5);      // 150% of original strength
aura.SetMagnitude(host, id, 1);        // restore original strength
```

- `EffectStatus.InstanceMagnitude` is the stored multiplier before defenses. `MagnitudeFactor` is the combined factor, including current magnitude resistance. At 50% resistance and 0.5 instance strength, the combined factor is 0.25. For an operation that multiplies by 1.4, the effective multiplier is 1.1.
- Direct edits bypass dispel restrictions. They affect only the addressed live instance, including an equipment link. They never rewrite the source item. Unlinking and creating a fresh link starts a new instance. Use the existing [duration methods](#editing-durations) separately when the item's deadline itself should change.
- Supply a finite nonnegative multiplier. The result must fit a float. The methods return false for invalid values, unknown or expired instances, disabled Aura, and effects without an eligible numeric operation. A valid unchanged value returns true. Setting zero leaves the status in place. Restore it with `SetMagnitude` because multiplying zero cannot raise it.
- Reconfirming or updating a grant retains its multiplier. Refreshing a timed dose resets it. A changed instance raises `magnitudeChanged`, including a combined strength and timer edit. Timer-only edits raise `durationChanged`. The usual `cleansed` reason applies to full removals.
- Custom numeric operations can implement [`IMagnitudeOperation`](../src/Runtime/Magnitudes.cs) in place of `IAuraOperation`. It adds no members. Opt in only if the operation applies the supplied factor. [Stride](../examples/MinimalProvider/Stride.cs) demonstrates this. Existing unmarked operations still receive `MagnitudeFactor` when part of an eligible mixed effect. A status consisting entirely of unmarked custom operations cannot be selected for strength-only edits.

## Effect defenses

Use [effect immunity and resistance](EffectTypes.md#effect-immunity-and-resistance) for incoming effect tags. A blocked instant or independent timed application returns `false`. A suppressed permanent effect or grant is accepted. Check `IsImmuneSuppressed` on a retained status. The `immune` event reason indicates disposal of a timed effect. A change to a retained effect can emit `resistanceChanged`.

**Provider API change in 0.5.26.** Implement `IInstantOperation.ApplyOnce(Entity host, float magnitudeFactor)`. Rebuild providers that implement this interface. Multiply the final signed amount by the supplied factor. For a multiplier use `1 + (value - 1) * magnitudeFactor` and clamp to the operation's valid range. Leave nonnumeric actions unchanged. See [HealingProbe](../tests/SpecTests.cs).

Continuous and periodic operations receive `context.MagnitudeFactor` (default 1). When the factor changes, Aura deactivates the old contribution and activates the new one under the same key. Keep activation reversible. Do one-time work in an instant operation and recurring payouts in `Pulse`. Never mutate the shared definition with a recipient's factor.

## Scheduling and persistence

Aura resolves calendar units once. At 30 times normal speed a 24-hour game day becomes 2,880,000 ms. Later changes to calendar speed affect newly calculated durations. Store and edit deadlines on `aura.NowMs`. The world checkpoint survives a restart. The server uses the unpaused time API where available and otherwise advances a shared clock from simulation ticks.

The [scheduler](../src/Runtime/Timing.cs) groups callbacks by deadline and tracks each action's current slot. A reschedule removes the previous entry. The [server clock](../src/Runtime/WorldClock.cs) arms the next callback for the earliest due work and disarms it when idle. Pulses use `skip`. A late wake can execute a due pulse once and advance to the next original interval boundary. Missed intervals never run in a burst. Expired effects still receive cleanup.

A player normally pauses offline. A stored item can continue aging in an unloaded chest. Choose the [owner](#three-different-objects) before choosing a timer. See the [save layout](Contracts.md#save-format-1) and [ownership rules](#player-death).

## Editing durations

Call these methods on the server. Use the applied instance ID from `GetRetainedEffects`, or the stored entry ID on an `EffectStorage` view. Each call below is a separate example.

```csharp
aura.AddDuration(player, effect.Id, -5_000);                 // subtract five base seconds
aura.MultiplyDuration(player, effect.Id, 1.5);              // extend remaining time by 50%
aura.SetDuration(player, effect.Id, 30_000);                // thirty base seconds left
aura.SetExpiration(player, effect.Id, aura.NowMs + 60_000); // absolute simulation time
aura.SetDuration(player, effect.Id, null);                  // remove the deadline
aura.Storage(slot).AddDuration("example:oil", 300_000);     // extend the coating by five minutes
```

On an applied effect, `AddDuration` and `SetDuration` use **base milliseconds**. `MultiplyDuration` scales the remaining budget. `SetExpiration` sets an absolute simulation deadline at the current rate. Later changes to resistance can move that deadline. Inspect `BaseRemainingMs`, `DurationRate`, `RemainingMs` (actual time) and `MagnitudeFactor` on `EffectStatus`. A rate of 1.5 consumes 30 base seconds in 20 seconds.

All four methods on storage omit the entity argument. A linked status shares the stored entry's deadline with every other recipient. An edit follows the item through transfers. Use `Storage(slot)` for automatic dirty marking. A consumed dose has its own timer, independent of the bottle. Editing storage changes the entry's lifetime and leaves the duration of future doses as specified. To reward a talent only on new applications, calculate the bonus when creating each new dose or coating.

- Both setters accept `null` for no time limit. Either setter can time a permanent grant. Charges, wear limits, provider removal and other end conditions still apply.
- Addition and multiplication require a deadline. Multiplication rounds up to milliseconds. Zero remaining time or a past deadline expires immediately without a final pulse.
- Missing or expired IDs, negative or nonfinite factors and overflow return `false`. A successful edit returns `true`, including an unchanged deadline. Instant actions leave no editable status.
- Disabled, suppressed and protected effects are eligible. Paused timers retain the new delay until resume. Absolute deadlines are measured against `aura.NowMs` at the call. Disconnected players have no live status to edit.
- Changes preserve stack position, instance ID and pulse phase. Aura updates the saved timer, scheduler and HUD and emits `durationChanged` for changed live instances or `expired` on expiry. Read the updated `RemainingMs` from a fresh snapshot. The application spec stays unchanged.

## Inspection

### Resistance queries

Call these read-only methods on the server thread before deciding whether to spend a resource.

```csharp
var response = aura.GetEffectResistance(target, "poison", "debuff");
bool poisonImmune = aura.IsImmuneToEffect(target, "poison", "debuff");
bool fireImmune = aura.IsImmuneToDamage(target, EnumDamageType.Fire);
double fireMultiplier = aura.GetDamageMultiplier(target, EnumDamageType.Fire);
double fireReduction = aura.GetFlatDamageReduction(target, EnumDamageType.Fire);
var preferredForHit = aura.GetLeastResistedDamageTypeForAmount(
    target, 4f, EnumDamageType.Fire, EnumDamageType.Poison);
var preferred = aura.GetLeastResistedDamageType(target, EnumDamageType.Fire, EnumDamageType.Frost);
```

- `EffectResistanceInfo` exposes `Immune`, `MagnitudeMultiplier` and `DurationRate`. Check immunity first. The neutral result is `false, 1, 1`. A multiplier of 0.5 halves numerical contributions and a rate of 1.5 spends 1.5 seconds of duration each second. Pass all incoming tags including bypass tags. A tag query cannot predict stacking, activation conditions or a new defense's graph dependencies.
- Damage queries include active Aura damage modifiers targeting the supplied type. Zero means immune, 1 means unchanged and 1.5 means 50% more damage. `Heal` includes `healingMultiplier` for ordinary healing. A revive or natural regeneration follows its own rules.
- `GetFlatDamageReduction` returns the signed total HP reduction after tag resistance. A flat reduction can absorb the entire hit without making the recipient immune. It is separate from `GetDamageMultiplier`.
- For a known incoming HP amount use `GetLeastResistedDamageTypeForAmount`. Supply a finite nonnegative amount and at least one candidate. The greatest remaining HP damage wins after Aura percentage modifiers and [flat reduction](EffectTypes.md#flat-damage-reduction). `GetLeastResistedDamageType` remains a multiplier-only comparison. Both queries keep the first type on ties.
- Queries never run damage handlers, roll deflection, change cooldowns or spend charges. Vanilla armor, shields and other mods' callbacks are outside the result.


Use `GetActiveEffects`, `GetRetainedEffects`, `GetEffect(target, id)`, `GetStackCount`, `GetStackLimit`, `GetTagCount` and `GetTagLimit`. Inspect `Spec`, `Origin`, `IsGrant`, `Enabled`, `IsSuppressed` and `RemainingMs` on status snapshots. Subscribe to `Changed` for lifecycle events.

### Lifecycle notifications

To raise gameplay events, use [RegisterTrigger and FireTrigger](Reactions.md#provider-events). A preview of an effect with reactions is incomplete because the event context is unknown. Previewing never rolls, spends charges or executes a reaction.

Subscribe to `aura.Changed` on the server and unsubscribe on disposal. An `EffectChange` includes the recipient in `Host`, a `Reason` string and an `EffectStatus` snapshot. Match the instance ID to follow one application. Match the effect code to observe all providers of that effect. A change to one stack can trigger notifications for other affected instances. Keep callbacks short and use the application result for rejections.

```csharp
void Observe(EffectChange change)
{
    if (change.Status.Code != "aurasample:quick-step") return;
    api.Logger.Debug("Stride {0} on entity {1} ({2})",
        change.Reason, change.Host.EntityId, change.Status.Id);
}
aura.Changed += Observe;
// Save the delegate and call aura.Changed -= Observe when disposing the provider.
```

## Bulk removal

Run these methods on the server thread for one loaded recipient. Each returns an `int` counting removed instances, including separate stacks. Zero means no match. Selectors are exact and case-sensitive.

| Example | What it removes |
|---|---|
| `aura.RemoveByCode(target, "example:stride")` | Every instance of that qualified effect code across sources |
| `aura.RemoveByDomain(target, "example")` | Effects with codes starting with `example:`. A code like `exampletools:stride` survives. |
| `aura.RemoveByTag(target, "poison")` | Instances carrying the literal tag across all domains |
| `aura.RemoveBySource(target, "example:boots")` | Every instance with that application source key |
| `aura.RemoveAll(target)` | All applied instances on the recipient |

For example, if boots grant `shared:stride` under the source `example:boots`, use `RemoveBySource` to withdraw only their contribution. `RemoveByDomain(target, "shared")` would also withdraw unrelated grants in that namespace. Aura determines the domain from the effect code alone.

These methods bypass dispel restrictions and include suppressed, disabled, permanent and death-persistent effects. Use `cleanse` for dispel rules or `RemoveInstance(target, id)` for a single copy. Removing a link leaves its underlying item or block entry and charges intact. Equipment, talents and emitters can grant the effect again. Withdraw the provider first if the effect must stay gone.

Aura takes a snapshot of matches, cleans up each instance, rebalances the recipient and rearms the scheduler once per nonempty batch. Each live removal raises a `Changed` event with reason `removed`. No world scan occurs. The code, domain, tag and all filters operate on unexpired instances from the recipient's runtime state. Grants waiting for provider confirmation after reload are outside that set. `RemoveBySource` can also withdraw a saved grant by its key before confirmation. This returns 1 without a live removal event.

## Development releases

Use a disposable world for [persistence tests](AuraTestProvider.md#3-persistence). Each [sample specification](../examples/specs) is input for your provider. Aura registers C# operation types and requires the complete specification on application. There is no effect file discovery or lookup by code.

## Server commands

### Harmony patch isolation

Administrators with `auraadmin` or `controlserver` can run `/aura patches` for a summary and `/aura patches wearablestats` for the owner, targets reached during installation, affected features and any failure. Use `/aura types aura:modifyItemStat` to check availability. These commands work with testing disabled. The server reports its own installation. Check the client log for a remote rendering problem.

Each group installs once under `aura.<group>`. Aura logs each installation failure once, removes the failed owner's hooks and continues with independent groups. Turn on `EnablePatchDiagnostics` under server IMM **Debug** to log successful groups once per session. It defaults to false. Restart after correcting the cause. The switch never retries installation. If rollback itself fails, startup stops because partially installed hooks could still run. This protection covers installation failures. It cannot detect every runtime conflict with another mod.

| Group | Gameplay dependency or fallback |
|---|---|
| `reactions` | Health pipeline observation for [combat and healing events](Reactions.md#combat-events) |
| `mapvisibility` | [Player map concealment](EffectTypes.md#player-visibility). A failed hook blocks effects requesting `map`. Other visibility parts remain available on their own. |
| `shieldreaction` | Vanilla shield protection for `onBlock` |
| `deflection` | `deflect` and armor hit identification, independent of wear modification |
| `smithing` | `actionSpeed` |
| `stepping` | `stepHeight`, `stepUpSpeed` |
| `climbing` | `wallClimbing`, `climbingSpeed` |
| `groundmovement` | [`groundSpeed`, `terrainPenaltyResistance`](EffectTypes.md#terrain-dependent-movement) |
| `fallgravity` | `fallGravity` |
| `falldamage` | Falls use vanilla landing damage if this fails |
| `regeneration` | `naturalRegenMultiplier` |
| `oxygen` | `oxygenDeprivation` |
| `stability` | `temporalStabilityDrain`, `temporalStabilityRecovery` |
| `lighting` | Entity `emitLight` |
| `blocklighting` | Placed block `emitLight`. Check this group separately. Visual-only entries need neither light hook. |
| `hotitems` | `heatResistHold`, `heatResistCraft` |
| `itemstats` | `attackPower`, `attackRange`, `miningSpeed`, `toolTier`, `maxDurability` and supported `knockbackStrength` |
| `wearablestats` | `walkSpeed`, `rangedWeaponsSpeed`, `rangedWeaponsAcc`, `healingeffectivness`, `hungerrate`, `warmth` |
| `armorstep` | `silentArmor` |
| `durability` | `durabilityLoss` and durability-based durations |
| `inventory` | Vanilla `SlotModified` refreshes linked inputs on monitored slots if the `MarkDirty` hook fails. Call `aura.NotifyAttributeChanged(slot)` for custom slots that skip vanilla notifications. |
| `tooltips` | Item tooltip text only |
| `itemappearance` | Item appearance only |
| `heldparticles` | Particle attachment to held items only |

If a required gameplay hook is missing, preview and application reject the entire new effect with `ApplicationFailure.Unavailable`. A dose keeps its charges. A failed presentation hook affects only its own output. A saved effect with a missing gameplay hook remains suppressed and releases its stacking slots. A failed activation condition still reserves slots. Inspect `EffectStatus.PatchFailure` on retained effects. Timers keep their normal pause and expiration rules. Unexpired records can resume after recovery. Restore provider grants using the same source, specification and tier.

### Administrative previews

Preview commands require the `auraadmin` privilege. The `controlserver` privilege alone does not grant preview access. No preview packet or automatic tooltip request is sent. The server-side provider API is independent of command privileges.

```text
/aura preview held [target]
/aura preview link [target]
/aura preview json [target] <json>
/aura preview json @self {"code":"example:stride","duration":{"type":"time","value":60,"unit":"seconds"},"operations":[{"type":"aura:modifyStat","stat":"walkspeed","value":0.2}]}
```

`held` previews each stored entry on the caller's active item independently as a dose. `link` checks the same entries as grants. The optional target defaults to the caller. `json` requires `EnableTestingCommands` and uses the target's active item for item modifiers. Held and linked previews remain available when testing is off. Commands assume tier 1 and a test source. Use [the API](#application-previews) for a specific provider source or tier. A preview never consumes the item or changes the target.

Players with chat access can use `/aura list` and `/aura info 3` on themselves. Use the number shown in brackets by `list`. This shortcut lasts while the instance stays loaded. Look it up again after unloading or restarting. Commands also accept full instance IDs.

Except for preview commands, all other commands and other-target inspection require `auraadmin` or `controlserver`. Reserve these privileges for trusted operators. Only `controlserver` can run [uninstall and resume](Server.md#removing-aura-from-a-world).

An omitted target means the caller. Use `@self`, `@look`, an online player name such as `@Ada`, or a loaded entity ID such as `#42`. The console needs an explicit target for recipient commands. For long inspection results put the page immediately after the command, as in `/aura list --page=2 @Ada`.

### Inspection and administration

Prefix each entry with `/aura`. Replace angle brackets with actual arguments and omit the square brackets.

| Command | Purpose |
| --- | --- |
| `list [target]` | Show timers and active, disabled, paused or suppressed instances. |
| `info <id> [target]` | Show stack count, tier, tags, timing, magnitude and flags. Administrators also see sources, full IDs and operation data. |
| `types` | List registered operation codes, including other mods. |
| `types all` | List current [operation capabilities](#operation-discovery) and the polling switch. |
| `types <operation>` | Inspect an exact code, for example `/aura types aura:stepHeight`. |
| `equipment [target]` | Inspect character inventory storage and its applied links. |
| `stats [target]` | Show Aura stat contributions and blended values. |
| `resistances [target]` | Inspect active defenses. |
| `conditions <id> [target]` | Compare the stored activation state with live condition checks. This does not reactivate the effect. |
| `cycles [target]` | List detected circular defense groups. |
| `attribute <source> <key> [target]` | Read a case-sensitive path from `watchedAttribute`, `entityAttribute`, `stackAttribute` or `collectibleAttribute`. Item sources use the target's active hotbar slot. |
| `watched` | Inspect [watched notification rates](#watched-attribute-diagnostics) for the current reporting interval, including roots below the logging threshold. |
| `watched reset` | Discard current measurements and restart the interval. |
| `debug [target]` | Toggle server lifecycle logging for this recipient until toggled again or unloaded. |
| `remove <id> [target]` | Force removal of one instance. |
| `clear all [target]` | Force removal of all applied instances on one recipient, including grants. |
| `clear tag <tag> [target]`, `clear code <code> [target]`, `clear mod <domain> [target]` | Force removal by matching tag, exact code or effect code domain. |
| `cleanse [tags] [target]` | Respect normal dispel rules. Try `cleanse poison,-buff @Ada` or `cleanse - @Ada` for all dispellable instances. |
| `enable <id> [target]`, `disable <id> [target]` | Toggle a grant while keeping it registered. |
| `duration add <id> <time> [target]`, `duration set <id> <time> [target]` | Adjust or replace remaining time. For example, `duration add 3 -30s`. |
| `duration multiply <id> <factor> [target]`, `duration permanent <id> [target]` | Scale remaining time or remove the deadline. |

Bare times are milliseconds. Use `ms`, `s`, `m`, `h` or calendar units `gh`, `gd`, `gm`, `gy` for game hours, days, months and years. Aura resolves calendar units when the command runs. Only addition accepts negative times. Setting zero expires the effect. Changing a linked deadline also changes its shared item timer. Removing a recipient instance leaves the underlying item storage intact. A provider can grant an effect again.

### Held items

Use the caller's active hotbar slot. The ID here is the storage key shown by `/aura held`. Only `held apply` takes a target, which selects the recipient.

| Command | Purpose |
| --- | --- |
| `/aura held` | Show storage keys, effects and lifetime information. |
| `/aura held attributes`, `/aura held collectible` | Display the stack or collectible attribute tree. |
| `/aura held charges <id> <amount>` | Set a positive charge count or `unlimited`. |
| `/aura held duration <id> <time>` | Set stored time or use `permanent`. |
| `/aura held remove <id>`, `/aura held clear` | Delete one or all stored entries on this stack, including their links. |

### Inline testing

Turn on `EnableTestingCommands` in IMM under **Debug** or in `ModConfig/aura-server.json`. It defaults to false. This gates the following testing commands, including JSON preview. `validatejson` checks a specification without applying it. `applyjson [target] <json>` makes a real application. `held add [id] <json>` stores a specification under an optional key that defaults to its code. `held apply <id> [target]` uses normal charge handling. Turning off testing leaves existing changes in place.

Paste one complete JSON object on one line. The first two commands use [Stride](../examples/specs/command-test.json). The last command deals periodic damage to the caller.

```text
/aura validatejson {"code":"test:stride","tags":["buff","test"],"duration":{"type":"time","value":30,"unit":"seconds"},"operations":[{"type":"aura:modifyStat","stat":"walkspeed","value":0.1}]}
/aura applyjson @self {"code":"test:stride","tags":["buff","test"],"duration":{"type":"time","value":30,"unit":"seconds"},"operations":[{"type":"aura:modifyStat","stat":"walkspeed","value":0.1}]}
/aura held add heal {"code":"test:heal","operations":[{"type":"aura:modifyHealth","value":7}]}
/aura held charges heal 2
/aura held apply heal @self
/aura applyjson {"code":"example:bleeding","tags":["debuff"],"duration":{"type":"time","value":10,"unit":"seconds"},"trigger":{"type":"interval","value":3,"unit":"seconds"},"operations":[{"type":"aura:modifyHealth","value":-2}]}
```

To test [movement conditions](EffectTypes.md#movement-conditions) with only Aura installed, enable polling on the server and creature highlights on the client. Keep an animal within 50 blocks. This command grants one minute of hunter vision while sneaking.

```text
/aura applyjson {"code":"test:scout","duration":{"type":"time","value":60,"unit":"seconds"},"conditions":[{"source":"movement","key":"sneaking","value":true}],"presentation":{"whileActive":[{"type":"aura:highlightEntities","tags":["animal"],"mode":"outline","occlusion":"vegetation","maxRange":50,"color":"#FFCA52"}]}}
```

Stand still and crouch. Only your client should display the animal outline. Stand up to clear it and crouch again to reactivate it. The original minute keeps counting down throughout. The [permanent example](../examples/specs/sneaking-hunter.json) also requires the player to stay still.

To test [watched entity conditions](Reactions.md#watched-entity-conditions), keep two animals of the same type within 50 blocks and reduce one to half health or below. Only the injured animal should have a red outline. Heal it above half health and the outline should disappear. The command expires after one minute.

```text
/aura applyjson {"code":"test:wounded","duration":{"type":"time","value":60,"unit":"seconds"},"presentation":{"whileActive":[{"type":"aura:highlightEntities","tags":["animal"],"color":"#FF4040","maxRange":50,"occlusion":"vegetation","conditions":[{"source":"healthPercent","max":50}]}]}}
```

### Watched attribute diagnostics

Use **Debug** in server IMM or edit `ModConfig/aura-server.json`. This profiler works independently of scheduler timing and testing commands. It counts calls to `SyncedTreeAttribute.MarkPathDirty` for tracked server entities, even if no Aura effect currently uses the root. Multiple listeners count as one notification. Repeated writes of the same value still count when the game marks the path dirty.

| Setting | Default | Behavior |
|---|---|---|
| `EnableWatchedAttributeDiagnostics` | `false` | Installs a temporary Harmony prefix owned by `aura.watcheddiagnostics`. Disabling it removes the hook, cancels the report and drops measurements. |
| `WatchedAttributeIncludeNonPlayers` | `false` | Include all other loaded server entities. This increases the tracking cost. |
| `WatchedAttributeThreshold` | `5` | Log only roots with a per-entity peak strictly above this value. Range 0–1,000. Zero logs all observed roots. |
| `WatchedAttributeReportInterval` | `60` | Seconds of unpaused server time between reports. Range 1–3,600. Quiet intervals produce no log message. |

Use `/aura watched` to inspect all observed roots without resetting. Use `/aura watched --page=2` for additional rows. Use `/aura watched reset` before reproducing an event. Each scheduled report, manual reset or change to a profiler setting starts a fresh interval.

Example output for one player with a single burst of six notifications over a minute

```text
Root | Entities | Avg/s | Peak/s | Deferred
hunger | 1 | 0.1 | 6 | 1s
```

- **Root** groups nested paths at the first slash or dot. Namespaces such as `mod:meter` are preserved. The report omits entity identities and attribute values.
- **Entities** counts contributing entity trees during this interval. Unloading releases the tree and its counters. Aggregate totals remain until the report resets.
- **Avg/s** divides total notifications by contributing entities and elapsed interval seconds. An entity joining mid-interval has less time to contribute.
- **Peak/s** is the highest count for a single entity in any fixed one-second window starting at the interval boundary, including the current partial window. A burst spanning two windows can split its count.
- **Deferred** reflects the current [watched scaling setting](Server.md#deferred-watched-attributes). The reserved `stats` tree displays `n/a`. High rates can suggest candidates for deferral. The profiler does not measure modifier writes, execution time or network packets, and never changes deferral automatically.

### Scheduler diagnostics

Use [the standalone benchmarks](Performance.md) to isolate deadline dispatch, polling, equipment, area lookup, resistance, application and serialized network payloads. Run `./benchmark.sh` for both supported versions or `./benchmark.sh scheduler scaling` for the two scheduler workloads.

Use `/aura status` for loaded recipients, effects, links, cycles and settings. Use `/aura schedule` for callback counts, distinct deadlines, scheduled polls and time to the next deadline.

The independent IMM switch `EnableTimingDiagnostics` defaults to false. When enabled, `/aura schedule` also reports sample count and last, mean, peak and total elapsed milliseconds for two measurements.

- Each deadline sample covers one scheduler dispatch, including queue work and non-poll callbacks. Aura subtracts the time spent inside recipient polls.
- Each polling sample covers one recipient's poll, including updates it triggers. A single dispatch can poll several recipients. Compare totals over the same window to see how much time each consumes.

Run `/aura schedule reset` before a measurement window to clear samples without changing deadlines. Turning timing off discards samples and skips stopwatch reads. It leaves the polling and testing switches unchanged.
