# Working on Aura

Keep changes and scratch files under the Aura project directory. Use published Vintage Story source for API research. Never decompile or disassemble local game DLLs. Using game assemblies as compilation references and running tests against them is expected.

For test results reported by the maintainer, assume Stratum unless another server is specified. Record version numbers only when known for that run.

Leave performance benchmarks to the maintainer. Run Aura tests on the designated remote test host over non-interactive SSH. Redirect long runs to remote logs and check progress with separate SSH commands.

## Release policy

Use numbered release candidates for Aura until the maintainer requests the final 1.0.0 release. Keep the provider versions independent. Follow the [v1 contract freeze](Contracts.md). Review changes against the checked-in API, JSON and save baselines. Preserve the 0.5.75 fixture and avoid compatibility shims for superseded development formats. Keep supporting the specified Vintage Story versions. Test current-format saves, including offline timers and provider restoration.

## Checklist workflow

After completing each step of an agreed checklist, update the checklist Markdown file and any affected documentation. Show the full ordered checklist with current completion marks in the response. For the 1.0 release, use [checklist1.0.md](checklist1.0.md). Leave proposals and unverified work open.

## What to read first

- [Performance and cleanup testing](Performance.md) explains the release checks and the separate `./benchmark.sh` runner.
- [Developer guide](DEVELOPERS.md) describes the public API and provides examples.
- [Executable examples](../examples/specs) feed [SpecTests](../tests/SpecTests.cs). The custom flat healing example uses a test probe. Built-in percentage operations and protections are covered by [SurvivalTests](../tests/SurvivalTests.cs).
- [Player guide](Readme.md) and [server guide](Server.md) cover current behavior. Keep proposals in [TODO](TODO.md) or [CompanionMods](CompanionMods.md).
- [EffectTypes](EffectTypes.md) documents the current operation contract.

## Where changes belong

| Concern | Files |
|---|---|
| [Aura Designer](../designer/README.md) | Regenerate `designer/index.html` with `python3 -B designer/build.py` after changing version, editor, schema, examples or the reference tables. Run the offline browser test. The [Pages workflow](../.github/workflows/designer.yml) publishes only the standalone file. |
| [Version 1 contracts](Contracts.md) | `contracts/`, `src/Runtime/SaveFormat.cs`, `tests/ContractTests.cs`, `tests/PublicApi.cs`, `tests/verify_schema.py` |
| [Specification validation](Validation.md) | `src/Core/AuraValidationException.cs`, `schema/generate.py`, `tests/ValidationTests.cs`, `tests/verify_schema.py`. Regenerate the schema and check shared invalid fixtures when changing JSON contracts. |
| [Placed block effects](VisualsandSound.md#placed-blocks) | `src/Blocks/`, `src/Storage/Storage.cs`, `tests/BlockEffectTests.cs` |
| [Custom item and block operations](HostOperations.md) | `src/Storage/HostOperations.cs`, `examples/HostOperations.cs`, `tests/HostOperationTests.cs` and Atlas `C_HostOperations`. Keep server selection provider-aware and client projections free of provider callbacks. |
| Self-contained input, validation, translation | `src/Core/EffectSpec.cs`, `src/Core/Definition.cs` |
| [Harmony patch isolation](DEVELOPERS.md#harmony-patch-isolation) | Keep owner registrations in `src/Integration/GameHooks.cs` aligned with dependencies in `src/Integration/PatchGroups.cs`. Exercise failure and recovery in `tests/PatchIsolationTests.cs`. |
| [Operation discovery](DEVELOPERS.md#operation-discovery) | `src/Core/Capabilities.cs`, `src/Core/Definition.cs`, `tests/CapabilityTests.cs`. Keep operation-wide gates aligned with server switches. |
| [Read-only application previews](DEVELOPERS.md#application-previews) | `src/Preview/Preview.cs`, `src/Preview/PreviewValues.cs`, `src/Preview/StoragePreview.cs`, `src/Storage/ItemConflicts.cs`, `tests/PreviewTests.cs` |
| [Application results](DEVELOPERS.md#application-results) and diagnostic fields | `src/Core/ApplicationResults.cs`, `src/Stacking/StackResolution.cs`, `src/Storage/Storage.cs` |
| [Bulk removal](DEVELOPERS.md#bulk-removal) | `src/Core/EffectManagement.cs`, `src/Runtime/EffectRemoval.cs`, `src/Administration/Commands.cs`, `tests/RemovalTests.cs`. Keep administrative clear commands on the public removal path. |
| Provider API, callbacks and effect queries | `src/Core/Applications.cs`, `src/Core/EffectManagement.cs`, `src/Runtime/EffectStatus.cs` |
| [Combat observers and custom presentations](ProviderEvents.md) | `src/Reactions/CombatApi.cs`, `src/Presentation/ProviderPresentation.cs`, `src/Presentation/PresentationSessions.cs`, `tests/CombatApiTests.cs`, `tests/PresentationProviderTests.cs` and Atlas `C_ProviderEvents`. Verify handler cleanup on a graphical client. |
| Startup, entity lifecycle and world clock | `src/Core/AuraSystem.cs`, `src/Runtime/WorldClock.cs` |
| Player visibility and named parts | `src/Presentation/HiddenParts.cs`, `src/Integration/MapVisibility.cs`, `src/Presentation/PlayerVisibility.cs`, `tests/PlayerVisibilityTests.cs`, [registration](DEVELOPERS.md#registering-player-shape-parts) |
| Item appearance, mesh cache and UV preservation | `src/Presentation/ItemAppearance.cs`, `tests/AppearanceTests.cs`, [sample](../examples/specs/gilded-spear.json) |
| World rendering, particle limits and looping audio | `src/Presentation/WorldPresentationRenderer.cs`, `src/Presentation/ContinuousBudget.cs`, `src/Presentation/ContinuousAudio.cs`, `tests/SoundTests.cs` |
| Continuous layers, watched state and held geometry | `src/Presentation/ActiveLayers.cs`, `src/Presentation/ContinuousRenderer.cs`, `src/Presentation/ToolAnchors.cs`, `tests/ContinuousTests.cs`, [reference](VisualsandSound.md#continuous-presentations) |
| [Creature highlighting](VisualsandSound.md#creature-highlights) and [shared entity filters](Reactions.md#entity-filters) | `src/Presentation/Highlight*.cs`, `src/Core/EntityFilter.cs`, `src/Core/GenerationRange.cs`, `tests/HighlightTests.cs`, `tests/ReactionTests.cs` |
| Vanilla controls and custom scene shaders | `src/Presentation/ShaderLayers.cs`, `src/Presentation/FullscreenShaders.cs`, `src/Presentation/SceneCopy.cs`, `tests/ShaderTests.cs`, [reference](VisualsandSound.md#fullscreen-shaders) |
| Character animations and frame-timed sound | `src/Presentation/AnimationLayer.cs`, `src/Presentation/CharacterAnimations.cs`, `tests/AnimationTests.cs`, [rage example](../examples/specs/animation-rage.json), [reference](VisualsandSound.md#character-animations) |
| Cast presentation and recipient filtering | `src/Presentation/CastSound.cs`, `tests/SoundTests.cs`, `src/Presentation/CastVisuals.cs`, `src/Presentation/CastRenderer.cs`, `tests/CastTests.cs`, [sample](../examples/specs/frost-cast.json) |
| Private HUD snapshots, client rendering, configurable bars | `src/Hud/HudSync.cs`, `src/Hud/StatusHud.cs`, `src/Hud/HudLayout.cs`, `tests/HudTests.cs` |
| Item replacement, suppression, automatic wearer links | `src/Storage/ItemConflicts.cs`, `src/Storage/ItemModifiers.cs`, `src/Storage/GearTimers.cs`, [wearer tests](../tests/WearerTests.cs), [example](../examples/specs/quiet-coating.json) |
| Stored attributes, block serialization, link bindings | `src/Storage/Storage.cs` |
| Instant watched writes without rollback | `src/Gameplay/WatchedAttribute.cs`, `tests/WatchedAttributeTests.cs`, [sample](../examples/specs/protein-dose.json) |
| [Event reactions](Reactions.md), nested actions, provider triggers, shared charges and cooldowns | `src/Reactions/`, `src/Gameplay/HitReactions.cs`, [tests](../tests/ReactionTests.cs) |
| [Physical stack consumption](Reactions.md#using-items-as-charges) | `src/Storage/GearTimers.cs`, `src/Gameplay/HitReactions.cs`, [tests](../tests/HostConsumptionTests.cs). Check the original live slot before a roll. The final successful action must run even when the inventory event unlinks its owner. |
| Incoming attack deflection, armor precedence, cooldown and charge persistence | [Hit reactions](../src/Gameplay/HitReactions.cs), [tests](../tests/HitTests.cs), [specification](EffectTypes.md#hit-deflection) |
| Server landing damage | [Formula](../src/Movement/FallDamage.cs), [vanilla comparison](../tests/FallDamageTests.cs), [tables](EffectTypes.md#velocity-based-fall-damage) |
| Terrain and mounted movement | [Physics hook](../src/Movement/GroundMovement.cs), [tests](../tests/GroundMovementTests.cs), [example](../examples/specs/trail-rider.json) |
| Gravity during descent | [Gravity hook](../src/Movement/FallGravity.cs), [movement aggregation](../src/Movement/Stepping.cs), [physics tests](../tests/FallGravityTests.cs), [sample](../examples/specs/feather-falling.json) |
| Wall climbing, exclusions and shared movement scaling | [Climbing](../src/Movement/Climbing.cs), [movement](../src/Movement/Stepping.cs), [climbing tests](../tests/ClimbingTests.cs), [stepping tests](../tests/SteppingTests.cs) |
| Smithing speed and per-swing snapshots | `src/Movement/ActionSpeed.cs`, `src/Scaling/Scaling.cs`, `tests/ActionSpeedTests.cs`, [sample](../examples/specs/master-smith.json) |
| Client item tooltips and provider localization | `src/Hud/ItemTooltips.cs`, `src/Integration/GameHooks.cs`, `tests/TooltipTests.cs`, [guide](DEVELOPERS.md#item-tooltips) |
| Item modifiers, wear, equipped expiry and scaling | `src/Storage/ItemModifiers.cs`, `src/Integration/ItemStatHooks.cs`, `src/Integration/DurabilityHooks.cs`, `src/Storage/GearTimers.cs`, `src/Scaling/Scaling.cs`, `tests/ItemTests.cs` |
| [Arrow breakage](EffectTypes.md#arrow-breakage-reduction) | `src/Gameplay/ArrowBreakage.cs`, `src/Core/AuraSystem.cs`, `tests/ItemTests.cs`, Atlas `C_ArrowBreakage`. Apply shooter and ammunition bonuses only on server spawn. |
| Effect immunity, resistance and cycle handling | `src/Stacking/EffectDefense.cs`, `src/Stacking/StackResolution.cs`, `tests/DefenseTests.cs` |
| Partial cleansing and per-instance magnitude | `src/Stacking/Cleansing.cs`, `src/Runtime/Magnitudes.cs`, `tests/PartialCleanseTests.cs`, [sample](../examples/specs/partial-antidote.json) |
| Explicit duration edits and shared storage deadlines | `src/Runtime/Durations.cs`, `tests/DurationTests.cs` |
| Server commands and optional diagnostics | `src/Administration/CommandRegistration.cs`, `src/Administration/WatchedDiagnostics.cs`, `src/Administration/Commands.cs`, `src/Administration/CommandDiagnostics.cs`, `src/Administration/CommandTiming.cs`, [tests](../tests/CommandTests.cs), [command guide](DEVELOPERS.md#server-commands) |
| Applied instances and grants | `src/Runtime/Effect.cs`, `src/Runtime/Effects.cs` |
| Saving, restoration and uninstall | `src/Runtime/EffectPersistence.cs`, `src/Runtime/EffectRemoval.cs`, `src/Runtime/SaveFormat.cs` |
| Typed comparisons and static collectible inputs | `src/Scaling/AttributeComparison.cs`, `src/Scaling/NumericInput.cs`, `tests/AttributeTests.cs` |
| Shared nested paths, ratios and parent notifications | `src/Scaling/NumericInput.cs`, `src/Scaling/Conditions.cs`, `src/Scaling/Scaling.cs`, `tests/NumericInputTests.cs` |
| Health pulses, HP snapshots and numerical gates | `src/Gameplay/HealthOperations.cs`, `src/Scaling/Conditions.cs`, `src/Scaling/EnvironmentalPolling.cs`, `tests/ConditionTests.cs` |
| [Movement conditions](EffectTypes.md#movement-conditions) | `src/Scaling/MovementConditions.cs`, `tests/MovementConditionTests.cs`, `integration/Network.cs`. Keep 100 ms movement samples independent of environmental checks. |
| [Effect counts](EffectTypes.md#effect-counts) | `src/Scaling/EffectCounts.cs`, `tests/EffectCountTests.cs`, `integration/Scenarios.cs`. Count active peers by code or descriptive tag during stack resolution. Keep preview read-only. |
| Capacity and replacement | `src/Stacking/StackResolution.cs`, `src/Stacking/Stacking.cs` |
| Custom operation contracts and built-in registration | `src/Core/Operations.cs`, `src/Core/Definition.cs` |
| Temporal stability, character selection, body temperature pulses, oxygen and freezing | `src/Gameplay/SurvivalOperations.cs`, `src/Gameplay/EnvironmentalProtection.cs`, `tests/SurvivalTests.cs` |
| Hot item permissions | `src/Gameplay/HotItemPermissions.cs`, `src/Integration/GameHooks.cs`, `tests/HotItemTests.cs` |
| Numeric and boolean entity properties, opt-in and client synchronization | `src/Gameplay/EntityProperties.cs`, `src/Administration/ServerSettings.cs`, `tests/PropertyTests.cs` |
| Shared modifier pass, temporal drain and recovery, light, damage and healing | `src/Gameplay/EntityModifiers.cs`, `src/Scaling/ScaledMultiplier.cs`, `src/Gameplay/Lighting.cs`, `src/Gameplay/DamageModifiers.cs`, `src/Gameplay/DamageReduction.cs`, `tests/EntityModifierTests.cs` |
| Vanilla goggles uniform, optional Prosequor Cat Eyes integration | `src/Gameplay/NightVision.cs`, `tests/NightVisionTests.cs` |
| Scheduling, time conversion and quantity weighting | `src/Runtime/Timing.cs`, `src/Storage/StackValues.cs` |

## Invariants to test

1. A spec contains data. Its qualified code identifies the logical effect. Never cache rolled settings globally by code. Keep recipes, talent identities and balance values in provider mods.
2. Stored entity applications are passive. Explicit item operations modify their own stack while enabled. Read its current attributes when applying. Expire unlinked storage lazily. Snapshot effects survive removal of the item. Provider links must release their references on removal, unload and uninstall.
3. For `"stacking":{"sameEffect":1,"brew":0}`, two copies use two identity slots and one category slot. Descriptive tags impose no limits. Test both application orders, overlaps, suppression, lost bonuses and provider reconnects.
4. Only the authoritative server mutates state. Preserve each stat contribution's unique key. Skip missed pulses. Keep the queue bounded by actual timed work. Honor the server IMM switch for Aura-managed polling and leave non-polling operations in mixed effects active. Label polling-based features explicitly in the public mod description. [Altitude](../src/Scaling/EnvironmentalPolling.cs) shares one two-second check per affected recipient. Test cleanup with [AltitudeTests](../tests/AltitudeTests.cs). No scanning inventories or unloaded chunks every tick.
5. Persist complete specs alongside applied state. Preserve offline player time, world generation invalidation and dormant records from missing providers. Never replay instant operations during restoration.

6. Test water breathing against oxygen deprivation in both application orders. Keep the HUD passive. Send active entries only to the affected player and update countdowns locally. Use the ordered bar list for layout. Keep the client IMM timer switch, two filter strings and [sample config](../examples/hud/aura-hud.json) in sync with defaults.

7. Verify wear from actual post-modifier loss once per finished stack. Keep repairs independent of wear deadlines. Preserve neutral multipliers at zero strength. Exercise [flexibility](../examples/specs/flexibility.json), [craftsmanship](../examples/specs/craftsmanship.json), [clothing](../examples/specs/condition.json) and [rage](../examples/specs/rage.json) across all targets. Unregister watched listeners and slot deadlines when ownership ends.

8. Flag overlaps between general and specialized operations for the user. Keep resistance, immunity and healing multipliers on the same per-payout callback. Verify queued healing across expiry and leave passive regeneration and revival unchanged. Verify independent server-side hot item permissions with [HotItemTests](../tests/HotItemTests.cs). Keep drain multipliers independent of the Prosequor divisor. Check the next tick’s velocity and cleanup of synchronized light and drain values.

9. Handle player death through the server event. Test [ownership and cleanup](../tests/DeathTests.cs) in one batch. Keep externally supplied links separate from snapshots, clear unprotected dormant records and honor `persistThroughDeath` on live, stored and dormant rows. Test interval phase and HUD timing across death, disconnect, restore and respawn. See [Death.cs](../src/Runtime/Death.cs).

10. Preserve max HP snapshots through refreshes, grant updates and reloads. Independent stacks sample again. Percentage pulses read current max HP on payout. Suppressed conditions keep stacking slots and expiry. Test item snapshots, live links, charge rejection and polling cleanup.

11. Exercise nested conditions with [Cave diver](../examples/specs/cave-diver.json). Polling-disabled branches fail individually. Preserve non-polling alternatives, snapshot item leaves on consumption and keep linked leaves live. Mark `extraTraits` dirty after array writes. Keep the 1.22.7 published source as the reference for 1.22.8 until an updated source is available.

12. Verify [cleansing](../tests/CleanseTests.cs) with [antidote](../examples/specs/antidote.json). Keep tag exclusions, protected permanent effects, grants and links, tied timers in encounter order and one batch per dose. A failed dose keeps its stored charge.

## External numeric inputs

[ExternalSources](../src/Scaling/ExternalSources.cs) binds public numeric behavior getters. Use the behavior name and exact property directly in JSON. Keep third-party examples in [Compatibility](Compatibility.md). Verify [shared reads and optional notifications](../tests/ExternalTests.cs) alongside position and condition tests.

## Area emitters

[Emitter documentation](AreaEmitters.md) describes the static JSON behavior. Keep recipient grants transient. Exercise [area tests](../tests/AreaTests.cs) and verify player and creature opt-ins, open and incomplete rooms, stationary recipients, dimensions and source unload.

## Shared position sampling

[PositionTracker](../src/Areas/PositionTracker.cs) is internal to the server runtime. Register on demand, initialize the effect immediately and dispose the subscription when its owner stops. Rearm the runtime after schedule mutations outside dispatch. Each subscriber compares its own last sample. A faster subscriber shares the callback without accelerating altitude checks.

```cs
var listener = Positions.Subscribe(host, clock(), 2000,
    PositionChange.Vertical | PositionChange.Dimension,
    (now, position, changes) => UpdateHeight(host, position.Y));
```

Include dimension changes for spatial consumers. Chunk changes cover all three axes. Use `EverySample` only for inputs that can change while stationary. See [tracker checks](../tests/PositionTrackerTests.cs) and [altitude lifecycle checks](../tests/AltitudeTests.cs).

## Build and verification

For Linux Stratum Atlas runs, check [local Unix socket access](Atlas.md#stratum-metrics-pipe-on-linux) first. If the sandbox denies socket creation, request permission to run the affected tests with socket access. Check the log for pipe failures and verify server shutdown separately.

For every new or changed function, assess whether [Atlas](Atlas.md) can test it usefully. Add or extend a scenario when the behavior depends on a real server, mod loading, persistence, inventory events, combat or multiplayer packet delivery. Keep isolated math in functional tests and actual rendering or input in the live checklist.

Keep 1.22.8 as the stable build and test target. Until 1.23 becomes stable, pair it with the latest 1.23 release candidate, starting with 1.23.0-rc.1. Skip all pre builds and superseded RCs. Update the preview path and benchmark version label when the next RC arrives.

Run [source and package checks](Release.md) from the project root using .NET 10 and Python 3.10 or later with `jsonschema`. The release command builds the portable functional runner and checks one Aura candidate against both installations. It also builds the minimal sample and the separate test provider. It does not publish or run benchmarks.

```sh
python3 -B tests/release.py --stable .refs/1.22.8/vintagestory --preview .refs/vs-1.23.0-rc.1/game/vintagestory
```

Verify both check counts and the new `dist/SHA256SUMS`. Stale archives can exist after failure. Update the version consistently in Aura.csproj, modinfo.json, provider dependencies and documentation.

When adding a feature, include a minimal sample and a regression check. Report the game versions actually tested and distinguish automated checks, game startup and in-world testing.
