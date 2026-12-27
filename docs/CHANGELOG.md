# Aura changelog

## 1.0.0 — Unreleased

The first stable release is in preparation. [Live verification and 1.0 publication](checklist1.0.md) remain open. No private development world is required for installation.

### Release preparation

- Separated the [player guide](Readme.md), [server guide](Server.md) and [developer reference](DEVELOPERS.md).
- Added [Aura Sample](MinimalProvider.md), a standalone provider with a custom timed operation. AuraTestProvider remains a separate tool for multiplayer testing.
- Added [source and package checks](Release.md) and a portable functional test archive.

## 1.0.0-rc.8 — Release candidate

- [Aura Designer](https://hettikus.github.io/vsmod_Aura/) builds, imports and exports standalone effects in the browser. It includes the schema, all 97 examples and a PNG icon tool. The [offline copy](../designer/README.md) works without a connection.
- [Movement conditions](EffectTypes.md#movement-conditions) can check 12 states including sneaking and gliding. [Effect counts](EffectTypes.md#effect-counts) let conditions and scaling depend on other active instances by code or tag.
- [Item consumption](Reactions.md#using-items-as-charges) lets a successful wearer reaction or deflection spend one item from the granting stack. A failed roll keeps the item and starts the cooldown. The [last chance charm](../examples/specs/last-chance-charm.json) demonstrates this on lethal damage.
- Added [combat observers](ProviderEvents.md) for all entities or a single participant and exposed the same context in custom combat actions. Added client handlers for entity and block `whileActive` layers with lifecycle callbacks and optional distance limits.
- Added [custom item and block operations](HostOperations.md), typed lifecycle callbacks and `EffectStorage.Evaluate`. Providers can calculate a value on demand for a particular stack or loaded block entity. The editor schema now accepts registered operations alongside built-in item and block operations.
- Updated Aura Sample 0.1.5, AuraTestProvider 0.1.19 and Aura Showcase 0.1.4 to require RC.8.

## 1.0.0-rc.7 — Release candidate

- [Temporal stability drain](EffectTypes.md#temporal-stability-drain) now supports multipliers above 1 and the same optional scaling as recovery.
- Added `map` to [player visibility](EffectTypes.md#player-visibility). It hides the wearer’s vanilla marker and map hover name from other players independently of `tag` and the model.
- Added [shared entity filters](Reactions.md#entity-filters) to participant triggers, area emitters and hunter vision. [Kill rewards](../examples/specs/hostile-kills.json) can exclude wildlife. [Hunter vision](../examples/specs/hunter-groups.json) can assign colors by spawn group within a single effect.
- Extended the [Atlas suite](Atlas.md) with filtered area effects, kill credit, map visibility and a separate survival world for temporal stability.
- Updated Aura Sample 0.1.4, AuraTestProvider 0.1.18 and [Aura Showcase 0.1.3](AuraShowcase.md) to require RC.7.

## 1.0.0-rc.6 — Release candidate

- Added the [Atlas server integration suite](Atlas.md) to the repository. It runs the packaged mods in disposable worlds and checks equipment, multiplayer messages, area effects, combat, persistence and uninstall behavior.
- Updated the optional Aura Sample 0.1.3, AuraTestProvider 0.1.17 and [Aura Showcase 0.1.2](AuraShowcase.md) to require RC.6.
- The runtime keeps the RC.5 outline fix. Provider API, effect JSON and save format remain unchanged.

## 1.0.0-rc.5 — Release candidate

- Fixed disappearing downhill outlines with `occlusion: "vegetation"`. Sight rays now start at the player's eyes, so the block underfoot no longer hides an animal in clear view. Solid walls still block sight.
- Added regression checks for downhill views over land and water, moving the camera, crouching, leaves and solid walls.
- Updated the optional Aura Sample 0.1.2, AuraTestProvider 0.1.16 and [Aura Showcase 0.1.1](AuraShowcase.md) for this candidate.

## 1.0.0-rc.4 — Release candidate

- Packaged one ZIP for clients and servers running Vintage Story 1.22.8 or 1.23.0-pre.5. The minimum game version is now 1.22.8.
- Includes the command help fixes from 0.5.91. Fully exit Vintage Story before replacing the old ZIP so the client loads the new assembly.
- Updated the optional Aura Sample 0.1.1 and AuraTestProvider 0.1.15 to depend on this candidate. Install them separately for development or testing.

## 0.5.91 — Development build

- AuraTestProvider 0.1.14 repeats the [frost test](AuraTestProvider.md#4-synchronization) particle burst every three seconds for 20 seconds. The private screen effects still play once.
- Aura command help and AuraTestProvider 0.1.13 now use square brackets for arguments. Vintage Story interpreted angle brackets as chat markup and hid parts of the test group list and help messages.
- Added parser checks for command usage, the group list, idle errors and manual test prompts. See the [multiplayer chat check](AuraTestProvider.md#check-multiplayer-chat) for live verification.

## 0.5.90 — Development build

- Added [creature outlines and silhouettes](VisualsandSound.md#creature-highlights), distance bands, visibility modes, optional pulses and client IMM controls.
- Added [generation filters](Reactions.md#generation-filters) for highlights, event participants and host conditions.
- Timed and permanent entity statuses can now consist entirely of continuous presentation layers. AuraTestProvider 0.1.12 includes `hunter-vision` and `hunter-pulse`.

## 0.5.89 — Development build

- Added [terrain-dependent ground speed and penalty resistance](EffectTypes.md#terrain-dependent-movement) for walking, controlled mounts and creatures. Both use the game's existing ground samples.
- Added the [trail-rider preset](AuraTestProvider.md#try-a-single-preset) in AuraTestProvider 0.1.11.

## 0.5.88 — Development build

- Added [fullscreen shader layers](VisualsandSound.md#fullscreen-shaders) for vanilla rendering controls and client-supplied GLSL. Casts, successful triggers and lasting effects support them.
- Added [screen-shaders](AuraTestProvider.md#try-a-single-preset) with a custom ripple shader in AuraTestProvider 0.1.10.

## 0.5.87 — Development build

- Added [character animation layers](VisualsandSound.md#character-animations) for casts, triggers, scheduled gestures and active poses. Frame-timed sounds support variants, pitch and volume.
- Added the [animation-rage preset](AuraTestProvider.md#try-a-single-preset) for local and nearby playback checks.

## 0.5.86 — Development build

- Added [partial cleansing](EffectTypes.md#partial-cleansing) for strength and remaining duration. Affected instances retain their stack order and pulse phase. Linked items stay unchanged.
- Added [per-instance magnitude methods](DEVELOPERS.md#editing-magnitude), saved strength, provider opt-in and a `partial-antidote` test preset. Full cleanse behavior remains available by omitting both reductions.

## 0.5.85 — Development build

- Added [gradual warming and cooling](EffectTypes.md#gradual-body-temperature) on Aura intervals. Signed temperature steps respect tag resistance and stop at the specified target or the recipient's normal temperature.
- Added the `body-warming` and `body-cooling` presets, item tooltip values, previews and editor validation.

## 0.5.84 — Development build

- Added [temporal stability recovery](EffectTypes.md#temporal-stability-recovery) for players with optional scaling, multiplicative stacking and tag resistance. The existing stability hook handles environmental gain separately from drain and direct changes.
- Added the `temporal-stability-recovery` test preset, an [example](../examples/specs/temporal-stability-recovery.json) and editor schema support.

## 0.5.83 — Development build

- Added [flat damage reduction](EffectTypes.md#flat-damage-reduction) on players and creatures. Each matching event uses a cached signed HP total after percentage modifiers and before deflection.
- Mixed damage chooses the type that leaves the greatest actual amount under Aura defenses. Added [two read-only queries](DEVELOPERS.md#resistance-queries) and the `damage-reduction` test preset.

## 0.5.82 — Development build

- Added [drop aggro](EffectTypes.md#drop-aggro), a one-time interruption of nearby pursuit and melee attacks targeting a living recipient. Standalone doses are preserved when nothing matches.
- Added the `drop-aggro` multiplayer preset and [custom AI compatibility backlog](TODO.md#enemy-ai-compatibility).

## 0.5.81 — Development build

- Added [player visibility](EffectTypes.md#player-visibility) for independently stackable body, armor, clothing, backpack, held-item and name-tag concealment.
- Added [named player shape parts](DEVELOPERS.md#registering-player-shape-parts) for other mods, optional Player Model Lib wearable hooks and a two-client `ghost-armor` preset. Live rendering verification remains open.

## 0.5.80 — Development build

- Added [blended stat inputs](EffectTypes.md#blended-stat-inputs) for scaling and conditions on recipients. Each recipient shares one deferred change listener.
- Added missing-stat handling, validation of self-references and automatic suppression of circular stat dependencies. Administrators can inspect loops with `/aura cycles`.
- Added a [stat scaling example](../examples/specs/stat-speed.json), preview support and functional tests.

## 0.5.79 — Development build

- Added [event reactions](Reactions.md) for combat, healing, lifecycle changes, condition transitions and provider events.
- Added event-derived HP amounts, child applications, shared charges, independent cooldowns and server-configurable recursion protection.
- Added examples for lifesteal, a transferable poison coating and a kill reward with exhaustion on expiration.

## 0.5.78 — Development build

- Added [placed block effects](VisualsandSound.md#placed-blocks) with texture replacement, vertex glow, anchored particles and real light through `aura:emitLight`.
- Added optional placement presets to [AuraStorage](AuraStorage.md). Providers can also manage timed or permanent effects through existing storage methods.
- Added a separate `blocklighting` patch group and expanded the effect schema and functional tests.

## 0.5.77 — Development build

- Split hot-item handling into `aura:heatResistHold` and `aura:heatResistCraft`. Providers using the previous combined operation must [replace it](Contracts.md#hot-item-permissions-in-0577). The save layout and public C# API are unchanged.
- Updated the effect schema and test provider to cover all 36 built-in operations.

## Earlier development milestones

| Version | Change |
| --- | --- |
| 0.5.76 | Recorded the public API, effect JSON and save format baselines. |
| 0.5.75 | Organized the 29 IMM settings into five sections. |
| 0.5.68–0.5.74 | Added performance and cleanup tests. Reduced repeated work in resistance handling, deferred updates and area removal. |
| 0.5.65–0.5.67 | Added bulk removal, power scaling, the editor schema and validation diagnostics. |
| 0.5.61–0.5.64 | Added structured application results, previews, capability queries and isolated patch groups. |
