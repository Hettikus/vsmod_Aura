# Aura server integration tests

[Atlas](https://github.com/Pixnop/Atlas) hosts a real Vintage Story server in xUnit. The [suite](../integration/Scenarios.cs) runs the packaged Aura and AuraTestProvider ZIPs in disposable worlds. Atlas and the fixture mod stay outside the public Aura package. We pin Pixnop.Atlas.XUnit 0.17.0-rc.2 because 0.16.1 calls a missing network method when a simulated player joins 1.23.0-pre.5.

## Running the suite

Use .NET 10 SDK, Python 3.10+ and a complete server installation per target. The first run restores NuGet packages. Build the [release archives](Release.md) before testing local changes, including changes made without changing the version. Run from the repository root.

```sh
python3 -B integration/run.py /srv/vs/1.22.8 /srv/vs/stratum/server /srv/vs/1.23.0-pre.5
```

On Windows use PowerShell and substitute the installation directories.

```powershell
py -3 integration/run.py 'D:\VS\1.22.8' 'D:\VS\Stratum\server' 'D:\VS\1.23.0-pre.5'
```

A single installation is also sufficient. Each directory must contain the game binaries, libraries, Mods and assets. For Stratum, select the prepared server containing the patched libraries. Keep mod and game assets separate. Vintage Story may use an unrelated assets directory two levels above the installation. Use a clean test installation with no extra mods.

The runner stages the versioned archives from dist, compiles the same test sources separately for each game API, runs each target sequentially in a separate process and writes TRX results under `integration/obj/results` in argument order. Run the entire class. The scenarios share two connections and carry a world across restarts. A failure during setup can cause subsequent failures, so inspect the first failure and the server log path Atlas prints. Atlas seeds a scratch Stratum configuration with update checks and statistics reporting disabled. It leaves existing worlds and configuration files alone.

## Coverage checklist

Checks mark the implemented scenarios. The results below distinguish server versions.

1. [x] **Equipment lifecycle.** Real character slots, duplicate dirty notifications, transfer of equipped boots between players, main-hand item swaps, offhand and restoration.
2. [x] **Persistence.** Keep a second player online during disconnect, compare the rejoined player's remaining time, verify death and revival, then restore a saved effect across a server restart.
3. [x] **Item storage.** Split and merge matching doses, reject unequal charges, then check the chest contents, charges and deadline after restart. Move a timed falx coating from the chest into the active slot and back, checking the wearer bonus both ways.
4. [x] **Combat.** Switch the Atlas player from creative to survival and call the real server damage path with controlled damage sources. Check immunity, resistance, flat mitigation, projectile charges and cooldown. Equip three coated chain pieces so every possible vanilla hit location has a deflector. Match the single charge spent to the piece that lost durability.
5. [x] **Area emitters.** Place overlapping cuboid and column emitters, vary altitude, test a living creature, move two players through a vanilla room and remove the sources while occupied.
6. [x] **Synchronization.** Capture private hunter outlines and screen effects, nearby particle messages and the final cleared HUD snapshot. Verify the observer receives only intended effects.
7. [x] **Uninstall.** Disable Aura in the disposable world, verify online cleanup, restart, resume and inspect previously offline effects, gear, storage and blocks.

The suite invokes `/auratest start automatic` and checks all 11 provider cases as a group. It reads the same embedded presets as the provider. Keep [AuraTestProvider](AuraTestProvider.md) for individual retries and human observations.

The [armor fixture](../integration/Armor.cs) uses chain armor items on 1.22.8. The 1.23.0-pre.5 test creates finished head, body and leg pieces through the game’s `ICombinedWearable.StoreBits` API. It gives each piece one occupied location with padding and chain. The test verifies that Aura rejects a coating on the loose chain before it coats the finished piece. Vanilla pre.5 fully blocks a tier-zero attack against protected slots. That hit costs armor wear and zero charges. The next attack uses tier one so some damage reaches deflection. This exercises the real wearer and damage hooks. Crafting interactions and rendering still need a client.

## Results

On December 27, 2026, Aura 1.0.0-rc.6 and AuraTestProvider 0.1.17 passed all 30 server scenarios with Atlas 0.17.0-rc.2. Each server loaded the [same runtime ZIP](Release.md#release-candidate) and the same provider ZIP. The 11 automatic provider checks are nested in the first scenario. The totals below count Atlas scenarios only.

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
| [C](../integration/Network.cs) | Compare the actual private and nearby packets. Removing the effect must send a cleared snapshot. |
| [D to G](../integration/WorldCases.cs) | Run area, room, damage, disconnect and death scenarios. Verify that time advances for the server while the offline player's timer pauses. |
| [H to J](../integration/Persistence.cs) | Place a chest and a storage block. Disconnect both players before each restart. Check the original save after each restart, including cleanup of old storage records on first access. |

The storage block belongs to a small [content fixture](../integration/fixtures/aurafixture/modinfo.json). The uninstall scenario runs only inside an Atlas world. It uses the real uninstall command and keeps the library installed so the next boot can verify that the disabled state survived. Removing the ZIP and trying the saved world without Aura remains a separate release check.

## Live checks

Atlas receives server messages through simulated connections. It cannot confirm what the General tab displays, whether a shader compiled, how an animation looks, whether audio plays or whether the client predicts movement correctly. Test real hotbar scrolling separately from swapping a stack into the active slot. Use the live combat cases to confirm projectile flight, collisions and tooltips.

For each new Aura function, consider whether an integration check can catch an error that a simulated API misses. Prefer the functional suite for isolated calculations. Keep visual and input checks in the live plan.
