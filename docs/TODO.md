# Aura investigation backlog

Reviewed against **Aura 1.0.0-rc.8** and **AuraTestProvider 0.1.19**. The [1.0 release checklist](checklist1.0.md) has **11 of 13 steps complete**. [Live verification](checklist1.0.md#step-10-live-verification) and [release preparation](checklist1.0.md#step-13-release-preparation) remain open.

The [effect reference](EffectTypes.md#built-in-operations) lists the 43 available operations. This backlog also tracks optional investigations beyond 1.0. Checked entries describe completed work only within the stated scope.

See [companion mod proposals](CompanionMods.md) for larger gameplay systems outside Aura’s scope.

## Current verification

- [x] Verify [Aura RC.8 with AuraTestProvider 0.1.19](Atlas.md#rc8) in Atlas on stock 1.22.8, Stratum 1.22.8-stratum.1 and 1.23.0-pre.5. All 17 scenarios passed on each server.
- [x] Run all 13 [Atlas integration scenarios](Atlas.md#rc7) with Aura RC.7 and AuraTestProvider 0.1.18 on stock 1.22.8, Stratum 1.22.8-stratum.1 and 1.23.0-pre.5. Each passed all 13, including the 11 nested provider checks, two server restarts and the separate survival world.

- [x] The maintainer reported all **11 automatic and 27 live cases** passing with Aura 0.5.91 on [Stratum 1.22.8-stratum.1](Compatibility.md#stratum) after retesting on December 26, 2026. This includes equipment transfer, stack handling, offline and restart persistence, death, combat, movement, synchronization and area membership. The earlier report with seven failures predates the retest.
- [x] Verify the packaged Aura RC.8 build with 2,112 functional checks each on stock and Stratum 1.22.8 and 2,120 on 1.23.0-pre.5. The [test provider](AuraTestProvider.md) now repeats the public frost burst every three seconds for 20 seconds. The private overlay plays once.
- [ ] Update the [manual armor presets](AuraTestProvider.md#7-combat) for 1.23.0-pre.5. Use finished combined wearables for armor deflection, flexibility and quiet armor. Keep loose bits excluded.
- [ ] Run the live cases of the [provider suite](AuraTestProvider.md#live-tests-in-recommended-order) on 1.23.0-pre.5. Fully exit the game before updating either ZIP. Check that the client loads Aura and registers the `aura-status` channel before testing movement or visuals.
- [ ] Finish the separate [multiplayer chat check](AuraTestProvider.md#check-multiplayer-chat) on Stratum. The parser tests cover the complete list and help text. Check that General retains earlier messages after the idle error.
- [ ] Complete the [Windows x64 checks](WindowsTests.md) and [additional live checks](Compatibility.md#additional-live-checks), including missing providers and clean uninstall. Run [the sample command](MinimalProvider.md) with a connected player. Track release decisions in [step 13](checklist1.0.md#step-13-release-preparation).

## Documentation and localization

- [x] Bundle [Aura Designer](../designer/README.md) with the schema, the current examples, JSON export and an optional PNG icon tool. The [Pages workflow](../.github/workflows/designer.yml) publishes only the standalone file.
- [x] Add a collapsible reference to the local ModDB description in `aura-desc.txt`. It covers 43 operations, 20 triggers, 28 input sources, seven event values, parameters and [provider localization](DEVELOPERS.md#provider-localization). The file is intentionally excluded from Git.
- [x] Support translated effect titles, descriptions, operation names, tooltips, notifications and IMM settings. Aura ships [English strings](../assets/aura/lang/en.json).
- [ ] Verify the [private HUD](Compatibility.md#additional-live-checks) with two client languages. Check a translated provider title and description, a missing title, item counters and gain, loss and stack notifications.
- [ ] Check the description in the ModDB preview before publishing. Expand the reference and vanilla attribute list, follow the section links and check the JSON examples on a narrow screen.

## Placed block effects

- [x] Support [block-owned effects](VisualsandSound.md#placed-blocks) through [AuraStorage](AuraStorage.md#effects-on-the-block-itself). Providers can use placement presets or start and stop permanent or timed effects through the storage API.
- [x] Reuse `aura:emitLight` for the controller or an owned multiblock cell. Support anchored particles, texture replacement and vertex glow independently. [Automated checks](../tests/BlockEffectTests.cs) cover mixed light, rotation, suppression, expiry, unloading, restoration and cleanup on both versions.
- [x] Check the Simple Alchemy workbench shape offline on both versions. All four orientations resolved the five enabled faces of `alembic/bowl-center/candle/tip` and the expected multiblock cell.
- [ ] Verify the [timed block example](../examples/specs/block-forge.json) in-world with a matching shape and anchor. Check texture, glow and particle placement from two clients in all four orientations. Disable continuous effects on one client and confirm world light remains visible to both.
- [ ] Check light propagation and removal on expiry, explicit removal, breakage and chunk reload after expiry. Verify native light returns and neighboring cells stay unchanged. Include a block with its own light getter and check whether it calls the base implementation.

## Custom presentations

- Defer provider-defined item rendering. Revisit stack copies, inventory and dropped views, mesh ownership and compatibility with collectible overrides. Keep the existing built-in item appearance and particle paths.
- Defer custom screen handlers. Existing fullscreen shaders and screen layers remain available.
- Verify [custom entity and block handlers](ProviderEvents.md) on a graphical client with native renderers, texture reload, suppression, distance exit and reentry, chunk unload and reconnection.

## Client-side previews

- [ ] Revisit dedicated preview networking if a client UI needs it. Define permissions, rate limits and which hidden information can be shared before exposing a remote request. The [server API](DEVELOPERS.md#application-previews) and administrative commands already cover server-side queries.

## Stationary area emitters

[Stationary block emitters](AreaEmitters.md) support players and living creatures in cuboids, full-height columns and rooms. They revoke grants on source unload and rebuild memberships on load. Moving emitters are out of scope.

- [x] Verify player entry, exit, re-entry and grant removal for cuboid, column and room emitters in the [Stratum suite](AuraTestProvider.md#5-area-emitters).
- [ ] Check [overlap across chunk boundaries, creature membership, room edits and source reloads](AreaEmitters.md#verification) in-world.
- [ ] Investigate a persistent area emitter registry keyed by dimension and source position. This could keep effects on loaded recipients when the source chunk unloads. Account for removed blocks, stale records, fuel and power changes without forcing chunks to load.
- [ ] Test larder spoilage across chunk boundaries and both load orders. Vanilla applies the rate at the first successful transition update to all elapsed calendar hours. Decide whether to accept this behavior or settle elapsed progress before reattaching cooling. Include partially loaded rooms and first access before the regular container tick.

## Vintage Story 1.23 armor

[Flat damage reduction](EffectTypes.md#flat-damage-reduction) is available on players and creatures. It leaves armor tiers, protection tables, coverage and durability calculations unchanged.

- [ ] Revisit the [1.23 armor system](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs) once support for 1.22.x ends. Evaluate damage-specific tiers, the reduction table, layered wear, legacy armor and cached tooltips. Keep the finished piece as the only effect host. Leave vanilla protection and hit selection unchanged during dual-version support.

## Action speed

- [x] Verify the [1.5× hammer preset](AuraTestProvider.md#6-movement-and-smithing) on Stratum 1.22.8, including swing speed and smithing progress.
- [ ] Check [smithing speed](EffectTypes.md#action-speed) at 0.5× and 2× on both versions. Cover held and repeated swings, welding, tool swaps, canceled strikes and two observers. Check first-person, immersive and third-person timing, sound, one voxel action per strike and per-hit wear.
- [ ] Investigate melee attacks, ground processing including hide scraping, hoe tilling and harvesting. Check separate action timers, frame callbacks and combat overhaul compatibility. Revisit bow drawing and scythes individually.

## Climbing effects

- [x] Verify ladder use, rough-wall climbing and smooth-wall exclusions with `wall-climber` on Stratum 1.22.8.
- [ ] Extend the [climbing tests](EffectTypes.md#climbing) on both versions to ledges, corners, slab faces, mixed surfaces, ladder transitions, fall catches, timed expiry and remote observers. Check IMM exclusion changes with active players.

## Stepping effects

- [ ] Investigate flat `add` for `aura:stepUpSpeed` in blocks per second before multiplication. Decide how to limit flat changes across movement modes. Currently [stepping speed](EffectTypes.md#stepping) supports multiplication only.
- [x] Verify automatic ascent of a two-block ledge with `high-step` on Stratum 1.22.8.
- [ ] Check low ceilings, ladder entry, diagonal sneaking and mounted travel on both versions. Test StepUp Advanced's speed patch, height limits and blacklist separately.
- [x] Use the generic [movement condition](EffectTypes.md#movement-conditions) with `sneaking` set to false to suspend a stepping bonus while crouched.
- [ ] **Later** — Investigate `maxWalkableSlopeGrade` for [1.23 collider slopes](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorPlayerPhysics.cs#L596-L641). Keep slope limits independent of step height and ascent speed.

## Terrain and mounts

- [x] Implement [ground speed and terrain penalty resistance](EffectTypes.md#terrain-dependent-movement) for the recipient, the controlled mount or both.
- [ ] Run [`trail-rider`](AuraTestProvider.md#try-a-single-preset) on foot and mounted. Compare bare roads, snow over roads and ordinary soil. Check driver changes, passengers and dismounts.

## Enemy AI compatibility

Live aggression filters and behaviour-based highlighting are [deferred ideas](maybe.md#ai-tasks-and-targeting).

- [x] Add [`aura:dropAggro`](EffectTypes.md#drop-aggro) for the vanilla pursuit and melee task families. Keep visibility and detection range independent.
- [ ] Investigate compatibility with custom AI tasks and threat systems, starting with Opttage IA, Expanded AI Tasks and Outlaw Mod on versions they support. Check target tracking, memory, pack alerts, ranged attacks and reacquisition. Verify that interruption leaves unrelated targets, flee tasks, guards and friendly followers alone. Consider optional integrations only where the vanilla task checks miss a real case.

## Gameplay operations

The [EffectLib](https://github.com/Llama3013/vs-effectlib/tree/7d798a075ad47346bfe2a423c983f40d322a870b/EffectLib) and [ArcanumLib](https://github.com/DreadMob/ArcanumLib/tree/a0a72f232e574240e13c4f3a9e45b71b5f30f5c3/src/Effects) comparisons informed the remaining proposals.

- [ ] **Deferred** — Add a recipient-side nutrition gain multiplier that combines with vanilla’s `nutritionGainMultiplier` when the player eats. Preserve saturation, hunger rate, nutrient caps and existing food-mod multipliers. Leave food definitions, direct feeding and nutrient redistribution to food mods.
- [x] Verify slower descent on a short drop with [fall gravity](EffectTypes.md#fall-gravity) at 0.5× on Stratum 1.22.8.
- [ ] Test both [landing damage modes](EffectTypes.md#velocity-based-fall-damage) with late application, midair expiry, knockback, glider transitions and multiplayer landings. Flight and ascent gravity remain separate proposals.
- [ ] Investigate physical resizing, including height limits, collision and selection boxes, pose changes and rendering. Coordinate these with the existing standing and swimming eye-height modifiers.

## Entity property modifiers

The [entity property modifier](EffectTypes.md#entity-property-modifiers) supports seven numeric and four boolean fields, including weight, knockback resistance and climbing. The [server switch](Server.md#entity-property-switch) defaults to off. [Automated checks](../tests/PropertyTests.cs) cover isolation, conflict resolution, serialized updates and restoration.

- [ ] Investigate compatibility with other mods that write the same property. Test changes before activation, during a contribution, after suspension and on removal. Decide how to preserve external edits when restoring a captured baseline. Check mods that retain a reference to the original properties object.
- [ ] Test remote observers, late joins, chunk reloads, mounted and swimming camera behavior and prediction during climbing on a multiplayer server. Verify which replicated fields can stay server-only.
- [ ] Measure network traffic and CPU for large groups using polling-based scaling. Compare fixed weight with altitude-scaled weight, including unchanged snapshots.

## Visuals, animation and sound

- [x] Verify the [two-player synchronization cases](AuraTestProvider.md#4-synchronization) on Stratum 1.22.8, including independent stat bonuses, shared light and particles, and private screen overlays.
- [x] Support [creature highlights](VisualsandSound.md#creature-highlights) with distance bands, visibility modes, pulse timing and breeding generation filters.
- [x] Start vegetation sight checks at the player’s current eye position. The [downhill tests](../tests/HighlightSightTests.cs) reproduce obstruction at foot height and verify visibility over land and water, crouching and wall occlusion.
- [x] The maintainer confirmed the [RC.5 downhill outline fix](next.md) in game on Stratum.
- [ ] Test `hunter-vision` and `hunter-pulse` with two clients. Check generation boundaries, grass, walls, camera movement, resolution changes, shader reload and expiry.
- [ ] Explore optional color gradients for [creature silhouettes](VisualsandSound.md#highlight-fields). Keep solid color as the default and preserve `distanceFade` as an independent opacity control.
  - **Vertical** — blend from the creature’s feet to its head.
  - **Edge to center** — fade from a bright rim toward the interior.
  - **Distance** — blend between colors as the viewer moves through the layer’s range.
  - **Watched attribute** — vary the color with health percentage or another synchronized numeric value.
  - **Thermal** — use a multicolor palette to simulate infrared vision without requiring temperature data.
- [ ] Verify [fullscreen shaders](VisualsandSound.md#fullscreen-shaders) with other rendering mods and both game versions. Check shader reload, multiple resolutions, scene capture and the client log with missing or invalid shader files.
- [ ] Verify [animation playback and sound](VisualsandSound.md#character-animations) in both camera modes and multiplayer on 1.22.8 and 1.23.0-pre.5. Check interruption, native and custom audio, alias conflicts, custom models, late joins, and overlapping loop cleanup. See the [rage preset](AuraTestProvider.md#try-a-single-preset).
- [ ] Check [player visibility](Compatibility.md#player-visibility-and-player-model-lib) with vanilla models and Player Model Lib. Verify overlapping sources and model swaps.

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

Use the older source snapshots below to understand version differences. Run live checks on 1.22.8 and 1.23.0-pre.5.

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

- [ ] **Deferred** — Custom condition registration. Prefer [existing attribute inputs](EffectTypes.md#vanilla-attribute-reference) and provider notifications. Revisit when a provider cannot expose a usable attribute.
- **Provider responsibility.** The calling mod handles application probability and cooldowns before requesting an Aura effect. Aura handles chance and cooldown for [registered event reactions](Reactions.md) and [hit deflection](EffectTypes.md#hit-deflection).
- [x] Verify projectile deflection, armor charges and wear, and fire resistance in the [Stratum combat cases](AuraTestProvider.md#7-combat).
- [x] Support [incoming and outgoing combat reactions](Reactions.md#combat-events), including generation filters and event-based health amounts. [Partial cleansing](EffectTypes.md#partial-cleansing) can reduce magnitude or duration.
- [ ] Verify shield blocks, fatal attacks, shot attribution, return damage and held coating transfer on a live multiplayer server. Verify cleanup on death and admin removal.
- [x] Gate effects on [movement states](EffectTypes.md#movement-conditions) and use `onConditionMet` and `onConditionLost` for sampled transitions.
- [x] Use [active effect counts](EffectTypes.md#effect-counts) by code or tag for conditions, condition reactions and scaling without polling.
- [ ] Consider additional built-in events for crafting, consumption and area entry when a provider needs them. Providers can already [register events](Reactions.md#provider-events).
- [x] [Bulk removal](DEVELOPERS.md#bulk-removal) supports exact code, domain, tag, source and all applied instances on one recipient. [Cleansing](EffectTypes.md#cleansing) already supports all eligible instances, tag filters, exclusions and count limits.

## Stacking and timing

- [x] Read [blended stats](EffectTypes.md#blended-stat-inputs) for conditions and scaling. Document [fStats keys and overlapping bonuses](Compatibility.md#fstats-and-other-stat-providers).
- [ ] Verify a shared vanilla stat and a mod-specific stat with fStats installed. Check removal of one contribution while the other remains active.

- [ ] Revisit custom control points, step and smoothstep interpolation, exponential and logarithmic curves if a provider needs behavior beyond [power scaling](EffectTypes.md#power-scaling). Examples include a peak at half health or discrete tiers.
- [ ] Explore shared timers for stacks with simultaneous expiry or one stack removed per interval. [Same-effect and tag limits](DEVELOPERS.md#stacking) already work with independent instances.
- [ ] Revisit calendar-following deadlines only if a use case needs them. Current durations intentionally freeze the calendar conversion at creation.
- [ ] Evaluate generic provider potency and duration multipliers alongside existing per-instance values and scaling.

## HUD and tools

- [ ] Consider dormant states and effective values beyond the [base-value HUD tooltips](DEVELOPERS.md#status-bars).
- [x] Support cropped HUD icons with `iconUV`, a [question-mark fallback](../assets/aura/textures/effects/question.png) and optional [status notifications](DEVELOPERS.md#status-bars).
- [ ] Consider compact and expanded HUD modes, a visibility hotkey and fallback icons derived from the source item.
- [ ] Evaluate finer server controls for individual operations beyond the existing [polling](Server.md#server-polling-switch) and [entity property](Server.md#entity-property-switch) switches.
- [ ] Evaluate an optional registry for complete named specifications. Providers can already [register operation types](DEVELOPERS.md#operation-contract). Consider dynamic ID resolution, reserved IDs, application channel restrictions and transient provider data on instances.

## Item textures and glow

[Item appearance](VisualsandSound.md#item-appearance) supports texture replacement with preserved UVs and native glow. Remaining work includes the following.

- [ ] Test vanilla texture overlays with configurable opacity. Check UV alignment on multi-texture tools and define how to handle an occupied overlay slot.
- [ ] Later, add `uvMode: "stretch"` to map the full replacement texture onto each selected face individually. Keep `"preserve"` as the default.
- [ ] Explore transparent emissive masks for details such as colored runes. Compare a second render pass with a custom shader. Check bloom on and off, model-specific UV mappings, animation and the cost of multiple simultaneous layers.
- [ ] Verify first-person and third-person rendering, inventory icons and dropped stacks on both supported versions. Check conflicts with mod-provided meshes and the 1.23 animated item renderer.

## ItemStack illumination

The [held activation](DEVELOPERS.md#item-activation) and `wearerEffects` combination already lights the player. [Item appearance](VisualsandSound.md#item-appearance) brightens the mesh. The proposed extension would let a stack supply its own light even after it leaves the player's hand.

- [x] Confirm the shared getter is a viable integration point. Vanilla `EntityPlayer.LightHsv` and `EntityItem.LightHsv` pass the stack to `CollectibleObject.GetLightHsv`. Aura currently handles placed blocks only in that hook.
- [ ] Verify dynamic light from held lanterns and glowing entities against server light readings.
- [ ] Extend [`aura:emitLight`](EffectTypes.md#emitted-light) to individual stacks through the existing [`CollectibleObject.GetLightHsv` hook](../src/Blocks/BlockLighting.cs). Preserve placed block handling. When VS supplies a stack and no position, read its active modifiers and merge with native light. Keep shared collectible definitions unchanged. Check suppression, expiry and overlap with held `wearerEffects` to avoid counting the same source twice.
- [ ] Verify both hands, dropping, pickup and ground storage. Check cached ground storage lighting on expiry and overrides that bypass the base getter.
- [ ] Investigate thrown spears. The vanilla projectile carries `ProjectileStack` but has no corresponding stack light query in the published source. Check the transition from held stack to projectile to dropped item.
- [ ] Investigate light positioned at a model anchor. The shared getter supplies HSV only. Held light follows the player, so placing light at the spear tip needs a separate positioning mechanism.

## Provider extensions

- [ ] Evaluate transient per-instance data for providers and batching of changes to several stats.
- **Weapon breakage.** Keep the accepted limitation for [weapon reactions](Reactions.md#action-targets). An action targeting `sourceItem` skips a broken or replaced melee stack. Aura cannot infer a projectile’s launching weapon from the item held at impact.

## Optional content integration

- [ ] Evaluate a companion mod for JSON-only collectible behaviors. Cover consumable items and liquids, volume requirements, consumption time, animations, sounds and durability costs.
- [ ] Consider manual toggles and one-shot triggers for [item activation](DEVELOPERS.md#item-activation).
- [ ] Investigate active periodic wear costs, broken-item eligibility and optional destruction at depletion. Preserve [wear-based expiry](EffectTypes.md#wear-duration), durability-loss modifiers and durability scaling.
- [ ] Throwable effects with impact radius and recipient filtering.
