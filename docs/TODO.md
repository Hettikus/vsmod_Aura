# Aura investigation backlog

Reviewed against Aura 0.5.29. The [effect reference](EffectTypes.md#built-in-operations) lists the 26 available operations. Checkboxes below track remaining work and investigations. Use 1.22.8 and 1.23 pre.4 for future verification.

## Vintage Story 1.23 armor

- [ ] Revisit the [1.23 armor system](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs) once support for 1.22.x ends. Evaluate damage-specific tiers, the reduction table, layered wear, legacy armor and cached tooltips. Keep the finished piece as the only effect host. Leave vanilla protection and hit selection unchanged during dual-version support.

## Oxygen

The current [oxygen deprivation operation](EffectTypes.md#oxygen-deprivation) is a binary air cutoff. Water breathing counters it. The items below are proposals only.

- [ ] Investigate variable depletion rates, including slower and faster than vanilla. Define whether a factor of zero restores normal recovery and how overlapping sources combine. Preserve ordinary underwater and solid-block suffocation. Check that a weak artificial effect cannot make either safer.
- [ ] Scale the oxygen depletion **rate** with altitude. An [altitude condition](EffectTypes.md#numerical-activation-conditions) can already switch deprivation on or off at a threshold. Reuse the shared two-second check and server polling switch for gradual changes.
- [ ] Evaluate a separate lung capacity modifier. Respect world configuration, other mods and player-specific maximum oxygen. Decide how changes should affect the current reserve.
- [ ] Evaluate resistance to artificial depletion. Keep it separate from resistance to Suffocation damage, which changes HP loss after the reserve runs out. Preserve the water breathing override.
- [ ] For variable rates, check whether synchronizing the resolved rate at changes is sufficient for a smooth client meter. Verify recovery, stacked effects, reconnects and revival on a dedicated server. Avoid a second per-tick simulation.

The vanilla breathing behavior manages both the oxygen meter and suffocation in [1.22.7](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorBreathe.cs#L93-L222) and [1.23-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorBreathe.cs#L93-L222).

## Gameplay operations

These are candidates for investigation from the [EffectLib](https://github.com/Llama3013/vs-effectlib/tree/7d798a075ad47346bfe2a423c983f40d322a870b/EffectLib) and [ArcanumLib](https://github.com/DreadMob/ArcanumLib/tree/a0a72f232e574240e13c4f3a9e45b71b5f30f5c3/src/Effects) comparison. Some would change earlier design decisions.

- [ ] **Deferred** — Add a recipient-side nutrition gain multiplier that combines with vanilla’s `nutritionGainMultiplier` when the player eats. Preserve saturation, hunger rate, nutrient caps and existing food-mod multipliers. Leave food definitions, direct feeding and nutrient redistribution to food mods.
- [ ] Investigate flight and gravity control for movement. [Fall protection](EffectTypes.md#choosing-fall-protection) already covers landing damage.
- [ ] Investigate physical resizing, including height limits, collision and selection boxes, pose changes and rendering. Coordinate these with the existing standing and swimming eye-height modifiers.

## Entity property modifiers

The [entity property modifier](EffectTypes.md#entity-property-modifiers) supports seven numeric and four boolean fields, including weight, knockback resistance and climbing. The [server switch](Readme.md#entity-property-switch) defaults to off. [Automated checks](../tests/PropertyTests.cs) cover isolation, conflict resolution, serialized updates and restoration.

- [ ] Investigate compatibility with other mods that write the same property. Test changes before activation, during a contribution, after suspension and on removal. Decide how to preserve external edits when restoring a captured baseline. Check mods that retain a reference to the original properties object.
- [ ] Test remote observers, late joins, chunk reloads, mounted and swimming camera behavior and prediction during climbing on a multiplayer server. Verify which replicated fields can stay server-only.
- [ ] Measure network traffic and CPU for large groups using polling-based scaling. Compare fixed weight with altitude-scaled weight, including unchanged snapshots.

## Teleport effects (deferred)

Both proposed operations, `aura:teleportToSpawn` and `aura:teleportToLastDeath`, remain unimplemented. Revisit them together when teleport work resumes.

### Agreed behavior for both recall effects

- Teleport mounted players together with their mount. Use the exact vanilla destination. Skip safe-landing checks and destination adjustments, even if the player could immediately die again.
- Refund only when the player has never died and requests last-death recall. Reject that request before spending an Aura charge so the provider can retain the item. Consume the dose on every other teleport failure, including an interrupted teleport.

### Vanilla destinations

- **Respawn.** [IServerPlayer.GetSpawnPosition(false)](https://github.com/anegostudios/vsapi/blob/63d33f7001/Server/API/IServerPlayer.cs#L109-L118) resolves the personal spawn or global fallback and preserves limited respawn uses.
- **Last death.** The server’s `ModSystemCorpseReturnTeleporter.lastDeathLocations` stores the latest position per player UID. Vanilla updates it on death and saves and restores it with the world. Read the record without clearing it or tracking deaths separately. See [1.22.7](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/JonasDevices/BlockCorpseReturnTeleporter.cs#L292-L324) and [1.23 pre.4](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/JonasDevices/BlockCorpseReturnTeleporter.cs#L287-L319).

### Dimension compatibility

[Vanilla dimensions](https://github.com/anegostudios/vsapi/blob/63d33f7001/Config/Dimensions.cs#L10-L23) include the normal world (0), internal storage for vehicles and previews (1), and the time-switched alternative world (2). The [saved death position](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityPos.cs#L150-L154) includes the dimension in [InternalY](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityPos.cs#L82-L85). Use `BlockPos.DimensionBoundary` for the offset, currently 32,768 blocks per dimension regardless of configured world height.

| Game version | Vanilla spawn teleporter | Player position update |
|---|---|---|
| 1.22.7 | [Passes local Y](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/JonasDevices/BlockBaseReturnTeleporter.cs#L71-L75) | [SetPos](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityPlayer.cs#L1510-L1522) leaves the dimension unchanged. Passing encoded Y directly risks an incorrect altitude even within dimension 2. |
| 1.23 pre.4 | [Passes InternalY](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/JonasDevices/BlockBaseReturnTeleporter.cs#L57-L61) | [SetPosWithDimension](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityPos.cs#L211-L217) decodes both altitude and dimension. |

### Open questions and verification

- [ ] Consider limiting initial recall to the same dimension. Test death in the alternative world followed by respawn in the normal world. Check whether returning directly could bypass progression. Decide how to handle a dimension mismatch under the agreed refund policy.
- [ ] Verify client chunk visibility, time-switch state and mount synchronization in both versions. [Vanilla time switching](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Lore/Devastation/Timeswitch/Timeswitch.cs#L436-L519) rejects mounted players and broadcasts separate state. Position changes alone may leave clients out of sync.
- [ ] Verify missing death records with a working vanilla tracker. A missing tracker or lookup error must not trigger the first-death refund.
- [ ] Test mounts, vessels and passengers. [Vanilla player teleport](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityPlayer.cs#L1911-L1955) can move a mount and loads the destination asynchronously.
- [ ] Revisit the refund policy after testing interrupted teleports, disconnects and destination loading failures.

## Eligibility, dispelling and resistance

- [ ] Verify dynamic light from held lanterns and glowing entities against server light readings.
- [ ] **Deferred** — Custom condition registration. Prefer [existing attribute inputs](EffectTypes.md#vanilla-attribute-reference) and provider notifications. Revisit when a provider cannot expose a usable attribute.
- [ ] **Deferred to providers** — The calling mod handles application probability and roll cooldowns before requesting an Aura effect.
- [ ] Consider bulk removal by effect code or provider domain. [Cleansing](EffectTypes.md#cleansing) already supports all eligible instances, tag filters, exclusions and count limits.

## Stacking and timing

- [ ] Accumulate durations with configurable caps.
- [ ] Explore shared timers for stacks with simultaneous expiry or one stack removed per interval. [Same-effect and tag limits](DEVELOPERS.md#stacking) already work with independent instances.
- [ ] Revisit calendar-following deadlines only if a use case needs them. Current durations intentionally freeze the calendar conversion at creation.
- [ ] Evaluate generic provider potency and duration multipliers alongside existing per-instance values and scaling.

## HUD and tools

- [ ] Display stack counts, potency, dormant states and localized details on hover. The [status bars](DEVELOPERS.md#status-bars) already show active icons and configurable countdowns.
- [ ] Compact and expanded HUD modes, a visibility hotkey and fallback icons derived from the source item.
- [ ] Evaluate finer server controls for individual operations and stacking beyond the existing [polling](Readme.md#server-polling-switch) and [entity property](Readme.md#entity-property-switch) switches.
- [ ] Evaluate an optional registry for complete named specifications. Providers can already [register operation types](DEVELOPERS.md#operation-contract). Consider dynamic ID resolution, reserved IDs, application channel restrictions and transient provider data on instances.

## Optional content integration

- [ ] Evaluate a companion mod for JSON-only collectible behaviors. Cover consumable items and liquids, volume requirements, consumption time, animations, sounds and durability costs.
- [ ] Automate [equipment links](DEVELOPERS.md#equipment-links) currently managed by providers. Cover equipped, held, hotbar and inventory items, hand selection, manual toggles and one-shot triggers. Reuse existing slot events and respect the polling switch.
- [ ] Investigate active periodic wear costs, broken-item eligibility and optional destruction at depletion. Preserve [wear-based expiry](EffectTypes.md#wear-duration), durability-loss modifiers and durability scaling.
- [ ] Throwable effects with impact radius and recipient filtering.
