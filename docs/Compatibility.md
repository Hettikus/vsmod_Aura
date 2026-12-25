# Aura mod compatibility

## Supported game targets

Use one Aura build on Vintage Story 1.22.8 and 1.23.0-pre.5. The pre-release checks cover that specific build. Repeat gameplay checks before claiming support for a later 1.23 release. The published 1.22.7 and earlier 1.23 source links below explain API differences. See the [release checks](Release.md) for the actual test targets.

### Server and client synchronization

The server restores authoritative effects from entity attributes on load. Players also need the equipment and HUD reconciliation performed at readiness. Aura uses global events without requiring a behavior patch on every creature. The server reads the unpaused world clock when available and falls back to accumulating simulation time on older builds.

[HUD synchronization](../src/Hud/HudSync.cs) uses the typed `aura-status` channel on both targets. The server queues one private snapshot per changed player until the pending task runs. Clients update countdown displays locally between snapshots. Nearby cast packets, movement prediction and changes to physical properties have separate visibility and synchronization requirements. A private status can still produce publicly visible particles.

Aura runs on clients and servers. A gameplay provider may register its custom operation exclusively on the server. An icon or sound path does not transfer a file. Distribute provider art, audio and translations to clients that need them. See [visuals and audio](VisualsandSound.md).

### Equipment and armor

[Equipment tracking](../src/Storage/GearTimers.cs) resolves the current slots and checks changes to both hands, including a change in the selected hotbar slot. A negative active index can represent an offhand or skill slot. A skill slot does not count as a held tool. Mark changed slots dirty when modifying a stack directly. See [item activation](DEVELOPERS.md#item-activation).

Use the finished armor stack for durability, wearer grants and charges. Avoid targeting loose parts or the assembly stand. The 1.23 combined armor path requires its own wear hook. See the published implementation of [aggregate durability](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedWearable.cs#L114-L121) and [slot updates](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs#L127-L133). Check `/aura patches durability` and `/aura patches deflection` separately.

### Dropped and thrown item storage

Keep a spear's coating, charges and deadline on its persistent `ItemStack.Attributes` throughout its lifetime. The world entity carries the item. It does not need a second Aura behavior or a copy of the effect.

- **Dropped from inventory.** Read `EntityItem.Itemstack`. Pickup returns the contained stack in [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityItem.cs#L313-L341) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityItem.cs#L314-L342). Dropping ends held bonuses and spends no hit charge.
- **Thrown or stuck after a throw.** Read `IProjectile.ProjectileStack`. The base projectile serializes this stack and returns it on pickup in [1.22.7](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entities/EntityProjectileBase.cs#L85-L118) and [1.23.0-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entities/EntityProjectileBase.cs#L88-L121). This concerns item persistence only.
- **Recovered by any player.** Check the original Aura deadline and remaining charges before reactivating eligible effects. An inactive coating needs no ground polling. If the item is destroyed or despawns permanently, its item-bound effects leave with it.

Providers handle outgoing weapon identification and on-hit application. A provider that waits for `DidAttack` can miss the weapon if it breaks during that hit. Aura handles [incoming deflection](EffectTypes.md#hit-deflection) separately.

## Additional live checks

These checks supplement the [guided multiplayer cases](AuraTestProvider.md). Record the game, loader, mod versions and actual outcome for each run. Keep each check on the same game version and use a disposable save.

| Case | Procedure | Expected result |
| --- | --- | --- |
| Missing provider | Apply a persistent custom operation. Save and stop. Remove only the provider from the test installation, then restart and inspect logs and unrelated effects. Restore the provider and reconnect. | An unknown operation can log a validation error. Its bonus stays inactive while unavailable. Other valid effects still restore. Check that the restored provider can resume eligible records without duplicate contributions. |
| Item ownership | Drop a coated item, then repeat with a thrown spear. Leave the chunk and have the second player recover it. | The original carrier loses the held bonus. The carried stack retains its charges and original deadline. |
| Private status | Use two client languages. Change the configured bars independently. Apply an effect tagged both `buff` and `debuff`. | Only the recipient sees the icon. It appears once in the first matching bar. The other player can still see permitted particles. |
| Clock | Apply a calendar duration, change calendar speed and apply another instance. Pause the world, resume and restart. | The first instance keeps its original simulation-time duration. The second uses the new conversion. Paused and stopped time do not spend either timer. |
| Clean uninstall | Put a coating in an unloaded chest and keep one player offline. Follow the [cleanup procedure](Server.md#removing-aura-from-a-world). Reinstall on the same disposable save before checking the old data. | Loaded contributions end. Invalidated records grant nothing on return. After `/aura resume`, fresh effects can be applied. |

## Dedicated server checks

Aura 0.5.76 was tested on Linux x64. See the [Windows x64 procedure](WindowsTests.md#stratum) to reproduce the checks. The two configurations used separate installations and test worlds. Both registered all 35 Aura operations on initial startup and restart. Player interaction and multiplayer synchronization remain part of [step 10](checklist1.0.md).

### Sample provider on 1.22.8

On Linux x64, a stock 1.22.8 server loaded Aura 0.5.77 and [Aura Sample](MinimalProvider.md) 0.1.0. The installed mod files matched the development ZIPs. The server reported `aurasample:stride Available`, installed all 19 patch groups, accepted the save command and shut down normally. The console correctly refused the player-only `/aurastride` command. The log showed two slow ticks around startup and command handling. This run checked registration. Player movement and HUD behavior still need a connected client.

### Stratum

The maintainer reported that basic multiplayer appeared to work on Vintage Story 1.22.8 with Stratum. Individual [multiplayer scenarios](AuraTestProvider.md) remain unconfirmed.

[Stratum 1.22.8-stratum.1](https://github.com/StratumServer/Stratum/releases/tag/v1.22.8-stratum.1) passed 1,484 functional checks against the prepared server's patched assemblies. The dedicated server reached `RunGame`, saved, stopped cleanly and reopened the same world. On both runs `/aura patches` reported 19 installed and zero failed. The sandbox denied access to Stratum's local metrics pipe. Both boots also logged a slow startup tick.

Stratum warns about the Harmony transpilers in `aura.climbing` and `aura.stepping`. The [release patches](https://github.com/StratumServer/Stratum/tree/v1.22.8-stratum.1/patches) show no direct change to Aura's three transpiler targets in 1.22.8. The [Block patch](https://github.com/StratumServer/Stratum/blob/v1.22.8-stratum.1/patches/VintagestoryApi/Common/Collectible/Block/Block.cs.patch) changes drop handling. Verify ladder pushes, wall climbing, smooth step speed and client correction on a connected player.

### Vanilla 1.22.8 with Tungsten

[Tungsten 1.3.9](https://mods.vintagestory.at/show/mod/35001) was installed with default settings on a stock 1.22.8 server. Its [conflict detector](https://github.com/Zaldaryon/Tungsten/blob/v1.3.9/Core/PatchConflictDetector.cs) counts distinct Harmony owner IDs. It reports two prefixes on `CollectibleObject.DamageItem`. Both belong to [Aura](../src/Integration/GameHooks.cs). The deflection hook records the armor slot and the [durability hook](../src/Integration/DurabilityHooks.cs) modifies the wear amount. Neither prefix returns a decision to skip vanilla damage.

A third Linux x64 boot with a temporary test mod found zero Aura methods shared with other Harmony owners at `RunGame`. On a synthetic 1,000-durability item, ten calls to `DamageItem` for one point each with a 1.3× wear multiplier left 987 durability and 87 of 100 coating wear. On a synthetic recipient, a brew spent one of three charges, raised walking speed by 20% and restored the baseline after expiry. This test did not simulate an actual projectile striking armor. The temporary mod is excluded from the release.

The server reached `RunGame`, saved and stopped cleanly twice on the same world. Both runs reported 19 Aura patch groups installed, zero failed and 18 of 19 Tungsten optimizations active. The first boot logged slow startup ticks. Tungsten skips its own entity simulation optimization because its entity list optimizer already patches `TickEntities`. For multiplayer testing pay particular attention to inventory synchronization and watched attributes. Tungsten optimizes [block entity packets](https://github.com/Zaldaryon/Tungsten/blob/v1.3.9/Optimizations/BlockEntityPacketOptimizer.cs) and [bulk attribute updates](https://github.com/Zaldaryon/Tungsten/blob/v1.3.9/Optimizations/BulkEntityAttributesPacketOptimizer.cs).

## Hydrate Or Diedrate

Use the `external` source to read the public numeric properties of the recipient's thirst behavior. No integration code or fixed maximum is needed. The prefix `thirst` comes from the behavior's `PropertyName()`. Match property names and capitalization exactly.

| HoD source | Remaining hydration | Maximum hydration |
|---|---|---|
| [2.5.12](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/0009a07c49d88096086f80424277000a065f2f4d/HydrateOrDiedrate/src/Thirst/EntityBehaviorThirst.Properties.cs#L18-L46) | `thirst:CurrentThirst` | `thirst:MaxThirst` |
| [Stat refactor](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/3de234f952ee625da154b93b9b3bd59868543312/HydrateOrDiedrate/src/Thirst/EntityBehaviorThirst.Properties.cs#L17-L51) | `thirst:CurrentHydration` | `thirst:MaxHydration` |

The refactor also exposes the older pair as obsolete forwarding properties. To support both revisions with one file, use the older pair while HoD still supplies it. Other public inputs in both revisions include `thirst:ThirstRate`, `thirst:HydrationLossDelay`, `thirst:MovementPenalty` and `thirst:NutritionDeficitAmount`.

### Normal scaling — stronger when hydrated

This [example](../examples/specs/external-scale.json) uses the newer property names. Put the operation in a lasting effect's `operations` array. Walking speed increases by up to 10%. At 750 out of 1,500 or 1,000 out of 2,000 hydration, the increase is 5%.

```json
{
  "type": "aura:modifyStat",
  "stat": "walkspeed",
  "value": 0.1,
  "scaling": {
    "source": "external",
    "key": "thirst:CurrentHydration",
    "relativeTo": "thirst:MaxHydration",
    "zeroEffectAt": 0,
    "fullEffectAt": 1
  }
}
```

### Reverse scaling — stronger when dehydrated

For HoD 2.5.12, reduce the [thirst rate multiplier](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/0009a07c49d88096086f80424277000a065f2f4d/HydrateOrDiedrate/src/HoDStats.cs) by up to 0.5. At half hydration this subtracts 0.25. For the refactor, also change the **output stat** to [`hydrateordiedrate:thirstRate`](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/3de234f952ee625da154b93b9b3bd59868543312/HydrateOrDiedrate/src/HoDStats.cs#L13). HoD applies its own rate limits.

```json
{
  "type": "aura:modifyStat",
  "stat": "HoD:ThirstRateMul",
  "value": -0.5,
  "scaling": {
    "source": "external",
    "key": "thirst:CurrentThirst",
    "relativeTo": "thirst:MaxThirst",
    "zeroEffectAt": 1,
    "fullEffectAt": 0
  }
}
```

### Activation conditions

This condition passes at or below 25% hydration on HoD 2.5.12.

```json
{
  "source": "external",
  "key": "thirst:CurrentThirst",
  "relativeTo": "thirst:MaxThirst",
  "max": 0.25
}
```

Aura samples lasting effects every two unpaused seconds. If the behavior or property is absent, or the maximum is invalid, both scaling directions produce zero strength and the condition fails. See [external numeric sources](DEVELOPERS.md#external-numeric-sources).
