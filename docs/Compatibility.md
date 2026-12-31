# Aura mod compatibility

## Supported game targets

Use one Aura build on Vintage Story 1.22.8 and 1.23.0-rc.1. The [test results](Atlas.md#results) identify the exact game versions used for each release candidate. Repeat gameplay checks before claiming support for a later 1.23 release. The published 1.22.7 and earlier 1.23 source links below explain API differences. See the [release checks](Release.md) for the actual test targets.

### Server and client synchronization

The server restores authoritative effects from entity attributes on load. Players also need the equipment and HUD reconciliation performed at readiness. Aura uses global events without requiring a behavior patch on every creature. The server reads the unpaused world clock when available and falls back to accumulating simulation time on older builds.

[HUD synchronization](../src/Hud/HudSync.cs) uses the typed `aura-status` channel on both targets. The server queues one private snapshot per changed player until the pending task runs. Clients update countdown displays locally between snapshots. Nearby cast packets, movement prediction and changes to physical properties have separate visibility and synchronization requirements. A private status can still produce publicly visible particles.

Aura runs on clients and servers. A gameplay provider may register its custom operation exclusively on the server. An icon or sound path does not transfer a file. Distribute provider art, audio and translations to clients that need them. See [visuals and audio](VisualsandSound.md).

### Equipment and armor

[Equipment tracking](../src/Storage/GearTimers.cs) resolves the current slots and checks changes to both hands, including a change in the selected hotbar slot. A negative active index can represent an offhand or skill slot. A skill slot does not count as a held tool. Mark changed slots dirty when modifying a stack directly. See [item activation](DEVELOPERS.md#item-activation).

Use the finished armor stack for durability, wearer grants and charges. Avoid targeting loose parts or the assembly stand. The 1.23 combined armor path requires its own wear hook. See the published implementation of [aggregate durability](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedWearable.cs#L114-L121) and [slot updates](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs#L127-L133). Check `/aura patches durability` and `/aura patches deflection` separately.

### Dropped and thrown item storage

Keep a spear's coating, charges and deadline on its persistent `ItemStack.Attributes` throughout its lifetime. The world entity carries the item. It does not need a second Aura behavior or a copy of the effect.

- **Dropped from inventory.** Read `EntityItem.Itemstack`. Pickup returns the contained stack in [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityItem.cs#L313-L341) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityItem.cs#L314-L342). Dropping ends held bonuses and spends no hit charge.
- **Thrown or stuck after a throw.** Read `IProjectile.ProjectileStack`. The base projectile serializes this stack and returns it on pickup in [1.22.7](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entities/EntityProjectileBase.cs#L85-L118) and [1.23.0-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entities/EntityProjectileBase.cs#L88-L121). This concerns item persistence only.
- **Recovered by any player.** Check the original Aura deadline and remaining charges before reactivating eligible effects. An inactive coating needs no ground polling. If the item is destroyed or despawns permanently, its item-bound effects leave with it.

Providers handle outgoing weapon identification and on-hit application. A provider that waits for `DidAttack` can miss the weapon if it breaks during that hit. Aura handles [incoming deflection](EffectTypes.md#hit-deflection) separately.

## Attribute Rendering Library

ARL stores per-stack variants in the `types` subtree. On 1.22.8 the [Atlas compatibility tests](Atlas.md#optional-mod-compatibility-tests) set a wood variant, add attack power to that stack, clone it and change the copy's wood. Removing the copy's modifier leaves both variants intact. `collectibleAttribute` reads the [shared definition](../src/Scaling/NumericInput.cs). Use the provider's API for a resolved variant value.

With ARL 3.2.0, startup can log `Stack empty` while scanning [HeldCommand](../src/Administration/Commands.cs). ARL's [attribute scanner](https://github.com/Craluminum-Mods/AttributeRenderingLibrary/blob/6f81b8182a4c1a2bf80a0faff120b7e527322a00/AttributeRenderingLibrary/HarmonyPatches/AttributeRedirectionPatch.cs#L28-L106) examines the command because it reads the collectible's attributes. The command dumps a complete JSON token. It needs none of ARL's per-key substitutions. Both inspection commands returned the expected JSON in the 1.22.8 runs. Treat other scanner warnings separately.

ARL 3.2.0 cannot load on 1.23.0-pre.5. See the [version results](Atlas.md#rc8-compatibility-results) for the affected interfaces.

## Player visibility and Player Model Lib

[Player model visibility](EffectTypes.md#player-visibility) is observer-side. The optional `map` part uses the vanilla server tracker independently of the model. Vanilla builds the skin and then attaches equipment. The client hides body faces before gear is attached, skips hidden slots during assembly, and applies named subtree filters to the final shape. A separate client patch group handles [Player Model Lib wearable assembly](https://github.com/Drathonix/vsmod_PlayerModelLib/blob/087d89e6bde6bb1999165f9c5dce3f5718140fdb/source/VanillaReplacementClass/WearablesTesselator.cs). PML is optional. The default functional checks use a wearable fixture. The [optional Atlas suite](Atlas.md#optional-mod-compatibility-tests) also exercises the installed PML wearable methods. Live rendering still needs a client.

Keep unknown slots visible. A model that combines clothing and skin in one texture cannot show those pixels independently of the skin. Mod authors can [register named subtrees](DEVELOPERS.md#registering-player-shape-parts) on the player shape. Independent renderers need separate integration.

## Live ARL and Player Model Lib checks

Use a disposable world, two clients, the same mod versions as the [Atlas run](Atlas.md#optional-mod-compatibility-tests) and [AuraTestProvider](AuraTestProvider.md) on the server. Record both client versions and keep their `client-main.log` files.

1. With an ARL content mod, prepare two items of the same type with different visible material variants. Put an Aura modifier on only one. Compare `/aura held attributes`, tooltips and appearance before and after swapping hands, dropping and picking up the items. Removing the modifier should leave each item's original variant intact. `/aura held collectible` reads the shared definition. Per-stack variants live on the stack.
2. Equip player A with armor, clothing, a visible backpack and a tool. Run `/auratest preset ghost-armor` as A. For 30 seconds B should see animated armor alone, without a name. A's own view should stay unchanged.
3. Change helmets, switch hands and move out of tracking range and back. On expiry B should see A's current outfit. Check for missing faces, shared textures changing on other players, duplicate meshes and thread errors. Repeat with a custom PML model and compare with the vanilla model.

## Additional live checks

These checks supplement the [guided multiplayer cases](AuraTestProvider.md). Record the game, loader, mod versions and actual outcome for each run. Keep each check on the same game version and use a disposable save.

| Case | Procedure | Expected result |
| --- | --- | --- |
| Player visibility | Run [ghost armor](AuraTestProvider.md) with two clients in vanilla and with Player Model Lib. Combine two different effects hiding the name. Test a custom wing element on a model with and without wings. | The observer sees the armor follow the player. The name returns after the last source ends. A missing element leaves other geometry alone. The local view remains unchanged. |
| Map visibility | Apply [map concealment](../examples/specs/hide-map.json) to one player. Check the observer's minimap, world map and hover text. Repeat with group members and overlap two sources. | Only the wearer keeps their own marker while concealed. The observer still sees the model and overhead tag. Normal map rules resume when the last source ends. |
| Missing provider | Apply a persistent custom operation. Save and stop. Remove only the provider from the test installation, then restart and inspect logs and unrelated effects. Restore the provider and reconnect. | An unknown operation can log a validation error. Its bonus stays inactive while unavailable. Other valid effects still restore. Check that the restored provider can resume eligible records without duplicate contributions. |
| Item ownership | Drop a coated item, then repeat with a thrown spear. Leave the chunk and have the second player recover it. | The original carrier loses the held bonus. The carried stack retains its charges and original deadline. |
| Private status | Use two client languages. Change the configured bars independently. Apply an effect tagged both `buff` and `debuff`. | Only the recipient sees the icon. It appears once in the first matching bar. The other player can still see permitted particles. |
| Clock | Apply a calendar duration, change calendar speed and apply another instance. Pause the world, resume and restart. | The first instance keeps its original simulation-time duration. The second uses the new conversion. Paused and stopped time do not spend either timer. |
| Clean uninstall | Put a coating in an unloaded chest and keep one player offline. Follow the [cleanup procedure](Server.md#removing-aura-from-a-world). Reinstall on the same disposable save before checking the old data. | Loaded contributions end. Invalidated records grant nothing on return. After `/aura resume`, fresh effects can be applied. |

## Dedicated server checks

Aura 0.5.76 was tested on Linux x64. See the [Windows x64 procedure](WindowsTests.md#stratum) to reproduce the checks. The two configurations used separate installations and test worlds. Both registered all 35 Aura operations on initial startup and restart. Player interaction and multiplayer synchronization remain part of [step 10](checklist1.0.md).

### Sample provider on 1.22.8

On Linux x64, a stock 1.22.8 server loaded Aura 0.5.77 and [Aura Sample](MinimalProvider.md) 0.1.0. The installed mod files matched the development ZIPs. The server reported `aurasample:stride Available`, installed all 19 patch groups, accepted the save command and shut down normally. The console correctly refused the player-only `/aurastride` command. The log showed two slow ticks around startup and command handling. This run checked registration. Player movement and HUD behavior still need a connected client.

### Stratum

On December 26, 2026 the maintainer reported that the [AuraTestProvider suite](AuraTestProvider.md) passed after retesting on **Stratum 1.22.8-stratum.1** with **Aura 0.5.91**. This covers the 11 automatic and 27 live cases, including stepping, climbing, fall gravity, smithing, combat and multiplayer synchronization. The original 0.1.13 provider report recorded 31 passes and seven failures. The passing retest was reported separately after the repeated frost burst was added in 0.1.14.

When updating either mod, fully exit Vintage Story on each client before replacing the ZIPs. In the first run the client had already loaded Aura 0.5.90. It rejected 0.5.91 with `Assembly with same name is already loaded` and logged an unregistered `aura-status` channel. Reconnecting left the client without Aura's movement and rendering hooks even though the server could run commands.

[Stratum 1.22.8-stratum.1](https://github.com/StratumServer/Stratum/releases/tag/v1.22.8-stratum.1) passed 1,484 functional checks against the prepared server's patched assemblies. The dedicated server reached `RunGame`, saved, stopped cleanly and reopened the same world. On both runs `/aura patches` reported 19 installed and zero failed. The sandbox denied access to Stratum's local metrics pipe. Both boots also logged a slow startup tick.

Stratum warns about the Harmony transpilers in `aura.climbing` and `aura.stepping`. The [release patches](https://github.com/StratumServer/Stratum/tree/v1.22.8-stratum.1/patches) show no direct change to Aura's three transpiler targets in 1.22.8. The [Block patch](https://github.com/StratumServer/Stratum/blob/v1.22.8-stratum.1/patches/VintagestoryApi/Common/Collectible/Block/Block.cs.patch) changes drop handling. Repeat the movement cases when changing Stratum builds.

### Vanilla 1.22.8 with Tungsten

[Tungsten 1.3.9](https://mods.vintagestory.at/show/mod/35001) was installed with default settings on a stock 1.22.8 server. Its [conflict detector](https://github.com/Zaldaryon/Tungsten/blob/v1.3.9/Core/PatchConflictDetector.cs) counts distinct Harmony owner IDs. It reports two prefixes on `CollectibleObject.DamageItem`. Both belong to [Aura](../src/Integration/GameHooks.cs). The deflection hook records the armor slot and the [durability hook](../src/Integration/DurabilityHooks.cs) modifies the wear amount. Neither prefix returns a decision to skip vanilla damage.

A third Linux x64 boot with a temporary test mod found zero Aura methods shared with other Harmony owners at `RunGame`. On a synthetic 1,000-durability item, ten calls to `DamageItem` for one point each with a 1.3× wear multiplier left 987 durability and 87 of 100 coating wear. On a synthetic recipient, a brew spent one of three charges, raised walking speed by 20% and restored the baseline after expiry. This test did not simulate an actual projectile striking armor. The temporary mod is excluded from the release.

The server reached `RunGame`, saved and stopped cleanly twice on the same world. Both runs reported 19 Aura patch groups installed, zero failed and 18 of 19 Tungsten optimizations active. The first boot logged slow startup ticks. Tungsten skips its own entity simulation optimization because its entity list optimizer already patches `TickEntities`. For multiplayer testing pay particular attention to inventory synchronization and watched attributes. Tungsten optimizes [block entity packets](https://github.com/Zaldaryon/Tungsten/blob/v1.3.9/Optimizations/BlockEntityPacketOptimizer.cs) and [bulk attribute updates](https://github.com/Zaldaryon/Tungsten/blob/v1.3.9/Optimizations/BulkEntityAttributesPacketOptimizer.cs).

## fStats and other stat providers

Aura can contribute to **any** named entity stat with [`aura:modifyStat`](EffectTypes.md#stat-contribution). fStats or another consumer supplies the behavior behind a custom key. Aura has no fStats dependency.

- **Write** `{"type":"aura:modifyStat","stat":"mushroomDropRate","value":0.5}` to add 0.5 to that stat. The operation can create a missing key, so its success cannot confirm that fStats is installed.
- **Read** `{"source":"stat","key":"damageDealt","min":1.25}` in a condition. The [speed example](../examples/specs/stat-speed.json) also uses this key for scaling. Aura reads the recipient’s existing blended value before any further combat formulas. Missing keys fail the condition or suspend scaling. See [stat updates and dependency cycles](EffectTypes.md#blended-stat-inputs).
- **Use exact spelling.** Replace placeholders with a concrete name such as `pickaxeDurability`. A status name such as `afterblock` is a different identifier. Writing `damageDealt` changes its stat without triggering that status.

### What both mods can change

| Marker | Meaning | Example |
|---|---|---|
| **Shared key** | The fStats catalogue names a [vanilla stat](EffectTypes.md#vanilla-stat-keys) that Aura can change directly. | Both contributions enter the same blended `fallDamageFactor`. |
| **Shared outputs** | An fStats effect writes vanilla stats that Aura can also modify. | `focused` can grant movement speed alongside an Aura speed brew. |
| **Overlap** | Different keys or operations can affect the same outcome. The scope, units and stacking rules may differ. | `armorSoundVolume` covers worn gear. [Silent armor](EffectTypes.md#silent-armor) mutes a particular piece. |
| — | No separate Aura equivalent identified. The generic stat interface still applies if the provider exposes this key. | `fishingAutoBait` requires a consumer that handles fishing. |

The effect definitions in `fstats_1.22.2.zip` under `assets/fstats/effects/` show the following shared outputs. Check these even if your own JSON never mentions a custom fStats key.

| fStats effect | Vanilla keys also available to Aura |
|---|---|
| `focused`, `moondrinker` | `walkspeed`, `healingeffectivness`, `rangedWeaponsAcc`, `rangedWeaponsSpeed`, `hungerrate` |
| `virepeat` | `walkspeed` |

**Avoid counting a bonus twice.** A 10 HP fall with a 0.75 fall factor deals 7.5 HP. Adding 25% [Gravity resistance](EffectTypes.md#choosing-fall-protection) reduces it again to 5.625 HP. Likewise, check armor wear alongside [item modifiers](EffectTypes.md#item-stat-modifiers) and passive HP recovery alongside [natural regeneration](EffectTypes.md#natural-regeneration). Aura’s `healingMultiplier` leaves passive regeneration unchanged.

### fStats key reference

The [fStats catalogue](https://mods.vintagestory.at/fstats) documents 255 names and five naming patterns across 20 groups. The release checked was [fStats 1.22.2](https://mods.vintagestory.at/download/152289/fstats_1.22.2.zip) for Vintage Story 1.22.x. The author lists Player Model Lib, All The Stats and WeaponDamageProficiencies as dependencies. CO means Combat Overhaul. Some entries require other mods for the activity they modify.

These are documented uses. The [Aura tests](../tests/StatInputTests.cs) cover native stats on simulated recipients. Live fStats integration, patch order and individual key availability remain unverified. A display label alone in the translation file is insufficient evidence of a working stat.

<details>
<summary>Damage dealt (37)</summary>

These are attacker bonuses. Aura’s damage resistance and flat reduction act on the recipient.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `airborneDamage` | Airborne melee and ranged hits | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `animalsDamage` | Hits against animals | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `bleedDamage` | Bleed strength per tick | — |
| `bleedOnHit` | Bleed duration in seconds on melee contact | — |
| `bluntDamage` | Blunt attacks | — |
| `clayBladesProficiencyDamage` | Runecraft clay blade hits | **Overlap** · Vanilla `meleeWeaponsDamage` or item `attackPower` on qualifying weapons. |
| `cleaverDamage` | Cleaver attacks | **Overlap** · Vanilla `meleeWeaponsDamage` or item `attackPower` on qualifying weapons. |
| `damageAfterBlock` | 3 s bonus after blocking or parrying in CO | — |
| `damageAfterHitTaken` | 3 s bonus after another entity hits you | **Overlap** · An Aura `onDamageReceived` buff can reward the same hit. |
| `damageOnHitStacking` | On being hit, up to three stacks refreshed for 5 s | **Overlap** · An Aura `onDamageReceived` buff can reward the same hit. |
| `damageBonusWhileTemporallyStable` | At least 95% temporal stability | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `damageDealt` | All outgoing damage | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `dayDamage` | Daytime attacks | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `divinityDamage` | Hits against divine creatures | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `fireDamage` | Outgoing fire damage | — |
| `groundedDamage` | Attacks while grounded | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `intoxicatedDaggersDamage` | Daggers at intoxication above 0 | **Overlap** · Vanilla `meleeWeaponsDamage` or item `attackPower` on qualifying weapons. |
| `intoxicatedDamage` | Attacks at intoxication above 1 | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `killAuraDamage` | On kill, up to three stacks for self and players within 8 blocks | — |
| `knifeDamage` | Knife attacks | **Overlap** · Vanilla `meleeWeaponsDamage` or item `attackPower` on qualifying weapons. |
| `lowStabilityDamage` | At most 35% temporal stability | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `meleeKnockback` | Force applied by melee attacks | — |
| `mushroomHighDamage` | Attacks under psychedelic effects | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `nightDamage` | Nighttime attacks | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `oneHandedWeaponsDamage` | One-handed melee hits | **Overlap** · Vanilla `meleeWeaponsDamage` or item `attackPower` on qualifying weapons. |
| `piercingDamage` | Piercing attacks | — |
| `playersDamage` | Hits on players | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `poisonDamage` | Outgoing poison, including supported coatings | — |
| `profanityDamage` | Hits on profane creatures | **Overlap** · Vanilla `meleeWeaponsDamage` and `rangedWeaponsDamage` cover qualifying weapon hits. |
| `riposteDamage` | Counterattacks after a parry | — |
| `slashingDamage` | Slashing attacks | — |
| `thornsDamage` | Return acid damage to a melee attacker | **Overlap** · Aura retaliation can fire on the same hit. |
| `thrownRockDamage` | Stone throws | — |
| `twoHandedWeaponsDamage` | Two-handed melee hits | **Overlap** · Vanilla `meleeWeaponsDamage` or item `attackPower` on qualifying weapons. |
| `unarmedDamageTierBonus` | Unarmed attack tier | — |
| `<family>Damage` | Ranged weapon family, e.g. `bowsDamage` | **Overlap** · Vanilla `rangedWeaponsDamage` covers multiple families. |
| `<family>ProficiencyDamageTierBonus` | Family attack tier, e.g. `axesProficiencyDamageTierBonus` | — |

</details>

<details>
<summary>Damage taken and protection (17)</summary>

See [flat reduction](EffectTypes.md#flat-damage-reduction), [resistance](EffectTypes.md#damage-resistance-and-immunity) and [deflection](EffectTypes.md#hit-deflection) for the order of Aura operations.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `animalsDamageFactor` | Hits from animals | — |
| `bleedDamageFactor` | Incoming bleed ticks | — |
| `blockingFireDamageFactor` | Fire while blocking | **Overlap** · `damageResistance` for `Fire` also applies outside blocks. |
| `projectileDamageFactor` | Incoming projectile hits | **Overlap** · `deflect` can cancel remaining projectile damage. |
| `fallDamageFactor` | Fall damage, including CO | **Shared key** · Vanilla fall multiplier. Check `Gravity` resistance too. |
| `clayShield` | Two charges block 100% then 50%, regain one per 120 s | **Overlap** · `deflect` can also prevent a hit. It has different charge rules. |
| `damageTierProtectionWhileBlocking` | Protection tier during a block | — |
| `divinityDamageFactor` | Divine sources, proportional | — |
| `divinityFlatDamageReduction` | Divine sources, flat | — |
| `flatDamageReduction` | Flat reduction per melee hit | **Overlap** · `damageReduction` filters by damage type, which may include ranged hits. |
| `flatDamageReductionWhileBlocking` | Flat melee reduction during a block | **Overlap** · `damageReduction` filters by damage type, which may include ranged hits. |
| `highStabilityFlatDamageReduction` | Flat melee reduction at ≥95% stability | **Overlap** · `damageReduction` filters by damage type, which may include ranged hits. |
| `lowStabilityFlatDamageReduction` | Flat melee reduction at ≤35% stability | **Overlap** · `damageReduction` filters by damage type, which may include ranged hits. |
| `profanityDamageFactor` | Profane sources, proportional | — |
| `profanityFlatDamageReduction` | Profane sources, flat | — |
| `undergroundFlatDamageReduction` | Flat melee reduction below Y=110 | **Overlap** · `damageReduction` filters by damage type, which may include ranged hits. |
| `damageTierProtection<DamageType>` | Armor tier by type, e.g. `damageTierProtectionSlashingAttack` | — |

</details>

<details>
<summary>Combat utility (16)</summary>

Aura’s [smithing speed](EffectTypes.md#action-speed) changes anvil work. Hammer combat speed and projectile velocity are separate.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `armorSteadyAimAffectedness` | Armor penalty to steady aim | — |
| `blockingSpeedPenalty` | Scale the CO block and parry movement penalty | **Overlap** · General `walkspeed` can affect the same movement. |
| `blockingWalkSpeed` | Offset that CO penalty up to normal speed | **Overlap** · General `walkspeed` can affect the same movement. |
| `hammersProficiency` | Selected CO hammer attack speeds | — |
| `parryAnimationDuration` | CO parry window and animation length | — |
| `scrapWeaponsProficiency` | CO scrap weapon attack speed | — |
| `dodgeDistance` | Distance covered by a dodge | — |
| `dodgeStaminaCost` | Stamina spent dodging | — |
| `firearmExplosionChance` | Risk of firearm destruction on firing | — |
| `firearmExplosionDamage` | Explosion damage from a failed firearm | — |
| `maxStamina` | Stamina pool | — |
| `mechanicalSeekingRange` | Detection distance for mechanical enemies | — |
| `oneHandedManipulationSpeed` | One-handed handling speed, 0.5–2× | — |
| `projectileRangeBonus` | Initial projectile velocity | — |
| `staminaRecoveryRate` | Stamina regeneration | — |
| `twoHandedManipulationSpeed` | Two-handed handling speed, 0.5–2× | — |

</details>

<details>
<summary>Movement (9)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `carryOnWalkspeedAffectedness` | CarryOn movement penalty | **Overlap** · General `walkspeed` can affect the same movement. |
| `armorSoundVolume` | Clothing and armor noise while walking, 0 mutes | **Overlap** · `silentArmor` mutes one piece. |
| `elkSpeed` | Mounted elk travel speed | **Overlap** · [`groundSpeed`](EffectTypes.md#terrain-dependent-movement) with `subject: "mount"` affects controlled land mounts. |
| `footstepVolume` | Step volume, 0 mutes | — |
| `sailingSpeed` | Boat forward speed at the helm | — |
| `pathWalkSpeed` | Speed on surfaces with a speed bonus | **Overlap** · `groundSpeed` with `terrain.minSpeed` above 1. |
| `snowWalkSpeed` | Speed on snow and snow-covered surfaces | **Overlap** · `groundSpeed` and `terrainPenaltyResistance` with snow block or material filters. |
| `surfaceWalkSpeed` | Movement at Y≥110 | **Overlap** · `walkspeed`. Aura altitude uses sea level as its baseline. |
| `undergroundWalkSpeed` | Movement at Y<110 | **Overlap** · `walkspeed`. Aura altitude uses sea level as its baseline. |

</details>

<details>
<summary>Health and body (15)</summary>

[Water breathing](EffectTypes.md#water-breathing) controls air supply. [Temperature pulses](EffectTypes.md#gradual-body-temperature) directly change body temperature. Neither changes the corresponding capacity or cooling stat.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `bandageSaveChance` | Chance to retain a used dressing | — |
| `virePeatEating` | Consume Vire Encrusted Peat for temporary tier protection | **Shared outputs** · The Vire Peat effect also writes `walkspeed`. |
| `damageTierProtectionAll` | Combined blunt, slash and pierce protection tiers | — |
| `flowerPotionEffects` | Eat a flower for a random weak Alchemy effect | — |
| `mechanicalSalvaging` | Recover metal from dead locusts and bells with a hammer | — |
| `cannibalism` | Extra meat from player remains in Dead | — |
| `corpseCarryNoPenalty` | Cancel corpse drag slowdown in Dead | **Overlap** · General `walkspeed` can affect the same movement. |
| `downedPlayerWalkSpeed` | Approach speed within 10 blocks in Downed | **Overlap** · General `walkspeed` can affect the same movement. |
| `dragDownedFullSpeed` | Cancel dragging slowdown in Downed | **Overlap** · General `walkspeed` can affect the same movement. |
| `bandageAreaHeal` | Share half a dressing’s heal within 2 blocks | — |
| `coolingBonus` | Flat cooling bonus | — |
| `healthRegenRate` | Passive HP recovery | **Overlap** · `naturalRegenMultiplier` also scales passive recovery. |
| `oxygenCapacity` | Maximum available breath | — |
| `psychedelicHealing` | HP from psychedelic food, 20 s cooldown | — |
| `moonwaterSubstats` | Temporary Moondrinker bonuses | **Shared outputs** · Five vanilla keys listed above. |

</details>

<details>
<summary>Day and night (8)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `dayBlindness` | Sunlight bloom | — |
| `dayHealthRegenRate` | Daytime passive HP gain | **Overlap** · `naturalRegenMultiplier` also scales passive recovery. |
| `nightHealthRegenRate` | Nighttime passive HP gain | **Overlap** · `naturalRegenMultiplier` also scales passive recovery. |
| `nightHungerRate` | Nighttime saturation drain | **Overlap** · Vanilla `hungerrate`. |
| `nightSaturationRefill` | One saturation grant each night | — |
| `nightManipulationSpeed` | Nighttime handling speed | — |
| `nightRangedWeaponsAcc` | Nighttime ranged accuracy | **Overlap** · Vanilla `rangedWeaponsAcc`. |
| `nightRangedWeaponsSpeed` | Nighttime draw speed | **Overlap** · Vanilla `rangedWeaponsSpeed`. |

</details>

<details>
<summary>Conditional substat bonuses (7)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `desperatePower` | Substats below 25% stability | — |
| `focused` | Substats after 10 minutes stationary, 2 h cooldown | **Shared outputs** · Five vanilla keys listed above. |
| `focusedFlow` | Substats above 95% stability | — |
| `lowStabilityManipulationSpeed` | Handling speed at ≤35% stability | — |
| `lowStabilityWalkSpeed` | Movement at ≤35% stability | **Overlap** · General `walkspeed` can affect the same movement. |
| `paragonBonus` | Substats without armor | — |
| `performanceAura` | VSInstrumentsRedux performance bonuses within 10 blocks | — |

</details>

<details>
<summary>Block and creature yield (24)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `berryDropRate` | Berry bush harvest | **Overlap** · Vanilla `forageDropRate` on eligible harvests. |
| `butcheringDoubleYieldChance` | Chance to double a butchered drop | **Overlap** · Vanilla `animalLootDropRate` on eligible carcass loot. |
| `charcoalYield` | Charcoal pile harvest | — |
| `clayDropRate` | Clay dug up | — |
| `farmedCropDropRate` | Farmland harvest | — |
| `fishDropRate` | Raw fish from filleting | — |
| `flaxPlantFibersDropRate` | Flax fibers | — |
| `fruitDropRate` | Orchard harvest | — |
| `grassDropRate` | Dry grass from cutting | — |
| `hideDropRate` | Animal hides | **Overlap** · Vanilla `animalLootDropRate` on eligible carcass loot. |
| `honeyYield` | Honeycomb from skeps | — |
| `mushroomDropRate` | Gathered mushrooms | **Overlap** · Vanilla `forageDropRate` on eligible harvests. |
| `panningDoubleResultChance` | Chance of a second panning roll | — |
| `peatDropRate` | Peat dug up | — |
| `reedDropRate` | Papyrus and cattails | — |
| `resinDropRate` | Collected resin | — |
| `sandDropRate` | Sand dug up | — |
| `saplingDropRate` | Sapling drops | — |
| `scrapDropRate` | Salvaged metal parts and scraps | — |
| `seedDropRate` | Seeds | — |
| `soilDropRate` | Soil dug up | — |
| `stickDropRate` | Leaf and ground sticks | — |
| `stoneDropRate` | Stone drops | — |
| `woodDropRate` | Wood harvest including LoggingMod | — |

</details>

<details>
<summary>Fishing (7)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `fishingAutoBait` | Supply bait from inventory, hotbar first | — |
| `fishingBaitSaveChance` | Chance to retain used bait | — |
| `fishingDoubleHookChance` | Second fish chance | — |
| `fishingFishChance` | Positive converts junk to fish, negative risks escape | — |
| `fishingHookSpeed` | Bite speed | — |
| `fishingPanningItemChance` | Extra panning roll based on local rock | — |
| `fishingTripleHookChance` | Third fish chance after a double | — |

</details>

<details>
<summary>Crafting and production yield (22)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `aquaVitaeYield` | Aqua vitae output, combines with general distillation yield | — |
| `barrelDoubleYieldChance` | Double barrel output chance | — |
| `bloomeryGlassYield` | Bloomery glass quantity | — |
| `brothYield` | Saucepan broth in A Culinary Artillery | — |
| `clayFormDoubleYieldChance` | Double clay form output chance | — |
| `clothingDoubleYieldChance` | Double clothing output chance | — |
| `stoneWoodGlassDoubleYieldChance` | Double stone, wood or glass block craft chance | — |
| `leatherDoubleYieldChance` | Double eligible finished leather craft chance | — |
| `cuttingsDoubleYieldChance` | Double cutting output chance | — |
| `driedFlowerYield` | Dried cuttings on Alchemy racks | — |
| `distillationYield` | Distillate per input | — |
| `dyeBarrelYield` | Dye produced in barrels | — |
| `firedClayVariantChance` | Chance of a decorated ceramic variant | — |
| `herbballDoubleYieldChance` | Double herbball output chance | — |
| `juiceYield` | Pressed juice | — |
| `leatherBarrelYield` | Leather produced in barrels | — |
| `mealServingBonus` | Additional meal portions | — |
| `paperCraftYield` | Paper produced | — |
| `shatterBitRecovery` | Metal reclaimed from shattered hot work | — |
| `twineDoubleYieldChance` | Double flax twine chance | — |
| `clothingTwineReturnChance` | Twine refund chance per clothing ingredient | — |
| `clothingRepairFiberChance` | Chance to recover two fibers during clothing repair | — |

</details>

<details>
<summary>Sealed barrels (7)</summary>

The player who seals the barrel supplies these stats.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `barrelRecipeSpeed` | All sealed recipes | — |
| `hideSoakingSpeed` | Additional soaked hide speed | — |
| `clothDyeingSpeed` | Additional cloth processing speed | — |
| `alcoholAgingSpeed` | Additional alcoholic drink speed | — |
| `dyeBarrelCost` | Dye consumption after refund | — |
| `tanninBarrelCost` | Tannin consumption after refund | — |
| `barrelAcidCost` | Vinegar, acid and sulfate consumption after refund | — |

</details>

<details>
<summary>Crafting, cooking and processing (27)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `axeMomentum` | Woodcutting speed ramps over 10 s, resets after 1 s idle | **Overlap** · Item `miningSpeed` when the action uses the vanilla getter. |
| `blockBreakingSpeed` | Mining speed | **Overlap** · Vanilla `miningSpeedMul` for stone and ore, or item `miningSpeed`. |
| `miningMomentum` | Stacking mining speed on stone or ore, ten stacks for 10 s | **Overlap** · Vanilla `miningSpeedMul` for stone and ore, or item `miningSpeed`. |
| `blockPlacingSpeed` | Repeated block placement speed | — |
| `clayFormInstantFinishChance` | Chance to complete a clay form in one roll | — |
| `clayLayerCopySpeed` | Layers duplicated per action | — |
| `cookingSpeed` | Oven and firepit cooking speed | — |
| `cookingIngredientSaveChance` | Chance to keep individual meal ingredients | — |
| `cropBreakSpeed` | Crop breaking speed with an occupied hand | **Overlap** · Item `miningSpeed` when the action uses the vanilla getter. |
| `distillationSpeed` | Still speed from 75°C | — |
| `fuelBurnDurationMult` | Fuel lifetime in firepits, ovens and forges | — |
| `glassBlowingHeatLoss` | Cooling of glass on a held pipe | — |
| `glassHeatingSpeed` | Heating bonus in units of 100°C/s | — |
| `glassInstantFinishChance` | Chance to finish a filled glass mold immediately | — |
| `glassMoldCost` | Glass consumed per mold | — |
| `handMixingSpeed` | Manual mixing bowl speed | — |
| `lastCookedMode` | Refill a cooking vessel from its previous recipe | — |
| `mealContainerCapacity` | Portions per bulk container | — |
| `mealExperienceBonus` | Fine Dining XP bonus for another player eating your meal | — |
| `mechanicalPowerOutput` | Torque from placed windmills and water wheels | — |
| `metalMoldCost` | Metal consumed per mold | — |
| `plantBreakSpeed` | Plant and leaf breaking speed with an occupied hand | **Overlap** · Item `miningSpeed` when the action uses the vanilla getter. |
| `quernSpeed` | Manual grinding speed, fastest operator counts | — |
| `perfectClayPlacementBrushSize` | Largest clay brush restricted to correct voxels | — |
| `voxelBonusPerClayUsed` | Additional voxels per clay unit | — |
| `woodBreakSpeed` | Wood breaking speed | **Overlap** · Item `miningSpeed` when the action uses the vanilla getter. |
| `wholeBlockMiningChance` | Chance to recover intact rock | — |

</details>

<details>
<summary>Owned growth (4)</summary>

The player who tilled or planted supplies the stats. Replant to pick up changed bonuses.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `cropGrowthSpeed` | Crop growth on farmland | — |
| `fruitTreeGrowthSpeed` | Time until a young fruit tree can flower | — |
| `soilNutrientRecovery` | Farmland nutrient replenishment | — |
| `treeGrowthSpeed` | Sapling and tree seed growth | — |

</details>

<details>
<summary>Anvil (5)</summary>

These affect player strikes on the workpiece. Helve hammers are excluded.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `hammerHitTemperature` | Heat per strike up to melting point | — |
| `heavyHitVoxels` | Misplaced metal moved into the recipe per heavy strike | — |
| `slagVoxelsPerHit` | Slag removed per strike | — |
| `armorSmithingInstantFinishChance` | Early armor completion chance with enough metal | — |
| `weaponSmithingInstantFinishChance` | Early weapon completion chance with enough metal | — |

</details>

<details>
<summary>Crafted items (7)</summary>

Crafting bonuses can stay with the finished item after it changes hands.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `craftedArmorDurability` | Maximum durability of newly made armor | **Overlap** · Item `maxDurability` on the finished stack. |
| `craftedWeaponDurability` | Maximum durability of newly made weapons | **Overlap** · Item `maxDurability` on the finished stack. |
| `craftedFuelBurnDuration` | Split firewood burn time | — |
| `leatherBagExtraSlots` | Extra capacity on crafted leather bags | — |
| `linenBagExtraSlots` | Extra capacity on crafted linen bags | — |
| `bagExtraSlots` | Permanent slots conferred on equipped bags | — |
| `scholarlyExtraSlots` | Dedicated writing and book inventory | — |

</details>

<details>
<summary>Quality (25)</summary>

Each domain bonus sets a quality floor. The gain multiplier is listed separately in the same table.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `alchemyQualityBonus` | Potions | — |
| `armorQualityBonus` | Crafted armor | — |
| `clayformingQualityBonus` | Clay forms | — |
| `cookingQualityBonus` | Cooked dishes | — |
| `diggingQualityBonus` | Clay, soil and sand | — |
| `engineeringQualityBonus` | Firearms and crossbows | — |
| `farmingQualityBonus` | Harvested crops | — |
| `fermentingQualityBonus` | Barrel drinks | — |
| `fishingQualityBonus` | Fish and worms | — |
| `foragingQualityBonus` | Gathered plants | — |
| `intoxicatingMushroomQualityBonus` | Additional floor for psychedelic mushrooms | — |
| `glassworkingQualityBonus` | Glasswork | — |
| `huntingQualityBonus` | Wild animal products | — |
| `husbandryQualityBonus` | Bred animal products | — |
| `jewellingQualityBonus` | Jewelry | — |
| `leatherworkingQualityBonus` | Leatherwork | — |
| `loggingQualityBonus` | Felled tree products | — |
| `masonryQualityBonus` | Worked stone | — |
| `medicineQualityBonus` | Healing supplies | — |
| `miningQualityBonus` | Ore and stone | — |
| `qualityGain` | Gain multiplier for multi-step crafts instead of a floor | — |
| `smithingQualityBonus` | Smithing | — |
| `tailoringQualityBonus` | Textile goods | — |
| `weaponsQualityBonus` | Crafted weapons | — |
| `woodworkingQualityBonus` | Woodwork | — |

</details>

<details>
<summary>Food and nutrition (8)</summary>

Satiety gained from food and the rate at which hunger consumes it are separate mechanics.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `backpackFoodDecayRate` | Backpack perish speed | — |
| `foodShelfLife` | Shelf life assigned on storage | — |
| `canEatRawMeat` | Cooked-equivalent nutrition for raw meat | — |
| `fishNutritionFactor` | Fish satiety | — |
| `maxSaturation` | Additional saturation capacity | — |
| `nonAlcoholNutritionFactor` | Satiety from eating, excludes container drinks | — |
| `preparedFoodNutritionFactor` | Meal satiety | — |
| `rawFoodNutritionFactor` | Unprocessed food satiety | — |

</details>

<details>
<summary>Potions and alchemy (6)</summary>

These entries refer to Alchemy. Do not assume they change Simple Alchemy brews or Aura timers. An Aura provider can explicitly use a stat when setting magnitude, duration or stacking limits.

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `extraPotionEffectsAllowance` | Extra active potion slots | — |
| `potionDuration` | Potion lifetime | — |
| `potionEffectiveness` | Potion potency | — |
| `potionInsight` | Reveal effect and side-effect details | — |
| `potionInsightEffects` | Number of effects revealed without full insight | — |
| `weaponPoisonDoses` | Additional charges from manual weapon coating | — |

</details>

<details>
<summary>Durability (5)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `toolDoubleDurabilityLossChance` | Chance of double tool or weapon wear | **Overlap** · Item `durabilityLoss` changes the wear amount. |
| `toolDurability` | General tool and weapon wear reduction | **Overlap** · Item `durabilityLoss` changes the wear amount. |
| `<tool>Durability` | Tool-specific wear bonus, e.g. `pickaxeDurability` | **Overlap** · Item `durabilityLoss` changes the wear amount. |
| `armorDurabilityLoss` | Armor wear including CO | **Shared key** · Vanilla armor wear. Item `durabilityLoss` is separate. |
| `clothingConditionLoss` | Wear and damage to clothing condition | **Overlap** · Item `durabilityLoss` changes the wear amount. |

</details>

<details>
<summary>Miscellaneous (4)</summary>

| fStats key | What it affects | Aura overlap |
|---|---|---|
| `canPlayInstruments` | VSInstrumentsRedux playing permission | — |
| `modelSize` | Player model scale | — |
| `expModifier-<skill>` | Class XP, e.g. `expModifier-warrior` | — |
| `experienceAura` | XP for others within 5 blocks, strongest source wins | — |

</details>

## Hydrate Or Diedrate

Use the `external` source to read the public numeric properties of the recipient's thirst behavior. No integration code or fixed maximum is needed. The prefix `thirst` comes from the behavior's `PropertyName()`. Match property names and capitalization exactly.

| HoD source | Remaining hydration | Maximum hydration |
|---|---|---|
| [2.5.12](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/0009a07c49d88096086f80424277000a065f2f4d/HydrateOrDiedrate/src/Thirst/EntityBehaviorThirst.Properties.cs#L18-L46) | `thirst:CurrentThirst` | `thirst:MaxThirst` |
| [Stat refactor](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/3de234f952ee625da154b93b9b3bd59868543312/HydrateOrDiedrate/src/Thirst/EntityBehaviorThirst.Properties.cs#L17-L51) | `thirst:CurrentHydration` | `thirst:MaxHydration` |

The refactor also exposes the older pair as obsolete forwarding properties. To support both revisions with one file, use the older pair while HoD still supplies it. Other public inputs in both revisions include `thirst:ThirstRate`, `thirst:HydrationLossDelay`, `thirst:MovementPenalty` and `thirst:NutritionDeficitAmount`.

### Normal scaling — stronger when hydrated

This [example](../examples/specs/external-scale.json) uses the newer property names. Put the operation in a lasting effect's `operations` array. Walking speed increases by up to 10%. At 750 out of 1,500 or 1,000 out of 2,000 hydration, the increase is 5%.

```json
{
  "type": "aura:modifyStat",
  "stat": "walkspeed",
  "value": 0.1,
  "scaling": {
    "source": "external",
    "key": "thirst:CurrentHydration",
    "relativeTo": "thirst:MaxHydration",
    "zeroEffectAt": 0,
    "fullEffectAt": 1
  }
}
```

### Reverse scaling — stronger when dehydrated

For HoD 2.5.12, reduce the [thirst rate multiplier](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/0009a07c49d88096086f80424277000a065f2f4d/HydrateOrDiedrate/src/HoDStats.cs) by up to 0.5. At half hydration this subtracts 0.25. For the refactor, also change the **output stat** to [`hydrateordiedrate:thirstRate`](https://github.com/Chronolegionnaire/HydrateOrDiedrate/blob/3de234f952ee625da154b93b9b3bd59868543312/HydrateOrDiedrate/src/HoDStats.cs#L13). HoD applies its own rate limits.

```json
{
  "type": "aura:modifyStat",
  "stat": "HoD:ThirstRateMul",
  "value": -0.5,
  "scaling": {
    "source": "external",
    "key": "thirst:CurrentThirst",
    "relativeTo": "thirst:MaxThirst",
    "zeroEffectAt": 1,
    "fullEffectAt": 0
  }
}
```

### Activation conditions

This condition passes at or below 25% hydration on HoD 2.5.12.

```json
{
  "source": "external",
  "key": "thirst:CurrentThirst",
  "relativeTo": "thirst:MaxThirst",
  "max": 0.25
}
```

Aura samples lasting effects every two unpaused seconds. If the behavior or property is absent, or the maximum is invalid, both scaling directions produce zero strength and the condition fails. See [external numeric sources](DEVELOPERS.md#external-numeric-sources).
