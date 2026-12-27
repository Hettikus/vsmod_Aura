# AuraStorage

`AuraStorage` is a Vintage Story block entity behavior that saves effect entries on a placed block. Each block instance owns its own entries, charges and deadlines. A provider mod decides when to use them and who receives the effect.

For example, a shrine can store three healing charges. Your interaction handler chooses the player and calls `Apply`. Alternatively, a workstation can supply a bonus through `Link` while a player uses it. Your mod calls `Unlink` when the player stops.

For effects on the block itself, see [custom block operations](HostOperations.md#block-example) and [placed block visuals and light](VisualsandSound.md#placed-blocks). Use `"target": "block"` and supply the entry through the server API or the optional `properties.onPlaced` dictionary. Each key is a storage ID. Placement runs once, so reloading a chunk keeps the original timer. Adding an empty behavior creates no entries.

For automatic grants to nearby entities in a cuboid, full-height column or room, use [AuraEmitter](AreaEmitters.md).

## Save compatibility

The [v1 world marker](Contracts.md#save-format-1) covers passive storage on items, entities and blocks. The format marker lives in the world save and adds no attributes to individual stacks. Keep entry IDs, effect codes and provider readers stable. A storage view belongs to its current owner and must be reopened after loading.

## Storage and application results

Use `TryAdd` to create a record or `TrySet` to write one with a [structured result](DEVELOPERS.md#application-results). Storing a passive dose returns `Stored` and leaves the recipient unchanged. `Apply` and `Link` also return structured results that convert implicitly to `bool`. A successful link can be suppressed. A rejected dose preserves its charge. Invalid specifications continue to throw exceptions.

Use [`PreviewApply` or `PreviewLink`](DEVELOPERS.md#application-previews) with the same ID, target, source and tier to inspect a dose or grant. Preview skips lazy cleanup of expired rows and preserves stored charges and deadlines.

[Bulk removal](DEVELOPERS.md#bulk-removal) ends matching effects on the recipient. The original storage entry remains available with its remaining charges. Use `storage.Remove(id)` to delete the entry itself and withdraw its live links.

## Missing gameplay patches

Passive doses can remain in storage while a required hook is unavailable. Applying one returns `Unavailable` without spending a charge. An item modifier takes effect at storage time, so `TryAdd` and `TrySet` reject a new unavailable coating. The throwing methods still throw.

Existing affected coatings retain their data and release stacking slots during [technical suppression](DEVELOPERS.md#harmony-patch-isolation). Aura withholds the entire coating, including wearer bonuses. Timers continue under normal pause rules. Wear still counts when the wear hook is available. Aura cannot reconstruct unreported wear. Check remaining wear and charges before reapplying a coating after restart.

## Hit reaction budgets

[Deflection](EffectTypes.md#hit-deflection) uses an attempt count separate from the doses of a stored consumable. A stored potion can spend one dose to give the drinker a five-attempt defense. Player statuses save their own spent attempts and cooldown deadline. Automatic armor wearer grants keep that state on the item under the coating row, indexed by child position. When the final charged child runs out, Aura removes the stored coating unless it also supplies an item operation or an unlimited wearer effect. A temporarily inactive child with charges left still counts. Keep the order of reactive children stable when toggling a coating. Reapplying the coating with `Set` while it is already enabled starts a fresh budget.

[Event reactions](Reactions.md) share this ownership model. Each status has one attempt count and one cooldown deadline per rule. Keep the listener order stable across grant updates. The [poisoned blade](../examples/specs/poisoned-blade.json) keeps its five attempts on the item. Poison already applied to a victim has its own timer and survives removal of the blade coating.

## Attach storage to a block

For a block without an existing block entity, include these fields in its block JSON.

```json
{
  "entityClass": "Generic",
  "entityBehaviors": [
    { "name": "AuraStorage" }
  ]
}
```

For a block that already has an `entityClass`, keep it and append the behavior to its existing `entityBehaviors` array. Preserve other behaviors. A custom block entity must call the base serialization methods so the behavior can save and restore its data.

## Open storage on the server

The snippets use `using Aura;`, a server API named `api`, a loaded `BlockEntity block` and an `Entity target`. Run mutations on the server thread.

```csharp
var aura = api.ModLoader.GetModSystem<AuraSystem>();
var storage = aura.Storage(block);
```

`Storage(block)` throws if the block entity lacks `AuraStorage`. When inspecting arbitrary blocks, check `block.GetBehavior<AuraStorageBehavior>()` first. Supply host tags such as `aura.Storage(block, new[] { "shrine" })` consistently when using `excludedHostTags`. Block tags default to an empty set.

The returned `EffectStorage` is a short-lived view. Reopen it for each interaction and after a reload. Writes automatically call `block.MarkDirty()`.

## Example 1 — A shrine with three charges

Seed the entry once when the shrine is first created or explicitly refilled. A provider block entity can do this in its server-side `OnBlockPlaced` callback. Avoid reseeding on every `Initialize` because that also runs on chunk load. Spending the final charge removes the entry, so checking for a missing ID on load would refill an exhausted shrine.

```csharp
var heal = EffectSpec.Parse("""
{
  "code": "example:minor-healing",
  "operations": [
    { "type": "aura:modifyHealth", "value": 3 }
  ]
}
""");

storage.Add("example:reservoir", heal, charges: 3);
```

In the server interaction handler, obtain a fresh storage view and apply a dose.

```csharp
bool applied = storage.Apply("example:reservoir", target, "example:shrine-use");
```

An accepted application spends one charge. A rejected application preserves it. Without a charge count, uses are unlimited. `Apply` takes a snapshot, so later changes to the shrine leave previously applied effects alone. The provider handles any inventory payment or cooldown.

## Example 2 — A workstation bonus

Store a permanent entity effect once on placement.

```csharp
var bonus = EffectSpec.Parse("""
{
  "code": "example:workstation-speed",
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.1 }
  ]
}
""");

storage.Add("example:workstation", bonus);
```

When a player starts using the workstation, link the entry to that player. Include the dimension and coordinates so two workstations can be distinguished on the same recipient.

```csharp
var pos = block.Pos;
string source = $"example:workstation:{pos.dimension}:{pos.X}:{pos.Y}:{pos.Z}";
bool linked = storage.Link("example:workstation", target, source);
```

Keep the source string with the recipient while linked. On exit, release only this workstation's grant.

```csharp
aura.Unlink(target, source);
```

| Identifier | Scope | Purpose |
|---|---|---|
| Storage ID `example:workstation` | One block instance | Finds the saved entry with `Get`, `Set`, `Link` or `Remove`. |
| Effect code `example:workstation-speed` | Effect specification | Identifies the effect for stacking and other rules. |
| Source string | One recipient | Distinguishes grants and selects the link to revoke. |

`Link` requires a permanent entity specification. It spends no charges. To limit the lifetime of a link, put the deadline on the storage entry. Several recipients can share that deadline. Compatible edits using the same ID and effect code update live links. Removing or disabling the entry ends its links. Re-enabling it requires the provider to link eligible recipients again. Normal stacking, suppression and immunity rules still apply.

## Inspect and edit entries

| Method | Behavior |
|---|---|
| `Get(id)`, `List()` | Read one entry or all entries, including disabled ones. Missing or expired entries return null from `Get`. |
| `Add(id, spec, charges, lifetime, unit)` | Create a new entry. Duplicate IDs throw. Optional lifetime defaults to milliseconds when no unit is given. |
| `Set(storedEffect)` | Create or replace an entry. Use a record copy to preserve other fields when editing. |
| `Remove(id)` | Delete the entry and end its live links. Returns false if absent. |
| `SetDuration(id, ms)`, `SetExpiration(id, timestamp)` | Set remaining milliseconds or an absolute Aura deadline. Pass null to clear the deadline. |
| `AddDuration(id, deltaMs)`, `MultiplyDuration(id, factor)` | Adjust an existing deadline. A remaining duration of zero ends the entry. |

For example, temporarily disable the shrine while preserving its remaining charges.

```csharp
if (storage.Get("example:reservoir") is { } entry)
    storage.Set(entry with { Enabled = false });
```

A block can store entity effects alongside its own light and presentation entries. Item modifiers, wear budgets and inputs that require an item stack need item storage instead. The [host storage reference](DEVELOPERS.md#host-storage) also covers item slots, stacks and entities.

## Effects on the block itself

Use `IAuraBlockOperation` to implement a custom operation. For instance, call `aura.Storage(station).Evaluate("example:stationSpeed", baseRate)` when the workstation computes its production rate. Your provider owns the calculation and any catch-up logic for elapsed time. Aura supplies the selected operations and their loaded lifetime. See [the complete example and limitations](HostOperations.md#block-practices).

`TryAdd` and `TrySet` activate block entries directly. Use `PreviewApplication`, `GetActiveEffects` and `GetSuppressedEffects` to inspect conflicts. Use the same stacking rules as item modifiers. A permanent entry displaced by a newer one can resume. Set `"overflow":"suppress"` on the incoming spec to preserve a displaced timed entry too. Its timer keeps running. These entries cannot carry charges or be applied or linked to an entity.

Aura schedules the earliest deadline for each loaded block with timed entries. A permanent entry needs no deadline. Unloading detaches that callback and stops client particles. Reloading removes expired block entries, restores active layers and reconciles the previous light. Removal and uninstall clear loaded block effects. Keep Aura installed while loading previously unloaded affected chunks if their saved lighting needs cleanup.

## Persistence and cleanup

- **Save and reload.** The behavior writes the complete effect specifications and entry state under `auraStorage` → `aura:stored` in the block entity's save tree. The block JSON supplies the behavior. Providers populate the individual entries through the API.
- **Time.** `ExpiresAtMs` uses `aura.NowMs`, Aura's unpaused world clock. A block entry's deadline advances while its chunk is unloaded. Expired passive doses are removed on access. An entry with a 30-minute lifetime can supply a five-minute timed effect in its final minute. The applied snapshot keeps its own five-minute duration.
- **Removal and unload of entity grants.** Track live recipients in the provider. For loaded-only grants, unlink them when the source block is removed or unloaded. The behavior serializes data and does not perform that cleanup. Recheck eligibility and re-establish links after reload or reconnection. Moving data into a dropped item also requires provider code.
- **Area effects.** An unloaded block's saved data cannot by itself serve as a live emitter. Keeping an area active across source chunk unloads would require a separate persistent registry, recipient detection and membership checks. AuraStorage provides none of those automatically.

## Implementation and tests

See [block deadlines](../src/Blocks/BlockEffects.cs), [block tests](../tests/BlockEffectTests.cs), [the block behavior and storage operations](../src/Storage/Storage.cs), [host access and unlinking](../src/Core/Applications.cs), [duration edits](../src/Runtime/Durations.cs) and [storage round-trip and link tests](../tests/SpecTests.cs).
