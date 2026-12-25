# Working on Aura

Keep changes and scratch files under the Aura project directory. Use published Vintage Story source for API research. Never decompile or disassemble local game DLLs. Using game assemblies as compilation references and running tests against them is expected.

Leave performance benchmarks to the maintainer. Do not run them locally, including subsets and portable benchmark packages. Continue to run functional, cleanup and compatibility tests locally.

## Release policy

Keep the minor version at 0.5 until the maintainer requests a change. Use patch increments for new builds. Follow the [v1 contract freeze](Contracts.md). Review changes against the checked-in API, JSON and save baselines. Preserve the 0.5.75 fixture and avoid compatibility shims for superseded development formats. Keep supporting the specified Vintage Story versions. Test current-format saves, including offline timers and provider restoration.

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
| [Version 1 contracts](Contracts.md) | `contracts/`, `src/SaveFormat.cs`, `tests/ContractTests.cs`, `tests/PublicApi.cs`, `tests/verify_schema.py` |
| [Specification validation](Validation.md) | `src/AuraValidationException.cs`, `schema/generate.py`, `tests/ValidationTests.cs`, `tests/verify_schema.py`. Regenerate the schema and check shared invalid fixtures when changing JSON contracts. |
| Self-contained input, validation, translation | `src/EffectSpec.cs`, `src/Definition.cs` |
| [Harmony patch isolation](DEVELOPERS.md#harmony-patch-isolation) | Keep owner registrations in `src/ItemHooks.cs` aligned with dependencies in `src/PatchGroups.cs`. Exercise failure and recovery in `tests/PatchIsolationTests.cs`. |
| [Operation discovery](DEVELOPERS.md#operation-discovery) | `src/Capabilities.cs`, `src/Definition.cs`, `tests/CapabilityTests.cs`. Keep operation-wide gates aligned with server switches. |
| [Read-only application previews](DEVELOPERS.md#application-previews) | `src/Preview.cs`, `src/PreviewValues.cs`, `src/StoragePreview.cs`, `src/ItemConflicts.cs`, `tests/PreviewTests.cs` |
| [Application results](DEVELOPERS.md#application-results) and diagnostic fields | `src/ApplicationResults.cs`, `src/Independent.cs`, `src/Storage.cs` |
| [Bulk removal](DEVELOPERS.md#bulk-removal) | `src/AuraSystem.cs`, `src/Effects.cs`, `src/Commands.cs`, `tests/RemovalTests.cs`. Keep administrative clear commands on the public removal path. |
| Provider API, callbacks and world clock | `src/Applications.cs`, `src/AuraSystem.cs` |
| Item appearance, mesh cache and UV preservation | `src/ItemAppearance.cs`, `tests/AppearanceTests.cs`, [sample](../examples/specs/gilded-spear.json) |
| Continuous layers, watched state, emitter limits and held geometry | `src/ActiveLayers.cs`, `src/ContinuousRenderer.cs`, `src/ToolAnchors.cs`, `tests/ContinuousTests.cs`, [reference](VisualsandSound.md#continuous-presentations) |
| Cast presentation and recipient filtering | `src/CastSound.cs`, `tests/SoundTests.cs`, `src/CastVisuals.cs`, `src/CastRenderer.cs`, `tests/CastTests.cs`, [sample](../examples/specs/frost-cast.json) |
| Private HUD snapshots, client rendering, configurable bars | `src/HudSync.cs`, `src/StatusHud.cs`, `src/HudLayout.cs`, `tests/HudTests.cs` |
| Item replacement, suppression, automatic wearer links | `src/ItemConflicts.cs`, `src/ItemModifiers.cs`, `src/GearTimers.cs`, [wearer tests](../tests/WearerTests.cs), [example](../examples/specs/quiet-coating.json) |
| Stored attributes, block serialization, link bindings | `src/Storage.cs` |
| Instant watched writes without rollback | `src/WatchedAttribute.cs`, `tests/WatchedAttributeTests.cs`, [sample](../examples/specs/protein-dose.json) |
| Incoming attack deflection, armor precedence, cooldown and charge persistence | [Hit reactions](../src/HitReactions.cs), [tests](../tests/HitTests.cs), [specification](EffectTypes.md#hit-deflection) |
| Server landing damage | [Formula](../src/FallDamage.cs), [vanilla comparison](../tests/FallDamageTests.cs), [tables](EffectTypes.md#velocity-based-fall-damage) |
| Gravity during descent | [Gravity hook](../src/FallGravity.cs), [movement aggregation](../src/Stepping.cs), [physics tests](../tests/FallGravityTests.cs), [sample](../examples/specs/feather-falling.json) |
| Wall climbing, exclusions and shared movement scaling | [Climbing](../src/Climbing.cs), [movement](../src/Stepping.cs), [climbing tests](../tests/ClimbingTests.cs), [stepping tests](../tests/SteppingTests.cs) |
| Smithing speed and per-swing snapshots | `src/ActionSpeed.cs`, `src/Scaling.cs`, `tests/ActionSpeedTests.cs`, [sample](../examples/specs/master-smith.json) |
| Client item tooltips and provider localization | `src/ItemTooltips.cs`, `src/ItemHooks.cs`, `tests/TooltipTests.cs`, [guide](DEVELOPERS.md#item-tooltips) |
| Item modifiers, wear, equipped expiry and scaling | `src/ItemModifiers.cs`, `src/ItemHooks.cs`, `src/GearTimers.cs`, `src/Scaling.cs`, `tests/ItemTests.cs` |
| Effect immunity, resistance and cycle handling | `src/EffectDefense.cs`, `src/Independent.cs`, `tests/DefenseTests.cs` |
| Explicit duration edits and shared storage deadlines | `src/Durations.cs`, `tests/DurationTests.cs` |
| Server commands and optional diagnostics | `src/WatchedDiagnostics.cs`, `src/Commands.cs`, `src/CommandDiagnostics.cs`, `src/CommandTiming.cs`, [tests](../tests/CommandTests.cs), [command guide](DEVELOPERS.md#server-commands) |
| Applied instances, saves, restoration, grants, uninstall | `src/Effects.cs` |
| Typed comparisons and static collectible inputs | `src/AttributeComparison.cs`, `src/NumericInput.cs`, `tests/AttributeTests.cs` |
| Shared nested paths, ratios and parent notifications | `src/NumericInput.cs`, `src/Conditions.cs`, `src/Scaling.cs`, `tests/NumericInputTests.cs` |
| Health pulses, HP snapshots and numerical gates | `src/SurvivalOperations.cs`, `src/Conditions.cs`, `src/Altitude.cs`, `tests/ConditionTests.cs` |
| Capacity and replacement | `src/Independent.cs`, `src/Stacking.cs` |
| Custom operation contracts and built-ins | `src/Operations.cs`, `src/SurvivalOperations.cs` |
| Numeric and boolean entity properties, opt-in and client synchronization | `src/EntityProperties.cs`, `src/ServerSettings.cs`, `tests/PropertyTests.cs` |
| Entity light, temporal drain and recipient healing | `src/EntityModifiers.cs`, `src/ItemHooks.cs`, `tests/EntityModifierTests.cs` |
| Vanilla goggles uniform, optional Prosequor Cat Eyes integration | `src/NightVision.cs`, `tests/NightVisionTests.cs` |
| Scheduling, time conversion and quantity weighting | `src/Timing.cs`, `src/StackValues.cs` |

## Invariants to test

1. A spec contains data. Its qualified code identifies the logical effect. Never cache rolled settings globally by code. Keep recipes, talent identities and balance values in provider mods.
2. Stored entity applications are passive. Explicit item operations modify their own stack while enabled. Read its current attributes when applying. Expire unlinked storage lazily. Snapshot effects survive removal of the item. Provider links must release their references on removal, unload and uninstall.
3. For `"stacking":{"sameEffect":1,"brew":0}`, two copies use two identity slots and one category slot. Descriptive tags impose no limits. Test both application orders, overlaps, suppression, lost bonuses and provider reconnects.
4. Only the authoritative server mutates state. Preserve each stat contribution's unique key. Skip missed pulses. Keep the queue bounded by actual timed work. Honor the server IMM switch for Aura-managed polling and leave non-polling operations in mixed effects active. Label polling-based features explicitly in the public mod description. [Altitude](../src/Altitude.cs) shares one two-second check per affected recipient. Test cleanup with [AltitudeTests](../tests/AltitudeTests.cs). No scanning inventories or unloaded chunks every tick.
5. Persist complete specs alongside applied state. Preserve offline player time, world generation invalidation and dormant records from missing providers. Never replay instant operations during restoration.

6. Test water breathing against oxygen deprivation in both application orders. Keep the HUD passive. Send active entries only to the affected player and update countdowns locally. Use the ordered bar list for layout. Keep the client IMM timer switch, two filter strings and [sample config](../examples/hud/aura-hud.json) in sync with defaults.

7. Verify wear from actual post-modifier loss once per finished stack. Keep repairs independent of wear deadlines. Preserve neutral multipliers at zero strength. Exercise [flexibility](../examples/specs/flexibility.json), [craftsmanship](../examples/specs/craftsmanship.json), [clothing](../examples/specs/condition.json) and [rage](../examples/specs/rage.json) across all targets. Unregister watched listeners and slot deadlines when ownership ends.

8. Flag overlaps between general and specialized operations for the user. Keep resistance, immunity and healing multipliers on the same per-payout callback. Verify queued healing across expiry and leave passive regeneration and revival unchanged. Verify independent server-side hot item permissions with [HotItemTests](../tests/HotItemTests.cs). Keep drain multipliers independent of the Prosequor divisor. Check the next tick’s velocity and cleanup of synchronized light and drain values.

9. Handle player death through the server event. Test [ownership and cleanup](../tests/DeathTests.cs) in one batch. Keep externally supplied links separate from snapshots, clear unprotected dormant records and honor `persistThroughDeath` on live, stored and dormant rows. Test interval phase and HUD timing across death, disconnect, restore and respawn. See [Death.cs](../src/Death.cs).

10. Preserve max HP snapshots through refreshes, grant updates and reloads. Independent stacks sample again. Percentage pulses read current max HP on payout. Suppressed conditions keep stacking slots and expiry. Test item snapshots, live links, charge rejection and polling cleanup.

11. Exercise nested conditions with [Cave diver](../examples/specs/cave-diver.json). Polling-disabled branches fail individually. Preserve non-polling alternatives, snapshot item leaves on consumption and keep linked leaves live. Mark `extraTraits` dirty after array writes. Keep the 1.22.7 published source as the reference for 1.22.8 until an updated source is available.

12. Verify [cleansing](../tests/CleanseTests.cs) with [antidote](../examples/specs/antidote.json). Keep tag exclusions, protected permanent effects, grants and links, tied timers in encounter order and one batch per dose. A failed dose keeps its stored charge.

## External numeric inputs

[ExternalSources](../src/ExternalSources.cs) binds public numeric behavior getters. Use the behavior name and exact property directly in JSON. Keep third-party examples in [Compatibility](Compatibility.md). Verify [shared reads and optional notifications](../tests/ExternalTests.cs) alongside position and condition tests.

## Area emitters

[Emitter documentation](AreaEmitters.md) describes the static JSON behavior. Keep recipient grants transient. Exercise [area tests](../tests/AreaTests.cs) and verify player and creature opt-ins, open and incomplete rooms, stationary recipients, dimensions and source unload.

## Shared position sampling

[PositionTracker](../src/PositionTracker.cs) is internal to the server runtime. Register on demand, initialize the effect immediately and dispose the subscription when its owner stops. Rearm the runtime after schedule mutations outside dispatch. Each subscriber compares its own last sample. A faster subscriber shares the callback without accelerating altitude checks.

```cs
var listener = Positions.Subscribe(host, clock(), 2000,
    PositionChange.Vertical | PositionChange.Dimension,
    (now, position, changes) => UpdateHeight(host, position.Y));
```

Include dimension changes for spatial consumers. Chunk changes cover all three axes. Use `EverySample` only for inputs that can change while stationary. See [tracker checks](../tests/PositionTrackerTests.cs) and [altitude lifecycle checks](../tests/AltitudeTests.cs).

## Build and verification

Verify future builds against 1.22.8 and 1.23.0-pre.5 only. Skip pre.3 and pre.4.

Run [source and package checks](Release.md) from the project root using .NET 10 and Python 3.10 or later with `jsonschema`. The release command builds the portable functional runner and checks one Aura candidate against both installations. It also builds the minimal sample and the separate test provider. It does not publish or run benchmarks.

```sh
python3 -B tests/release.py --stable .refs/1.22.8/vintagestory --preview .refs/pre5/vintagestory
```

Verify both check counts and the new `dist/SHA256SUMS`. Stale archives can exist after failure. Update the version consistently in Aura.csproj, modinfo.json, provider dependencies and documentation.

When adding a feature, include a minimal sample and a regression check. Report the game versions actually tested and distinguish automated checks, game startup and in-world testing.
