# Stationary area emitters

Attach `AuraEmitter` to a block entity to grant effects while recipients are inside its area. The block supplies the effect specifications in JSON. Aura handles entry, exit and removal. Only loaded source blocks emit. No provider C# code or [AuraStorage](AuraStorage.md) is required.

## Example

Add these fields to a block definition. Keep the existing `entityClass` if one is already present. Append one emitter to the existing `entityBehaviors` list, preserving other behaviors.

```json
{
  "entityClass": "Generic",
  "entityBehaviors": [
    {
      "name": "AuraEmitter",
      "properties": {
        "area": { "shape": "cuboid", "radius": [4, 2, 4] },
        "targets": ["players"],
        "effects": [
          {
            "code": "example:stride",
            "tags": ["buff"],
            "duration": { "type": "permanent" },
            "operations": [
              { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.1 }
            ]
          }
        ]
      }
    }
  ]
}
```

This example adds 10% walking speed to players within a 9 × 5 × 9 block volume. A player who leaves loses only the contribution from this block. Two blocks can supply the same code. Aura's normal stacking rules decide how much applies.

## Choose a shape

| Example | `area` | Coverage |
|---|---|---|
| [Cuboid](../examples/areas/cuboid.json) | `{"shape":"cuboid","radius":[4,2,4]}` | X, Y and Z radii. Both ends are inclusive. Zero limits an axis to one block. |
| [Column](../examples/areas/column.json) | `{"shape":"column","radius":[8,8]}` | X and Z radii. The full height of the dimension is covered. |
| [Room](../examples/areas/room.json) | `{"shape":"room","offset":[0,1,0],"enclosedOnly":false}` | The vanilla room containing the specified starting block. Irregular shapes use the room's occupied cells. |

- Coordinates use the block containing the recipient's feet, rounded down. Areas never cross dimensions. Radii are nonnegative integers. Each emitter can index up to 4,096 horizontal chunk columns.
- Optional `offset` is an integer array in world X, Y, Z order, independent of block facing. It defaults to `[0,0,0]` for cuboids and columns. A column ignores vertical displacement.
- Room detection starts one block above the source by default. Choose a starting cell in the intended room. For a ceiling emitter use `[0,-1,0]`. For a wall emitter point into the room.
- Open rooms are allowed by default. Vanilla limits detection to 14 blocks per axis. In an open or oversized space, only the cells returned by vanilla can receive a grant. Set `enclosedOnly` to `true` to require zero detected exits. Doors and wall materials follow vanilla heat-retention rules.
- Incomplete rooms suspend grants. Aura batches nearby chunk changes for 500 ms, then checks the room again, including stationary recipients. It does not force chunks to load.

## Choose recipients and effects

Set `targets` explicitly. Use `["players"]`, `["creatures"]` or `["players","creatures"]`. Creatures are living non-player `EntityAgent` instances with the game's health behavior. Dropped items and inventories are excluded. Individual [effects](EffectTypes.md) can further restrict targets through `excludedTargetTags` and conditions. Operations that require a player retain that restriction.

Put [entity filters](Reactions.md#entity-filters) directly in the behavior's `properties`, alongside `targets`. They narrow the selected recipients for every grant. For example, these fields limit the emitter to hostile creatures without the `animal` tag.

```json
{
  "targets": ["creatures"],
  "spawnGroups": ["hostile"],
  "excludedTags": ["animal"]
}
```

You can also use `excludedSpawnGroups`, `tags`, `codes`, `excludedCodes`, `minGeneration` and `maxGeneration`. The filters apply to players too. A typical player has group `unknown`. Use `hostTags` to describe the emitter itself. Changes to tags or generation take effect at the next membership check. With only these filters, a stationary player may need to change blocks or wait for a room refresh.

Add [watched entity conditions](Reactions.md#watched-entity-conditions) beside `targets` to control membership for all grants. For example, a healing station could admit injured players and creatures with these fields.

```json
{
  "targets": ["players", "creatures"],
  "conditions": [{ "source": "healthPercent", "max": 50 }]
}
```

Crossing above 50% withdraws the grants. Returning to 50% or below creates fresh grants. To keep the grant and its stacking slot while suspending its operations, put `conditions` inside the individual effect instead. Avoid membership rules based on a value the grant itself reversibly changes. For example, raising maximum HP can change `healthPercent` and make a grant repeatedly switch on and off.

`effects` takes one or more complete entity effect specifications. Use `duration.type: "permanent"` with the default `whileEnabled` trigger. Grants use tier 1. Instant actions, interval triggers, timed effects, item modifiers, wear and inputs requiring a stack are unsupported. Optional `properties.hostTags` describes the source for `excludedHostTags`. An incompatible entry rejects the emitter and logs an error.

## Timing and lifetime

- **Players** share Aura's position tracker. While any player emitter is loaded, Aura samples online players every 250 ms. On a block or dimension change it checks previous memberships and emitters indexed in the destination chunk column. For emitters with `properties.conditions`, players inside the geometry also get checked on each sample while stationary, including those currently failing the conditions. A brief crossing between samples can be missed.
- **Creatures** use local cuboid queries once per second per eligible emitter. Only emitters targeting creatures run these queries. Large areas and overlapping creature emitters increase the work. The server checks previously affected creatures for departures even when they leave the query bounds.
- **Grants** use separate sources per dimension, block position and effect index. Normal stacking, suppression, immunity and resistance apply. Aura grants once on entry. Removing a grant manually while standing inside does not trigger continuous reapplication. Leave and reenter to request it again.
- **Cleanup** happens on exit, death, despawn, block removal or source chunk unload. Grants are transient and membership is rebuilt on reload or rejoin. A custom block entity must forward initialization, removal and unload callbacks to its base class.
- **Multiple grants** from one emitter are withdrawn together for each recipient. Aura recalculates the remaining effects once for that withdrawal, then sends one removal notification per removed grant. Overlapping emitters keep their own grants, including any that were suppressed. Removal is synchronous.
- **Server control** uses [Enable polling effects](Server.md#server-polling-switch). Turning it off withdraws area grants and stops sampling. Turning it on rebuilds membership for loaded emitters.

Moving sources, inventory transition modifiers, fuel simulation and persistence across source chunk unloads are outside this implementation. See [the backlog](TODO.md#stationary-area-emitters).

## Verification

[Automated checks](../tests/AreaTests.cs) use the example files and simulated recipients, room masks and query results. For a world test, place two emitters across a chunk boundary, enter the overlap, break one and teleport outside the other. Check the same setup with a creature. For a room, change the wall while standing still, then unload and reload the source chunk. Check that the player HUD and applied stats agree.
