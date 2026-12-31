# Aura changelog

## 1.0.0 — Unreleased

The first stable release is in preparation. [Live verification and 1.0 publication](checklist1.0.md) remain open. No private development world is required for installation.

### Release preparation

- Separated the [player guide](Readme.md), [server guide](Server.md) and [developer reference](DEVELOPERS.md).
- Added [Aura Sample](MinimalProvider.md), a standalone provider with a custom timed operation. AuraTestProvider remains a separate tool for multiplayer testing.
- Added [source and package checks](Release.md) and a portable functional test archive.

## 1.0.0-rc.10 — Release candidate

### Upgrading from RC.8 or RC.9

Stop the server and exit Vintage Story. Replace the old Aura ZIP on the server and every client with `aura_1.0.0-rc.10.zip`. Use the same ZIP for Vintage Story 1.22.8 and 1.23.0-rc.1. The [public API and save format](Contracts.md) remain unchanged. Existing effects need no migration.

If you're upgrading from RC.8, this release also includes [player voices](#player-voices), [arrow breakage bonuses](#arrow-breakage) and [watched entity filters](#entity-filters). Review any custom stat named `arrowBreakageReduction` in your mods. Aura now uses it when an arrow is fired.

### Changes since RC.9

- Hunter vision skips a scan when the game’s spatial index is unavailable and retries on the next 250 ms scan.
- A missing room registry leaves room emitters inactive. Block emitters log an error and skip registration if Aura’s system is unavailable.
- If Prosequor is enabled but its system is unavailable, Aura logs a warning and keeps ordinary night vision working.
- The [offline Designer](../designer/README.md#preview-a-player-voice) now includes voice playback with eight instruments, looping, randomized takes and local OGG or WAV previews. Preview settings stay out of exported effects.
- Added five regression checks for missing game and mod systems. Updated the test fixtures for the 1.23.0-rc.1 API while retaining 1.22.8 support.
- Aura Sample 0.1.7, AuraTestProvider 0.1.21 and Aura Showcase 0.1.6 target RC.10. On 1.23.0-rc.1 the [manual armor presets](AuraTestProvider.md#7-combat) still give components. Aura requires finished armor for coatings.

## 1.0.0-rc.9 — Release candidate

### Upgrading from RC.8

Stop the server and exit Vintage Story. Replace the old Aura ZIP on the server and every client with `aura_1.0.0-rc.9.zip`. One ZIP supports both 1.22.8 and 1.23.0-pre.5. The [public API and save format](Contracts.md) are unchanged. Existing saves need no conversion. Mods using the new JSON fields should require RC.9.

If your mod already writes a custom stat named `arrowBreakageReduction`, review the values. Aura now applies this stat to arrows at launch.

### Player voices

- [Voice layers](VisualsandSound.md#player-voices) play one of 13 vanilla vocal responses or up to 32 custom notes using the character’s instrument and pitch. The character can still speak normally. Standard single-sample player voices are supported.
- Play a voice when an effect starts, when a reaction succeeds or at intervals while the effect is active. The server shares the same random choices with all listeners.
- [Aura Designer](../designer/README.md) has a timeline for editing note timing, pitch and volume. Notes can overlap, glide, fade or use vibrato. Try the [laugh](../examples/specs/voice-laugh.json) and [sigh](../examples/specs/voice-sigh.json) examples.

### Arrow breakage

- [Arrow breakage reduction](EffectTypes.md#arrow-breakage-reduction) combines bonuses from the [shooter](../examples/specs/arrow-recovery.json) and [ammunition](../examples/specs/reinforced-arrows.json) at launch. A bonus stored on crafted arrows stays with them when the stack is split or traded.
- Use `arrowBreakageReduction` with `aura:modifyStat` on the shooter or `aura:modifyItemStat` on the arrows. A shooter bonus of `0.10` and an arrow bonus of `0.05` lower a flint arrow’s break chance on hitting an entity from 25% to 10%. The final chance stays between 0% and 100%. Tooltips show bonuses in percentage points.

### Entity filters

- [Entity conditions](Reactions.md#watched-entity-conditions) let highlights, event triggers and area effects check health, saturation, body temperature, temporal stability, breeding generation and watched attributes supplied by mods.
- A hunting ability can highlight [wounded animals](../examples/specs/wounded-animals.json). A healing area can respond to a player's health changes while they stand still. Reaction tooltips show conditions on the other participant.
- Highlights reuse each candidate’s result until the next nearby scan. Reactions check the other participant before spending an attempt.

### Tools for mod authors

- Aura Designer includes 102 examples and validates the new options. Aura Sample 0.1.6, AuraTestProvider 0.1.20 and Aura Showcase 0.1.5 target RC.9.
- Added optional [Atlas compatibility tests](Atlas.md#optional-mod-compatibility-tests) for Attribute Rendering Library and Player Model Lib.
- Added benchmark suites for [creature highlighting and entity filters](PerfOpt.md#watched-entity-filters), including line-of-sight checks, stationary area recipients and hit reactions.

## 1.0.0-rc.8 — Release candidate

### Upgrading from RC.4

RC.8 keeps the [v1 save format](Contracts.md). Existing Aura effects need no conversion. Stop the server, exit Vintage Story and replace the old Aura ZIP on the server and every client with `aura_1.0.0-rc.8.zip`. The same ZIP supports 1.22.8 and 1.23.0-pre.5. Mods that use the new RC.8 APIs or JSON fields should require RC.8.

The new gameplay options below are available to mods. Installing Aura alone gives players no new abilities.

### Designing effects

- [Aura Designer](https://hettikus.github.io/vsmod_Aura/) lets you create, import, validate and export effect JSON in your browser. Start from any of 97 examples and download a PNG icon separately. An [offline edition](../designer/README.md) is also available.
- [Movement conditions](EffectTypes.md#movement-conditions) support 12 states. For example, [Sneaking hunter](../examples/specs/sneaking-hunter.json) highlights animals only while you crouch and stand still. The server samples movement every 100 ms for recipients with lasting movement conditions.
- [Effect counts](EffectTypes.md#effect-counts) let conditions and scaling depend on other active effects by code (`effectCount`) or tag (`effectTagCount`). [Cornered](../examples/specs/cornered.json) adds 5% melee damage per debuff, up to 15%, and suspends the bonus while exhausted.
- With [`consumeHost: true`](Reactions.md#using-items-as-charges), a successful wearer reaction or deflection spends one item from the stack that grants it. A failed roll starts the cooldown and keeps the item. The HUD and tooltips show the remaining uses.
- The [Last chance charm](../examples/specs/last-chance-charm.json) example consumes one charm to leave the wearer at 1 HP after otherwise lethal damage. It [cannot prevent a direct call to `Die()`](Reactions.md#preventing-death-from-damage).

### Mod APIs

- [Combat observers](ProviderEvents.md#observe-combat-without-applying-an-effect) report hits and kills globally or for one participant, even when neither participant has an Aura effect. Custom combat actions receive the same context, including damage, actual HP lost, and available attacker, weapon and armor information.
- [Custom item and block operations](HostOperations.md) support individual stacks and loaded block entities. Use `EffectStorage.Evaluate` to calculate a value when your mod needs it, such as a tool's harvest yield or a workstation's processing speed.
- [Client presentation handlers](ProviderEvents.md#register-custom-client-presentations) let mods attach custom `whileActive` layers to entities and placed blocks, such as a spinning rotor or a looping motor sound. Aura manages activation, updates, optional distance limits and cleanup.
- Updated the schema and examples for the new fields and provider operations. Aura Sample 0.1.5, AuraTestProvider 0.1.19 and Aura Showcase 0.1.4 target RC.8.

### Server verification

The [RC.8 Atlas suite](Atlas.md#rc8) passed 17 scenarios on each of stock 1.22.8, Stratum 1.22.8-stratum.1 and 1.23.0-pre.5 on Linux x64. These automated server checks do not cover client rendering.

## 1.0.0-rc.7 — Release candidate

- [Entity filters](Reactions.md#entity-filters) let combat triggers, area emitters and hunter vision include or exclude creatures by spawn group, tags and code patterns, with optional generation limits. Spawn groups describe the creature type, so an idle wolf still counts as hostile.
- One [hunter vision effect](../examples/specs/hunter-groups.json) can highlight hostile, neutral and passive creatures in different colors. The [kill reward example](../examples/specs/hostile-kills.json) heals the killer for 2 HP on hostile kills while excluding animals.
- Added `map` to [player visibility](EffectTypes.md#player-visibility). Mods can hide a player's vanilla map and minimap marker and hover name from others independently of the model and overhead name tag. The player keeps their own marker.
- [Temporal stability drain](EffectTypes.md#temporal-stability-drain) now supports scaling and multipliers above 1. A value of `1.5` increases environmental loss by 50% while stability is draining. Recovery and direct meter changes are unaffected.
- Extended the [Atlas suite](Atlas.md) with filtered area effects, kill credit, map visibility and a separate survival world for temporal stability.
- Updated Aura Sample 0.1.4, AuraTestProvider 0.1.18 and [Aura Showcase 0.1.3](AuraShowcase.md) to require RC.7.

## 1.0.0-rc.6 — Release candidate

- Added the [Atlas server integration suite](Atlas.md) to the repository. Its first 10 scenarios run the packaged mods in disposable worlds and check equipment, multiplayer messages, area effects, combat, persistence and uninstall behavior.
- Updated the optional Aura Sample 0.1.3, AuraTestProvider 0.1.17 and [Aura Showcase 0.1.2](AuraShowcase.md) to require RC.6.
- The runtime keeps the RC.5 outline fix. Provider API, effect JSON and save format remain unchanged.

## 1.0.0-rc.5 — Release candidate

- Fixed [hunter vision](VisualsandSound.md#creature-highlights) losing outlines when looking downhill at animals on land or in water. In `vegetation` mode, sight checks now start at the player's eyes in both camera modes. The block underfoot no longer hides an animal in clear view. Solid walls still block sight.
- Added regression checks for downhill views over land and water, moving the camera, crouching, leaves and solid walls.
- Updated the optional Aura Sample 0.1.2, AuraTestProvider 0.1.16 and [Aura Showcase 0.1.1](AuraShowcase.md) for this candidate.

## 1.0.0-rc.4 — Release candidate

- Packaged one ZIP for clients and servers running Vintage Story 1.22.8 or 1.23.0-pre.5. The minimum game version is now 1.22.8.
- Fixed missing text in `/aura` and `/auratest` help. Argument hints now use square brackets so Vintage Story displays them as text in chat.
- The optional [Aura Showcase](AuraShowcase.md) 0.1.0 targets RC.4. Use `/aurashow reel` to play three scenes for screenshots and recordings.
- The [AuraTestProvider frost test](AuraTestProvider.md#4-synchronization) repeats its particle burst every three seconds for 20 seconds so nearby players can see it. The private screen overlay plays once.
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
