# Aura performance optimization

Track optimization priorities, workload definitions and findings here. See [Performance.md](Performance.md) for runner instructions, metric definitions and cleanup checks. The maintainer runs performance benchmarks. Use the same hardware and game version when comparing changes.

## Priorities

| # | Work | Status |
|---|---|---|
| 1 | [Deferred watched attribute scaling](Server.md#deferred-watched-attributes) | ✅ Implemented in 0.5.69 |
| 2 | [Watched attribute diagnostics](DEVELOPERS.md#watched-attribute-diagnostics) | ✅ Implemented in 0.5.70 |
| 3 | Custom deferral intervals per attribute | ⏸ Deferred |
| 4 | [Resistance benchmark across 200 players](#resistance-workload) | ✅ Measured in 0.5.70 |
| 5 | [Isolate vanilla stat modification costs](#vanilla-stat-controls) | ✅ Measured in 0.5.70 |
| 6 | Effect recalculation and stacking capacity evaluation | ✅ [Tag matching](#tag-matching-results-for-0570), [equal populations](#equal-population-results) and [phase costs](#phase-results) measured. [Provider indexing measured in 0.5.71](#provider-index-results). |
| 7 | [Single-effect application and removal](#single-effect-application-and-removal) | ✅ [Measured on both versions](#single-effect-results) |
| 8 | [Reduce allocations during deferred processing](#single-root-deferred-updates) | ✅ [Measured in 0.5.73](#single-root-results) |
| 9 | [Mass area-effect removal](#mass-area-effect-removal) | ✅ [Batch removal measured in 0.5.74](#batch-removal-results) |
| 10 | [Stack selection and resistance caching](#stack-selection-and-resistance-caching) | ✅ [Measured in 0.5.72](#single-effect-results) |
| 11 | [Event reactions](#event-reactions) | ✅ [Measured in 0.5.79 on both versions](#reaction-results) |
| 12 | [Watched entity filters](#watched-entity-filters) | Prepared for measurement after RC.8 |

## Watched entity filters

Use the [Windows setup](WindowsTests.md#performance-benchmarks) and run `py -3 .\benchmarks\run.py highlights filters`. Both versions use the same release DLL. These cases measure the implementation after RC.8. The development kit retains the RC.8 version string. Identify builds by the two hashes in the report.

### Animal highlights

The [63 highlight cases](../benchmarks/HighlightBenchmarks.cs) use one viewer and 20, 200 or 1,000 candidate animals, plus a separate ray test. Candidates share a type code, a passive spawn group and wild generation. Half have 40 HP and half have 80 HP out of 100. They are already inside the view and range. The 1,000-animal scene deliberately stresses filters that reject every candidate before the target limit fills.

| Rows under `highlights/` | What one timed batch includes |
| --- | --- |
| `distance-sort` | Measure squared distances and sort a deterministically shuffled list nearest first. Once per nearby scan for all layers. |
| `scan-plain`, `scan-all` | Select up to 24 animals with identical group, code and generation checks. Only the second also tests health. |
| `scan-wounded-24`, `scan-wounded-64` | Only animals at or below 50% health match. Filling the two caps takes up to 48 or 128 candidates. |
| `scan-flipped-24` | Swap healthy and wounded animals before every scan. Check that the selected half changes. Health writes and dirty notifications occur outside the timer. |
| `scan-triage` | Apply three layers in order at ≤10%, ≤50% and ≥51%. Each creature takes the first matching layer. Stop after 24 selections. |
| `scan-group-miss`, `scan-none`, `scan-three-misses` | Reject every animal by spawn group, by one health rule or by three health rules. Even a low target cap permits scanning the entire list when nothing matches. |
| `scan-nested-array-miss` | Try a missing boolean mark, then a two-value `containsAll` on a nested string array, followed by a failing health check. Look for allocations from array comparisons. |
| `frame-*` | Repeat selection with cached positive and negative results between nearby scans. Compare with the corresponding `scan-*` row, which clears the cache first. |
| `sight-clear`, `sight-foliage`, `sight-wall` | Four uncached creature checks at 10, 50 or 128 blocks, the current budget for one frame. Clear air and ignored grass and leaves need one ray each. A wall two blocks before the animal forces all three samples, up to 12 rays per frame. |

The report models 60 frames with four sorts and fresh selections plus 56 cached selections. It sums mean times and allocations. P95 columns remain individual measurements. Ray tests have a separate budget and use Vintage Story's intersection code with synthetic block lookups. The selection driver uses Aura's actual layer gain, compiled filters and match cache. It omits the live world partition query, frustum culling, model drawing, post-processing and GPU costs. These figures cannot predict FPS.

### Server filters

The [24 server cases](../benchmarks/FilterBenchmarks.cs) separate the cost of checking eligibility from the cost of changing actual grants.

| Rows under `filters/` | What to compare |
| --- | --- |
| `players-*`, `creatures-*` | One position sample for 200 stationary players every 250 ms, or one local scan for 200 creatures every second. Creature candidates are already partitioned. |
| `static`, `steady` | A code filter and a watched health filter each keep the same 100 recipients eligible. Compare the cost of checking unchanged values. |
| `change-10pct`, `change-all` | Flip 20 or 200 recipients across half health, half in each direction. Time the check, grant creation, removal and walking speed updates. Health writes happen before timing. Each batch verifies membership and final speed. |
| `miss-1`, `miss-10` | Every candidate is inside one or ten overlapping emitters and fails every health check. This isolates repeated checking with zero grants. |
| `hit-plain`, `hit-match`, `hit-miss`, `hit-array` | One incoming hit with 1, 10 or 50 listeners. The attacker has exactly half health. Compare no filter, a passing health test, a failing health test and a passing array check. Each accepted listener increments a counter. The runner averages 64 hits per sample. |

Use the per-batch P95 to look for spikes. For steady cost per second, multiply player sample means by four and creature means by one. The mass-change case models a single burst. It is unlikely to repeat every sample. `Units/s` counts candidates visited for selection, full scans for `scan-flipped-24`, individual sight checks for rays, candidate and emitter pairs for areas, and individual hits for combat.

## Event reactions

Set the [Windows game paths](WindowsTests.md#performance-benchmarks) and run `py -3 .\benchmarks\run.py reactions`. The combined report is `dist/benchmarks/aura-0.5.79-reactions.json`. Keep the same power mode and close other intensive applications. Preserve the report before repeating the run.

The [26 cases](../benchmarks/ReactionBenchmarks.cs) use the actual health method and Aura server hooks on simulated entities. Each row collects at least 21 timed samples. Compare median and P95 wall time and allocated bytes on the same game version. The first 15 rows average 64 consecutive hits per sample. Their reported time and allocations are **per hit** and size counts listeners on the combatants. HP reset and outcome checks happen outside the timed batch.

| Rows under `reactions/` | What to compare |
| --- | --- |
| `vanilla`, `hooks-empty`, `other-host`, `other-event` | Each hit deals one HP. Compare vanilla, hooks with no listeners anywhere, a listener on an unrelated entity and an unrelated listener on the victim. |
| `filter-miss`, `cooldown-skip`, `roll-failed`, `counter` | Melee hits against 1, 10 or 50 projectile-only listeners. Compare with one cooling listener, a zero-chance roll, then 1 or 10 successful actions that only increment a counter. |
| `deflect`, `lifesteal`, `thorns`, `both` | Guaranteed deflection, 15% healing, 25% retaliation and both reactions on the same strike. The latter executes two nested health calls. |
| `charged-roll-0`, `charged-roll-1` | One failed or successful attempt. Both write a ten-second cooldown and spend one of five charges. |
| `poison-fresh`, `poison-refresh`, `poison-last-charge` | One hit with the example blade. Compare first application, refreshing an existing poison and a refresh that also removes the exhausted coating. The simulated item stores charges. The victim owns the timer. |
| `condition-stay`, `condition-cross` | One HP update that stays above 20% or crosses below it. The crossing runs one counter action. |
| `expire-only`, `expire-child` | Expire Berserker with and without its exhaustion follow-up. Both keep the kill listener. |
| `population-miss`, `population-hit` | One batch of 100 melee hits across 100 independent pairs. All 200 entities have nine passive statuses and one listener. The controls select projectiles. Matching listeners apply lifesteal and thorns. Time and allocation cover **all 100 hits**, throughput counts hits per second. |

The fixture skips world simulation, animations, sound, inventory synchronization and network delivery. Its world interface uses a .NET proxy, so additional side checks can incur fixture overhead. A positive allocation difference alone cannot establish that the same allocation occurs on a live server. The charge cases use deterministic 0% and 100% outcomes to isolate persistence and action cost. The runner stops if HP, attempts, timers, coating removal or action counts differ from the expected results.

## Reaction results

Both 0.5.79 per-version files contain all 26 expected cases with 101 samples each. The files omit the combined report’s build hashes and machine metadata. The results describe simulated combat on the maintainer’s machine. No live server tick rate or network cost was measured.

**100 attacks across 200 entities.** Each combatant had ten statuses. Activating lifesteal on each attacker and thorns on each victim added 0.273 ms and 0.271 ms to the respective batch medians compared with two nonmatching listeners per pair. The additional allocation was 118,400 bytes per batch on both versions.

| 100-hit batch | 1.22.8 median / P95 ms | 1.23.0-pre.5 median / P95 ms | Bytes per batch |
| --- | ---: | ---: | ---: |
| Both filters miss | 0.1154 / 0.1176 | 0.1102 / 0.1183 | 34,400 |
| Lifesteal and thorns | 0.3884 / 0.4076 | 0.3807 / 0.4011 | 152,800 |

**Single hits and transitions.** Times below are microseconds. The first 15 rows show the distribution of 64-hit sample averages. From `charged-roll-0` onward each sample times one event. Allocation is the mean in bytes per event, including the underlying game method and fixture. Deflection prevents the usual HP change, so its time cannot be treated as the overhead of adding a listener to a damaging hit.

| Case | 1.22.8 median / P95 µs | 1.23.0-pre.5 median / P95 µs | Bytes 1.22.8 / pre.5 |
| --- | ---: | ---: | ---: |
| `vanilla` | 0.656 / 0.708 | 0.630 / 0.703 | 160 / 160 |
| `hooks-empty` | 0.678 / 0.691 | 0.686 / 0.711 | 208 / 208 |
| `other-host` | 0.748 / 0.761 | 0.748 / 0.766 | 256 / 256 |
| `other-event` | 0.906 / 0.944 | 0.897 / 0.934 | 344 / 344 |
| `filter-miss` × 1 | 1.011 / 1.116 | 0.980 / 1.033 | 344 / 344 |
| `filter-miss` × 10 | 1.617 / 1.639 | 1.667 / 1.709 | 344 / 344 |
| `filter-miss` × 50 | 4.198 / 4.361 | 4.258 / 4.592 | 344 / 344 |
| `cooldown-skip` | 1.247 / 1.300 | 1.264 / 1.323 | 344 / 344 |
| `roll-failed` | 1.256 / 1.331 | 1.333 / 1.564 | 544 / 544 |
| `counter` × 1 | 1.312 / 1.597 | 1.341 / 1.595 | 544 / 544 |
| `counter` × 10 | 4.183 / 4.594 | 4.220 / 5.078 | 2,344 / 2,344 |
| `deflect` | 0.553 / 0.578 | 0.558 / 0.584 | 560 / 560 |
| `lifesteal` | 2.358 / 2.417 | 2.298 / 2.347 | 936 / 936 |
| `thorns` | 2.294 / 2.798 | 2.302 / 2.439 | 936 / 936 |
| `both` | 3.889 / 4.411 | 3.747 / 4.111 | 1,528 / 1,528 |
| `charged-roll-0` | 3.300 / 4.100 | 3.200 / 5.400 | 1,512 / 1,512 |
| `charged-roll-1` | 3.400 / 4.200 | 3.300 / 4.200 | 1,512 / 1,512 |
| `poison-fresh` | 40.100 / 42.200 | 40.500 / 44.000 | 20,693 / 20,694 |
| `poison-refresh` | 41.200 / 44.700 | 41.500 / 45.600 | 21,493 / 21,493 |
| `poison-last-charge` | 68.900 / 74.400 | 67.700 / 74.100 | 41,413 / 41,414 |
| `condition-stay` | 0.300 / 0.400 | 0.300 / 0.400 | 0 / 0 |
| `condition-cross` | 3.800 / 4.600 | 3.800 / 4.600 | 2,808 / 2,808 |
| `expire-only` | 3.600 / 7.000 | 3.600 / 6.900 | 2,376 / 2,376 |
| `expire-child` | 41.000 / 47.800 | 42.600 / 56.500 | 19,306 / 19,306 |

**Optimization priorities.** Empty hooks added 0.022 and 0.056 µs to the vanilla medians. Increasing rejected listeners from one to 50 kept allocation at 344 bytes per hit. These results give little reason to change listener indexing. Failed and successful charged attempts both allocated 1,512 bytes, consistent with both consuming a charge and saving a cooldown.

Applying exhaustion on expiry added about 37–39 µs and 16.9 kB to ordinary expiry. Using the last coating charge added 26–28 µs and about 19.9 kB over a normal poison refresh. The [reaction parser](../src/Reactions/ReactionSpec.cs) compiles the child to validate it, then [action execution](../src/Reactions/ReactionEngine.cs) compiles the stored specification again for each entity application. A useful next measurement would isolate that compilation from applying the child and from coating cleanup. These timings combine those costs and cannot establish how much caching would save. Any reuse must preserve independent operation state for different recipients.

## Mass area-effect removal

Run `py -3 .\benchmarks\run.py emitter` in the 0.5.74 benchmark folder after setting the [Windows game paths](WindowsTests.md#performance-benchmarks). Upload `dist/benchmarks/aura-0.5.74-emitter.json`. This suite replaces mass expiration as the optimization priority. The separate scheduler expiration test remains available.

The [benchmark](../benchmarks/AreaBenchmarks.cs) times one call to [AreaTracker.Remove](../src/Areas/AreaTracker.cs), shared by block removal and source chunk unload. Each sample starts with a registered cuboid containing simulated living creatures. The one-effect case grants +0.1 walkspeed. The five-effect case adds four separate grants for hunger rate, ranged accuracy, ranged speed and ranged damage. Each creature starts without other effects.

| Creatures | Grants revoked in `emitter/remove-1` | Grants revoked in `emitter/remove-5` |
|---:|---:|---:|
| 10 | 10 | 50 |
| 50 | 50 | 250 |
| 100 | 100 | 500 |
| 200 | 200 | 1,000 |
| 500 | 500 | 2,500 |

Size is creature count. Time and allocated bytes cover the entire removal. Throughput counts revoked grants per second. Compare median and P95 by size and grant count. The runner takes 21–101 timed samples. Outside timing it populates through the scheduled creature scan, verifies grant sources, active contributions and membership, then checks that removal restores stats, clears grants and memberships and cancels the last scan. Each grant must produce one stat write during setup and one during removal.

These results isolate Aura's synchronous removal cost. They exclude block and chunk processing by the game, live spatial searches, networking and crops. The 200-creature row approximates the number of recipients in a 14 × 14 example only. Agricultural blocks are outside this workload.

## Emitter removal results

The Windows 0.5.73 report matched the release and runner hashes. All ten cases completed on each game version with the expected stat write counts. Times are median / P95 milliseconds to remove one emitter. Allocation figures are decimal MB per removal, equal across versions at the shown precision.

| Creatures | Grants each | 1.22.8 ms | 1.23.0-pre.5 ms | MB |
|---:|---:|---:|---:|---:|
| 10 | 1 | 0.035 / 0.042 | 0.036 / 0.044 | 0.023 |
| 10 | 5 | 0.281 / 0.337 | 0.281 / 0.297 | 0.235 |
| 50 | 1 | 0.146 / 0.189 | 0.147 / 0.192 | 0.112 |
| 50 | 5 | 1.398 / 1.950 | 1.398 / 2.067 | 1.176 |
| 100 | 1 | 0.288 / 0.319 | 0.289 / 0.312 | 0.224 |
| 100 | 5 | 2.855 / 4.038 | 2.854 / 3.828 | 2.352 |
| 200 | 1 | 0.575 / 0.640 | 0.579 / 0.652 | 0.448 |
| 200 | 5 | 6.383 / 7.291 | 6.465 / 7.290 | 4.704 |
| 500 | 1 | 1.516 / 2.648 | 1.566 / 2.624 | 1.120 |
| 500 | 5 | 19.335 / 23.168 | 19.370 / 33.658 | 11.760 |

At 200 creatures, five grants took about 11 times the median time and allocated 10.5 times as much as one. At 500 creatures with five grants, 21 samples per version included six and seven generation 2 collections respectively. P95 is the second slowest sample, so repeat this case before drawing conclusions about version differences.

In 0.5.74, [Leave](../src/Areas/AreaTracker.cs) keeps single-grant removal unchanged. For multiple grants it selects transient grants by the emitter's unique origin reference. [RemoveBatch](../src/Runtime/EffectRemoval.cs) withdraws them together, balances once per affected recipient and then sends individual removal notifications. This applies to movement, despawn, block removal, source unload and tracking shutdown. The process remains synchronous. For 200 recipients with five grants each, normal withdrawal now requests 200 balance operations across 1,000 removals. Further condition changes may trigger additional internal passes.

## Batch removal results

The two 0.5.74 per-version reports matched all 20 baseline workloads, recipient counts and expected stat writes. They omit the combined report's binary hashes, so only the 0.5.73 baseline hashes could be verified. The one-grant controls had identical allocations and median times within 4% of baseline.

Five grants per creature, 0.5.73 → 0.5.74. Times are milliseconds per emitter removal and allocations are decimal MB per removal.

| Creatures | 1.22.8 median | pre.5 median | 1.22.8 P95 | pre.5 P95 | MB on both |
|---:|---:|---:|---:|---:|---:|
| 10 | 0.281 → 0.108 | 0.281 → 0.108 | 0.337 → 0.115 | 0.297 → 0.114 | 0.235 → 0.124 |
| 50 | 1.398 → 0.522 | 1.398 → 0.524 | 1.950 → 0.914 | 2.067 → 1.144 | 1.176 → 0.619 |
| 100 | 2.855 → 1.055 | 2.854 → 1.071 | 4.038 → 2.046 | 3.828 → 2.125 | 2.352 → 1.237 |
| 200 | 6.383 → 2.294 | 6.465 → 2.307 | 7.291 → 4.346 | 7.290 → 4.094 | 4.704 → 2.474 |
| 500 | 19.335 → 7.615 | 19.370 → 7.402 | 23.168 → 21.152 | 33.658 → 20.639 | 11.760 → 6.184 |

Five-grant medians fell by 60.6–64.3% and allocations fell by 47.4%. Keep removal synchronous. The 500-creature cases still reached about 21 ms P95 with four generation 2 collections during each set of 21 samples. P95 here is the second slowest observation. The benchmark includes stat writes and garbage collection but excludes live chunk unload and networking. Revisit if large emitters cause observable server stalls.

## Single-root deferred updates

In 0.5.73 the [deferred scaling queue](../src/Scaling/Scaling.cs) holds the first changed watched root by reference. Repeated notifications for that root share the entry. A second distinct root for the same effect in the same one-second window promotes the entry to a set. There is no fixed root limit. Multiple fields under `hunger` still count as one root.

Vanilla [OwnStability](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L43-L47) writes `temporalStability` on each [eligible tick](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L308-L340), even when clamping leaves the value unchanged. [SetDouble](https://github.com/anegostudios/vsapi/blob/63d33f7001/Datastructures/AttributeTree/Other/SyncedTreeAttribute.cs#L151-L155) marks that path dirty. [MarkPathDirty](https://github.com/anegostudios/vsapi/blob/63d33f7001/Datastructures/AttributeTree/Other/SyncedTreeAttribute.cs#L81-L98) checks the listener list on each call and records the path in a set. Aura coalesces its own scaling work after the notification arrives.

Changing the IMM list applies roots switched to immediate mode and preserves the deadline for the rest. A notification received during a flush belongs to the next window. Suppression and removal still cancel queued work. These cases are covered by [functional tests](../tests/DeferredScalingTests.cs).

Run `py -3 .\benchmarks\run.py scaling` in the [separate Windows benchmark folders](WindowsTests.md#performance-benchmarks) for 0.5.72 and 0.5.73. Compare allocated bytes per batch, median and P95 times for `scale/hunger-single-deferred`, `scale/hunger-six-deferred` and `scale/stability-30-deferred` on each game version. Use their immediate counterparts as controls. Each batch exercises 200 entities with ten effects each. The single-update hunger case on 0.5.70 allocated 416,456 more bytes when deferred. The new comparison measures the actual difference between adjacent versions.

### Single-root results

Verified both Windows uploads against the packaged Release DLLs and runners. The same 48 scenarios completed on each game version. Every deferred case below allocated 3,232,456 → 2,816,456 bytes per batch, saving 416,000 bytes (12.87%) across 2,000 effect instances. Single hunger updates now allocate only 456 bytes more per batch than immediate updates. Allocations were unchanged in the other 45 scenarios on each game version.

Times in milliseconds per batch, 0.5.72 → 0.5.73.

| Deferred case | 1.22.8 median | 1.22.8 P95 | pre.5 median | pre.5 P95 |
|---|---:|---:|---:|---:|
| One hunger update | 7.34 → 6.80 | 8.81 → 8.20 | 7.35 → 6.77 | 9.18 → 8.09 |
| Six hunger updates | 8.07 → 7.19 | 9.38 → 8.17 | 8.06 → 7.34 | 9.53 → 8.31 |
| 30 stability updates | 11.48 → 9.96 | 12.73 → 11.59 | 11.35 → 10.05 | 13.03 → 11.67 |

All six deferred medians and P95s fell. Deferred cases had 16–26 samples each. The immediate single hunger control on pre.5 rose from 6.69 to 7.58 ms median, so treat precise timing gains as provisional. Keep the single-root path. These benchmarks cover one distinct root per effect, including six changes under hunger. Multi-root correctness is covered by functional tests.

## Stack selection and resistance caching

The 0.5.72 implementation preserves sequential application. The [single-effect results](#single-effect-results) compare the combined changes with 0.5.71.

1. ✅ Skip conflict checks when a constraint has only one eligible member. Minimum capacity is one. Effects still report their actual limits.
2. ✅ Index members by effect code and explicit stacking tag for each selection pass. Allocate member lists only for duplicate keys. Resolve codes in application order and tags in ordinal order. Previews use the same selection logic.
3. ✅ Reuse the last defense graph per entity when eligible provider references, order, definitions and tiers still match. If stack selection changes the eligible set, evaluate it again. Tarjan still handles cycles on rebuild. Drop cached state when the entity detaches.
4. ✅ Index resistance and immunity by tag. Precompute unconditional contributions up to the first exclusion rule for a tag. Evaluate the remaining contributions in order to preserve exclusions and clamping. Live queries use active providers in host order and check for expiry before reusing a profile.
5. ✅ Cache individual responses with a graph version token. Definition updates invalidate the effect's cache. The last applied response stays separate so changes still trigger stat and timer updates.

Use separate folders for the refreshed 0.5.71 benchmark ZIP (Release runner hash starts with `55266f2947b0`) and the 0.5.72 ZIP. Run `py -3 .\benchmarks\run.py single` in each with the same game paths and upload both combined JSON files. The matching workloads isolate the aggregate change across the five optimizations. They do not measure each optimization independently.

The optional `profile` run on 0.5.72 checks that stable preloaded providers require zero new graphs during each timed batch. The Graph timer measures construction only. Lookup calls include cache hits. Profile results from 0.5.71 remain available as a baseline.

## Single-effect application and removal

Run the [single-effect suite](../benchmarks/SingleBenchmarks.cs) after setting the [Windows game paths](WindowsTests.md#performance-benchmarks).

```powershell
py -3 .\benchmarks\run.py single
```

Upload `dist/benchmarks/aura-0.5.74-single.json`. The suite covers 58 cases per game version. Each sample times one application or one removal by source on one player. Ten-application tests remain useful for diagnosis. Gameplay priorities now use individual operations.

| Existing effects | Resistance counts tested | Cases including both operations |
|---:|---|---:|
| 0 | 0 | 2 |
| 5 | 0, 1, 2, 5 | 14 |
| 10 | 0, 2, 5, 10 | 14 |
| 20 | 0, 4, 10, 20 | 14 |
| 50 | 0, 10, 25, 50 | 14 |

Existing permanent grants are 0%, 20%, 50% or 100% resistance providers, rounded down. The rest are passive controls that leave the vanilla stat tree unchanged. Each resistance covers a unique tag. A miss matches none. A hit matches exactly one and is tested only when providers exist. The all-resistance rows are upper bounds for provider count in this setup.

The precompiled timed effect adds 0.02 to walkspeed for one hour. A match reduces the bonus to 0.01 and remaining time to 40 minutes. Setup, verification and the opposite operation run outside timing. The runner checks the stat value, one stat write per measured operation, effect strength, duration, deadlines and restoration of the starting grants. Read `single/existing-20/wards-4/hit/remove` as removal of the extra resisted effect from a player with 20 existing grants, four of them resistances. Compare medians, P95 and allocations for apply and remove separately. Results exclude JSON compilation, networking and live server load.

## Single-effect results

Both Windows uploads matched the packaged runner and Aura hashes. Each version had 58 single-operation cases with 101 samples each and one stat write per operation. Across both game versions, median time and allocated bytes fell in all 116 comparisons. Each percentage below is the median of the individual percentage reductions across 29 equally weighted cases per operation.

| Game | Apply time | Remove time | Apply bytes | Remove bytes |
|---|---:|---:|---:|---:|
| 1.22.8 | 50.2% | 51.5% | 52.1% | 55.6% |
| 1.23.0-pre.5 | 48.5% | 52.0% | 52.1% | 55.6% |

Selected median times in microseconds per operation, 0.5.71 → 0.5.72. Each row with resistances matches exactly one provider. The existing effect count includes resistance providers.

| Existing | Resistances | Apply 1.22.8 | Remove 1.22.8 | Apply pre.5 | Remove pre.5 |
|---:|---:|---:|---:|---:|---:|
| 0 | 0 | 23.1 → 20.6 | 14.6 → 12.6 | 24.8 → 18.8 | 14.8 → 13.0 |
| 5 | 1 | 35.9 → 24.2 | 23.3 → 15.6 | 37.9 → 24.3 | 23.9 → 15.5 |
| 10 | 2 | 52.9 → 31.7 | 36.4 → 20.1 | 54.7 → 31.7 | 37.2 → 20.0 |
| 20 | 4 | 93.3 → 46.2 | 72.7 → 31.2 | 96.3 → 46.5 | 73.6 → 32.0 |
| 50 | 10 | 306.7 → 114.2 | 268.7 → 89.7 | 309.8 → 119.7 | 273.3 → 91.5 |
| 50 | 50 | 566.9 → 115.5 | 524.7 → 91.5 | 579.9 → 119.1 | 527.0 → 96.0 |

P95 fell in 111 of 116 comparisons. The following five rose in this run. Repeat these cases before attributing the difference to the changes.

| Game | Case | P95 µs, 0.5.71 → 0.5.72 |
|---|---|---:|
| 1.22.8 | `single/existing-5/wards-1/hit/apply` | 49.4 → 58.1 |
| 1.22.8 | `single/existing-20/wards-0/miss/apply` | 74.1 → 84.2 |
| 1.22.8 | `single/existing-20/wards-4/miss/apply` | 104.1 → 116.1 |
| 1.23.0-pre.5 | `single/existing-10/wards-0/miss/apply` | 47.0 → 67.6 |
| 1.23.0-pre.5 | `single/existing-10/wards-0/miss/remove` | 30.3 → 33.7 |

The separate nine-case profile recorded zero graph builds during measured applications on both game versions. For ten stable resistance grants and ten matching applications, mean batch time fell from 0.941 to 0.424 ms on 1.22.8 and from 0.944 to 0.423 ms on pre.5. Allocations fell from 826,936 to 265,456 bytes per batch. Graph construction went from ten calls to zero. On 1.22.8, stack selection fell from 0.168 to 0.015 ms and 310 graph lookups fell from 0.150 to 0.012 ms with zero lookup allocations. Capacity checks fell from 320 to 165.

The single-effect tests use stable providers and distinct effect codes without contested slots. They measure steady-state application and removal. Replacing providers, frequent cache invalidation, stack conflicts and live server tick rates remain outside this comparison.

## Phase profile

Run `py -3 .\benchmarks\run.py profile` by itself after setting the [Windows game paths](WindowsTests.md#performance-benchmarks). Upload `dist/benchmarks/aura-0.5.74-profile.json`. This optional run uses a separate optimized Profile build. The standard suite uses Release.

The six [population cases](#equal-population-comparison) repeat with no matches. Cases C, E and F also run with all ten effects matching a resistance. With five providers each tag is used twice. These are fresh applications. The runner checks ten stat writes, the effective values, timers and baseline after cleanup.

| Group | JSON phase | Measured work |
|---|---|---|
| Stacking | `Plan` | Check incoming rules and choose replacements |
| Stacking | `SelectStacks` | Build constraints, choose active effects and reconsider displaced effects |
| Stacking | `Capacity` | Calculate limits, including calls inside the two preceding phases and final per-effect limits |
| Graph | `Graph` | Defense graph constructor body, including cycle detection and provider resolution |
| Resistance | `Incoming` | Check the incoming effect against active providers |
| Resistance | `Lookup` | Resolve an existing or newly added effect through the graph |
| Resistance | `Rate` | Check and apply duration rate changes in SetRate |
| Resistance | `Magnitude` | Scale the stat value before writing it |

Each phase reports calls, mean allocated bytes, mean time, median and P95 in milliseconds per batch of ten. Timings and allocations exclude nested measured phases. Add **means** to estimate group totals. Medians and percentiles do not add. Graph field initializers, provider filtering, scheduling, persistence, vanilla stat writes and other unmeasured work remain in the batch total. The profiler measures only the application batch on the runner thread and excludes verification and cleanup. Probes add overhead, especially on tiny operations. Use `mix` for uninstrumented end-to-end comparisons.

### Phase results

Windows runner `f9d7e7e0ae52` recorded 101 samples for each case on each version. Each batch applied ten effects and recorded ten stat writes. Values are mean milliseconds per batch, shown as 1.22.8 / 1.23.0-pre.5. The batch includes work outside the three groups.

| Ordinary | Providers | Matches | Batch | Stacking | Graph | Resistance lookup and application |
|---:|---:|---:|---:|---:|---:|---:|
| 0 | 0 | 0 | 0.329 / 0.339 | 0.142 / 0.146 | 0.000 / 0.000 | 0.005 / 0.005 |
| 5 | 0 | 0 | 0.509 / 0.525 | 0.294 / 0.304 | 0.000 / 0.000 | 0.007 / 0.008 |
| 0 | 5 | 0 | 0.672 / 0.683 | 0.300 / 0.309 | 0.067 / 0.068 | 0.073 / 0.075 |
| 0 | 5 | 10 | 0.781 / 0.757 | 0.318 / 0.311 | 0.071 / 0.068 | 0.124 / 0.119 |
| 10 | 0 | 0 | 0.762 / 0.781 | 0.519 / 0.539 | 0.000 / 0.000 | 0.010 / 0.010 |
| 5 | 5 | 0 | 0.988 / 0.999 | 0.528 / 0.544 | 0.068 / 0.067 | 0.128 / 0.127 |
| 5 | 5 | 10 | 1.076 / 1.076 | 0.536 / 0.547 | 0.070 / 0.069 | 0.180 / 0.176 |
| 0 | 10 | 0 | 1.111 / 1.126 | 0.521 / 0.540 | 0.190 / 0.189 | 0.135 / 0.133 |
| 0 | 10 | 10 | 1.189 / 1.207 | 0.527 / 0.545 | 0.189 / 0.190 | 0.178 / 0.179 |

With ten ordinary grants, stacking consumed 68–69% of batch time. With ten providers and ten matches it consumed 44–45%. In the latter case the largest individual phase was Capacity (320 calls, 0.316 / 0.333 ms, 82,440 bytes). Graph construction allocated the most (10 calls, 258,720 bytes). Graph lookup ran 310 times and allocated 144,320 bytes. The entire batch allocated 826,936 bytes on each version.

## Stack-limit provider index

Version 0.5.71 compiles each definition's `modifyStackLimit` operations into an array. [Bonus](../src/Runtime/Effects.cs) reads only the current entity's list of effects containing those operations. Adding, restoring, replacing or removing a provider updates the list. Removing its last provider or detaching the entity releases the list. Each effect is listed once even if it supplies several bonuses. The index is runtime-only.

Eligibility is evaluated during each capacity calculation. Disabled, expired and conditionally inactive providers are skipped. Stack selection checks membership in its current candidate set. Outside selection, only contributing effects count. External API bonuses and the base bonuses on individual effects still apply independently.

Compare against the 0.5.70 baseline on the same PC. Run the two commands separately in the extracted 0.5.71 benchmark folder after setting both game paths.

```powershell
py -3 .\benchmarks\run.py mix
py -3 .\benchmarks\run.py profile
```

Compare uninstrumented batch medians in `mix` and exclusive `Capacity` time, call counts and allocated bytes in `profile`. The resistance grants in these suites do not modify stacking limits, so the provider lists should be absent. The count of capacity calls should stay the same for the 0.5.70 to 0.5.71 comparison. Version 0.5.72 skips singleton checks. These cases measure the cost when no stack-limit provider is present. Functional tests cover providers that do change limits.

### Provider index results

The Windows uploads matched the 0.5.71 Release and Profile binaries. The comparison uses the latest 0.5.70 full run (runner `edf890005d29`) and its separate profile. Each case had 101 samples and ten stat writes per batch. These are median milliseconds for ten sequential applications in the uninstrumented mix suite. Each pair shows 0.5.70 → 0.5.71.

| Ordinary | Resistances | 1.22.8 | Time saved | 1.23.0-pre.5 | Time saved |
|---:|---:|---:|---:|---:|---:|
| 0 | 0 | 0.3179 → 0.2625 | 17.4% | 0.3167 → 0.2672 | 15.6% |
| 5 | 0 | 0.5108 → 0.3766 | 26.3% | 0.5086 → 0.3757 | 26.1% |
| 0 | 5 | 0.6634 → 0.5281 | 20.4% | 0.6597 → 0.5258 | 20.3% |
| 10 | 0 | 0.7718 → 0.5119 | 33.7% | 0.7608 → 0.5086 | 33.1% |
| 5 | 5 | 0.9844 → 0.7209 | 26.8% | 0.9853 → 0.7090 | 28.0% |
| 0 | 10 | 1.1105 → 0.8585 | 22.7% | 1.1058 → 0.8365 | 24.4% |

Across nine profile cases per version, mean exclusive capacity time fell 64.2–74.6%. Capacity call counts and bytes allocated inside Capacity stayed identical. Total allocated bytes also stayed identical in every mix case. These measurements cover entities without stack-limit providers.

With ten resistances and ten matches, 320 capacity checks took 0.0871 / 0.0872 ms per batch on 1.22.8 / pre.5. Graph construction was the largest single measured phase at 0.1839 / 0.1820 ms and 258,720 bytes across ten builds. Stack selection took 0.1681 / 0.1699 ms. Use the single-effect measurements to judge the gameplay impact of this work.

## Equal population comparison

Run the six `mix` cases with the [Windows game paths](WindowsTests.md#performance-benchmarks) set.

```powershell
py -3 .\benchmarks\run.py mix
```

Upload `dist/benchmarks/aura-0.5.74-mix.json`. Each [case](../benchmarks/TagMatchBenchmarks.cs) starts with one player. Report names use `mix/ordinary-N/wards-M`.

| Case | Ordinary grants | Resistance grants | Total before applying ten effects |
|---|---:|---:|---:|
| A | 0 | 0 | 0 |
| B | 5 | 0 | 5 |
| C | 0 | 5 | 5 |
| D | 10 | 0 | 10 |
| E | 5 | 5 | 10 |
| F | 0 | 10 | 10 |

Each preloaded grant is permanent with one unique tag. Ordinary grants use a passive operation with no stat writes. Resistance grants each target a distinct unused tag. The timed batch applies ten precompiled one-hour effects sequentially. Each has one nonmatching tag and adds 0.02 to a different stat. Outside timing the runner checks ten stat writes, ten deadlines, full strength and duration, then removes the ten effects and checks the original grants and stat values.

Compare median time and allocated bytes per batch within each game version. B and D against A measure the cost of carrying additional passive grants. C against B and F against D measure the extra cost of replacing those grants with resistances at fixed counts. E shows how that cost changes halfway between D and F. A large difference warrants profiling resistance handling. These measurements alone cannot identify the cost of graph construction or predict the cost of ordinary grants that also modify stats.

### Equal population results

The Windows run with runner hash beginning `41e4580f86e7` completed 215 cases per version. All eight predefined targets passed on each version. The six mix cases recorded 101 samples each and ten stat writes per batch. Times are median milliseconds for ten applications. Allocation counts matched across versions.

| Case | 1.22.8 ms | 1.23.0-pre.5 ms | Bytes per batch |
|---|---:|---:|---:|
| A | 0.3071 | 0.3117 | 216,776 |
| B | 0.4992 | 0.5105 | 291,032 |
| C | 0.6554 | 0.6648 | 422,832 |
| D | 0.7528 | 0.7702 | 389,368 |
| E | 0.9584 | 0.9832 | 558,368 |
| F | 1.0851 | 1.1160 | 737,408 |

Ten passive grants increased median batch time to 2.45–2.47 times the empty baseline. Replacing all ten with nonmatching resistance grants added another 44–45% over the passive case and 89% more allocated bytes. The passive population accounted for about 57% of the additional time from A to F, calculated as (D − A) / (F − A). The remaining 43% includes all differences between passive and resistance grants.

The [phase results](#phase-results) separate stack selection, capacity checks, graph construction and response lookup.

## Single-player tag matching

Run the [tag matching suite](../benchmarks/TagMatchBenchmarks.cs) after setting the [Windows game paths](WindowsTests.md#performance-benchmarks).

```powershell
py -3 .\benchmarks\run.py tagmatch
```

Upload `dist/benchmarks/aura-0.5.74-tagmatch.json`. The 0.5.74 runner had 283 standard cases per version. This subset has 21.

| Permanent resistances | Tags per effect | Matching effects out of ten | Cases |
|---:|---|---|---:|
| 10 | 3, 2, 1 | 10, 5, 0 | 9 |
| 5 | 3, 2, 1 | 10, 5, 0 | 9 |
| 0 | 3, 2, 1 | 0 | 3 |

Each row times ten fresh, sequential applications on one simulated player. Providers are installed before timing. Each targets a distinct tag and reduces magnitude by 50% while increasing the timer rate to 1.5×. The first five effects match in the half-match cases. With five providers and ten matches, each provider covers two effects. Each matching effect has exactly one matching tag, placed last. Other tags are neutral and have no stacking rules.

The same ten effect codes each modify a different stat. Outside timing the runner verifies ten stat writes and checks each bonus and remaining duration. A matching effect gives +0.01 for 40 minutes. An unmatched effect gives +0.02 for 60 minutes. The runner removes all ten effects before the next sample, retaining the providers.

Compare zero providers with nonmatching providers to estimate the cost of having defenses present. Hold provider and tag counts fixed to compare match counts. Hold provider and match counts fixed to compare tag counts. These measurements include application, stacking, stat updates and storage, so they cannot isolate the cost of a single tag comparison.

### Tag matching results for 0.5.70

The maintainer's Windows run with runner hash beginning `64811e40c01e` completed 209 cases on each version. Both builds passed all eight predefined targets. Each tag case recorded 101 timed batches with ten stat writes per batch. Times are median milliseconds for all ten applications, grouped by the number of tags per effect. Allocations are bytes per batch and were identical across tag counts and game versions.

| Providers | Matches | 1.22.8 · 1 tag | 2 tags | 3 tags | pre.5 · 1 tag | 2 tags | 3 tags | Bytes |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0 | 0 | 0.3157 | 0.3175 | 0.3151 | 0.3103 | 0.3112 | 0.3100 | 216,776 |
| 5 | 0 | 0.6448 | 0.6503 | 0.6534 | 0.6308 | 0.6433 | 0.6427 | 414,512 |
| 5 | 5 | 0.7019 | 0.7083 | 0.7075 | 0.6833 | 0.6949 | 0.7038 | 475,256 |
| 5 | 10 | 0.7259 | 0.7248 | 0.7329 | 0.7058 | 0.7170 | 0.7252 | 504,040 |
| 10 | 0 | 1.0405 | 1.0589 | 1.0751 | 1.0172 | 1.0312 | 1.0438 | 704,288 |
| 10 | 5 | 1.1024 | 1.1143 | 1.1270 | 1.0837 | 1.0894 | 1.1070 | 765,032 |
| 10 | 10 | 1.1217 | 1.1401 | 1.1513 | 1.0980 | 1.1175 | 1.1223 | 793,816 |

Across both versions, going from one to three tags changed median time by at most 3.4% in any fixed provider and match configuration. At ten providers, the zero-match cases already account for 89–91% of the extra time between zero providers and ten fully matched providers. The five-match case applies the matching effects first, so its cost also reflects how often those earlier effects are reconsidered.

[BalanceOnce](../src/Stacking/StackResolution.cs) rebuilds the defense graph when providers are present and also rechecks stacking across the active population. The [equal population comparison](#equal-population-comparison) controls for the number of active grants.

## Earlier 188-case Windows results for 0.5.70

The maintainer's Windows 10 run used .NET SDK 10.0.404. Both uploaded files matched the combined report. Both DLL hashes matched the packaged build. Each version completed all 188 cases and passed the eight predefined targets. The new comparison cases have no timing thresholds.

Median milliseconds per batch of 200 simulated players. Each pair produced the same number of watched stat writes. The two unchanged cases produced zero writes, taking 0.72–0.75 ms per batch.

| Batch | Writes | 1.22.8 vanilla | 1.22.8 Aura | pre.5 vanilla | pre.5 Aura |
|---|---:|---:|---:|---:|---:|
| Ten contributions to one stat | 2,000 | 23.22 | 27.04 | 24.11 | 26.48 |
| Ten different stats | 2,000 | 20.68 | 23.48 | 20.10 | 24.60 |
| Refresh ten bonuses | 4,000 | 42.20 | 334.45 | 42.19 | 332.84 |
| Remove five resistances | 2,000 | 19.84 | 125.70 | 20.36 | 126.96 |
| Reapply five resistances | 2,000 | 20.23 | 153.82 | 19.17 | 155.06 |
| All three phases together | 8,000 | 82.38 | 624.36 | 81.23 | 626.56 |

Direct writes took 82–91% of the elapsed time of the equivalent watched scaling cases. Aura allocated 0.32 MB more per batch. For the combined resistance workload the direct writes took about 13% of the full time, with 73.06 MB allocated versus 369.72 MB for Aura. The difference is approximately 297 MB of temporary allocations per batch. Allocation volume alone cannot establish retention.

**Refresh follow-up.** Investigate the ten refreshes separately from fresh applications. They had the largest gap, about 291–292 ms per batch. Compare identical precompiled refreshes with zero providers, ten nonmatching providers and the existing five matching providers. Measure time and allocations in stack selection, defense resolution, persistence and activation separately before choosing an optimization. The current controls cannot attribute the gap to any one subsystem.

The resistance rows have five timed samples each. These are deliberately synchronized bursts, without live server networking. The scaling comparison uses Vintage Story player instances with registered stat categories. The older hunger benchmark uses simpler synthetic entities, so its absolute times are not directly comparable.

## Running the population and stat controls

The [population and stat benchmarks](../benchmarks/PopulationBenchmarks.cs) use the released 0.5.74 Aura DLL. Extract the refreshed benchmark ZIP into a new folder. Set the [two game paths](WindowsTests.md#performance-benchmarks), then run

```powershell
py -3 .\benchmarks\run.py population statcost
```

Upload `dist/benchmarks/aura-0.5.74-population-statcost.json`. It includes 14 cases per version. The runner records its own SHA-256 alongside the Aura DLL hash to distinguish benchmark revisions. Use the same game version and hardware for each pair.

## Resistance workload

**Population stress case.** Use a plausible number of effects per player and deliberately synchronize changes across an unusually large population. This measures a burst. It does not predict sustained server load.

| Parameter | Per player | Across 200 players |
|---|---:|---:|
| Active resistance providers | 10 | 2,000 |
| Other active effects | 10 | 2,000 |
| Effects matching a resistance | 5 | 1,000 |
| Effects matching no resistance | 5 | 1,000 |
| Effect changes per batch | 10 | 2,000 |
| Resistance removals per batch | 5 | 1,000 |
| Resistance reapplications per batch | 5 | 1,000 |

Each simulated player starts with ten timed effects and ten permanent resistance grants. One changed provider matches each of the first five effects. The other five effects match no provider. A matching resistance halves the bonus and advances its timer at 1.5 times the ordinary rate. The other five providers remain active throughout.

| Phase | Timed Aura work | Expected stat writes per batch |
|---|---|---:|
| `refresh` | Refresh ten timed effects per player, alternating their base bonuses between +0.01 and +0.02. | 4,000 |
| `remove` | Remove the five matching grants per player. | 2,000 |
| `reapply` | Reapply those five grants per player. | 2,000 |
| `combined` | Run all three phases consecutively for 4,000 effect operations. | 8,000 |

Each row has an Aura and a direct vanilla counterpart. Each modifier replacement removes the old contribution and sets its replacement. The vanilla control mirrors only those writes. Setup and verification are outside timing. The clock stays fixed. The runner checks final stats, effect counts, magnitude, timer rates and remaining duration. Removing a matching resistance should restore 60 minutes from 40, and reapplication should return it to 40. Unmatched effects retain 60 minutes. The combined timing is measured separately.

The [existing resistance suite](../benchmarks/ResistanceBenchmarks.cs) puts all effects on one entity. Both balance cases give every effect the poison tag. The shared-tag case also adds a stacking rule. Its independent counterpart still matches every effect to the resistance. The separate graph cases measure graph construction and resolution on one host.

## Vanilla stat controls

Determine how much time is spent publishing stat changes through Vintage Story and how much is spent deciding which changes Aura needs to make.

The `statcost` suite uses 200 simulated players with ten contributions each. The `one-stat` layout changes ten separate contributions to walking speed. The `ten-stats` layout uses ten different stat categories. Each layout has three rows.

| Row | Work per player | Expected stat writes per batch |
|---|---|---:|
| `vanilla` | Ten direct `Stats.Set` calls using matching keys, values and listener counts. | 2,000 |
| `aura` | Change one immediate watched input, refreshing all ten scaled contributions. | 2,000 |
| `unchanged` | Notify the same watched input with its previous value, exercising the cached result. | 0 |

An extra listener on each player counts dirty notifications on the `stats` tree in every case. The runner checks the count and blended values after each batch. The JSON field `statWrites` is the count from the last measured batch. This counts stat publications, not network packets. The vanilla row includes no input notification. The Aura row includes the input change and its listener dispatch.

Vanilla [rebuilds the watched stats tree on each write](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityStats.cs#L66-L86). Preserve equivalent listener counts where possible. The difference between matched runs estimates the extra cost of the Aura path. It cannot identify a particular method without further profiling.

If direct writes account for most of the time, investigate reducing redundant writes while preserving independent removal and stacking. If the Aura path adds substantial cost, profile listener dispatch, stack selection and resistance recalculation before choosing an optimization.

## Evidence and decisions

The maintainer's Windows 0.5.69 report covered 174 cases per version. All eight advisory targets passed on 1.22.8 and 1.23.0-pre.5. The following medians cover a complete batch of 200 entities with ten effects each.

| Notifications per entity | 1.22.8 immediate → deferred | 1.23.0-pre.5 immediate → deferred |
|---|---:|---:|
| One satiety write | 6.77 → 7.13 ms | 6.82 → 7.51 ms |
| Five nutrient writes and one satiety write | 12.53 → 8.03 ms | 12.62 → 8.53 ms |
| 30 temporal stability changes | 176.45 → 11.11 ms | 182.04 → 12.65 ms |

- Keep the one-second default for `temporalStability,hunger`. The single-write case added 416,456 allocated bytes per batch. With 30 stability changes, allocations fell from 84.48 MB to 3.23 MB. Deferred writes can still concentrate work in one server tick.
- Revisit per-root intervals only if profiler results and gameplay needs justify them. The proposed `hunger:1,bodyTemp:5` syntax is **unsupported**. The current setting accepts comma-separated root names.
- Applying 100 instances in the HUD burst case makes 100 sequential calls on one recipient before flushing one packet. HUD batching alone does not batch application work.
- The 1,000 simultaneous expiration case stayed under its 10 ms P95 target on both versions. Ten resistance providers on one entity took about 0.02 ms for graph construction and resolution. Emitter removal follows a separate path from scheduled expiration.
