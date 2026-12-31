# Aura server integration tests

[Atlas](https://github.com/Pixnop/Atlas) hosts a real Vintage Story server in xUnit. The [suite](../integration/Scenarios.cs) runs the packaged Aura and AuraTestProvider ZIPs in disposable worlds. Atlas and the fixture mod stay outside the public Aura package. We pin Pixnop.Atlas.XUnit 0.17.0-rc.2 because 0.16.1 calls a missing network method when a simulated player joins 1.23.0-pre.5.

## Running the suite

Use .NET 10 SDK, Python 3.10+ and a complete server installation per target. The first run restores NuGet packages. Build the [release archives](Release.md) before testing local changes, including changes made without changing the version. Run from the repository root.

```sh
python3 -B integration/run.py /srv/vs/1.22.8 /srv/vs/stratum/server /srv/vs/1.23.0-rc.1
```

On Windows use PowerShell and substitute the installation directories.

```powershell
py -3 integration/run.py 'D:\VS\1.22.8' 'D:\VS\Stratum\server' 'D:\VS\1.23.0-rc.1'
```

A single installation is also sufficient. Each directory must contain the game binaries, libraries, Mods and assets. For Stratum, select the prepared server containing the patched libraries. Keep mod and game assets separate. Vintage Story may use an unrelated assets directory two levels above the installation. Use a clean test installation with no extra mods.

### Stratum metrics pipe on Linux

Run Stratum tests where the test process can create local Unix stream sockets. In a restricted runner, allow those sockets for the test job or run that job in an approved environment with socket access. The [Stratum startup code](https://github.com/StratumServer/Stratum/blob/v1.22.8-stratum.1/sources/VintagestoryLib/Vintagestory.Server/ServerSystemStratum.cs#L102-L109) starts its dashboard pipe independently of `ServerStats.Enabled`. The [publisher](https://github.com/StratumServer/Stratum/blob/v1.22.8-stratum.1/sources/VintagestoryLib/Vintagestory.Server/StratumMetricsPublisher.cs#L86-L129) retries every 500 ms after a permission failure.

The runner warns before boot if Linux denies socket creation. This probe checks the same permission without creating a socket file or opening a network port.

```sh
python3 -c 'import socket; socket.socket(socket.AF_UNIX, socket.SOCK_STREAM).close()'
```

If this fails with a permission error, changing `TMPDIR` or file permissions cannot fix it. The failure occurs before binding a path. If it succeeds and Stratum still reports errors, check that the user running the tests can write to the temporary directory used by .NET. Verify that `metrics pipe ready` appears and `metrics pipe accept failed` stays absent. Stratum logs the ready message before its background thread confirms the pipe is usable.

### Running the Windows pre.5 server on Linux x64

The Windows 1.23.0-pre.5 package includes `e_sqlite3.dll`. The Linux process needs `libe_sqlite3.so`. For this test combination, keep the preview's managed assemblies, mods and assets together and supply the native libraries from the stock Linux 1.22.8 server for this invocation. Replace both installation paths below.

```sh
LD_LIBRARY_PATH="/srv/vs/1.22.8/Lib${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}" \
  python3 -B integration/run.py /srv/vs/1.23.0-pre.5
```

If `Microsoft.Data.Sqlite.SqliteConnection` fails during startup with a missing `e_sqlite3` library, fix the library path and rerun the class. Scenarios in each class share their initial boot. These libraries belong to the test environment. Keep them out of Aura's runtime ZIP.

### What the runner does

The runner stages the versioned archives from dist, compiles the same test sources separately for each game API, runs each target sequentially in a separate process and writes TRX results under `integration/obj/results` in argument order. Run the entire `Scenarios` class together. Its scenarios share two connections and carry a world across restarts. The separate `TemporalStability` class boots a survival world and can run independently. A failure during setup can cause subsequent failures, so inspect the first failure and the server log path Atlas prints. Atlas seeds a scratch Stratum configuration with update checks and statistics reporting disabled. It leaves existing worlds and configuration files alone.

## Optional mod compatibility tests

The [compatibility scenarios](../integration/compat/Compatibility.cs) run separately from the ordinary suite. Only the matching Aura ZIP in `dist` is required from this project. Supply the other mods as local ZIPs in a separate directory. Keep one version per requested mod. The runner reads each root `modinfo.json`, stages only the requested mods and checks that Atlas loaded the staged assemblies. It downloads no mods and adds nothing to the Aura package.

| Profile | Extra mods | Checks |
| --- | --- | --- |
| `control` | None | Empty hotbar, full stack and collectible JSON replies and an empty effect list |
| `arl` | [Attribute Rendering Library](https://mods.vintagestory.at/attributerenderinglibrary) | Control plus ARL variants on a modified stack, independent copies, attack power and removal |
| `pml` | [Player Model Lib](https://mods.vintagestory.at/playermodellib), [JSON Patches Lib](https://mods.vintagestory.at/jsonpatcheslib), [Overhaul Lib](https://mods.vintagestory.at/overhaullib) | Control plus body faces, armor, worn clothing, backpack, overlapping sources and restoration |
| `both` | All four | All three scenarios together |

Start with the combined run. Use the other profiles to isolate failures. Example paths for 1.22.8 follow.

```sh
python3 -B integration/run.py --compat both --mods /srv/aura-mods/1.22.8 /srv/vs/stratum/server
python3 -B integration/run.py --compat control /srv/vs/stratum/server
python3 -B integration/run.py --compat arl --mods /srv/aura-mods/1.22.8 /srv/vs/stratum/server
python3 -B integration/run.py --compat pml --mods /srv/aura-mods/1.22.8 /srv/vs/stratum/server
```

```powershell
py -3 integration/run.py --compat both --mods 'D:\AuraMods\1.22.8' 'D:\VS\Stratum\server'
```

Use a separate mod directory for pre.5 and the [Linux native library setting](#running-the-windows-pre5-server-on-linux-x64) when needed. The runner saves each profile and game API combination in `integration/obj/results/compat-<profile>-<api hash>.trx`. Rerunning that combination replaces its report.

The [report check](../integration/compatibility.py) requires all selected scenarios and assembly checks to pass. Unexpected server errors, fatal messages, an abandoned Atlas game thread and new ARL simulation failures in Aura or Player Model Lib fail the run. It reports the following known issues even on successful runs. Add `--strict` to fail on those findings too.

- ARL 3.2.0 logs `Stack empty` while scanning `Aura.AuraSystem.HeldCommand` at startup. The test verifies both JSON replies against their actual source data.
- The server can pass JSON braces to `TranslationService.TryFormat` when replying to `/aura held attributes` and `/aura held collectible`. This also occurs in the control run. Only formatting errors during these commands count as known findings.
- The vanilla pre.5 stack randomizer references the missing `claytile-fired-plainaged-grey` item. This exception in the report check applies only to this exact item on pre.5.
- Repeated Stratum metrics pipe permission warnings are counted together. See [Stratum metrics pipe on Linux](#stratum-metrics-pipe-on-linux) to correct the test environment.

[ModelVisibility](../integration/compat/ModelVisibility.cs) invokes Aura’s client hooks on the installed PML wearable class in a disposable Atlas world. It uses a small shape and empty slots to avoid the texture atlas. The test removes its own Harmony patches and listener afterward. Check the rendered result with the [two-client procedure](Compatibility.md#live-arl-and-player-model-lib-checks).

### RC.8 compatibility results

The Linux checks on December 28 used the released `aura_1.0.0-rc.8.zip`, ARL 3.2.0, JSON Patches Lib 1.5.9 and Overhaul Lib 2.0.10. The results count functional scenarios. The log findings above remain visible.

| Server | Profile | Player Model Lib | Result |
| --- | --- | --- | --- |
| Stock 1.22.8 | `both` | 1.26.4 | 3/3 |
| Stratum 1.22.8-stratum.1 | `both` | 1.26.4 | 3/3 |
| Stratum 1.22.8-stratum.1 | `arl` | None | 2/2 |
| Stratum 1.22.8-stratum.1 | `control` | None | 1/1 |
| Stock 1.23.0-pre.5 | `pml` | 1.26.5-pre.3 | 2/2 |
| Stock 1.23.0-pre.5 | `both` | 1.26.5-pre.3 | 2/3. ARL failed to load |

With [local socket access](#stratum-metrics-pipe-on-linux) enabled, the three combined checks and six separate Prosequor Classes scenarios passed on Stratum 1.22.8-stratum.1. Both runs created the metrics socket with zero permission warnings. Shutdown took about 13 and 18 seconds respectively. The earlier Prosequor Classes shutdown timeout has no confirmed cause.

Use `pml` on pre.5 until ARL supplies a compatible build. The [pre.5 wearable interface](https://github.com/anegostudios/vsessentialsmod/blob/f6e1a5bc38fb1e47d8a6c4ff264d81939e910dc1/Entity/Behavior/BehaviorContainer.cs#L45-L54) adds an entity parameter to `GetAttachedShape`. The [container interface](https://github.com/anegostudios/vssurvivalmod/blob/5578d8619c3f73e36997086bff26ca1b722c5c6e/BlockEntity/BEContainerDisplay.cs#L19) takes `BlockEntity` in `OnContainedInteractStart`. ARL 3.2.0 uses the older signatures. A test can call its variant helper directly even when the game cannot load the mod, so the suite checks the mod loader and Atlas assembly verification as well.

## Coverage checklist

Checks mark the implemented scenarios. The results below distinguish server versions.

1. [x] **Equipment lifecycle.** Real character slots, duplicate dirty notifications, transfer of equipped boots between players, main-hand item swaps, offhand and restoration.
2. [x] **Persistence.** Keep a second player online during disconnect, compare the rejoined player's remaining time, verify death and revival, then restore a saved effect across a server restart.
3. [x] **Item storage.** Split and merge matching doses, reject unequal charges, then check the chest contents, charges and deadline after restart. Move a timed falx coating from the chest into the active slot and back, checking the wearer bonus both ways.
4. [x] **Combat.** Switch the Atlas player from creative to survival and call the real server damage path with controlled damage sources. Check immunity, resistance, flat mitigation, projectile charges and cooldown. Equip three coated chain pieces so every possible vanilla hit location has a deflector. Match the single charge spent to the piece that lost durability.
5. [x] **Area emitters.** Place overlapping cuboid and column emitters, vary altitude, test a living creature, move two players through a vanilla room and remove the sources while occupied.
6. [x] **Synchronization.** Capture private hunter outlines and screen effects, nearby particle messages and the final cleared HUD snapshot. Verify the observer receives only intended effects. The first private highlight using spawn groups sends the type table once to its viewer. Removing and reapplying the effect reuses the table.
7. [x] **Uninstall.** Disable Aura in the disposable world, verify online cleanup, restart, resume and inspect previously offline effects, gear, storage and blocks.
8. [x] **Temporal stability.** Apply a drain effect to a connected player, change its watched input and run the server’s stability tick with controlled velocities. Check increased loss, unchanged recovery and the original loss rate after removal.

The suite invokes `/auratest start automatic` and checks all 11 provider cases as a group. It reads the same embedded presets as the provider. Keep [AuraTestProvider](AuraTestProvider.md) for individual retries and human observations.

The [sneaking scenario](../integration/Network.cs) changes a connected player's server controls in place. It checks suppression while standing, private hunter vision packets on crouch, removal on standing and reuse of the original instance on a second crouch. It also checks that the observer receives no outline data. Use the [live command](DEVELOPERS.md#inline-testing) to verify client input and rendering.

The [armor fixture](../integration/Armor.cs) uses chain armor items on 1.22.8. The 1.23.0-pre.5 test creates finished head, body and leg pieces through the game’s `ICombinedWearable.StoreBits` API. It gives each piece one occupied location with padding and chain. The test verifies that Aura rejects a coating on the loose chain before it coats the finished piece. Vanilla pre.5 fully blocks a tier-zero attack against protected slots. That hit costs armor wear and zero charges. The next attack uses tier one so some damage reaches deflection. This exercises the real wearer and damage hooks. Crafting interactions and rendering still need a client.

The [effect count scenario](../integration/Scenarios.cs) gives two players independent marks. It checks the first player's walking speed with zero, one and two active stacks, then waits for the timed mark's stat contribution to be removed. It disables and restores the permanent mark and verifies that the dependent bonus keeps its instance ID.

The [combat scenario](../integration/WorldCases.cs) loads the [Last chance example](../examples/specs/last-chance.json) directly. It deals ten more points of damage than the player's remaining HP and checks survival at 1 HP and removal of the spent effect.

[`C_ArrowBreakage`](../integration/WorldCases.cs) fires a vanilla simple bow using three flint arrows. It checks the actual projectile's `DropOnImpactChance` after launch. Survival starts at 75%, reaches 90% with the shooter and stack bonuses, then drops to 80% after the shooter bonus is removed. This catches lost stack data when taking one arrow from a stack and repeated application across server spawn and load events.

The [host operation scenario](../integration/Scenarios.cs) runs the [sample provider operations](../examples/HostOperations.cs) under the `auratestprovider` domain. It checks per-stack inputs, cloning and independent removal, then places a station and verifies that a timed rate multiplier returns to baseline. Use Aura RC.10 and AuraTestProvider 0.1.21 together for this scenario.

The [provider event scenario](../integration/Network.cs) delivers lethal damage from a hacked bronze locust to a rooster. It verifies the owner's UID, capped HP loss, one global hit, the same scoped hit and one death. It then checks a private entity layer, a different public layer and a timed custom layer on a placed block. These tests exercise Aura's API. They do not load Prosequor Classes or award XP.

The [presentation tests](../tests/PresentationProviderTests.cs) exercise handler lifetime, value changes, faults and range using a simulated client context. Atlas can check server packets and storage. Confirm actual rendering and audio in a graphics client.

## Results

### RC.10

On December 31, 2026, the remote Linux x64 host tested Aura 1.0.0-rc.10 with AuraTestProvider 0.1.21. The Aura ZIP in each Atlas output folder matched the [runtime checksum](Release.md#release-candidate).

| Server | Portable checks passed | Focused Atlas scenarios passed |
|---|---:|---:|
| Stock 1.22.8 | 2,204 | 6/6 |
| Stratum 1.22.8-stratum.1 | 2,204 | 6/6 |
| Stock 1.23.0-rc.1 | 2,212 | 6/6 |

The six scenarios covered all 11 automatic provider checks, arrow breakage, private highlights and voice packets, area membership, filtered kill credit and room emitters. All three servers stopped cleanly. RC.1 logged two slow ticks. Stratum logged one slow tick and its existing warnings for the climbing, ground movement and stepping transpilers. Its metrics pipe started successfully.

An additional portable run on 1.23.0-pre.5 passed 2,212 checks before that preview was retired. Use the latest 1.23 build for future preview checks. The offline Designer passed with eight instruments, 13 responses, 102 examples, 149 invalid fixtures and 43 operations. These checks do not cover graphics or audio playback in a game client.

### RC.9

On December 30, 2026, the remote Linux x64 host ran the portable checks, the offline Designer test and five focused Atlas scenarios per server. All three staged copies of `aura_1.0.0-rc.9.zip` matched the [release checksum](Release.md#release-candidate). Each Atlas run used AuraTestProvider 0.1.20.

| Server | Portable checks passed | Focused Atlas scenarios passed |
|---|---:|---:|
| Stock 1.22.8 | 2,199 | 5/5 |
| Stratum 1.22.8-stratum.1 | 2,199 | 5/5 |
| Stock 1.23.0-pre.5 | 2,207 | 5/5 |

The scenarios covered the 11 automatic provider cases, arrow breakage on launch, private highlights and voice packets, area membership and filtered kill credit. The offline Designer passed with 102 examples, 149 invalid fixtures and 43 operations. Listening to the voices and inspecting the rendered highlights still require a game client.

An earlier preview run timed out during player login, and an earlier Stratum run passed its assertions but exceeded the shutdown timeout. All three servers stopped cleanly in the sequential reruns. The logs still showed slow ticks, Stratum's existing movement transpiler warnings and the preview's unresolved `claytile-fired-plainaged-grey` asset.

### Arrow breakage after RC.8

On December 28, 2026, the same development ZIP (SHA-256 prefix `4747101c9c5c`) passed the portable checks and two focused Atlas scenarios on Linux x64. `A_BootAndProviderAutomatic` ran all 11 provider cases. `C_ArrowBreakage` verified the launch probabilities directly, without estimating the result from random hits.

| Server | Portable checks passed | Focused Atlas scenarios passed |
|---|---:|---:|
| Stock 1.22.8 | 2,154 | 2/2 |
| Stratum 1.22.8-stratum.1 | 2,154 | 2/2 |
| Stock 1.23.0-pre.5 | 2,162 | 2/2 |

All three runs reported slow ticks during startup or the test sequence. Stratum also logged the restricted metrics pipe and existing movement transpiler warnings. The preview logged the unresolved `claytile-fired-plainaged-grey` asset. The tooltip text passed its formatting test. Visual inspection in a game client remains open.

### Watched entity filters after RC.8

On December 28, 2026, the development build passed all 17 scenarios on Stratum 1.22.8-stratum.1 and stock 1.23.0-pre.5. Stock 1.22.8 initially passed 16 of 17. The private snapshot test attached the health condition to the silhouette layer and expected it on the vegetation layer. After selecting the vegetation layer explicitly, all four stock reruns passed, covering startup, private snapshots, areas and filtered kill credit. The mod binary was unchanged. These checks cover packet contents and server behavior. Actual outlines still require a graphical client.

### RC.8

The [1.0.0-rc.8 runtime](Release.md#release-candidate) and AuraTestProvider 0.1.19 passed all 51 server scenarios on Linux x64. All three runs used the same ZIP. The preview used the [Windows server package with Linux native libraries](#running-the-windows-pre5-server-on-linux-x64).

| Server | Portable checks passed | Atlas scenarios passed |
|---|---:|---:|
| Stratum 1.22.8-stratum.1 | 2,112 | 17/17 |
| Stock 1.22.8 | 2,112 | 17/17 |
| 1.23.0-pre.5 | 2,120 | 17/17 |

This includes all 11 automatic provider cases within the startup scenario, active effect counts, a consumable charm, movement conditions, custom host operations, combat attribution, presentation packets and restoration across restarts. Stratum logged a local metrics pipe permission warning. The pre.5 game assets again referenced the unresolved `claytile-fired-plainaged-grey` in `survival/itemtypes/meta/stackrandomizer.json`. Both servers completed their suites. The [live checklist](checklist1.0.md#step-10-live-verification) still covers graphical clients and native Windows runs.

### Combat observers and provider presentations after RC.7

On December 27, 2026 the following Linux x64 runs used the same Aura development archive (SHA-256 prefix `934cce4a2234`) and AuraTestProvider DLL (`af9f77f8fe40`). The pre.5 run used Windows server assemblies with stock 1.22.8 Linux native libraries. The two focused Atlas scenarios were `A_BootAndProviderAutomatic` and `C_ProviderEvents`.

| Target | Functional checks passed | Focused Atlas scenarios passed |
| --- | ---: | ---: |
| Stratum 1.22.8-stratum.1 | 2,112 | 2/2 |
| Stock 1.22.8 | 2,112 | 2/2 |
| 1.23.0-pre.5 | 2,120 | 2/2 |

During an earlier run alongside compilation, the stock server reported the automatic 300 ms speed bonus still active at the expiry check. The new event scenario passed during that run. A separate rerun on the final build passed both scenarios without changing the expiry test or scheduler. The cause of the earlier failure is unconfirmed.

### Custom item and block operations after RC.7

On December 27, 2026 both focused scenarios passed on all three Linux x64 runs. The same development builds of Aura and AuraTestProvider were staged for every run. Their SHA-256 prefixes are `362a59fe1c04` and `235f56a50ad8`, respectively. The pre.5 run used Windows server assemblies with the stock 1.22.8 Linux native libraries.

| Target | Functional checks passed | Atlas boot and host operations |
| --- | ---: | ---: |
| Stratum 1.22.8-stratum.1 | 2,080 | 2/2 |
| Stock 1.22.8 | 2,080 | 2/2 |
| 1.23.0-pre.5 | 2,088 | 2/2 |

The [functional tests](../tests/HostOperationTests.cs) also cover callback ordering, item suppression and wear, a missing provider, block serialization, unloading and reactivation. The Atlas runs exercised the two scenarios above. Client rendering was outside these runs.

### Item consumption after RC.7

On December 27, 2026 the development ZIP with SHA-256 beginning `1b75e64f6de6` passed both focused Atlas scenarios on Stratum 1.22.8-stratum.1, stock 1.22.8 and 1.23.0-pre.5 on Linux x64. These runs covered provider startup and combat. They used AuraTestProvider 0.1.18.

The combat scenario attaches the [Last chance charm](../examples/specs/last-chance-charm.json) to a stack of two sticks in a real hotbar slot. Two consecutive overkill hits leave the player alive at 1 HP each time. The first hit leaves the original stack with one item. The second empties the slot. The [functional tests](../tests/HostConsumptionTests.cs) also cover unsuccessful rolls, cooldowns across re-equipping, slot replacement, equipped and held deflection, tooltip and HUD quantities, and removal of sibling grants.

### Effect counts and Last chance after RC.7

On December 27, 2026 the Linux x64 runs used AuraTestProvider 0.1.18 and the same development ZIP on all three servers. Its SHA-256 begins with `2df3afcfc2ee`. The development ZIP retains RC.7 metadata and includes the movement changes below.

| Target | Functional checks passed | Atlas scenarios passed |
| --- | ---: | ---: |
| Stratum 1.22.8-stratum.1 | 2,033 | 15/15 |
| Stock 1.22.8 | 2,033 | 15/15 |
| 1.23.0-pre.5 | 2,041 | 15/15 |

The [effect count](EffectTypes.md#effect-counts) scenario and [one-charge death prevention](Reactions.md#preventing-death-from-damage) example passed on all three servers. Stack queries exclude elapsed deadlines before the scheduled callback removes the corresponding bonus. To check a stat after natural expiry, wait for that callback's observable result. The combat test embeds the JSON in the test assembly because Atlas can set the base directory to the game installation.

The Stratum metrics pipe warning and the pre.5 vanilla clay tile error appeared again. These tests cover server logic. They do not exercise live client rendering.

### Movement conditions after RC.7

The development build adds the sneaking test to the shared multiplayer world. On December 27, 2026 the functional runner and Atlas used the same Aura DLL on Linux x64. The packaged IMM help text was updated separately. Atlas used AuraTestProvider 0.1.18.

| Target | Functional checks passed | Atlas scenarios passed |
| --- | ---: | ---: |
| Stratum 1.22.8-stratum.1 | 1,998 | 14/14 |
| Stock 1.22.8 | 1,998 | 14/14 |
| 1.23.0-pre.5 | 2,006 | 14/14 |

All 42 scenarios passed. The same Stratum metrics pipe warning and pre.5 vanilla clay tile error observed during RC.7 testing appeared again. Live client input and rendering remain unverified.

### RC.7

On December 27, 2026, the same [Aura 1.0.0-rc.7 runtime](Release.md#release-candidate) and AuraTestProvider 0.1.18 passed all 39 Atlas scenarios on Linux x64. Each run includes 12 scenarios sharing a world across two restarts and a separate survival world for the stability meter. The first multiplayer scenario includes 11 automatic provider checks.

| Target | Functional checks passed | Atlas scenarios passed |
| --- | ---: | ---: |
| Stock 1.22.8 | 1,955 | 13/13 |
| Stratum 1.22.8-stratum.1 | 1,955 | 13/13 |
| 1.23.0-pre.5 | 1,963 | 13/13 |

Stratum logged a permissions warning for its local metrics pipe. The pre.5 server again reported the unresolved vanilla item `claytile-fired-plainaged-grey`. Both runs completed. The preview used the [Linux native libraries](#running-the-windows-pre5-server-on-linux-x64) described above. Native Windows and live client checks remain open.

### Temporal stability after RC.6

On December 27, 2026, the [targeted survival scenario](../integration/TemporalStability.cs) passed on stock 1.22.8, Stratum 1.22.8-stratum.1 and 1.23.0-pre.5. At a fixed negative velocity, the player lost 1 percentage point at baseline, 1.5 at half exposure, 2 at full exposure and 1 after removal. Positive velocity restored the same 4 percentage points during the effect. The functional runner passed 1,955, 1,955 and 1,963 checks respectively.

### Map visibility after RC.6

On December 27, 2026, the development build with the optional `map` part passed all 12 scenarios on each of stock 1.22.8, Stratum 1.22.8-stratum.1 and 1.23.0-pre.5. Atlas captured the marker updates for both players. The [live map check](Compatibility.md#additional-live-checks) covers the rendered marker and hover name.

### Entity filters after RC.6

On December 27, 2026, the development build with [entity filters](Reactions.md#entity-filters) passed all 11 scenarios on each of stock 1.22.8, Stratum 1.22.8-stratum.1 and 1.23.0-pre.5. Atlas verified private spawn group synchronization, reuse and the filtered ward and kill rewards. The first pre.5 attempt failed during SQLite initialization. The full run passed with the Linux libraries described above. Client outline colors still need a live check.

### RC.6

On December 27, 2026, Aura 1.0.0-rc.6 and AuraTestProvider 0.1.17 passed all 30 server scenarios with Atlas 0.17.0-rc.2. Each server loaded the same RC.6 runtime ZIP and provider ZIP. The 11 automatic provider checks are nested in the first scenario. The totals below count Atlas scenarios only.

| Target | Scenarios | Notes |
| --- | ---: | --- |
| Stock 1.22.8 | 10/10 | Linux x64. |
| Stratum 1.22.8-stratum.1 | 10/10 | Linux x64. Local metrics pipe access was denied during the run. |
| 1.23.0-pre.5 | 10/10 | Windows server assemblies and assets on Linux x64 with native libraries from stock Linux 1.22.8. |

The pre.5 server logged an unresolved `claytile-fired-plainaged-grey` item from the game's `survival/itemtypes/meta/stackrandomizer.json`. This was a nonfatal startup error. The results cover the scenarios above. A native Windows run and client checks remain open.

## Scenario order

| Scenarios | Setup and assertions |
| --- | --- |
| [A and B](../integration/Scenarios.cs) | Join two players, run the automatic group through player chat and test gear transfer and hand changes. |
| [C host operations](../integration/Scenarios.cs) | Query custom values on two independent stacks and a placed workstation with a timed modifier. |
| [C arrow breakage](../integration/WorldCases.cs) | Fire a bow and compare ordinary arrows with crafted arrows, with and without a shooter bonus. |
| [C provider events](../integration/Network.cs) | Check hacked locust damage and death attribution, scoped callbacks, presentation audience separation and expiry on a station. |
| [C](../integration/Network.cs) | Compare the actual private and nearby packets, verify a cleared snapshot on removal and check vanilla map tracking from both players' perspectives. |
| [D to G](../integration/WorldCases.cs) | Run area, room, filtered kill, damage, disconnect and death scenarios. Verify that time advances for the server while the offline player's timer pauses. |
| [H to J](../integration/Persistence.cs) | Place a chest and a storage block. Disconnect both players before each restart. Check the original save after each restart, including cleanup of old storage records on first access. |
| [Temporal stability](../integration/TemporalStability.cs) | Start a separate `surviveandbuild` world. Vanilla omits the meter in Atlas’s default creative world. Feed known velocities into the connected player's meter and verify the actual gain and loss. |

The [map visibility scenario](../integration/Network.cs) reads vanilla `remoteplayertracker` packets on two connections. It checks that `tag` leaves the marker visible, two `map` sources keep it hidden until the last removal, and the wearer keeps receiving position updates. It also checks that the server's `mapHideOtherPlayers` setting can prevent the marker from returning.

The [ward fixture](../integration/fixtures/aurafixture/assets/aurafixture/blocktypes/ward.json) selects hostile creatures and excludes the `animal` tag. The server spawns a marked rooster, wolf and drifter plus an unmarked drifter. Only the marked drifter should receive the grant. Clearing and restoring its watched `atlasMarked` flag must withdraw and restore the grant. Killing the rooster, wolf and unmarked drifter must leave three charges on the player's `onKill` effect. Killing the marked drifter should immediately spend one charge and revoke the grant.

The [private snapshot scenario](../integration/Network.cs) checks that the hunter receives a vegetation layer with a health condition and the observer receives no highlights. Verify the actual outline in a graphical client using [wounded animals](../examples/specs/wounded-animals.json). Damage one of two nearby animals of the same type to half health, leave the other healthy, then heal the first above half. Only the injured animal should gain an outline, which should clear after the update reaches the client and the next scan runs.

The storage block belongs to a small [content fixture](../integration/fixtures/aurafixture/modinfo.json). The uninstall scenario runs only inside an Atlas world. It uses the real uninstall command and keeps the library installed so the next boot can verify that the disabled state survived. Removing the ZIP and trying the saved world without Aura remains a separate release check.

## Live checks

Atlas receives server messages through simulated connections. It cannot confirm what the General tab displays, whether a shader compiled, how an animation looks, whether audio plays or whether the client predicts movement correctly. Test real hotbar scrolling separately from swapping a stack into the active slot. Use the live combat cases to confirm projectile flight, collisions and tooltips.

For [hunter vision by group](../examples/specs/hunter-groups.json), have the viewer approach an adult wolf, an adult chicken and a fish in clear view within 50 blocks. Check red, yellow and green outlines respectively, with one HUD entry. Confirm that a second player sees no outlines. Reapply the same effect after removal, then reconnect and check again.

For each new Aura function, consider whether an integration check can catch an error that a simulated API misses. Prefer the functional suite for isolated calculations. Keep visual and input checks in the live plan.
