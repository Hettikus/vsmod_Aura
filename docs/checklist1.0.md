# Aura 1.0 release checklist

Reviewed against Aura 0.5.77. Work through the numbered priorities in order. A checked item means the work described here is complete. In-game verification is tracked separately under item 10.

1. [x] **Detailed application results** — [Implemented in 0.5.61](DEVELOPERS.md#application-results). Providers can inspect outcomes, suppression, conflicts and rejection reasons. Invalid specifications continue to throw. See [step 1 decisions](#step-1-design-decisions).
2. [x] **Application preview API** — [Implemented in 0.5.62](DEVELOPERS.md#application-previews) for all five paths. [Admin previews](DEVELOPERS.md#administrative-previews) require `auraadmin`. Predictions use current defenses and identify incomplete estimates. Automated checks passed on 1.22.8 (1,237) and 1.23.0-pre.4 (1,245).
3. [x] **Operation availability and capability discovery** — [Implemented in 0.5.63](DEVELOPERS.md#operation-discovery). Server queries and `/aura types` expose registration, live settings, provider readiness and optional dependencies. Automated checks passed on 1.22.8 (1,253) and 1.23.0-pre.4 (1,261).
4. [x] **Harmony patch isolation** — [Implemented in 0.5.64](DEVELOPERS.md#harmony-patch-isolation). Verified 19 independent groups, rollback, partial availability, inventory fallback, expiry during suppression and recovery. Automated checks passed on 1.22.8 (1,280) and 1.23.0-pre.4 (1,288).
5. [x] **Resolve item stack merging responsibility** — Vanilla controls inventory merges. Aura normalizes JSON keys, tag order and equivalent whole numbers while preserving operation order. Different strength, stacking bonuses, durations or charges keep doses separate. [Automated merge checks](../tests/SpecTests.cs) passed on both target versions. See [inventory rules](Readme.md#merging-and-splitting-item-stacks).
6. [x] **Bulk removal API** — [Implemented in 0.5.65](DEVELOPERS.md#bulk-removal). Remove by code, domain, tag, source or all on one recipient. [Tests](../tests/RemovalTests.cs) verify counts, batch cleanup, storage and unrelated grants. Automated checks passed on 1.22.8 (1,287) and 1.23.0-pre.4 (1,295).
7. [x] **Nonlinear scaling** — [Implemented in 0.5.66](EffectTypes.md#power-scaling). Optional positive finite `exponent` defaults to 1. [Tests](../tests/NumericInputTests.cs) cover endpoints, clamping, reverse and fractional powers, preview, item multiplication and restoration. Automated checks passed on 1.22.8 (1,304) and 1.23.0-pre.4 (1,312).
8. [x] **JSON schema and validation diagnostics** — [Implemented in 0.5.67](Validation.md). The [editor schema](../schema/aura-effect.schema.json) covers all 36 built-ins and supports provider extensions. Packaging checks 67 examples and 19 invalid cases against the schema and runtime. Structured errors include nested paths and provider context. Automated checks passed on 1.22.8 (1,332) and 1.23.0-pre.4 (1,340).
9. [x] **Performance benchmarks and memory leak testing** — The [portable runner](Performance.md) now includes 283 standard cases per game version. [Functional and cleanup checks](WindowsTests.md) passed on 1.22.8 (1,396) and 1.23.0-pre.5 (1,404) with all 843 tracked objects collected on each version. [Performance results through 0.5.74](PerfOpt.md) cover stacking, resistance caching, deferred scaling and emitter removal. Custom deferral intervals remain deferred. The optional 500 and 1,000 effect single-host stress suite remains unverified. Run future benchmarks on the maintainer's hardware. Live multiplayer measurements belong to step 10.
10. [ ] **Multiplayer and compatibility testing** — The [AuraTestProvider guide](AuraTestProvider.md) covers 11 automatic checks and 27 live cases. On stock Linux x64 1.22.8 the automatic checks passed, the results survived a restart and a single-case retry and reset produced separate report histories. The maintainer reported no issues in basic multiplayer on [1.22.8 with Stratum](Compatibility.md#stratum). Individual live cases and [additional compatibility checks](Compatibility.md#additional-live-checks) remain open. [Linux x64 server checks](Compatibility.md#dedicated-server-checks) passed for startup, patch registration, save and restart on Stratum 1.22.8-stratum.1 and stock 1.22.8 with Tungsten 1.3.9. Stratum also passed 1,484 functional checks. [Windows x64 checks](WindowsTests.md) remain with the maintainer. Complete the live cases on 1.22.8 and run multiplayer tests on 1.23.0-pre.5. Verify IMM and preview command permissions with privileged and ordinary players. Edit settings in several sections, save, reconnect and restart. Confirm server changes persist and clients retain separate preferences. Cover death, inventory merges and splits, equipment transfers, climbing, stepping, armor deflection, HUD synchronization, missing provider mods and clean uninstall. Measure [live transport, tick latency and client resources](Performance.md#live-follow-up-for-step-10).
11. [x] **Organize IMM options** — [Five sections](Server.md#imm-settings) in 0.5.75 retain all 29 controls and both configuration files. [Automated checks](../tests/ImmTests.cs) model successive edits and verify routing, localization, slider bounds and preservation of other settings including custom HUD positions and filters. Passed on 1.22.8 (1,470) and 1.23.0-pre.5 (1,478). Live IMM saves and permissions remain in step 10.
12. [x] **Freeze public API, JSON contracts and save format** — [Version 1 contract policy](Contracts.md) in 0.5.76. The [0.5.77 hot item split](Contracts.md#hot-item-permissions-in-0577) revises the candidate JSON baseline. Recorded the public API and JSON baselines, compiled a [provider example](../examples/ProviderUsage.cs) and versioned world saves. [Save format tests](../tests/ContractTests.cs) read 0.5.75 trees and verify effects, offline timers, grants, coating wear, charges, uninstall state and rejection of unknown versions. Passed on 1.22.8 (1,484) and 1.23.0-pre.5 (1,492).
13. [ ] **Documentation cleanup and 1.0 release** — [Preparation and remaining release work](#step-13-release-preparation). Keep publication open until the remaining live checks and the final release packaging pass.

## Step 13 release preparation

- [x] Separate [player instructions](Readme.md), [server operations](Server.md) and [provider development](DEVELOPERS.md). Keep proposals in the [backlog](TODO.md) and [companion mod notes](CompanionMods.md).
- [x] Document performance costs, client and server responsibilities, [compatibility limits](Compatibility.md) and missing-provider behavior.
- [x] Create the [changelog](CHANGELOG.md).
- [x] Build the [minimal provider](MinimalProvider.md) separately from the [multiplayer test mod](AuraTestProvider.md). Check registration, refresh, validation and cleanup.
- [x] Add [automated source and local release checks](Release.md). The hosted workflow checks source and schema inputs. The full build uses locally installed game assemblies.
- [x] Verify the 0.5.77 development archives. The portable runner passed 1,495 checks on 1.22.8 and 1,503 on 1.23.0-pre.5. Verified all six ZIP digests. The [Linux server check](Compatibility.md#sample-provider-on-1228) confirmed the sample operation was available.
- [ ] Complete the remaining live checks in step 10, including the sample command with a connected player.
- [ ] Set the release version, finalize the changelog and verify the actual 1.0.0 ZIP on clean client and server installations.
- [ ] Publish Aura and the sample provider separately.

## Step 1 design decisions

- [x] Replace boolean application results with a structured result and provide implicit conversion to `bool` through `Success`. Providers must recompile.
- [x] Make extra reporting optional and add a server IMM switch under **Debug**.
- [x] Allow custom operations to return optional namespaced rejection reasons even when debug reporting is off.
- [x] Cover `ApplyDirect`, `UpsertGrant`, stored `Apply` and `Link`. Add result-returning `TryAdd` and `TrySet` while keeping the throwing storage methods. Distinguish passive storage from application.
- [x] Keep invalid specifications throwing during validation and application. Use explicit `Validate` at configuration load to avoid compiling twice per application.
- [x] Implement the result contract and Debug switch. Document provider usage and verify charge handling with diagnostics both on and off. Automated checks passed on 1.22.8 (1,216) and 1.23.0-pre.4 (1,224). Verify the live IMM controls in step 10.

## Step 4 design decisions

See the [operator and provider guide](DEVELOPERS.md#harmony-patch-isolation) and [failure and recovery tests](../tests/PatchIsolationTests.cs).

1. Install independent, atomic Harmony groups with distinct owner IDs. Roll back only the failed group. Cover deflection, smithing, stepping, climbing, fall gravity, landing damage, regeneration, oxygen deprivation, stability drain, lighting, hot items, tool stats, wearable stats, armor footsteps, durability, inventory updates, tooltips, item appearance and held particles.
2. Report partial availability for operations spanning multiple groups. Support a capability query for an individual operation JSON object, including its selected stat.
3. Reject an entire new gameplay application with `Unavailable` if any required operation is unavailable. Reflect this in previews and preserve charges.
4. Preserve existing affected records. Suppress contributions until recovery and retain charges and wear information. Keep tracking wear where supported.
5. Continue normal timed expiration during technical suppression, respecting existing pause rules.
6. Release stacking slots during technical suppression. Keep the existing reservation behavior for ordinary failed activation conditions.
7. Keep presentation and tooltip failures local. Preserve gameplay when rendering fails.
8. Add `/aura patches` and `/aura patches <group>` for administrators.
9. Always log installation failures once. Gate successful patch diagnostics behind `EnablePatchDiagnostics` in server IMM Debug, default off.
10. Retry failed installations only on restart.

### Inventory dependency findings

[GearTimers](../src/Storage/GearTimers.cs) listens to vanilla `SlotModified` and tracks hand selection independently of the [MarkDirty postfix](../src/Integration/GameHooks.cs). Normal equipment removal can therefore revoke grants even if the postfix fails. The postfix also runs [RefreshItem](../src/Scaling/Scaling.cs) for existing links. A stack value changing in place can leave scaling or conditions stale if only the slot membership is checked.

The fallback refreshes linked inputs on monitored vanilla slot changes when the postfix is unavailable. It avoids re-entering equipment synchronization. [Activation tests](../tests/ActivationTests.cs) simulate attribute-only edits, resumption and removal with a failed inventory patch. A custom slot that bypasses vanilla events still needs `NotifyAttributeChanged(slot)`. Deflection identifies the struck armor through its own hook. Failure tests verify that losing either the deflection or durability group leaves the other owner installed. Include transfers, hotbar changes, custom slots and actual armor hits in step 10.

Keep longer-term investigations in [TODO.md](TODO.md) and gameplay systems outside Aura’s scope in [CompanionMods.md](CompanionMods.md).
