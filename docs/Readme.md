# Aura — effect library for Vintage Story

**0.5.29 development build** — Aura manages effect instances, timers, storage, stacking and provider registration. Provider mods supply the gameplay specifications. Aura provides twenty-six [built-in operations](EffectTypes.md#built-in-operations), including [effect immunity and resistance](EffectTypes.md#effect-immunity-and-resistance), [one-use character selection](EffectTypes.md#character-selection), [damage resistance and immunity](EffectTypes.md#damage-resistance-and-immunity), [per-stack item modifiers](EffectTypes.md#item-stat-modifiers), [flat and percentage HP changes, periodic healing or damage and maximum HP bonuses](EffectTypes.md#health), percentage changes to temporal stability, water breathing, [oxygen deprivation](EffectTypes.md#oxygen-deprivation), [hot item handling](EffectTypes.md#heat-resistant-hands), freeze protection and [two forms of night vision](EffectTypes.md#night-vision). Damage can [select the least resisted type](EffectTypes.md#choosing-damage-types) on each hit. Prosequor is optional. The [player HUD](#player-status-hud) lists active effects by tag. Players can inspect their own timers with `/aura list`.

[Current effect types and supported JSON](EffectTypes.md) · [Vanilla stat keys](EffectTypes.md#vanilla-stat-keys) · [Sample specifications](../examples/specs) · [Server API](../src/AuraSystem.cs) · [MIT License](../LICENSE)

## Installation

Install `aura_0.5.29.zip` in Mods on both client and server. Remove older copies of Aura. The verification targets are 1.22.8 and 1.23.0-pre.4. Use a test world before deploying an update.

**Development release policy** — Until 1.0.0, Aura can change APIs and save formats in patch releases. Use matching provider builds and back up your world. Aura 0.5.29 requires complete specifications. Code-only records cannot be restored and are discarded on load.

[Attribute comparisons](EffectTypes.md#attribute-comparisons) support boolean, string, number, array and existence checks on entities, individual stacks and collectible definitions. [Activation conditions](EffectTypes.md#condition-groups) can suspend a lasting effect while its duration continues and its stacking slots stay reserved. See [Recovery](../examples/specs/recovery.json) for a heal that pauses above half health. [Vitality](../examples/specs/vitality.json) combines a fixed maximum HP bonus with a percentage calculated once per instance.

[Cleansing](EffectTypes.md#cleansing) removes eligible Aura statuses in one batch. The [antidote example](../examples/specs/antidote.json) clears up to three poisons while preserving effects tagged `buff`. Permanent effects, grants and linked equipment bonuses are protected by default.

## Entity property switch

**Off by default.** Enable **Aura server settings → Enable entity property effects** in IMM or set `"EnableEntityPropertyEffects": true` in `ModConfig/aura-server.json` and restart. This controls [seven numeric and four boolean properties](EffectTypes.md#entity-property-modifiers). Switching off restores original values. Property-only effects stay suspended with their existing timers and reserved slots. Other operations in mixed effects keep working.

Fixed values are generally inexpensive. Frequently changing values can increase server work and network traffic. For example, altitude-scaled weight requires polling and can send new weights to nearby clients as players climb. Leave weight alone unless you understand its effects on AI and physics.

## Server polling switch

In Integrated Mod Manager, open **Aura server settings** and toggle **Enable polling effects**. The server creates `ModConfig/aura-server.json` with `"EnablePollingEffects": true` and `"EnableEntityPropertyEffects": false`. Aura reads the file at server startup and on the server’s IMM save event. For manual edits, restart the server.

Turning this off makes altitude, light, underwater, climate and calendar checks fail on lasting effects. An `any` group can still pass through another branch such as a class or trait. Their timers keep running. Instant checks and scheduled health pulses without polling conditions still work. For altitude scaling alone, disabling polling cancels altitude sampling and removes altitude bonuses and penalties. Other operations in the same effect remain active. The instance, icon, stacking rules and timer remain in place. Turning it back on resamples the environment. Expired effects stay expired. Scheduled actions, vanilla breathing and non-polling effects continue normally.

See [future oxygen investigations](TODO.md).

## Self-contained effects in 0.5

Start with the [developer guide](DEVELOPERS.md), [sample data](../examples/specs) or [agent instructions](AGENTS.md). Aura accepts complete specifications from providers. Register C# operations and pass complete settings in an immutable `EffectSpec`. Use the same logical code with different values on different items.

- `aura.Storage(slot).Add("mymod:oil", spec)` activates [item modifiers](DEVELOPERS.md#item-modifiers) on the individual stack. [Flexibility](../examples/specs/flexibility.json) multiplies the signed movement modifier by 0.75 and wear by 1.3. The provider chooses eligible gear. [Quiet armor](../examples/specs/quiet-armor.json) mutes one piece’s footstep sounds and halves its accuracy modifier. [Wearable stats](EffectTypes.md#item-stat-modifiers) also cover aiming speed, healing item application time, hunger rate and clothing warmth.
- `aura.Storage(itemStack).Add("mymod:dose", spec)` stores a passive effect. Entities and block entities with the AuraStorage behavior can also hold effects.
- `aura.Storage(portion).Apply("mymod:dose", player.Entity, "mymod:drink")` applies a snapshot to an entity. Your mod handles inventory changes.
- `storage.Link(id, target, source)` connects a permanent or wear-limited bonus to equipment. `aura.Unlink(target, source)` ends it. [Keep equipment timers on the item](DEVELOPERS.md#equipment-links). A shared storage deadline follows the item when it changes hands.
- `aura.ApplyDirect(target, spec, source)` and `aura.UpsertGrant(target, spec, source, tier)` support effects without stored items.
- `"stacking": {"sameEffect": 1, "brew": 0}` permits two copies of that effect and one distinct brew code. Categories require no registration. Descriptive tags do not affect stacking. Permanent effects retain their state when displaced.

Use `/aura list` and `/aura info <id>` to inspect your effects. The [server command reference](DEVELOPERS.md#server-commands) covers the `auraadmin` privilege, targeted cleanup, held items and inline JSON. In IMM, `EnableTestingCommands` and `EnableTimingDiagnostics` default to false and work independently. Use `/aura schedule` to inspect the queue and optional deadline and polling timings.

## Player death

Aura listens for the server’s `PlayerDeath` event in [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Server/API/IServerEventAPI.cs#L166-L169) and [1.23](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Server/API/IServerEventAPI.cs#L185-L188). By default it clears player-owned effects, including direct grants and applied potion effects. Set `"persistThroughDeath": true` at the top level of a specification to keep that effect. See the [persistent talent example](../examples/specs/persistent-talent.json).

Preserved timers and periodic actions pause until respawn. A player dying with 12 seconds remaining and 2 seconds until the next pulse resumes with those same times, including after a disconnect. Permanent grants keep their tier and enabled state. Stacking rules still apply.

Player storage follows the same flag, including links it supplies to others. Equipment, blocks and other entities retain their own effects. Providers still handle unequipping and grant reconfirmation on login. See [the ownership rules](DEVELOPERS.md#player-death).

## Light, stability and healing

- [Emitted light](EffectTypes.md#emitted-light) uses `lightHSV` and combines with the entity’s existing light. Link it to the wearer for glowing equipment.
- [Temporal stability drain](EffectTypes.md#temporal-stability-drain) scales environmental loss and stacks multiplicatively with Prosequor. A value of 0.8 reduces the remaining drain by 20%.
- [Healing multiplier](EffectTypes.md#healing-multiplier) affects instant healing and each healing-over-time tick. Natural regeneration and revival remain unchanged.
- [Natural regeneration](EffectTypes.md#natural-regeneration) multiplies passive recovery and the associated saturation cost on vanilla updates. [Fast recovery](../examples/specs/natural-regeneration.json) grants +50% for a minute.

## Wear and effectiveness

An item effect can last a fixed number of durability points or a fraction of maximum durability. Each stack with wear deadlines has one saved counter. Aura advances it by **actual loss after modifiers** on each vanilla wear event. Repairs never reduce the counter. Item modifiers can also expire by world time. Equipped character slots share the server scheduler and refresh on expiry. There is no inventory polling.

[Scaling](EffectTypes.md#scaling) independently adjusts the value of an operation. [Condition](../examples/specs/condition.json) grants full strength at half durability and 80% strength at 40%. [Craftsmanship](../examples/specs/craftsmanship.json) reads a custom stack value. [Rage](../examples/specs/rage.json) reads a player attribute. Providers can explicitly notify Aura of changes to ordinary attributes. Watched attributes update automatically.

## Building and testing

Use .NET 10, Python 3 and Bash. Use game installs with Harmony, MonoMod and Mono.Cecil in Lib. The first path is the baseline game directory and defaults to `.refs/1.22.8/vintagestory`. With no arguments the script tests both the baseline and `.refs/pre4/vintagestory`. Supply additional game directories to test the same ZIP against other builds.

```sh
./pack.sh .refs/1.22.8/vintagestory .refs/pre4/vintagestory
```

The script compiles once, packages the DLL, mod metadata, icon and HUD assets, then runs the [test suite](../tests/Program.cs) against the candidate ZIP using separate provider fixtures. It publishes the ZIP to `dist/` when all supplied builds pass.

## Removing Aura from a world

These commands require `controlserver` and work from the server console or an administrator account. They affect only Aura. Keep Aura installed until cleanup has been saved.

1. Back up the world. Identify mods that depend on Aura and plan to remove or update them at the same time.
2. Run `/aura uninstall` to see the current mode and confirmation instructions. This command alone changes nothing.
3. Run **`/aura uninstall confirm`** once. It blocks new effects and provider grants, cancels timers, calls deactivation hooks and removes active, disabled and dormant Aura records from loaded hosts. This is a one-time scan of loaded entities.
4. Save the world and stop the server normally. Remove Aura and any incompatible dependent mods on the server and clients before restarting.

The command advances a world generation number. Stored item and block records become invalid and are discarded on subsequent Aura access. It does not scan every chest. Offline players and unloaded creatures retain old attributes on disk, but those records are invalid. If Aura is installed when a host returns, it discards stale records before restoration. The disabled flag and generation survive saves and reinstalls.

To keep or reinstall Aura, run `/aura resume` to allow new applications. Previously cleared effects stay removed. Providers may grant bonuses again from their own progression data. The command cannot undo past damage or changes stored independently by another mod. It never forces chunks to load or rewrites offline player files.

## Design notes and roadmap

The following sections include proposals, examples of external mod content and compatibility research. Refer to [the current reference](EffectTypes.md) for the current specification format. Automatic inventory merge hooks and generic numerical requirements remain planned. See [the developer guide](DEVELOPERS.md) for the current host and application model.

## Design decisions

- Classify effects with tags alone. Reserve `buff` and `debuff` for their impact on the target. Let other mods inspect effects through read-only queries and subscribe to lifecycle events.
- Keep effect specifications separate from individual running instances.
- Let the object carrying an effect differ from the object receiving it.
- Allow each effect to scale independently with clothing condition, tool durability or another numerical value.
- Use one server scheduler for expiration and periodic actions. Convert calendar units to milliseconds **once at instance creation**. Existing effects keep their duration when the calendar changes.
- Use **`skip` by default** for missed periodic executions. Expiration and cleanup always run.
- Advance Aura time only while the server simulation runs. Freeze every timer during a server pause, including effects on unloaded items.
- Pause every effect on an offline player by default. Preserve remaining duration and the time until the next periodic action.
- Exclude real-world clocks and UTC expiration from this version.

## Vintage Story compatibility

Aura targets **1.22.8 and 1.23.x** with one ZIP. Build against 1.22.8 and keep calls to newer APIs optional. The server binds the public unpaused clock when available and uses the simulation tick fallback otherwise. Use one current Aura API and save format across both game versions.

**Evidence and limits.** The test suite targets .NET 10. Historical source links retain their original revision labels. The pre.4 upload is the current 1.23 reference. Confirm future previews and stable releases separately. The automated checks exercise the effect runtime and provider samples. Game startup and live server behavior require separate testing.

### Shared implementation

- Keep the one-shot scheduler and calendar conversion. Both API documents list `RegisterCallback(Action<float>, int)`, `UnregisterCallback(long)`, `ElapsedMilliseconds`, `SpeedOfTime` and `CalendarSpeedMul`.
- Use the common `GetMany<T>` asset lookup. Use `EntityTagRegistry` for creatures and `CollectibleTagRegistry` for items and blocks. Resolve filters separately for each registry after asset loading. Persist tag names rather than registry indices.
- Apply stat contributions with a unique source key. Always remove with `Stats.Remove(stat, sourceKey)`. The single-argument overload documented in pre.3 removes every contribution to that stat, including those from other mods.
- Load PNG icons with the shared `IRenderAPI.GetOrLoadTexture` API. Use `Lang.GetIfExists` for optional mod text and `Lang.Get` for Aura labels. Keep the HUD client-side and effect evaluation server-side.

### Changes to account for in 1.23

| Area | Finding | Aura implementation |
|---|---|---|
| Held equipment | The active slot number can be −2 for offhand or −1 for a skill item. | Resolve the actual slot, handle missing inventories, and deduplicate by slot when scanning both hands. Never index the hotbar with an unchecked number. |
| Combat and armor | Melee contact, weapon damage types and modular armor change how hits and equipment work. | Use vanilla stats for passive bonuses and leave hit processing to Vintage Story. Read equipped stacks and keep tool durability separate from clothing condition. |
| Entity assets | Entity paths and behavior configuration changed. | Use global lifecycle events and native tags. No creature JSON patches are needed for Aura storage. |
| Mod loading | Mods for the opposite application side may have no assembly loaded. | Load Aura on both sides. Register shared IDs before asset processing. Send display data to the client without requiring server-only operation classes there. |
| Packets and saves | Entity packet handlers changed and binary reader APIs evolved. | Send HUD updates over Aura's typed network channel. Use attribute trees for persistence. Isolate direct packet overrides if needed. |
| HUD scrolling | In 1.23.0-pre.4, `delta` and `deltaPrecise` remain as obsolete fields. The replacements are `DeltaYInt` and `DeltaY`. | Use the shared `AddVerticalScrollbar` helper for the expanded list. Aura need not read wheel deltas. |

See the [pre.1 combat and API changes](https://wiki.vintagestory.at/1.23.0-pre.1), [pre.2 armor revisions](https://wiki.vintagestory.at/1.23.0-pre.2), [pre.3 serialization and targeting fixes](https://wiki.vintagestory.at/1.23.0-pre.3) and [pre.4 armor and attribute changes](https://wiki.vintagestory.at/1.23.0-pre.4).

### Networking and status synchronization

Aura can use one typed mod channel on both versions. The published [1.22.7 server channel](https://github.com/anegostudios/vsapi/blob/63d33f70018c606fb0f70ead900fe90625fbd7b2/Server/API/IServerNetworkChannel.cs) and [1.23.0-pre.4 server channel](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Server/API/IServerNetworkChannel.cs) share the registration, handler and targeted send signatures. Pre.4 adds `BroadcastPacketInRange<T>`. The client network API and channel source files match across these revisions.

The `aura-status` channel sends a private `HudSnapshot` to the affected player after restoration and when applied effects change. Aura groups changes within a transaction and sends the current active list. Each instance has its own entry with the code, descriptive tags, optional icon and remaining milliseconds. The client calculates the countdown locally. No per-second server messages are needed. Uninstall sends a clearing snapshot.

Direct entity and block entity packet handlers acquired [SerializedData](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Datastructures/SerializedData.cs) overloads. Client-originated handlers also receive a permission cache. Raw block entity broadcasts and inventory packet handling changed separately. Aura's HUD avoids these paths. Verify targeted delivery with two players and reconnect on both versions before claiming runtime compatibility.

### Entity storage and scope

Keep persistent effect data in `Entity.Attributes`. The central server system restores active instances on spawn or load, schedules timed work and releases runtime state on despawn. Use [global entity lifecycle events](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IEventAPI.html) and player readiness checks. Deduplicate by live host and preserve saved effects on chunk unload.

Aura core adds no custom entity behavior and edits no creature definitions. It does not intercept attacks, identify weapons or projectiles, or apply coatings on hit. A future optional AuraCombat extension could register those triggers through the public API. Global death events, scheduled damage and passive stat modifiers remain in scope.

### Dropped and thrown item storage

Keep a spear's coating, charges and deadline on its persistent `ItemStack.Attributes` throughout its lifetime. The world entity carries the item. It does not need a second Aura behavior or a copy of the effect.

- **Dropped from inventory.** Read `EntityItem.Itemstack`. Pickup returns the contained stack in [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityItem.cs#L313-L341) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityItem.cs#L314-L342). Dropping ends held bonuses and spends no hit charge.
- **Thrown or stuck after a throw.** Read `IProjectile.ProjectileStack`. The base projectile serializes this stack and returns it on pickup in [1.22.7](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entities/EntityProjectileBase.cs#L85-L118) and [1.23.0-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entities/EntityProjectileBase.cs#L88-L121). This concerns item persistence only.
- **Recovered by any player.** Check the original Aura deadline and remaining charges before reactivating eligible effects. An inactive coating needs no ground polling. If the item is destroyed or despawns permanently, its item-bound effects leave with it.

### Player equipment changes

Use server events for normal equipment changes. Vanilla wearable stats subscribe to the character inventory on join and evaluate existing gear in both [1.22.7](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/WearableStats.cs#L62-L76) and [1.23.0-pre.4](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/WearableStats.cs#L89-L112).

| Event | Aura action |
|---|---|
| `PlayerJoin` | Bind once to the player's character inventory via `GetOwnInventory(GlobalConstants.characterInvClassName)` and to `GetHotbarInventory()`. Evaluate existing items. |
| Character inventory `SlotModified` | Recheck the changed clothing or armor slot, including an emptied slot. |
| Hotbar `SlotModified` | Recheck the changed slot and both hands. Replacing the selected item can leave its slot number unchanged. |
| `AfterActiveSlotChanged` | Resolve both hands again. Scrolling can change the held item without changing any stack. |
| `PlayerReady` and `PlayerRespawn` | Retry missing bindings, replace stale inventory references and reconcile current bonuses once. |
| `PlayerDisconnect` | Unsubscribe stored delegates, discard pending work and clear transient equipment state. |

Use the same [active selection event in 1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f70018c606fb0f70ead900fe90625fbd7b2/Server/API/IServerEventAPI.cs#L181-L190) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Server/API/IServerEventAPI.cs#L200-L209). Ignore skill slots for ordinary held effects. Resolve physical slots instead of assuming numerical positions.

A swap can notify both slots. Group their changes per player and compare the final eligible contributions with the previous set. Track source instances separately even for identical item codes. Remove departed sources, update changed values and leave unchanged effects and timers alone. Flush pending changes before a gameplay action relies on the result. Updating a stat must not mark the source slot dirty again.

A notification signals a possible change. The standard [slot mutation path](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Common/Inventory/InventoryBase.cs#L496-L510) raises `SlotModified`, but `InventoryBase.MarkSlotDirty` alone only queues synchronization. These player events do not establish coverage for non-player gear.

### Durability and clothing condition changes

Reuse the server equipment subscriptions. The standard path is `ItemSlot.MarkDirty()` → `InventoryBase.DidModifyItemSlot` → `IInventory.SlotModified(slotId)`. No periodic scan is needed for the following vanilla paths.

| Change | What Aura should observe |
|---|---|
| Tool damage or breakage | [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f70018c606fb0f70ead900fe90625fbd7b2/Common/Collectible/Collectible.cs#L1201-L1229) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Common/Collectible/Collectible.cs#L1313-L1342) call `MarkDirty()` after `DamageItem`. Re-read the slot and remove the contribution if the item is gone. |
| Clothing wear, combat damage and direct clothing repair | Vanilla routes these through `ChangeCondition`, which writes the clamped condition and marks the slot dirty in [1.22.7](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/BehaviorWearable.cs#L356-L363) and [1.23.0-pre.4](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/CollectibleBehavior/BehaviorWearable.cs#L329-L336). |
| Conventional armor damage | The wearable damage handler marks the armor slot dirty. Multiple notifications can describe one change. |
| Crafting repair | Read the resulting stack when it enters a monitored slot. A direct `SetDurability` call alone does not guarantee a notification. |

On a changed slot, evaluate only dependent requirements and scaling. Update the stat and HUD only when their effective values change. For example, 75% to 60% condition leaves a warmth-style bonus unchanged. Wear from 50% to 40% reduces it to 80% of its base value. Neither change restarts the timer. Third-party mods writing attributes directly should call `slot.MarkDirty()` after the write.

### Modular armor

Treat each finished armor piece as one equipped `ItemStack`. In 1.23.0-pre.3, `combinedwearable-head`, `combinedwearable-body` and `combinedwearable-legs` use the same head, body and leg equipment slots as conventional armor.

Individual armor components are ineligible for all effects, including direct targeting from JSON or C#. Ignore loose parts and crafting stand slots. Do not scan assembled parts, track their durability separately or transfer effects from parts during assembly. Evaluate effects and durability scaling only on the finished stack.

In 1.23.0-pre.4, vanilla [updates the combined durability](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedWearable.cs#L114-L121) and [marks the finished armor slot dirty](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs#L127-L133). Read the aggregate through the usual durability getters. Aura intercepts the separate 1.23 combined armor wear path once at the carrier and uses its final durability difference.

### Release checks

Run the acceptance checks below on 1.22.8 and the intended 1.23 build in single-player and on a dedicated server with a matching client. Repeat against stable 1.23 before claiming stable support. Record exact builds and results.

- Change hands, select a skill slot where supported, equip armor and repair clothing. Verify each contribution appears once and removing it preserves unrelated bonuses.
- Load a copy of a 1.22.8 save in 1.23. Verify item state, remaining milliseconds, tags and stat restoration. Reconnect and verify icon loading, scrolling and expiry with a server-only operation provider.

## How an effect works

An event is something that happens, such as equipping a jacket. An effect is the action or ongoing change caused by that event.

| Component | Question | Example |
|---|---|---|
| Host | Where does the effect live? | An individual work jacket |
| Compatibility | Can the host carry it and the target receive it? | Poison excludes mechanical creatures |
| Target | Who or what receives it? | The wearer |
| Trigger | When does it act? | While worn |
| Duration | What ends it? | Unequipping the jacket |
| Operations | What does it do? | Add a stat contribution |
| Scaling | How does strength respond to changing values? | Full strength above 50% condition |
| Requirements | When is it allowed to work? | Wearer has at least 30 craftsmanship |
| Stacking | How do multiple sources interact? | Use the strongest qualifying contribution |

An `EffectSpec` contains the complete configuration. A `StoredEffect` keeps a specification on a host. Each applied instance owns its timer and contribution.

### Effect tags

JSON and C# specifications use one optional `tags` list, empty by default. Aura reserves the exact tags `buff` and `debuff`. Other tags can describe the effect independently.

| Example tags | Classification |
|---|---|
| `["buff", "crafting"]` | Beneficial |
| `["debuff", "poison"]` | Detrimental |
| `["buff", "debuff", "rage"]` | Both beneficial and detrimental |
| `["physical"]` or `[]` | Neutral because neither reserved tag is present |

A berserk effect that increases damage and reduces movement speed can carry both reserved tags. Both queries find the same instance. It has one HUD entry and removing it ends both modifiers together. Define separate effects if the modifiers need independent lifetimes or removal.

Match whole identifiers and ignore duplicates. Mods can share tags such as `poison` or use qualified tags such as `workwear:crafting`. Effect tags describe the effect itself. Equipment categories such as `workClothing` and native host or target tags such as `mechanical` still govern eligibility separately.

See [equipment links](DEVELOPERS.md#equipment-links) for updating a clothing bonus as condition changes.

## Numerical values and scaling

[Attribute paths](EffectTypes.md#nested-attribute-paths) support nested values and optional `relativeTo` ratios for scaling and conditions. [Protein strength](../examples/specs/protein-strength.json) scales a melee bonus with nutrition. [Last stand](../examples/specs/last-stand.json) requires at least half the grain meter and increases movement speed as HP falls.

The current [operation reference](EffectTypes.md#scaling) covers all six scaling sources. Use `durability` for both vanilla clothing condition and the remaining fraction on tools and armor. The other sources are `stackAttribute`, `collectibleAttribute`, `entityAttribute`, `watchedAttribute` and `altitude`. Read the original base amount on every update. An addition scales from zero, a multiplier from one.

**Altitude scaling is polling-based.** The server checks each affected recipient’s block Y once every two unpaused seconds. Effects on the same recipient share one check. The last active altitude modifier releases that check when it ends. [Deep Mining](../examples/specs/deep-mining.json) grants up to 50% more mining speed at 80% of the distance from sea level to the bottom.

| Input | Constant | Linear over full range | Vanilla warmth curve |
|---:|---:|---:|---:|
| 100% | 100% | 100% | 100% |
| 50% | 100% | 50% | 100% |
| 40% | 100% | 40% | 80% |
| 25% | 100% | 25% | 50% |
| 10% | 100% | 10% | 20% |
| 0% | 100% | 0% | 0% |

Use `zeroEffectAt` and `fullEffectAt` to set the linear range. Set `fullEffectAt` below `zeroEffectAt` for [a bonus that grows as the input falls](../examples/specs/unstable-fury.json). Vanilla warmth uses `min(1, 2 × condition)`. Use this curve on custom bonuses without applying vanilla warmth a second time. Future numerical requirements could use additional inputs such as shared collectible attributes, blended stats, block state or provider-defined values.

### Host and target tag exclusions

Use native Vintage Story tags where available. For example, the 1.22.7 and 1.23.0-pre.3 entity assets `survival/entities/lore/locust.json` and `locust-hacked.json` both declare the tag `mechanical`. Mods can tag their own creatures the same way without adding their entity codes to Aura.

| Compatibility field | When Aura checks it | Result of any matching tag |
|---|---|---|
| `excludedHostTags` | Before attaching or restoring an instance | Reject the host before creating active state or scheduling work |
| `excludedTargetTags` | After resolving each recipient, before applying an operation | Skip that recipient without affecting other targets |

Both lists are optional and default to empty. Match complete tag identifiers. An exclusion overrides an otherwise allowed host type, category or passing requirement. The checks apply equally to JSON and C# applications. When the host is also the target, both checks must pass.

### Requirements and stacking

The provider checks gameplay requirements. Use the [stacking dictionary](DEVELOPERS.md#stacking) to select categories and specify additional capacity.

## Indefinite effects and talent progression

See [direct effects and talents](DEVELOPERS.md#direct-effects-and-talents) and the [tiered talent example](../examples/specs/talent.json). Reconfirm provider-owned grants on login. Withdraw a grant at tier zero.

## Duration and scheduling

An effect may be instant, timed, permanent, limited by uses, tied to equipment or requirements, or removed on death. A composite duration can end at the first qualifying limit, such as 20 uses or two game days.

For a periodic operation use a trigger such as `{"type":"interval","value":3,"unit":"seconds"}` and a separate timed or permanent duration.

### Convert time once

Allow `milliseconds`, `seconds`, `minutes`, `hours`, `gameHours`, `gameDays`, `gameMonths` and `gameYears`. Resolve calendar units using the current world's calendar lengths and speed when creating the instance. Apply the same rule to periodic intervals.

```text
speed      = SpeedOfTime × CalendarSpeedMul
durationMs = ceil(gameHours × 3,600,000 / speed)
expiresAtMs = auraNowMs + durationMs
```

Reject invalid or nonpositive conversion speeds, nonpositive intervals and overflowing deadlines. Keep timestamps in 64-bit milliseconds. A calendar duration looks like this in JSON.

```json
{ "duration": { "type": "time", "value": 1, "unit": "gameDays" } }
```

With a 24-hour day and effective speed of 30, one game day resolves to 2,880,000 ms or 48 minutes. If the speed doubles ten minutes later, the original effect still has 38 minutes left. A newly created effect lasts 24 minutes. Sleeping or advancing the calendar does not move existing deadlines.

| Operation | Timing rule |
|---|---|
| Create, replace or refresh | Resolve the incoming duration using current settings. A refresh keeps the pulse phase if the interval matches. |
| `AddDuration` | Add or subtract base milliseconds before duration resistance. |
| `MultiplyDuration` | Multiply the remaining time and round up to whole milliseconds. |
| `SetDuration` | Set the remaining base milliseconds. Pass `null` to remove the deadline. |
| `SetExpiration` | Set an absolute deadline using `aura.NowMs`. Pass `null` to remove it. |
| Recalculate scaling | Keep the current deadline. |
| Pause and resume | Preserve remaining milliseconds and interval phase. |
| Save and restore | Keep world deadlines and restore paused player effects from saved delays. |

[Explicit timer edits](DEVELOPERS.md#editing-durations) update the scheduler and preserve stack order. A talent acquired later leaves existing timers alone unless its provider explicitly edits them.

### Offline players

Default `pauseWhileOffline` to `true` for every effect on a player, regardless of its source. Use the same rule for disconnects, timeouts and server shutdown. The world clock and unrelated hosts continue under their own rules. A dropped item or a potion in a chest still uses the world clock.

- On disconnect, save the remaining lifetime and delay to the next action in player data. Invalidate queued work. Do not remove the grant or fire an expiration event.
- Also checkpoint these relative values in ordinary player saves so a restart can restore the last saved state even without a disconnect callback. Online deadlines stay unchanged during autosaves.
- On player readiness, rebuild deadlines once from the current Aura clock plus the saved delays. Offline time creates no missed actions. A permanent effect has no expiry to rebuild. Preserve explicit disablement and recheck talent and equipment ownership before restoring contributions.
- Send the restored status snapshot after reconciliation. A player with 17 seconds remaining and 2 seconds until the next pulse resumes with those same values after an hour offline.

### One scheduler per server world

Use a shared C# priority queue ordered by the next due timestamp. Schedule only the next required action for each instance. Effects without timed work need no queue entry.

1. Insert the next action with its instance ID, revision and deadline.
2. Arm one Vintage Story `RegisterCallback` for the earliest deadline. If an earlier entry arrives, cancel and rearm the callback. Cap long waits to the API's integer delay limit and recheck the deadline on wake.
3. On wake, check the Aura clock and process due entries only while running. Ignore stale revisions from refreshed, removed or paused effects.
4. Schedule the next action from the original interval sequence, preserving its phase. Remove expired contributions and run cleanup once.
5. Arm the next callback or leave the scheduler idle when the queue is empty.

Peeking at the earliest deadline costs O(1). Queue insertion and removal cost O(log n). Compact stale entries when cancellation or frequent refreshes cause significant buildup. Avoid per-effect tick listeners and full scans of active effects.

### Missed executions

Vintage Story callbacks run on game ticks and can be slightly late. Ordinary tick delay must still allow an action to run. The proposed rule treats an occurrence as missed once a later interval boundary has arrived. Process the most recent due occurrence once if still eligible, then schedule the first future boundary.

| Policy | Handling missed intervals |
|---|---|
| **`skip` (default)** | Discard missed occurrences without replaying them |
| `once` | Coalesce missed occurrences into one recovery action |
| `accumulate` | Combine compatible numerical outcomes |
| `catchUp` | Replay individual actions up to a configured cap |

For a three-second interval, a callback at 3.04 seconds handles the three-second action. If the next wake is at 12.04 seconds, skip the six- and nine-second actions, handle the twelve-second action once and schedule fifteen seconds. Never extend the deadline to compensate. Always perform cleanup even when every pending action is skipped.

## Persistence and server load

### Cross-version save format

Use one versioned `aura` subtree of native `ITreeAttribute` values on each persistent host. Vintage Story owns the binary encoding. The [1.22.7 tree reader](https://github.com/anegostudios/vsapi/blob/63d33f70018c606fb0f70ead900fe90625fbd7b2/Datastructures/AttributeTree/TreeAttribute.cs) takes a `BinaryReader`. In [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Datastructures/AttributeTree/TreeAttribute.cs#L181-L208), calling that overload directly is a compile-time error. The engine now uses `ref BinarySpanReader`. Aura and custom effects should use typed tree accessors and avoid implementing binary readers.

| Host | Shared storage contract |
|---|---|
| Item | Use `ItemStack.Attributes`. Temporary attributes are discarded. Keep the instance data on the stack when it moves between inventories. |
| Player or creature | Store authoritative records in `Entity.Attributes`. Use the HUD channel for display. Restore after server entity initialization, when saved attributes and definitions are available. Do not depend on `EntityBehavior.FromBytes(bool)` as the sole server load hook. |
| Placed block with a block entity | Read and write the subtree in `BlockEntityBehavior.FromTreeAttributes` and `ToTreeAttributes`. Defer scheduling until initialization is complete. |

Proposed schema version 1 stores a tree of instances keyed by stable instance ID. This example shows the logical structure of a timed poison record.

```text
aura
  schemaVersion = 1
  instances
    instance-42
      code = "alchemy:poison"
      durationMs = 30000
      expiresAtMs = 117000
      intervalMs = 3000
      nextActionAtMs = 102000
```

Use 64-bit integers for milliseconds. Include charges, stack count, source identity and a provider-owned data subtree when applicable. Never persist engine callback IDs, live object references or session timestamps. Preserve unknown records without activating them.

At an Aura clock reading of 100000 ms, the example poison with 17 seconds remaining and 2 seconds until its next action should tick after 2 seconds and expire after 17. Reloading must not repeat application actions or duplicate timers. Verify this on each version and on an upgraded world copy.

### Persistent clock and server pauses

A timed coating continues while the world runs, even inside an unloaded chest. Paused time and server downtime both contribute zero. Store a deadline on the stack when applying the coating and checkpoint one 64-bit counter per world. No inventory traversal or per-item callback is needed for an inactive coating.

```text
auraNowMs   = savedBaseMs + (unpausedMsNow - unpausedMsAtLoad)
expiresAtMs = auraNowMs + durationMs                 (on application)
remainingMs = max(0, expiresAtMs - auraNowMs)       (on access)
```

1. Initialize once per world on creation or load. Read `aura:elapsedMs` with `ISaveGame.GetData<long>` (default 0) and capture the unpaused counter at that instant.
2. On `GameWorldSave`, write the current `auraNowMs` with `ISaveGame.StoreData<long>`. Keep the in-memory base and initial counter fixed through all autosaves to avoid double counting.
3. On restart, load the saved base and capture a fresh unpaused counter baseline. When a stack becomes relevant, compare its deadline against the restored clock before displaying or applying the effect. Explicitly paused effects store remaining time and rebuild deadlines on resume.
4. Test two consecutive autosaves, a clean restart and a crash. Only time through the last successful checkpoint is recoverable. Verify final-save timing on both builds. Do not rely on a shutdown callback to run before a save.

Both [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f70018c606fb0f70ead900fe90625fbd7b2/Server/API/IServerEventAPI.cs#L100-L104) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Server/API/IServerEventAPI.cs#L116-L120) describe shutdown unload events for loaded chunks only. An already unloaded chest may never receive another event before restart.

#### Pause and resume rules

- On pause, freeze the shared clock and suspend dispatch. Save the frozen reading if a world save occurs. On resume, rearm the earliest pending action using its remaining delay. All stored deadlines stay unchanged. A pause creates no missed ticks, including for `catchUp` effects.
- On [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a3d7112e1273be7449bcc461a7aecb8/Server/API/IServerWorldAccessor.cs#L66-L74), use differences in `GetTotalUnpausedTimeMs()`. Do not subtract pauses a second time.
- On [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f70018c606fb0f70ead900fe90625fbd7b2/Server/API/IServerEventAPI.cs#L226-L234), verify the behavior of `ElapsedMilliseconds` during both single-player pauses and server suspension. If it advances, accumulate only running intervals. `ServerSuspend` is a repeatable request, so verify actual pause boundaries and handle duplicate notifications and cancelled suspensions. Confirm single-player coverage separately. Never infer a pause from a late callback alone.
- Freeze the HUD countdown during actual pauses and reconcile it with the server on resume. Opening a menu on one multiplayer client leaves a running server's clock unchanged.

### Merging and splitting item stacks

Effect values belong to each item in a stack. When otherwise compatible stacks carry the same effects, average each corresponding numeric effect value by the number of items actually combined. Keep fractional values. This rule applies to item stacks independently of the stacking policy for active effects.

```text
newValue = (destinationCount × destinationValue + movedCount × sourceValue)
           / (destinationCount + movedCount)
```

| Operation | Result |
|---|---|
| Combine one 10 HP potion and one 5 HP potion | Two potions restoring 7.5 HP each |
| Split those two potions | Each restores 7.5 HP |
| Move one of four 5 HP potions into three 10 HP potions | Four potions at 8.75 HP each. The three left behind still restore 5 HP each. |

For matching timed effects, average **remaining duration** independently of effect strength. Different remaining times are compatible. Read both timers at the same Aura clock instant, then use the quantities actually combined.

```text
remainingMs = (destinationCount × destinationRemainingMs + movedCount × sourceRemainingMs)
              / (destinationCount + movedCount)
expiresAtMs = auraNowMs + remainingMs
```

For example, merging three items with 10 minutes left and one with 30 minutes left gives four items with 15 minutes each. Preserve the original deadline of any items left in the source stack. Replace any scheduled destination expiration with the new deadline. Keep the resolved time in milliseconds without repeating calendar conversion.

For matching charged effects, apply the same quantity-weighted average to **remaining charges per item**. Mod authors may prefer a maximum stack size of one for charged items. Aura respects the item's stack limit and imposes no extra restriction for charges. Combining one item with 5 charges and one with 2 gives each item 3.5 charges. Preserve fractional balances through splits and saves. Items left in the source stack keep their original charge count.

On split, copy each effect and its per-item value to both stacks. Preserve any running deadline. Track the resulting stacks independently so using one cannot alter the other. Avoid rounding during merges or changing shared JSON definitions.

Vintage Story checks stack equality before normal merging in [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L2538-L2570) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Collectible/Collectible.cs#L2713-L2745). Use the collectible merge hooks for eligible items. Compare matching effect IDs and operation fields, preserving vanilla restrictions, stack limits and unrelated attributes. Do not globally ignore Aura attributes. Average only after confirming the quantity transferred.

### Host lifecycle

- **Items** — Store instance state in namespaced `ItemStack.Attributes` and mark changed inventory slots dirty. Apply per-item merge and split rules during transfers.
- **Entities** — Let the central manager track active instances by host. Apply stat contributions with unique source keys and remove only the relevant contribution. Rebuild temporary contributions exactly once on restore.
- **Placed blocks** — Prefer `BlockEntityBehavior` and tree serialization. A position registry for ordinary blocks without block entities is a possible later extension.
- **Inactive hosts** — Check stored deadlines lazily on access when nothing must happen at expiration. Remove active bonuses before detaching a host. Effects with required side effects need scheduling or explicit reconciliation on load.
- **Restarts** — Keep resolved durations, intervals and deadlines in Aura clock units. Recreate scheduled callbacks only for active hosts.
- **Live changes** — Listen for equipment, attribute, wear and repair changes. Recalculate affected contributions only. Use limited reconciliation for integrations that cannot notify the library.
- **Networking** — The server owns gameplay. Send clients the initial remaining time and subsequent changes. Let the HUD count down locally between updates.

## Item tooltips

Hover over an item with stored Aura effects to see what it does, how long it lasts and any remaining charges or wear. Turn off **IMM → Aura status bars → Show item effect tooltips** to hide all Aura item sections on your client. This is enabled by default. See [provider localization and examples](DEVELOPERS.md#item-tooltips).

## Player status HUD

Buffs appear above debuffs beside the upper-right minimap. If the minimap is closed or moved to another corner, the screen's right edge becomes the anchor. Each bar starts on the right, fills leftward and wraps after ten icons. Extra buff rows move the debuff bar down. The HUD ignores mouse and keyboard input.

The client draws each active instance once, in the first matching bar. Only descriptive tags participate. Stored, disabled, suppressed and instant effects have no icon. Timers refresh locally once a second in the standard Vintage Story font. `HH:MM` means hours and minutes, rounding a partial minute up. A permanent effect has no timer.

Timers use **in-game time** by default. In IMM, open **Aura status bars** and turn off **Show timers in game time** to see real hours and minutes on all bars. You can also set `"UseGameTime": false` in `ModConfig/aura-hud.json`. At 30× calendar speed, two real minutes remaining appear as `01:00` in game time or `00:02` in real time. Changing the display leaves effect durations and pause rules unchanged.

### Filters and layout

The client creates `ModConfig/aura-hud.json` on first use. The [default file](../examples/hud/aura-hud.json) contains an ordered list of bars and a filter dictionary. Edit the file directly or change **Buff tags** and **Debuff tags** in the optional [Integrated Mod Manager](https://mods.vintagestory.at/show/mod/66824). The client reads saved changes without restarting.

- `buff,blessing,-hidden` accepts either positive tag and excludes any effect tagged `hidden`. Matching is exact and case-sensitive. Spaces around entries are ignored. Empty filters match nothing.
- The defaults are `buff` and `debuff`. A mixed effect appears once in the buff bar. Set the buff filter to `buff,-debuff` to move mixed effects to the debuff bar.
- Each bar has its own start position, growth direction, icon size, text size, gap and wrap count. See [the layout options](DEVELOPERS.md#status-bars) for additional bars. The timer switch also applies to custom bars.

### Provider icons

Supply a top-level `icon` such as `"icon": "workwear:textures/effects/precision.png"`. Ship the PNG at `assets/workwear/textures/effects/precision.png` on the client. Icons scale proportionally and center in a square capped at 64 physical pixels. Missing art uses an outlined square with the first two characters of the local effect code.

## Extension API for mod authors

Register operations in server-side `Start`. Registration closes at `AssetsLoaded`. See [the operation contract](DEVELOPERS.md#operation-contract).

### Server-only providers and client display

Aura itself runs on both sides. [Vintage Story 1.23](https://wiki.vintagestory.at/1.23.0-pre.1) skips assembly loading and compilation for mods intended only for the opposite side. Never require gameplay types from a server-only provider to construct a client status. Keep Aura's network message types fixed across providers.

Clients resolve provider textures locally. An asset path does not transfer a PNG. Ship custom art and translations to clients that should display them. In multiplayer, defer any client lookup requiring registered game items until the server assets are available.

### Public effect queries

Expose read-only snapshots to third-party mods through the server API. The following signatures are proposed. A host can be an item stack, entity or supported placed block. A target query also finds effects supplied by other hosts, such as a jacket granting a bonus to its wearer.

| Query | Result |
|---|---|
| `HasEffect(host, code)` | Whether the host owns an active instance of the qualified code |
| `GetEffect(host, instanceId)` | One retained instance, including a disabled grant, or null |
| `GetActiveEffects(host)` | All active instances on this host, including independent stacks |
| `GetEffectsAffecting(target)` | Active contributions received from every source |
| `GetEffectsByTag(host, tag)` | Active instances with the exact effect tag |
| `GetRemainingDuration(instance)` | Remaining milliseconds on the Aura clock, or null without a time limit |
| `GetStackCount(host, code)` | Current stack count |

Include instance ID, qualified code, tags, source, host, target, state and applicable values in each snapshot. Active queries omit disabled, suppressed and expired instances. Return empty collections for no matches. Check deadlines on access without loading unrelated chunks. Queries must not activate effects or refresh timers.

### Public lifecycle events

Other mods can subscribe to server-side notifications without implementing the observed effect. Publish each transition after committing its state so listeners can safely query the result. Include the effect code, host, target, source, instance ID when available, reason and relevant before/after snapshots.

| Event | When it fires |
|---|---|
| `OnEffectApplied` | A new instance is accepted |
| `OnEffectRefreshed` | An existing instance's duration is renewed |
| `OnEffectStacked` | An existing stack count increases |
| `OnEffectUpdated` | A tier, scaled value or other property changes outside a more specific transition |
| `OnEffectDisabled` | An instance is retained but deactivated |
| `OnEffectEnabled` | A retained instance becomes active again |
| `OnEffectExpired` | A lifetime limit is reached |
| `OnEffectRemoved` | An instance ends explicitly, for example on talent reset or replacement |
| `OnEffectRejected` | An application attempt fails, with the reason and no new instance |

An expiration produces one terminal event. Repeated unchanged grant notifications produce none. Restoring saved state must not replay application rewards. Unsubscribe on disposal and isolate listener failures so one integration cannot prevent cleanup or delivery to others.

## Acceptance checks

- Move one of three items with 2 charges into a stack of three with 5 charges. Verify four items with 4.25 charges each and two with 2 each. Split, save and reload without rounding or duplicating charges.
- Move one of two items with 30 minutes left into a stack of three with 10 minutes left. Verify the four merged items each have 15 minutes left, the remaining source item still has 30 minutes and splitting the merged stack preserves its new deadline.
- Disconnect with 17 seconds remaining and a pulse due in 2 seconds. Keep the world running, restart and reconnect. Verify the same delays, one active timer and no catch-up damage.
- Merge 10 HP and 5 HP potions, split and use each for 7.5 HP. Verify partial transfers conserve total healing and leave the source remainder unchanged. Check rejected transfers leave both stacks untouched.
- Join with two client languages. Verify localized labels and default-language fallback, then remove both translations and verify the effect ID appears.
- Query a mixed effect separately by `buff` and `debuff`. Verify both return the same instance ID, the HUD lists it once and removal clears both modifiers. An effect tagged only `physical` is neutral.
- Query two independently timed poisons from different mods by the `poison` and `debuff` tags. Verify distinct IDs and deadlines. A rejected mechanical target should produce one rejection and no active instance.
- Observe a talent grant, tier change, disable, enable and reset from another mod. Verify each transition is delivered once, with separate terminal events for natural expiration and explicit removal.
- Learn tier 1, repeat the notification and upgrade to tier 2. Expect one +10% contribution and one untimed icon. Disable, upgrade to tier 3 and reconnect. Expect no bonus until enabled, then +15%. Reset and confirm no grant remains after restart. Repeat reset while disabled and verify unrelated stat contributions survive.
- Drop a coated spear and separately throw one into the ground. Unload and reload the chunk, then have another player recover each spear. Verify unchanged charges, original deadlines, no duplicated effects and no bonus left on the previous holder. Repeat after expiration.
- Spawn and reload a player, wolf, locust and modded creature. Verify active state restores once without a custom target behavior, vanilla behaviors remain intact and locusts reject poison. Test direct application to an entity without vanilla health.
- Load a JSON-only consumer and a C# provider in either order. Verify a cross-mod reference resolves on the server. Join without the server-only provider on the client and verify the fallback HUD. Reopen a world to check for duplicate registrations.
- Verify that scrolling the expanded status list leaves the selected tool unchanged. Close the list and verify normal hotbar scrolling with the passive HUD visible.
- Trigger a charged effect without a vanilla wear action. Verify that only the charge count decreases and that repairing the item leaves the charge count unchanged.
- Damage and break a held tool, wear and repair clothing across the 50% threshold, and take armor damage. Verify one effective update per change and no timer reset. In 1.23, check the finished modular armor stack after damage.
- Scroll between held tools, replace a selected tool without scrolling, swap hands, and exchange two jackets of the same type with different condition. Check for stale bonuses, double activation and timer resets. Repeat after reconnect and respawn.
- Coat a sword for 30 minutes and unload its chest. Run 10 minutes, pause for 5, save during the pause, resume for 10 more minutes, save and restart. Expect 10 minutes left. A periodic action due 2 seconds after pause begins must still have 2 seconds left at resume.
- On 1.23, targeting a loose armor part creates no effect. Equipping a finished modular piece applies its configured bonus once, regardless of component count.
- Direct poison on a tagged locust creates no instance, timer, damage or HUD entry. A target-only exclusion lets a mechanical dispenser affect a wolf while skipping a locust in the same area.
- Two mods can use the same local effect name under different domains. A third mod can reference either by full ID.
- A jacket at 40% condition gives 80% of its configured bonus. Repair, unequip and re-equip update it without duplicating contributions.
- Changing calendar speed affects new applications only. Save and reload preserve the original converted duration and phase.
- A delayed periodic effect skips missed actions by default. It always cleans up, including when a wake occurs after expiration.
- Refreshing or removing an effect invalidates its old scheduled action. A stale callback cannot remove a newer application.
- Thousands of unrelated long-duration effects require no full duration scan. An empty queue leaves no scheduler callback armed.
- At unit scale, verify 40 px icons and the 64 px cap at higher scale. Check missing art, wrapping, equipment removal and timer expiry.

## Issues

- **Deferred AuraCombat extension — accepted behavior if a melee weapon breaks.** If the weapon breaks before `DidAttack` fires, its effects do not apply to that hit. Aura still evaluates the attacker's own effects. No fix is planned.

## Later consideration

These ideas from the ArcanumLib comparison are deferred. They are outside the current implementation plan.

| Feature | Question to resolve later |
|---|---|
| Custom runtime instance data | How can providers attach transient objects alongside saved attributes? |
| Generalized stat update batching | Can multiple stat changes share a flush without delaying gameplay updates? |

## Open decisions

- Final asset path, schema version and exact public API signatures.
- Exact limits for catch-up work, simultaneous expirations and stale queue compaction.
- Optional automatic C# discovery.

## Vintage Story references

Use published Vintage Story source and API documentation for implementation checks. Check both supported versions before adopting newer APIs.

- [ModSystem lifecycle source](https://github.com/anegostudios/vsapi/blob/master/Common/API/ModSystem.cs) and [asset discovery API](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IAssetManager.html)
- [Event callback source](https://github.com/anegostudios/vsapi/blob/master/Common/API/IEventAPI.cs), [world clock](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IWorldAccessor.html) and [calendar settings](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.IGameCalendar.html)
- [ItemStack](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.ItemStack.html), [Entity](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.Entities.Entity.html), [EntityStats](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.EntityStats.html) and [BlockEntity](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.BlockEntity.html)
- [Clothing condition and warmth](https://wiki.vintagestory.at/Clothes)
