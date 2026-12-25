# Aura investigation backlog

The [effect reference](EffectTypes.md#built-in-operations) lists the 36 available operations. Checkboxes below track remaining work and investigations. Use 1.22.8 and 1.23.0-pre.5 for future verification.

See [companion mod proposals](CompanionMods.md) for larger gameplay systems outside Aura’s scope.

## Client-side previews

- [ ] Revisit dedicated preview networking if a client UI needs it. Define permissions, rate limits and which hidden information can be shared before exposing a remote request. The [server API](DEVELOPERS.md#application-previews) and administrative commands already cover server-side queries.

## Stationary area emitters

[Stationary block emitters](AreaEmitters.md) support players and living creatures in cuboids, full-height columns and rooms. They revoke grants on source unload and rebuild memberships on load. Moving emitters are out of scope.

- [ ] Investigate a persistent area emitter registry keyed by dimension and source position. This could keep effects on loaded recipients when the source chunk unloads. Account for removed blocks, stale records, fuel and power changes without forcing chunks to load.
- [ ] Test larder spoilage across chunk boundaries and both load orders. Vanilla applies the rate at the first successful transition update to all elapsed calendar hours. Decide whether to accept this behavior or settle elapsed progress before reattaching cooling. Include partially loaded rooms and first access before the regular container tick.

## Vintage Story 1.23 armor

- [ ] Revisit the [1.23 armor system](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs) once support for 1.22.x ends. Evaluate damage-specific tiers, the reduction table, layered wear, legacy armor and cached tooltips. Keep the finished piece as the only effect host. Leave vanilla protection and hit selection unchanged during dual-version support.

## Action speed

- [ ] Verify [smithing speed](EffectTypes.md#action-speed) in-world with held and repeated swings, welding, tool swaps, canceled strikes and two observers. Check first-person, immersive and third-person timing, sound, one voxel action per strike and per-hit wear at both limits on both supported versions.
- [ ] Investigate melee attacks, ground processing including hide scraping, hoe tilling and harvesting. Check separate action timers, frame callbacks and combat overhaul compatibility. Revisit bow drawing and scythes individually.

## Climbing effects

- [ ] Verify [wall climbing and climbing speed](EffectTypes.md#climbing) in-world on both versions. Check entry from ledges, corners and slab faces, mixed allowed and excluded surfaces, climbing onto a ledge, ladder transitions, fall catches, timed expiry and remote observers on a dedicated server. Check IMM exclusion changes with active players.

## Stepping effects

- [ ] Investigate flat `add` for `aura:stepUpSpeed` in blocks per second before multiplication. Decide how to limit flat changes across movement modes. Currently [stepping speed](EffectTypes.md#stepping) supports multiplication only.
- [ ] Verify ledges, low ceilings, ladder entry, diagonal sneaking, mounted travel and multiplayer movement in-world. Check StepUp Advanced's speed patch, height limits and blacklist on both game versions.
- [ ] **Later** — Consider a per-effect flag to disable stepping modifiers while sneaking.
- [ ] **Later** — Investigate `maxWalkableSlopeGrade` for [1.23 collider slopes](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorPlayerPhysics.cs#L596-L641). Keep slope limits independent of step height and ascent speed.

## Gameplay operations

These are candidates for investigation from the [EffectLib](https://github.com/Llama3013/vs-effectlib/tree/7d798a075ad47346bfe2a423c983f40d322a870b/EffectLib) and [ArcanumLib](https://github.com/DreadMob/ArcanumLib/tree/a0a72f232e574240e13c4f3a9e45b71b5f30f5c3/src/Effects) comparison. Some would change earlier design decisions.

- [ ] **Deferred** — Add a recipient-side nutrition gain multiplier that combines with vanilla’s `nutritionGainMultiplier` when the player eats. Preserve saturation, hunger rate, nutrient caps and existing food-mod multipliers. Leave food definitions, direct feeding and nutrient redistribution to food mods.
- [ ] Verify [fall gravity](EffectTypes.md#fall-gravity) and both [landing damage modes](EffectTypes.md#velocity-based-fall-damage) in-world with late application, midair expiry, knockback, glider transitions and multiplayer landings. Flight and ascent gravity remain open for investigation. [Fall protection](EffectTypes.md#choosing-fall-protection) already covers landing damage.
- [ ] Investigate physical resizing, including height limits, collision and selection boxes, pose changes and rendering. Coordinate these with the existing standing and swimming eye-height modifiers.

## Entity property modifiers

The [entity property modifier](EffectTypes.md#entity-property-modifiers) supports seven numeric and four boolean fields, including weight, knockback resistance and climbing. The [server switch](Server.md#entity-property-switch) defaults to off. [Automated checks](../tests/PropertyTests.cs) cover isolation, conflict resolution, serialized updates and restoration.

- [ ] Investigate compatibility with other mods that write the same property. Test changes before activation, during a contribution, after suspension and on removal. Decide how to preserve external edits when restoring a captured baseline. Check mods that retain a reference to the original properties object.
- [ ] Test remote observers, late joins, chunk reloads, mounted and swimming camera behavior and prediction during climbing on a multiplayer server. Verify which replicated fields can stay server-only.
- [ ] Measure network traffic and CPU for large groups using polling-based scaling. Compare fixed weight with altitude-scaled weight, including unchanged snapshots.

## Operation aliases

Proposed for a future release. An alias supplies an existing operation type and preset parameters. Aura uses the full operation definitions.

| Proposed alias | Operation | Preset parameters |
|---|---|---|
| `aura:teleportToSpawn` | `aura:teleport` | `{"destination":"spawn"}` |
| `aura:teleportToLastDeath` | `aura:teleport` | `{"destination":"lastDeath"}` |
| `aura:emitWhiteLight` | `aura:emitLight` | `{"lightHSV":[0,0,10]}` |

- [ ] Define a JSON format for mods to register namespaced aliases. Decide which preset fields callers may override and how to report conflicting definitions.
- [ ] Expand aliases before validation, including in wearer effects. Use the expanded operation for tooltips and saved specifications so existing effects survive changes to presets.
- [ ] Check that aliases and explicit operations behave identically. Cover unknown targets, duplicate names, cycles and invalid parameters.

## Teleport verification

[Normal-world recall](EffectTypes.md#teleport) uses a single operation for both destinations. Cross-dimensional travel remains out of scope.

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

- [ ] Verify personal spawn, global fallback and last-death recall in the normal world. Confirm that limited respawn uses and the saved death position remain unchanged.
- [ ] Verify refusal from the alternative world and to death records in other dimensions. Check that the player and mount stay put and the dose is spent.
- [ ] Verify missing death records with a working vanilla tracker. A missing tracker or lookup error must not trigger the first-death refund.
- [ ] Test mounts, vessels and passengers. [Vanilla player teleport](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityPlayer.cs#L1911-L1955) can move a mount and loads the destination asynchronously.
- [ ] Revisit the refund policy after testing interrupted teleports, disconnects and destination loading failures.

## Eligibility, dispelling and resistance

- [ ] Verify dynamic light from held lanterns and glowing entities against server light readings.
- [ ] **Deferred** — Custom condition registration. Prefer [existing attribute inputs](EffectTypes.md#vanilla-attribute-reference) and provider notifications. Revisit when a provider cannot expose a usable attribute.
- [ ] **Deferred to providers** — The calling mod handles application probability and cooldowns before requesting an Aura effect. Aura handles attempt chance and cooldown for [hit deflection](EffectTypes.md#hit-deflection).
- [x] [Bulk removal](DEVELOPERS.md#bulk-removal) supports exact code, domain, tag, source and all applied instances on one recipient. [Cleansing](EffectTypes.md#cleansing) already supports all eligible instances, tag filters, exclusions and count limits.

## Stacking and timing

- [ ] Revisit custom control points, step and smoothstep interpolation, exponential and logarithmic curves if a provider needs behavior beyond [power scaling](EffectTypes.md#power-scaling). Examples include a peak at half health or discrete tiers.

- [ ] Explore shared timers for stacks with simultaneous expiry or one stack removed per interval. [Same-effect and tag limits](DEVELOPERS.md#stacking) already work with independent instances.
- [ ] Revisit calendar-following deadlines only if a use case needs them. Current durations intentionally freeze the calendar conversion at creation.
- [ ] Evaluate generic provider potency and duration multipliers alongside existing per-instance values and scaling.

## HUD and tools

- [ ] Consider dormant states and effective values beyond the [base-value HUD tooltips](DEVELOPERS.md#status-bars).
- [ ] Compact and expanded HUD modes, a visibility hotkey and fallback icons derived from the source item.
- [ ] Evaluate finer server controls for individual operations beyond the existing [polling](Server.md#server-polling-switch) and [entity property](Server.md#entity-property-switch) switches.
- [ ] Evaluate an optional registry for complete named specifications. Providers can already [register operation types](DEVELOPERS.md#operation-contract). Consider dynamic ID resolution, reserved IDs, application channel restrictions and transient provider data on instances.

## Item textures and glow

[Item appearance](VisualsandSound.md#item-appearance) supports texture replacement with preserved UVs and native glow. Remaining work includes the following.

- [ ] Test vanilla texture overlays with configurable opacity. Check UV alignment on multi-texture tools and define how to handle an occupied overlay slot.
- [ ] Later, add `uvMode: "stretch"` to map the full replacement texture onto each selected face individually. Keep `"preserve"` as the default.
- [ ] Explore transparent emissive masks for details such as colored runes. Compare a second render pass with a custom shader. Check bloom on and off, model-specific UV mappings, animation and the cost of multiple simultaneous layers.
- [ ] Verify first-person and third-person rendering, inventory icons and dropped stacks on both supported versions. Check conflicts with mod-provided meshes and the 1.23 animated item renderer.

## Provider extensions

- [ ] Evaluate transient per-instance data for providers and batching of changes to several stats.
- **Deferred combat extension.** If a melee weapon breaks before `DidAttack`, accept that its weapon effect misses that attack. Aura currently handles incoming hit reactions. Weapon-on-hit behavior remains a provider concern.

## Optional content integration

- [ ] Evaluate a companion mod for JSON-only collectible behaviors. Cover consumable items and liquids, volume requirements, consumption time, animations, sounds and durability costs.
- [ ] Consider manual toggles and one-shot triggers for [item activation](DEVELOPERS.md#item-activation).
- [ ] Investigate active periodic wear costs, broken-item eligibility and optional destruction at depletion. Preserve [wear-based expiry](EffectTypes.md#wear-duration), durability-loss modifiers and durability scaling.
- [ ] Throwable effects with impact radius and recipient filtering.
