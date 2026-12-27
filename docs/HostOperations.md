# Custom effects on items and placed blocks

Use these interfaces when the result belongs to one particular stack or workstation. The [compiled C# example](../examples/HostOperations.cs) and its [tool](../examples/specs/tool-yield.json) and [station](../examples/specs/station-speed.json) specifications use the public API.

| Desired result | Where it belongs |
|---|---|
| An axe yields extra resin when your mod harvests a tree | `IAuraItemOperation` on the axe stack |
| An axe raises the user's movement speed while held | An entity operation in [`wearerEffects`](DEVELOPERS.md#item-activation) |
| A potion heals whoever drinks it | A stored entity dose. Call `storage.Apply` from the drinking handler |
| A workstation processes material faster | `IAuraBlockOperation` on its block entity |
| A workstation grants the operator a buff during use | [`storage.Link` and `Unlink`](AuraStorage.md) |
| A placed object affects nearby players or creatures | [AuraEmitter](AreaEmitters.md) |

Use existing [item stats](EffectTypes.md), [appearance, particles and light](VisualsandSound.md#placed-blocks) where they cover the mechanic. Custom operations supply behavior that your mod implements. Registering a new type alone cannot intercept a vanilla calculation.

## Register once on the server

Reference Aura and declare the dependency in your mod. Register types during `ModSystem.Start` before Aura closes its registry in server `AssetsLoaded`. The two classes in the example have public parameterless constructors. Replace `example` consistently with your mod ID.

```csharp
public override void Start(ICoreAPI api)
{
    if (api.Side != EnumAppSide.Server) return;
    var aura = api.ModLoader.GetModSystem<AuraSystem>()!;
    aura.RegisterEffectType<ToolYield>("example:toolYield");
    aura.RegisterEffectType<StationSpeed>("example:stationSpeed");
}
```

Implement one host interface per operation. Both extend `IAuraOperation`. Implement `Configure(JObject settings, bool periodic)` to read and validate settings, throwing `ArgumentException` for invalid input. Keep it free of side effects. Validation, preview, cloning and loading can configure separate instances. Here `periodic` is always false.

Choose either or both of the following hooks. Use the context overload that matches your host.

- `double Evaluate(context, double value)` returns a modified number when your code requests it. This is the preferred approach for speed, cost, yield and similar calculations. The default returns the input.
- `void Activate(context)` and `void Deactivate(context)` observe transitions. These optional callbacks are useful for invalidating a local cache or attaching and removing a loaded workstation's event handler. Both default to doing nothing. The entity overloads taking `EffectContext` are never used for these operations.

`ItemEffectContext.Host` is the actual `ItemStack`. `BlockEffectContext.Host` is the actual `BlockEntity`. Both expose `Id` (storage entry), `Code` (effect identity) and `OperationIndex` (zero-based position in the full operations array). Use the host and these identifiers together for transient state. Several stacks and positions may use identical IDs.

## Item example

This [tool coating](../examples/specs/tool-yield.json) adds a provider-defined yield bonus alongside a built-in attack bonus. Aura infers the stack target from the operation type. Omit the top-level `target`.

```json
{
  "code": "example:sharpened",
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "example:toolYield", "bonus": 2 },
    { "type": "aura:modifyItemStat", "stat": "attackPower", "value": 1 }
  ]
}
```

When the coating is applied, parse the specification into `spec` and store it once. Use a stable ID for the coating. Handle a rejected result before consuming any ingredients.

```csharp
var result = aura.Storage(slot).TryAdd("example:edge", spec);
if (!result.Success) return;
```

In your server harvest calculation, query the current nonempty slot at the point where you compute yield.

```csharp
double adjustedYield = aura.Storage(slot).Evaluate("example:toolYield", baseYield);
```

The example operation reads `context.Host.Attributes.GetInt("example:quality", 1)`. At quality 3, a base yield of 5 becomes 11. Passing 5 again still gives 11. Feeding the previous result back into the calculation would compound the bonus. The built-in attack bonus uses Aura's normal weapon hooks automatically.

### Item practices

- Read per-stack data from the context. Mutating `Host.Collectible` can affect every copy of the item.
- Prefer `Storage(slot)` for writes. For a loose stack, use `Storage(stack, markDirty)` with the owning inventory's dirty callback when needed. After changing a condition input yourself, call `aura.NotifyAttributeChanged(slot)`. Report actual wear once with `NotifyItemWear` only if you bypass vanilla wear handling.
- Allow permanent, time or durability durations. Stack-based conditions are supported. A false gate suspends the operations while keeping the stacking slot. Put wearer-specific checks and reactions in a separate wearer child.
- Splitting copies persistent data. A clone is a separate host. Ordinary merges require matching stored attributes. Reacquire storage after a slot changes hands or contents.
- Timers on untouched items expire lazily. A subsequent evaluation ignores an expired entry even in a chest. Discarding or merging a stack can leave no live object to receive a final callback. Avoid global subscriptions, permanent base-value edits and any resource that depends on a guaranteed final `Deactivate`.

## Block example

Use a block that already has a block entity. Add [`AuraStorage`](AuraStorage.md#attach-storage-to-a-block) to its `entityBehaviors`, preserving existing behaviors. A plain block without a block entity cannot hold per-position operations.

This block JSON fragment starts the [station effect](../examples/specs/station-speed.json) once on placement.

```json
{
  "entityBehaviors": [
    {
      "name": "AuraStorage",
      "properties": {
        "onPlaced": {
          "example:motor": {
            "code": "example:overdrive",
            "target": "block",
            "duration": { "type": "time", "value": 60, "unit": "seconds" },
            "operations": [
              { "type": "example:stationSpeed", "factor": 1.5 }
            ]
          }
        }
      }
    }
  ]
}
```

For a boost applied later, use `aura.Storage(station).TryAdd("example:motor", spec)` instead of the placement preset. In your existing workstation calculation, ask for the current rate.

```csharp
double rate = aura.Storage(station).Evaluate("example:stationSpeed", baseRate);
```

A rate of 10 becomes 15 until expiry. The result applies when sampled. If a job snapshots its rate on start it will keep that rate. To change an in-progress job, use your existing progress update or account for elapsed work when the rate changes.

If your workstation caches its rate, these optional methods can go inside `StationSpeed`. Here `MyStation` and `InvalidateRate` belong to your mod. Have `InvalidateRate` set a flag. Recalculate from the base rate the next time the machine actually works. This handles overlapping bonuses and removal in either order.

```csharp
public void Activate(BlockEffectContext context) => Invalidate(context);
public void Deactivate(BlockEffectContext context) => Invalidate(context);

private static void Invalidate(BlockEffectContext context)
{
    if (context.Host is MyStation station) station.InvalidateRate();
}
```

### Block practices

- Use `"target": "block"` and permanent or timed duration. Combine custom operations with other block operations, `aura:emitLight` and block presentation layers as needed. Block effects have no item wear, wearer children or generic condition tree. Inspect station state in the provider.
- Storage writes mark the block entity dirty. Save provider-owned state separately and mark it dirty when changed. Keep per-position state off the shared `Block` definition.
- Aura shares one earliest deadline per loaded block. Unload deactivates the operations. On reload, eligible entries activate again and expired entries are discarded. Timers use unpaused world time through chunk unload. Aura performs no offline work simulation. A provider simulating catch-up must account for historical rates itself.
- Reacquire the block entity and its storage after replacement or reload. Dropping a block as an item does not convert the operation to an item operation. Decide explicitly what should transfer and translate the specification in your own placement and drop code.

## Selection, persistence and limits

- Use the server main thread. `Evaluate` accepts a finite base number and an exact namespaced operation type. It processes selected matching provider operations oldest entry first, then in JSON order. It returns the base unchanged if none qualify. It does not evaluate native item stats, run an entity effect, spend charges or save the result. Provider exceptions and non-finite results are logged and skipped.
- For example, two selected `example:stationSpeed` operations with factors 1.5 and 2 turn 10 into 30. Removing the first returns 20 on the next query. To allow two copies of the same effect, give them separate storage IDs and allow a second slot with `"stacking": { "sameEffect": 1 }`. Different effect codes can also contribute to the same operation.
- `TryAdd` requires a new storage ID. Use `TrySet` for an intentional update, `Remove` to withdraw and the storage duration methods to edit deadlines. A timer edit alone keeps the active operation. Replacing a row can deactivate the old instance and activate a new one. Make both callbacks idempotent and avoid mutating or recursively evaluating the same host's Aura storage inside callbacks.
- Normal storage conflict rules apply. Newer eligible entries take precedence. Displaced permanent entries can resume. To preserve a displaced temporary entry, set `"overflow": "suppress"` on the incoming effect. A suppressed timer keeps running. Use `PreviewApplication` to inspect conflicts. Preview never calls lifecycle or evaluation hooks and reports an incomplete numerical prediction for custom host operations.
- Host operations use `whileEnabled`, the default. They do not run instant actions, interval pulses or charge-based activations. Aura adds no inventory or block polling. For a one-shot interaction use your own handler. For effects delivered to an entity use a stored dose or link.
- Aura persists the specification and its own storage state. Operation objects and evaluation results stay in memory. Keep the provider ID and payload reader stable. A missing provider leaves its row dormant on the server. Client projection can still display native layers or stat hints from a mixed entry and cannot verify that a server provider is installed. Synchronize custom UI or rendering through your mod when required.
- The [editor schema](Validation.md) accepts namespaced operations. Add parameter checks with [provider schema extensions](../schema/example.operations.json). Aura validates host compatibility against the server registry. Run `aura.Validate(spec)` during development.

See the [public interfaces](../src/Storage/HostOperations.cs), [lifecycle tests](../tests/HostOperationTests.cs) and [Atlas scenario](../integration/Scenarios.cs).
