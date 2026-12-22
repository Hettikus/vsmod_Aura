# Working on Aura

Keep changes and scratch files under the Aura project directory. Use published Vintage Story source for API research. Never decompile or disassemble local game DLLs. Using game assemblies as compilation references and running tests against them is expected.

## Release policy

Keep the minor version at 0.5 until the maintainer requests a change. Use patch increments for new builds. Before 1.0.0, prioritize the current design and remove superseded APIs, formats, samples and tests. Do not build compatibility shims or migrations for earlier Aura releases. Keep supporting the specified Vintage Story versions. Test current-format saves, including offline timers and provider restoration.

## What to read first

- [Developer guide](DEVELOPERS.md) describes the public API and provides examples.
- [Executable examples](../examples/specs) feed [SpecTests](../tests/SpecTests.cs). The custom flat healing example uses a test probe. Built-in percentage operations and protections are covered by [SurvivalTests](../tests/SurvivalTests.cs).
- [Readme](Readme.md) separates current features from research and future work. The roadmap contains older JSON ideas. Use the developer guide for new content.
- [EffectTypes](EffectTypes.md) documents the current operation contract.

## Where changes belong

| Concern | Files |
|---|---|
| Self-contained input, validation, translation | `src/EffectSpec.cs`, `src/Definition.cs` |
| Provider API, callbacks and world clock | `src/Applications.cs`, `src/AuraSystem.cs` |
| Private HUD snapshots, client rendering, configurable bars | `src/HudSync.cs`, `src/StatusHud.cs`, `src/HudLayout.cs`, `tests/HudTests.cs` |
| Stored attributes, block serialization, link bindings | `src/Storage.cs` |
| Client item tooltips and provider localization | `src/ItemTooltips.cs`, `src/ItemHooks.cs`, `tests/TooltipTests.cs`, [guide](DEVELOPERS.md#item-tooltips) |
| Item modifiers, wear, equipped expiry and scaling | `src/ItemModifiers.cs`, `src/ItemHooks.cs`, `src/GearTimers.cs`, `src/Scaling.cs`, `tests/ItemTests.cs` |
| Effect immunity, resistance and cycle handling | `src/EffectDefense.cs`, `src/Independent.cs`, `tests/DefenseTests.cs` |
| Explicit duration edits and shared storage deadlines | `src/Durations.cs`, `tests/DurationTests.cs` |
| Server commands and optional timing | `src/Commands.cs`, `src/CommandDiagnostics.cs`, `src/CommandTiming.cs`, [tests](../tests/CommandTests.cs), [command guide](DEVELOPERS.md#server-commands) |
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

## Build and verification

Verify future builds against 1.22.8 and 1.23.0-pre.4 only. Skip pre.3.

Run from the project root using .NET 10, Python 3 and Bash. The game paths must include matching API, Newtonsoft.Json protobuf-net, Harmony, MonoMod and Mono.Cecil assemblies, plus `Mods/VSEssentials.dll` and `Mods/VSSurvivalMod.dll` from that game version.

```sh
./pack.sh .refs/1.22.8/vintagestory .refs/pre4/vintagestory
```

Substitute actual game directories if those local references are absent. One baseline build is tested in isolated processes against each supplied game. Verify each check count and the final ZIP path. A stale archive can exist after failure. The runtime ZIP contains Aura.dll, LICENSE, modinfo.json, modicon.png and the shared IMM descriptor and language assets under assets/aura/. Keep sample content separate. Update the version consistently in Aura.csproj, modinfo.json and the developer guide.

When adding a feature, include a minimal sample and a regression check. Report the game versions actually tested and distinguish automated checks, game startup and in-world testing.
