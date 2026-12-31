# Testing Aura with AuraTestProvider

The [Atlas integration suite](Atlas.md) runs the automatic group and additional server scenarios. Use this guide for manual checks and individual retries.

Use this guide for **Aura 1.0.0-rc.10** and **AuraTestProvider 0.1.21**. Run a separate session on each game version, **Vintage Story 1.22.8** and **1.23.0-rc.1**. Keep the server and clients on the same game version.

**Use a disposable Survival world and test characters.** Tests can kill or teleport a character, change health, nutrition or stability, and grant character selection. Resetting the test session cannot undo those changes.

## Install and run the first check

1. Extract the outer test kit once. Leave `aura_1.0.0-rc.10.zip` and `auratestprovider_0.1.21.zip` zipped.
2. With the game and server stopped, copy **both ZIPs** to the server's data directory under `Mods` and to each client's `Mods` directory. Remove duplicate versions. The usual client folders are `%APPDATA%\VintagestoryData\Mods` on Windows and `~/.config/VintagestoryData/Mods` on Linux. A custom `--dataPath` overrides the default.
3. Start with just Aura and the provider. Look for `[AuraTest] Ready with 55 presets` in the server log. Use the server console for the first check, or run it in chat with the `auraadmin` privilege. Aura's separate `EnableTestingCommands` switch can stay off.
4. Enter these commands one at a time. Wait for the expiry check to finish before asking for status.

```text
/auratest list
/auratest start automatic
/auratest status
/auratest report
```

A fresh session should finish with **11 Passed**. If the server pauses when empty, join the world to let the timer advance. Results accumulate until reset. You can run this group on a dedicated server without a second player.

The checks validate the preset catalog, exercise a custom operation, verify preview isolation, stacking, resistance, immunity, charge spending, coating wear, grant updates, duration edits and expiry. They use isolated objects on the server. Catalog validation checks the specifications and test item and block codes. You'll need the live tests below to check rendering, actual equipment changes and multiplayer behavior.

## Check multiplayer chat

While the provider is idle, run these commands individually in General chat as an administrator. Keep an earlier message in view so you can check that it remains in the scrollback.

1. `/auratest list` should show all ten groups. The four groups requiring another player show `[partner]`. Supply the online player's name without brackets when starting one.
2. `/auratest status` should show `Idle.` and the session summary.
3. `/auratest next` should show `No active test.` and the full command help. **Only do this while idle.** During a test this command skips a step.
4. `/aura list` should show your effects or an empty result message.

If a reply is missing or General loses earlier lines, record which command triggered it and check `client-main.log` at that time. A successful server report confirms execution but cannot verify chat rendering.

## Prepare the players

- **Player A** has `auraadmin`, starts each live group from chat and records manual results. **Player B** is an ordinary player. Replace `PlayerB` in commands with B's online name. B follows chat prompts and reports observations to A.
- Use empty footwear, body armor and offhand slots, an empty selected hotbar slot and several free inventory slots. Keep both players free of other speed modifiers. Both can run `/aura list` to check their own statuses.
- Enable PvP for combat. Prepare a bow, weak arrows, an empty chest, a two-block ledge, a ladder, rough and smooth walls, an anvil, hammer and workable ingot. Find a small room with a door and a dark area.
- Leave polling, stepping, climbing and action speed enabled in the server's `ModConfig/aura-server.json`. Enable the HUD, tooltips and active visuals on both clients. Install Integrated Mod Manager (IMM) for the preferences check. Record the server distribution and any extra mods for each run.

## How to advance

One group runs at a time across the world. The server advances after a result and removes the current test effects and issued items it can reach. **Wait for the prompt before taking the next action.** A new case may start immediately.

| Mode | What to do |
| --- | --- |
| Automatic | Wait for the server to check the result. |
| Guided | Follow the chat instructions. The server checks the current state about every 400 ms. Leave items in place until the prompt changes. |
| Manual | Verify the result yourself, ask B where relevant, then use `/auratest pass` or `/auratest fail <reason>`. |

| Command | Purpose |
| --- | --- |
| `/auratest status` | Repeat the current prompt or show totals when idle. |
| `/auratest repeat` | Record a retry and restart the current case with fresh test items or effects. Instant effects can apply again. |
| `/auratest fail B saw my screen overlay` | Record what went wrong and advance. Use this if a guided check stalls. |
| `/auratest next` | Skip the current case. It will be recorded as skipped. |
| `/auratest start equipment/offhand` | Run just one case while idle. Find case names with `/auratest list`. |
| `/auratest start combat/armor PlayerB` | Run just one two-player case. |
| `/auratest report` | Write the current text and JSON reports, including any active prompt. |
| `/auratest reset` | Cancel the active case, export results and start a fresh journal. |

## Live tests in recommended order

Run each command after the previous group finishes. A complete first pass has **38 results** across ten groups, including the 11 automatic checks. Check the outcomes individually. Retries and skips also create records.

### 1. Equipment

```text
/auratest start equipment
```

1. Equip the issued boots. Wait for the +0.20 walking speed check, then remove them.
2. Select the issued iron falx, wait for +0.10, then switch away. Inspect its +2 attack power separately.
3. Put the issued stick in the offhand, wait for +0.10, then remove it. Each bonus should appear once and fully clear.
4. Split four issued sticks into two stacks of two. Wait for confirmation, then merge them. Each stack should retain three charges.
5. Try to merge the two new sticks. They should stay separate with two and three charges respectively. Record the manual result.

### 2. Transfer between players

```text
/auratest start transfer PlayerB
```

A equips the boots and waits for confirmation. A removes them and gives them to B. B waits for the equip prompt, then puts them on. A should return to baseline and B should gain exactly one +0.20 bonus. The test also compares the stored specification.

### 3. Persistence

```text
/auratest start persistence
```

1. A disconnects for at least **60 seconds** while the server remains running, then rejoins. Keep B online. Avoid incoming projectiles during both timer checks.
2. Once the restart prompt appears, save, stop the server cleanly, restart it with the same world and mods, then rejoin. Use `/auratest status` to resume. Both checks expect the same instance and five charges, with the remaining timer within three seconds of its saved value.
3. Store valuables, die and respawn. Only the effect marked to persist through death should resume.
4. Put the issued stick in a chest. Wait for the retrieval prompt after ten seconds. Retrieve it and check the deadline and three charges. The server detects absence from inventory and the returned item. You verify that it actually stayed in the chest.

### 4. Synchronization

```text
/auratest start synchronization PlayerB
```

Stand together in darkness before starting. The server verifies +0.20 speed on A and +0.10 on B, with separate effect codes. Then record each manual observation.

- Both players should see light around A. Only A should get the light status.
- Both should see the particle ring around A. Only A should see the golden vignette. B should leave and return within the 30-second effect. Check that the ring resumes without duplicates.
- Stand a few blocks apart with continuous effects enabled on both clients. Both players should see pale blue cubes burst around A immediately and then every 3 seconds for 20 seconds. Only A should see frost and blue screen edges once at the start. The particles repeat locally on each client, so their timing can differ slightly. Use `/auratest repeat` to replay the screen effects.

To run only the frost test, use `/auratest start synchronization/frost PlayerB` while idle. Replace `PlayerB` with the observer’s online name.

### 5. Area emitters

```text
/auratest start area
```

For each beacon, A places the supplied block, enters its area, leaves, returns and breaks the beacon while inside. Wait for each prompt. The +0.10 walking speed grant should appear, disappear, return, then disappear on removal. Stay close enough to keep the beacon loaded.

| Beacon | Where to test |
| --- | --- |
| Cuboid | Move beyond four blocks horizontally or two vertically from the beacon. |
| Column | Change elevation while staying inside, then move beyond four blocks horizontally. Height alone should have no effect. |
| Room | Place it on the floor with air above. Use a small room that vanilla detects. Walk out and close the door, then return. Open rooms within vanilla bounds are allowed. |

The beacons target players and living creatures. The guided check follows A only. B can independently cross the boundary to check that each player loses the bonus at the correct time.

### 6. Movement and smithing

```text
/auratest start movement
```

Record each case manually. Compare against an unmodified attempt. Step onto a two-block ledge, climb a ladder and then a rough wall using forward and jump, try an excluded smooth wall, and test a short drop onto level ground. Expect faster stepping, working ladders, no smooth-wall climbing and slower descent. Have B watch for position corrections. For smithing, confirm that both the hammer animation and actual progress accelerate at 1.5×.

### 7. Combat

**Armor presets on 1.23.** Provider 0.1.21 uses the old body armor item codes for `armor`, `quiet-armor` and `flexibility`. On 1.23.0-pre.5 and 1.23.0-rc.1 these items have the `ArmorBitStats` behavior and Aura excludes them from coating. Use the [Atlas armor test](Atlas.md) for server-side deflection and wear on finished combined armor. The live armor presets need to be updated separately.

```text
/auratest start combat PlayerB
```

1. B waits for A's signal, then fires **one** weak arrow at A. The server checks that charges fall from five to four, cooldown starts and A has no net HP loss.
2. A equips the issued body armor. B shoots again, one projectile at a time. Only hits resolved against that piece count. Check wear and the tooltip after each qualifying hit. The coating should disappear after three attempts. Record the result manually.
3. Compare a controlled fire hit against an equivalent baseline without the effect. The preset reduces Fire, Heat and Lava by 75% for 60 seconds. Record the result manually.

### 8. Permissions and preferences

```text
/auratest start administration PlayerB
```

B tries `/auratest status` and `/aura preview held`. Both should be denied. B should still be able to inspect personal effects with `/aura list`. Then choose different HUD preferences on the two clients using IMM. Save, reconnect and verify that each client kept its own choices. Verify any server setting changes separately after restarting.

### 9. Longer play session

```text
/auratest start stability
```

Play normally with both clients, reconnect and inspect the server and client logs. Look for exceptions, stale bonuses and duplicate HUD entries. Record the result manually. This case records your observation without measuring performance.

## Try a single preset

Use `/auratest presets` for the names. While idle, run one example, observe it and record a manual result.

```text
/auratest preset active-halo
/auratest pass
```

Run `/auratest preset hunter-vision` near wild and bred animals. For 60 seconds expect orange silhouettes through walls under 10 blocks, gold outlines through tall grass from 10 to under 30 and pale outlines only on exposed parts from 30 to under 50. Walk across each boundary. Bred animals (generation 1+) should stay unmarked. Verify a second client sees nothing. Hide the HUD, resize, reload shaders and try the two client highlight controls in IMM. Look for misplaced shapes and any changes to normal world rendering after expiry.

Run `/auratest preset hunter-pulse` separately. At 20 blocks a concealed wild animal should appear after one second, fade out after three seconds of visibility and reappear eight seconds after the first reveal. Move it into full view and verify that the silhouette disappears. See [creature highlights](VisualsandSound.md#creature-highlights).

Run `/auratest preset trail-rider` in survival. Compare soil, a stone road and deep snow before and during the 60-second effect. Expect ordinary soil speed, 20% above the usual road speed and half the usual snow penalty. Repeat on a ridden elk at a fixed gait. Dismount, swap drivers and let the effect expire. Check that the bonus follows the driver, passengers add nothing and the observer sees smooth travel. See [terrain filters](EffectTypes.md#terrain-dependent-movement).

Run `/auratest preset screen-shaders` with IMM screen effects and continuous playback enabled. Expect 3.5 seconds of vanilla frost and ten seconds of gentle world ripples with a 5% walking speed penalty. Check that the HUD stays sharp and another player sees neither shader. Hide the HUD, resize the window and reload shaders during separate runs. Watch for stuck frost, distorted menus or a missing scene. After expiry check the normal world view and movement. For details see [shader testing and troubleshooting](VisualsandSound.md#fullscreen-shaders).

Run `/auratest preset animation-rage` with idle hands and a second observer nearby. Expect one rage gesture and one stag roar, followed by silent cough gestures at 5, 10 and 15 seconds. The 20-second status also adds 0.1 melee weapon damage multiplier. Try first person, third person and a hidden HUD. Listen for duplicated audio. Repeat while using an item to test skipped gestures. Stop the run, then check for stray sounds or motion. See [animation cues](VisualsandSound.md#character-animations).

Run `/auratest preset partial-antidote` with no other speed modifiers. It applies the provider's 60-second poison and immediately reduces strength by 50% and remaining time by 25%. Expect a 10% walking penalty and about 45 seconds remaining. Check that the poison stays on the HUD until expiry and walking speed then returns to normal. Record the result with `/auratest pass` or `/auratest fail <reason>`.

For [gradual body temperature changes](EffectTypes.md#gradual-body-temperature), use `/auratest preset body-warming` on a cold character. Expect up to +0.25 °C every five seconds for one minute, stopping at normal temperature. On a warmer character use `/auratest preset body-cooling` to subtract up to 0.5 °C every five seconds for 30 seconds, stopping at 35 °C. Watch `bodyTemp.bodytemp` and account for environmental changes between pulses. Repeat with freeze protection to verify its floor.

For [temporal stability recovery](EffectTypes.md#temporal-stability-recovery), start below full stability in a stable location. Stay still and measure the gain over a fixed interval. Run `/auratest preset temporal-stability-recovery` and repeat before the meter fills. Expect 1.5 times the previous gain for 60 seconds, then the previous rate. Repeat with Prosequor and compare against its own baseline.

For [flat damage reduction](EffectTypes.md#flat-damage-reduction), compare a repeatable physical attack against an unarmored player before and after `/auratest preset damage-reduction`. During the next 60 seconds expect 2 HP less damage per eligible hit, down to zero. Repeat with armor and check that armor wear still occurs. Fire damage should stay unchanged.

For [drop aggro](EffectTypes.md#drop-aggro), let an enemy start chasing A within 20 blocks and have another enemy target B. While A is still being pursued, run `/auratest preset drop-aggro` as A. The first enemy should interrupt its pursuit. The second should continue. Break line of sight to help distinguish an interruption from immediate reacquisition. Repeat during a melee attack. With no matching task, expect `NoApplicableEffect` and no dose usage.

For a two-client visibility check, equip armor, clothing, a visible backpack and a held tool on A. Run `/auratest preset ghost-armor`. For 30 seconds B should see animated armor alone, with no overhead name. A should see the normal local model. Change helmets, switch hands and move out of tracking range and back. Check that the current outfit returns on expiration. Repeat with Player Model Lib and a custom model.

Try `boots`, `weapon`, `shield`, `armor`, `quiet-armor` or `flexibility` for issued gear. The other presets apply directly to A. The `sure-footed` preset requires `EnableEntityPropertyEffects`, which defaults to false. Use `/aura types` and `/aura patches` to diagnose unavailable operations. Some presets require environmental conditions or another source of damage to observe.

Run `/auratest preset heat-resist-hold` without tongs. A hot ingot should stay in a normal inventory slot and still trigger the vanilla heat check in the crafting grid. Record the result. For `/auratest preset heat-resist-craft`, use tongs to move the ingot into the grid if needed. The grid should allow hot ingredients, and ordinary slots should still enforce their usual restrictions without tongs. Test with an ingot hot enough to trigger the vanilla check.

To test `quiet-armor`, walk on a consistent surface in ordinary iron chain body armor with other armor removed. Confirm that you can hear the chain rattle. Run `/auratest preset quiet-armor`, equip the issued iron chain body armor (`game:armor-body-chain-iron`) and walk the same route. The chain rattle should disappear while ordinary footsteps remain audible. Switch back to the untreated piece to confirm the rattle returns before recording the result. If you cannot hear the untreated armor, use `/auratest next` to skip this check.

Take extra care with `recall-spawn`, `character-selection`, `protein-dose`, `flat-health`, `health-percent`, `stability-percent` and `oxygen-deprivation`. Removing a test effect cannot reverse a teleport, instant write or damage already taken.

## Collect results and clean up

1. Run `/auratest report`. Look under **the server data directory** in `AuraTestReports` for a matching `.txt` and `.json` pair. A completed group exports automatically. Exports update the same pair until reset.
2. Keep both files together with relevant excerpts from the server log and each affected client's `client-main.log`. Note the OS, test group, player roles, expected result and actual result. Reports contain player names, versions and any failure notes. Review before sharing.
3. Run `/auratest reset` while the participants are online. Return issued items from chests or the ground first. Cleanup covers participant inventories, provider effects and the tracked loaded beacon. Offline participant cleanup waits for login. Check for dropped items and unloaded beacons yourself.
4. Stop the server before removing the provider ZIP from server and clients. Discard the test world or restore your clean copy before switching versions. Aura itself can stay installed.
