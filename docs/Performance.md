# Performance and cleanup testing

The [benchmark executable](../benchmarks/) is a separate .NET 10 project. Its simulated recipients use the real Aura runtime and the selected Vintage Story assemblies. No benchmark workloads, test doubles or forced garbage collections ship in the mod ZIP.

See [performance optimization priorities](PerfOpt.md) for the Windows results, planned resistance workload and vanilla stat controls.

## Historical 0.5.68 baseline

[All 168 cases per game version](benchmarks/aura-0.5.68.md) · [Raw JSON](benchmarks/aura-0.5.68.json)

One Linux run on a virtualized Intel Xeon Gold 6148 at 2.40 GHz. Each cell gives the median and P95 wall time in milliseconds per batch. A bold P95 exceeded an advisory target. Compare versions cautiously. Expensive cases have as few as five samples.

| Batch | 1.22.8 median / P95 | 1.23.0-pre.4 median / P95 |
|---|---:|---:|
| Empty dispatch | 7.04e-05 / 0.000187 | 1.96e-05 / 7.81e-05 |
| 100,000 future deadlines | 0.00109 / 0.00297 | 0.00101 / 0.00292 |
| Compile and apply one effect | 0.164 / **0.416** | 0.223 / **0.513** |
| Remove one effect | 0.0245 / 0.0462 | 0.0107 / 0.0761 |
| 100 stationary altitude polls | 0.192 / 0.542 | 0.41 / 0.717 |
| Unequip and equip one item | 0.166 / 0.239 | 0.181 / **0.79** |
| 1,000 simultaneous expirations | 53.7 / **108** | 34.8 / **45.1** |
| 10,000 simultaneous expirations | 711 / 856 | 776 / 1.09e+03 |
| 1,000 deferred notifications across 100 recipients | 0.32 / 0.457 | 0.487 / 1.65 |
| Same notifications processed immediately | 3.63 / 33.4 | 7.2 / 14.5 |
| One resistance added and removed with 100 shared-tag effects | 503 / 558 | 376 / 492 |
| 1,000-node defense cycle | 979 / 1.75e+03 | 996 / 1.18e+03 |
| 10,000 candidates across 1,000 columns | 13.9 / 37.3 | 7.73 / 12.8 |

Idle dispatch stayed below its target on both versions. Start profiling with simultaneous expiry and effect application. Separate time in the queue from effect teardown, stat updates and storage. For dense resistance cases, investigate repeated stack capacity checks and graph traversal. These timings cover whole batches and cannot attribute the cost to any single method. No runtime optimizations were made for this baseline.

The unaffected attack getter allocated the same amount as vanilla on each target. Both versions sent a single 10,602-byte HUD payload when 100 effects were applied together and a single 5-byte reset on simultaneous expiry. A particle and sound cast reached 101 recipients through two calls totaling 20,301 payload bytes. Live transport costs remain unmeasured.

## Running on another PC

Extract the separate `aura-benchmarks-1.0.0-rc.8-dev.zip` into a writable directory. Keep the extracted directory structure intact. Use the .NET 10 SDK and Python 3.9 or newer. Extract the Vintage Story 1.22.8 and 1.23.0-pre.5 dedicated server packages into separate folders. Client installations also work with the same files. Each path below should contain `VintagestoryAPI.dll`, `Lib` and `Mods`. There is no need to start the game or install Aura in either copy.

See [Windows tests](WindowsTests.md) for the separate functional test runner and log capture. Open PowerShell in the extracted folder on Windows and substitute the actual installation paths.

```powershell
$env:VS_1228 = 'D:\Games\VS-1.22.8'
$env:VS_PRE5 = 'D:\Games\VS-1.23.0-pre.5'
py -3 benchmarks/run.py highlights filters
```

On Linux, use the following from the extracted folder.

```sh
export VS_1228="/games/VS-1.22.8"
export VS_PRE5="/games/VS-1.23.0-pre.5"
python3 benchmarks/run.py highlights filters
```

These commands run [87 watched entity cases](PerfOpt.md#watched-entity-filters) per game version. Keep the combined `dist/benchmarks/aura-1.0.0-rc.8-highlights-filters.json` and `.md` reports. The kit marked `-dev` contains the development build after RC.8.

The prebuilt runner uses the same Aura DLL on both machines. For a quick check append `application` to the Python command. Omit it for the full run. Keep the combined `dist/benchmarks/aura-1.0.0-rc.8.json` and `.md` reports. Record the CPU, RAM, operating system and power mode alongside each result. Compare medians across several idle runs and confirm the same DLL hash and case list. CPU timing has different resolution on Windows and Linux. A different machine gives a hardware comparison. Use the same PC and game version to assess a code change.

## Building from source

From the Aura directory, run the following on an otherwise idle machine. Use the same hardware and operating system for comparisons. The full run includes 100,000 queued callbacks and 10,000 live entities. Run a subset for a faster iteration.

```sh
./benchmark.sh
./benchmark.sh reactions
./benchmark.sh highlights filters
./benchmark.sh application scaling
./benchmark.sh scheduler
./benchmark.sh single
./benchmark.sh emitter
./benchmark.sh profile
```

Set `VS_1228` and `VS_PRE5` to the two game directories if they are outside `.refs/1.22.8/vintagestory` and `.refs/pre5/vintagestory`. The script needs the .NET 10 SDK and Python 3. It builds once against 1.22.8, copies the required dependencies into isolated directories and starts one process per game version. It writes JSON and Markdown under `dist/benchmarks/`. Subsets have their own filenames. The JSON includes the SHA-256 of the tested Aura DLL. Save the reports before repeating a run on the same version.

### Packaging without running benchmarks

After the [release checks](Release.md), compile `benchmarks/Aura.Benchmarks.csproj` with `dotnet build` under both `-c Release` and `-c Profile` using the 1.22.8 reference directory. Run `python3 benchmarks/package.py`. For a development kit use `python3 benchmarks/package.py --artifacts PATH` with the directory holding the matching mod and functional test ZIPs. The packager checks that the release DLL matches the packaged mod and functional test fixture. It excludes all game libraries.

## What the workloads measure

| Suite | Unit of work and scope |
|---|---|
| `highlights` | [63 client CPU cases](PerfOpt.md#animal-highlights) covering distance sorting, fresh and cached selection, changing health, multiple layers and the four-target sight budget. |
| `filters` | [24 server cases](PerfOpt.md#server-filters) covering stationary players and creatures, overlapping areas, membership changes and hits with up to 50 listeners. |
| `reactions` | [26 event cases](PerfOpt.md#event-reactions) covering vanilla and patched hit costs, event filters, charge and cooldown handling, nested healing and damage, coating use, condition transitions, expiry and 100 simultaneous attacks. |
| `application` | Parse one JSON specification, compile a built-in or custom operation, preview a compiled effect, reject an invalid grant, compile and apply a timed stat or remove it. Host preparation is outside the measurement. |
| `scheduler` | Empty and idle dispatch against distinct future deadlines. Staggered dispatch drains 100 callbacks per clock advance. Expiration, bulk clear, duration edits and periodic dispatch use one live effect per entity. Periodic callbacks use a minimal provider to isolate scheduling. Bulk clear here calls removal once per host. |
| `scaling` | Fixed idle dispatch, altitude polling while stationary and moving, synthetic light and temperature reads, watched writes and bursts of 20 changes, external getters and bursts of ten notifications per recipient. The one-host case places 100 watched effects on one entity. Power tests evaluate 10,000 inputs per batch. |
| `equipment` | Compare the vanilla attack getter before hook installation with the same unaffected item after installation and a modified item. Exercise coating replacement, vanilla durability damage, reported condition loss, unequip/equip, slot transfers and hotbar changes. Gear sizes indicate wearer effect count. |
| `emitter` | [Ten removal cases](PerfOpt.md#mass-area-effect-removal) with 10–500 creatures receiving one or five grants each. Size counts creatures. Stat writes and throughput count grants. |
| `area` | The suffix gives emitter count. Size is recipient count. Far movement and a miss inside an indexed chunk measure two position changes without any grants. Crossing measures exit and reentry. Overlap uses two emitters. Room invalidation uses a supplied room mask. Column scans use prepartitioned candidate lists with ten occupants and the remainder outside the exact bounds. Engine room finding and world spatial queries are excluded. |
| `profile` | Optional [phase profile](PerfOpt.md#phase-profile). Run separately to measure exclusive time, calls and allocations in nine instrumented cases per version. |
| `single` | [58 individual application and removal cases](PerfOpt.md#single-effect-application-and-removal) with 0, 5, 10, 20 or 50 existing effects and varying resistance counts. |
| `mix` | [Six equal population controls](PerfOpt.md#equal-population-comparison) comparing passive and resistance grants on one player receiving ten effects with no resistance matches. |
| `tagmatch` | [21 tag matching cases](PerfOpt.md#single-player-tag-matching) on one player. Ten fresh applications per batch, varying resistance count, tags per effect and number of matches. |
| `population` | [Resistance changes](PerfOpt.md#resistance-workload) for 200 players with ten timed effects and ten resistance grants each. Four phases with matched vanilla controls. |
| `statcost` | [Direct vanilla writes, Aura scaling and unchanged output](PerfOpt.md#vanilla-stat-controls) on 200 players using one or ten stat categories. |
| `resistance` | Reconcile one host with 10, 50 or 100 independent or shared-tag effects while adding and withdrawing a resistance. Measure clearing the same populations separately. Graph cases build the actual defense graph with up to 1,000 nodes from independent resistance providers, immunity providers or one directed cycle. Large recipient populations are staged through saved-effect restoration outside the timed region. |
| `stress` | Optional only. Append `stress` to the Python command to run the single-host application and clear workloads with 500 and 1,000 effects. Allow substantial time. The first 500-effect workload ran for over three minutes without completing on the reference machine and was interrupted. These cases are excluded from the standard run. |
| `network` | Run real Aura publication, queued HUD work and protobuf serialization against a simulated server channel. Measure same-tick stacks, simultaneous expiry, repeated equipment-style grant and removal pairs, and one particle and sound cast for the caster plus N observers. The observer list is supplied by the fixture. |

Time is advanced explicitly. There are no waits for game ticks. Recipient polling and deadline workloads run independently. For live measurements, the existing [timing commands](DEVELOPERS.md#server-commands) report recipient polling separately from other scheduled callbacks. Room and creature callbacks count toward deadline time there.

### Watched scaling on 200 entities

The 0.5.79 runner includes six cases added in 0.5.69 to the historical 168-case suite. Each compares the same 200 entities with ten independent `walkspeed` contributions each. Run `py -3 .\benchmarks\run.py scaling` on Windows after setting the game paths. Compare the `-immediate` and `-deferred` rows for each case.

| Workload | Simulated changes per entity in one batch |
|---|---|
| `scale/hunger-single` | One satiety change between 750 and 1,500 out of 1,500. |
| `scale/hunger-six` | Five nutrient writes followed by the same satiety change. All six mark the hunger root dirty. Only the last changes the calculated bonus. |
| `scale/stability-30` | Thirty distinct temporal stability values moving between 0.5 and 1.0. All thirty change the calculated bonus in immediate mode. |

The timed batch includes notifications and dispatch at the end of one simulated second. The runner then checks that no work remains queued and that every entity has a blended speed of 1.05 or 1.10 as expected. Throughput counts entities per second. A batch represents simultaneous activity across all recipients. Vanilla hunger simulation and live transport are excluded.

## Reading the reports

- Each row measures a batch. Size is the workload parameter. Repeat is the number of batches timed together for small operations. Values are divided by repeat. The first result includes first-use costs for the case and can benefit from earlier cases in the same process. It is not game startup time.
- The runner disables tiered compilation for consistent generated code. It takes the first measurement separately and runs up to three more warmups. It then samples up to 101 times with a 180 ms time budget and at least five samples (21 for `emitter`, `reactions`, `highlights` and `filters`). Setup and cleanup affect the sample count but are excluded from measured time. Percentiles use nearest rank. With fewer than 20 samples P95 is the maximum, and with fewer than 100 P99 is the maximum. Repeat expensive cases before drawing conclusions about outliers.
- Time columns show milliseconds. CPU uses the calling thread clock on 64-bit Linux and process CPU time elsewhere. The CPU clock can have coarse resolution. Wall time includes scheduling delays. Throughput counts affected entries or recipients per second, counting both directions of movement and individual burst writes where relevant. Idle throughput counts dispatch calls.
- Allocations count bytes allocated on the calling thread per batch. GC columns count generation 0, 1 and 2 collections during measured batches. Heap change is the difference in total managed memory after forced collection before and after the sample series. It includes runtime caches and live fixture state, can be negative and cannot establish a leak by itself.
- Stat writes count watched `stats` notifications during the last measured batch in `filters` area cases, `emitter`, `single`, `profile`, `mix`, `tagmatch`, `population` and `statcost`. Throughput counts effects per second for `emitter`, `single`, `profile`, `mix` and `tagmatch` and players per second for the other two.
- Network calls, recipient deliveries and total protobuf payload bytes are for the last measured batch. Divide payload by deliveries for the average per recipient. A grouped send can have multiple deliveries. An empty HUD reset can have a tiny payload. Transport headers, compression, retries, player discovery and actual throughput require a live server.
- Timing warnings compare P95 against the initial engineering targets. Empty dispatch has a 0.01 ms target, idle dispatch with 100,000 future callbacks 0.05 ms, 100 stationary altitude polls 1 ms, application and removal 0.1 ms each, one wearer unequip/equip cycle 0.25 ms and 1,000 simultaneous expirations 10 ms. For an unaffected getter the threshold is zero additional allocation over vanilla. Warnings are advisory. A failed workload assertion stops the run.

## Release gates

[MemoryLeakTests](../tests/MemoryLeakTests.cs) runs in the release test executable before [packaging](../tests/package.py) publishes the candidate. It retains the runtime and area tracker while checking weak references across 120 cycles. Each cycle attaches an external subscription and a watched listener, changes resistance, withdraws a link, disposes equipment, removes an area and unloads recipients. Assertions check listener releases, inventory subscriptions, grants, area membership, position tracking and deadline queues.

Three separate simulated server sessions exercise Harmony ownership, 100 simultaneous expirations, HUD batching, disconnect with queued work and disposal. Collection checks run after the fixture methods return to avoid stack references keeping objects alive. A surviving tracked object or an orphaned callback fails the release. The simulated sessions do not allocate real GPU or audio resources.

## Live follow-up for step 10

Run a dedicated server and remote clients on both targets. Use `/aura schedule reset` with timing diagnostics enabled and record separate idle, movement, equipment and mass-expiration windows. Compare with diagnostics disabled to estimate profiling overhead. Capture transmitted bytes at the transport, tick latency, working set after repeated joins, chunk unloads and world restarts, and client texture and sound resource counts. Check the expensive synthetic cases with real game populations before choosing optimization thresholds.
