# Developing with Aura 0.5

Aura manages effect state on the server and renders visuals on the client. Add `"aura": "0.5.29"` to your mod's dependencies and reference Aura.dll, VintagestoryAPI.dll and Newtonsoft.Json.dll when compiling. Install the same Aura ZIP on server and clients. Use the server thread for every mutation. Register operation types in your server-side `Start` before assets load. Apply effects once the world and recipient are ready.

```csharp
using Aura;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;

var aura = api.ModLoader.GetModSystem<AuraSystem>();
```

Your mod decides when crafting, drinking, equipping, unequipping and talent events occur. Aura handles the state transitions. You can construct a specification entirely in C# or parse an object supplied by your mod. There is no required JSON directory or registration step for an effect code.

## Three different objects

| Object | Lifetime | Example |
|---|---|---|
| `EffectSpec` | Immutable data containing a logical code and operation settings | Seven points of healing |
| `StoredEffect` | Saved under a provider-selected ID. Item stat modifiers apply on the stack and entity effects await application or linking | A potion's contents |
| Applied instance | Owned by an entity target, reported as an `EffectStatus` snapshot | The timed benefit after drinking |

The stored ID is local to the holder. A source key identifies a provider on a target. The applied instance ID identifies one running or suppressed copy. Use a stable, distinct source for each equipment slot, talent or independently removable effect family. The logical code determines same-effect stacking. Two effects may use the same operation and modify the same stat while having unrelated logical codes.

## A crafted brew

The following complete specification is [brew.json](../examples/specs/brew.json). You can also embed this object under a provider-owned property in an item, block or entity asset. Pass that property's JSON to `EffectSpec.Parse`. Aura does not scan arbitrary asset properties.

```json
{
  "code": "example:speed-brew",
  "tags": ["buff", "speed"],
  "duration": { "type": "time", "value": 60, "unit": "seconds" },
  "stacking": { "brew": 1, "sameEffect": 0 },
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.2 }
  ]
}
```

During crafting, copy the asset data and set the rolled values on the output. Here `output` is an ItemStack. Call `Add` once for a new product. Supply the actual owning slot's dirty callback if the stack is already in inventory.

```csharp
var data = EffectSpec.Parse(brewJson).ToJson();
data["operations"]![0]!["value"] = rolledSpeed;
data["stacking"]!["brew"] = hasBrewingTalent ? 1 : 0;
var brew = new EffectSpec(data);
aura.Validate(brew);
aura.Storage(output).Add("example:contents", brew);
```

When the player drinks one portion, use the actual portion. This example assumes the caller has already checked that a portion is available and the inventory transaction can succeed.

```csharp
var bottle = aura.Storage(portion);
bool accepted = bottle.Apply("example:contents", player.Entity, "example:drink-speed");
if (accepted)
{
    // Finish consuming the portion and mark its owning slot dirty.
}
```

`Apply` snapshots the current stored values. Removing the bottle leaves the applied effect intact. A rejected application returns false. Invalid configuration can throw during validation or application. Handle errors at your mod's input boundary. Aura never takes an inventory item. Charges live on the supplied stack, so split a single portion before changing per-item state in a multi-item stack.

## Entity properties

Check the [server setting](Readme.md#entity-property-switch) before designing a feature around [Sure-footed](../examples/specs/sure-footed.json) or [Climbing reach](../examples/specs/climbing-reach.json). A successful application can be suspended while the switch is off and can still spend a stored charge. Property-only effects retain their timers and stacking slots. A mixed effect keeps its other operations.

Fixed values are usually fine. Frequent changes can raise CPU and network load, especially with polling-based scaling such as weight changing with altitude. Prefer a fixed bonus. For networked properties the server publishes changed values in `aura:entityProperties`. Clients read the current overrides when an entity appears and restore fields that disappear. The two fall-damage fields stay server-side. Do not edit the watched tree directly. Concurrent changes to the same field by other mods are outside current compatibility guarantees.

## Character selection

Apply [character-selection.json](../examples/specs/character-selection.json) once on the server. On success, tell the player to run `.charsel`. Check the return value before consuming the item. Existing permission, including an admin grant, prevents another dose. Creative players already have access. Vanilla handles the confirmation and resets the permission. See [eligibility and lifetime](EffectTypes.md#character-selection).

## Conditional effects

Use [attribute comparisons](EffectTypes.md#attribute-comparisons) for flags, strings, array membership and missing keys. [Scout stride](../examples/specs/scout-stride.json) checks a watched skill flag and a private stance. For a live update after writing the stance, call `aura.NotifyAttributeChanged(entity, "example:stance")`. Mark the `example:skills` watched parent dirty after changing a nested skill. [Tempered blade](../examples/specs/tempered-blade.json) reads the material from `collectibleAttribute` and the crafting marks from `stackAttribute`. The former reads the definition’s JSON attributes and the latter reads the current stack. Item conditions are sampled when consumed. Links reevaluate on slot notification.

For the [tempered blade](../examples/specs/tempered-blade.json) example, the collectible JSON includes `"attributes": { "example:smithing": { "material": "steel" } }`. Write the crafting marks on each stack through `ITreeAttribute`. This example uses `Vintagestory.API.Datastructures.StringArrayAttribute`.

```csharp
if (slot.Itemstack is {} stack)
{
    stack.Attributes["example:marks"] = new StringArrayAttribute(new[] { "forged", "tempered" });
    aura.NotifyAttributeChanged(slot);
}
```

The example requires `example:cracked` to be absent. Setting the flag to false still leaves the key present. Use `equals` for a stored flag and `exists` for presence.

Use [nested any and all groups](EffectTypes.md#condition-groups) to combine item, player and environmental conditions. [Cave diver](../examples/specs/cave-diver.json) grants speed to a bowyer, a submerged recipient or someone in a dark area with little skylight. For total ambient illumination use `light`. For sky exposure independent of time use `sunlight`. Neither requires combining light readings yourself. Player checks listen to `characterClass` and `extraTraits`. After calling `SetStringArray("extraTraits", codes)` or modifying the array in place, call `player.WatchedAttributes.MarkPathDirty("extraTraits")`. Vanilla does not notify listeners for this array setter automatically.

## Health, stability and protection

Use [flat HP](../examples/specs/flat-health.json) or [percentage HP](../examples/specs/health-percent.json) for an instant dose. For periodic payouts add an interval and duration as in [Bleeding](../examples/specs/bleeding.json). [Recovery](../examples/specs/recovery.json) combines periodic healing with a live health threshold. See [condition inputs, units and notifications](EffectTypes.md#numerical-activation-conditions). Check the return of `Apply` before consuming a dose. A suspended lasting effect still counts as accepted and reserves capacity.

[Maximum HP bonuses](../examples/specs/vitality.json) add to `maxhealthExtraPoints`. Each independent percentage instance snapshots the current maximum including existing bonuses. Keep the grant source stable across tier updates and reconnects to retain the snapshot. Vanilla schedules recalculation.

A single instant effect can change one meter. Use a separate application for each instant action.

```csharp
var healing = EffectSpec.Parse("""
    {"code":"example:heal-quarter","operations":[{"type":"aura:modifyHealthPercent","percent":25}]}
    """);
bool accepted = aura.ApplyDirect(player.Entity, healing, "example:heal-dose");
```

Use [oxygen deprivation](../examples/specs/oxygen-deprivation.json) for a binary air cutoff. An active `aura:waterBreathing` counters it even on land. The target needs the vanilla breathing behavior. The game controls depletion and recovery. No additional polling is required.

See [health](../examples/specs/health-percent.json), [stability](../examples/specs/stability-percent.json), [water breathing](../examples/specs/water-breathing.json) and [freeze protection](../examples/specs/prevent-freezing.json) for complete inputs. The protections can share a timed or permanent effect with other continuous operations. Use a permanent spec for linked gear or a provider grant. See [survival operations](EffectTypes.md#survival-operations) for eligibility, units and expiry behavior.

## Continuous entity effects

For ordinary falls, use [`fallDamageFactor`](EffectTypes.md#choosing-fall-protection) alone. Reserve Gravity resistance or immunity for effects that should also affect void damage.

**Leave entity weight unchanged unless you understand all affected mechanics.** Weight can influence [AI target selection](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/AI/TasksRefactored/AiTaskBaseTargetable.cs#L382-L387) and, in [1.23 pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/Entity.cs#L944-L960), both incoming and outgoing knockback on qualifying hits. Changing weight for knockback resistance alone can alter which creatures target the entity. Use [entity property modifiers](EffectTypes.md#entity-property-modifiers) only on servers that have opted in. `modifyStat` cannot change `EntityProperties.Weight`.

Use [damage resistance](../examples/specs/damage-resistance.json) or [damage immunity](../examples/specs/damage-immunity.json) on the recipient. Supply `damageTypes` as an array of [vanilla names](EffectTypes.md#damage-resistance-and-immunity). Resistance uses `1 − value`. To increase incoming healing by 20%, use either `aura:damageResistance` with `"damageTypes":["Heal"],"value":-0.2` or `aura:healingMultiplier` with `"value":1.2`. Applying both would grant 44% more healing.

Use [natural regeneration](EffectTypes.md#natural-regeneration) for passive recovery. Store `{"type":"aura:naturalRegenMultiplier","value":1.5}` in a continuous effect. Vanilla already calculates the proportional saturation cost. Adding a separate `hungerrate` penalty increases that cost again and also affects ordinary hunger. See [fast recovery](../examples/specs/natural-regeneration.json).

Apply [reduced healing](../examples/specs/healing-multiplier.json) to the recipient. Each instant heal and each healing tick uses the multiplier active at payout. For a third-party healing spell use the vanilla health pipeline.

```csharp
var treatment = new DamageSource {
    Source = EnumDamageSource.Internal,
    Type = EnumDamageType.Heal,
    Duration = TimeSpan.FromSeconds(10),
    TicksPerDuration = 5
};
player.Entity.ReceiveDamage(treatment, 20f);
```

This schedules five 4 HP heals. Each tick under `value: 0.8` heals 3.2 HP before other modifiers and the maximum HP cap. Do not pre-scale the spell. Direct writes to `Health`, passive regeneration and revival bypass the modifier.

Use [steady mind](../examples/specs/temporal-stability-drain.json) as a grant or link to a player. The multiplier acts on environmental drain independently of Prosequor. [Lantern glow](../examples/specs/emit-light.json) is a timed entity effect. To use it on equipment, change the duration to permanent and use the [equipment link](#equipment-links) pattern. The entity emits light while the link contributes. These operations accept `whileEnabled` and can share one specification when the target supports them all.

## Hot items

Apply [Smith’s hands](../examples/specs/heat-resistant-hands.json) to a player using a grant, a link or a timed effect. To upgrade a smithing talent, update its grant with `allowCrafting` set to true alongside `allowHolding`. A separate source can also grant crafting alone. [Heat-resistant hands](EffectTypes.md#heat-resistant-hands) bypasses the selected inventory checks. Fire immunity alone still allows forced drops.

## Night vision

Apply [fixed night vision](../examples/specs/night-vision.json) to a player for a 90-second goggles effect. Use [adaptive night vision](../examples/specs/night-vision-prosequor.json) as a permanent grant and revoke it when the talent is lost. Set `perceptionBonus` to an integer, including zero. If your mod needs a fallback, choose the fixed operation when `api.ModLoader.IsModEnabled("prosequor")` is false. Including both operations activates both visuals when Prosequor is present.

See [night vision behavior and limits](EffectTypes.md#night-vision). Filtering a tag out of the HUD leaves its visuals active.

## Seven and ten points of healing

For damage, pass a negative flat value or percentage. Both health operations accept an optional `damageTypes` array. The [mixed damage sample](../examples/specs/mixed-damage.json) uses the [least resisted type](EffectTypes.md#choosing-damage-types) on each hit. Omit the field for `Injury`.

Use `aura:modifyHealth` for standard flat healing. [heal.json](../examples/specs/heal.json) demonstrates the separate custom operation used by the [test provider](../tests/SpecTests.cs).

```csharp
static EffectSpec Healing(float amount) => new(JObject.FromObject(new
{
    code = "example:heal",
    operations = new[] { new { type = "aura:modifyHealth", value = amount } }
}));

aura.Storage(firstPotion).Add("example:contents", Healing(7));
aura.Storage(secondPotion).Add("example:contents", Healing(10));
```

An omitted duration selects an instant action. The operation must implement `IInstantOperation`. Its `CanApply` runs before `ApplyOnce`. Instant actions leave no record, timer or HUD entry. Omit stacking. Descriptive tags are optional.

## Item modifiers

Use [flexibility.json](../examples/specs/flexibility.json) on eligible finished armor. The provider handles metal checks, coating application and oil consumption. Store item operations together on that stack. [Quiet armor](../examples/specs/quiet-armor.json) combines `aura:silentArmor` with `aura:modifyItemStat`. Keep entity operations in a separate specification. All five signed wearable modifiers and clothing warmth support `add` and `multiply`. See the [item keys and examples](EffectTypes.md#item-stat-modifiers).

```csharp
var armor = aura.Storage(slot);
var oil = EffectSpec.Parse(oilJson);
armor.Add("example:oil", oil);
double? remaining = armor.Get("example:oil")?.RemainingWear;
```

Use `Set(new StoredEffect("example:oil", oil))` to replace a coating in the same slot with a fresh wear budget. Use `Set(entry with { Enabled = false })` to preserve its remaining budget while disabled. Use `Remove(id)` for removal. A timed item modifier starts on storage and keeps a stored deadline across edits. Remove it and add it again for a fresh timer. Prefer the `ItemSlot` overload for equipped items so vanilla refreshes equipment. Pure item rows have no charges, entity application, player HUD or tier table.

Item rows share the holder's same-effect and tag limits. The newest eligible row wins conflicts, and earlier rows resume when space opens. The only explicit item overflow policy is `suppress`. Use a single stored ID to replace oils permanently. Active rows run oldest first, then in JSON order. The server schedules only the next timed item expiry per equipped character slot. A stack outside those slots checks deadlines on read.

For [craftsmanship.json](../examples/specs/craftsmanship.json), write `slot.Itemstack.Attributes.SetFloat("craftsmanship", 75f)` before attaching the effect. After later changes use `aura.NotifyAttributeChanged(slot)`. For [rage.json](../examples/specs/rage.json) use a permanent grant and update its server attribute as follows.

```csharp
aura.UpsertGrant(player.Entity, EffectSpec.Parse(rageJson), "example:rage");
player.Entity.Attributes.SetFloat("rage", 60f);
aura.NotifyAttributeChanged(player.Entity, "rage");
```

For [nested attributes](EffectTypes.md#nested-attribute-paths) use the same path format for scaling and conditions. For example, `"key":"health.currenthealth","relativeTo":"health.maxhealth"` with `"source":"watchedAttribute"` returns 0.25 at 5 of 20 HP. See [Last stand](../examples/specs/last-stand.json). With custom attributes, notify Aura when either operand changes. A private entity notification for `"skills"`, `"skills.archery"` or `"skills.archery.level"` reaches a reader of `"skills.archery.level"`. When changing a watched subtree, mark its top-level parent dirty. A stored item application samples both item paths once. Links keep both live.

To use automatic watched notifications, change the source to `watchedAttribute` and call `player.Entity.WatchedAttributes.SetFloat("rage", 60f)`. Omit the manual notification. For custom wear paths bypassing vanilla, call `aura.NotifyItemWear(slot, actualLoss)` once after the change. Use positive durability points or a positive clothing condition delta. Never duplicate a vanilla damage or condition callback. For repairs just mark the slot dirty.

For reverse scaling, set `zeroEffectAt` higher than `fullEffectAt`. [Unstable Fury](../examples/specs/unstable-fury.json) uses 1 and 0 for temporal stability. For a bonus that starts below 80% durability and reaches full strength at 40%, use `"scaling": {"source":"durability","zeroEffectAt":0.8,"fullEffectAt":0.4}`. Equal endpoints are invalid.

[Altitude scaling](EffectTypes.md#altitude-scaling) is **polling-based**. Use `"scaling": {"source":"altitude","zeroEffectAt":0.1,"fullEffectAt":0.5}` on `aura:modifyStat` for a bonus that starts 10% of the way from sea level to the top and reaches full strength halfway up. See [Deep Mining](../examples/specs/deep-mining.json) for the reverse direction. All altitude operations on the same recipient share one two-second server check. The [server polling switch](Readme.md#server-polling-switch) can disable these contributions without stopping the parent effect. The switch covers Aura-managed polling only. Provider callbacks and timers continue.

See [item stat keys, wear and scaling](EffectTypes.md#item-stat-modifiers) for the full input contract.

## Equipment links

> **Keep the timer on the object it affects.** Give the wearer a permanent bonus through `Link` and unlink it on unequip. For temporary changes to the equipment itself, use a timed item modifier. A timed entity spec cannot be linked directly. Avoid using a storage deadline to simulate a personal countdown. That deadline follows the item through transfers, continues while unequipped and is shared by every live link. Editing one linked timer changes the deadline for everyone.

For a separate timed status, call `Apply` on the intended recipient. A provider can keep a 30-minute coating on a sword and apply 15 seconds of poison to an enemy on hit. The enemy's poison then expires independently of the coating.

`aura:emitLight` illuminates the recipient entity. Linking it to a wearer makes the wearer emit light. Aura currently has no operation for making an individual armor stack emit light on its own.

[condition.json](../examples/specs/condition.json) grants up to +0.1 walkspeed, with full strength at half durability. The same source works for clothing, armor and tools. Use a permanent or wear-limited entity effect. The provider owns equip and unequip events.

```csharp
var equipment = aura.Storage(slot);
const string id = "example:stride";
const string source = "example:feet";
// At creation only
equipment.Add(id, EffectSpec.Parse(conditionJson));
// On equip or provider reconfirmation
equipment.Link(id, player.Entity, source);
// On unequip
aura.Unlink(player.Entity, source);
```

`Set` preserves an existing link when the same permanent code changes values. Removing, disabling or replacing the stored code ends that link. Link again on re-enable. Reacquire views and reconfirm links after login, entity replacement or stack replacement. Unlink on removal or unloading of an external host. A linked effect can be suppressed and resume without losing ownership. A passive storage deadline also bounds the lifetime of a live link.

## Direct effects and talents

```csharp
aura.ApplyDirect(player.Entity, brew, "example:reward");
var talent = EffectSpec.Parse(talentJson);
aura.UpsertGrant(player.Entity, talent, "example:tolerance-skill", tier);
aura.SetEnabled(player.Entity, "example:tolerance-skill", false);
```

Use [talent.json](../examples/specs/talent.json) for the tiered example. A grant requires a permanent specification. Repeating the same grant is idempotent. Tier zero withdraws it. A disabled grant remains disabled through updates until explicitly enabled. Reconfirm grants after login. Direct permanent applications have no time limit and follow the death policy below.

## Player death

Use the optional **top-level boolean** `persistThroughDeath`. Omit it or use `false` for normal cleanup. Use `true` for effects such as [learned talents](../examples/specs/persistent-talent.json).

```json
{
  "code": "example:training",
  "persistThroughDeath": true,
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:modifyStat", "stat": "meleeWeaponsDamage", "value": 0.15 }
  ]
}
```

| Source | Omitted or false | True |
|---|---|---|
| Direct application or consumed potion snapshot | Dispelled on the dead player | Keeps its identity and remaining time |
| Grant directly on the player | Removed even if permanent | Keeps its tier and enabled state. Reconfirm after login as usual. |
| `aura.Storage(player.Entity)` | Entry removed and its live links end | Keeps the entry, charges and links |
| Item, block or another entity supplying a live link | Follows the external host | Same |
| Item modifiers and unused potions in inventory | Remain on their stacks | Same |
| Completed instant action | No reversal or replay | Same |

A preserved timer stops at death and continues from its remaining duration on respawn. This also freezes periodic pulses and their progress. The server counts overlapping offline and death time once. Continuous contributions stay attached. Stacking is reevaluated when other effects disappear, so a suppressed copy can become eligible. The flag grants no immunity to explicit removal, replacement, expiry or uninstall.

Inspect `status.Spec.PersistThroughDeath` and `status.IsPaused`. The latter describes a suspended clock. `Changed` reports `death` for a removed live instance, `deathPaused` for a paused timer and `deathResumed` for a timer resumed in memory. A permanent effect without scheduled work needs no pause notification. Dormant records and stored specifications have no live callbacks.

The server uses the player's saved rows, active effects and outgoing link index. It does not poll players or scan inventories.

## Host storage

| API | Persistence and responsibilities |
|---|---|
| `aura.Storage(slot, hostTags)` | Uses the current stack and calls `slot.MarkDirty()` on writes. |
| `aura.Storage(stack, markDirty, hostTags)` | ItemStack attributes. Supply a callback and relevant host tags when needed. |
| `aura.Storage(entity)` | Entity attributes. Uses the entity tag registry unless you supply tags. |
| `aura.Storage(blockEntity, hostTags)` | Add `"entityBehaviors": [{"name": "AuraStorage"}]` to a block with a block entity. Writes through its behavior and marks the block entity dirty. |

Call `List()`, `Get(id)`, `Add(id, spec)`, `Set(stored)` or `Remove(id)` on a view. For a stored entity effect, `storage.Add("example:dose", spec, charges: 10, lifetime: 30, unit: "minutes")` creates ten uses with a shared deadline. Each accepted snapshot spends one charge. Links do not spend charges. Unlinked storage expires lazily on access. `ExpiresAtMs` is an absolute Aura world-clock value. Use `aura.NowMs` for comparisons. Storage time and the duration starting at application are independent. Player applied timers freeze offline. Item and block storage deadlines use world time even while unloaded.

The tree key is `aura:stored`. Ordinary splits copy the tree. Different data can prevent vanilla merging. Custom transfer hooks must verify compatible identities and permissions and handle any weighting themselves. `StackValues.Merge` provides arithmetic for values, remaining lifetime and charges. Aura observes slot dirty notifications and leaves inventory transfer rules to the provider.

## Stacking

```json
{
  "code": "example:tonic",
  "tags": ["buff", "regeneration"],
  "duration": { "type": "time", "value": 2, "unit": "minutes" },
  "stacking": { "sameEffect": 1, "brew": 2, "example:tonic": 0 },
  "overflow": "reject",
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.1 },
    { "type": "aura:modifyStat", "stat": "meleeWeaponsDamage", "value": -0.05 }
  ]
}
```

Every persistent effect has an implicit `sameEffect` slot even if `stacking` is absent. Other keys opt into categories. Values are nonnegative integer **bonuses**. Each limit starts at one, adds the largest participating instance bonus and adds recipient modifiers, with a minimum of one. The incoming candidate participates. Only active instances contribute to observable capacity. No gameplay categories are predefined.

The tonic permits two copies of its own code, three distinct brew codes and one distinct tonic code. All constraints apply together. Its descriptive tags never occupy slots. A plain name such as `brew` is shared across mods. Qualify private categories. Both operations share one instance, deadline and stacking decision.

| Incoming policy | Result when full |
|---|---|
| Omitted | Refresh the shortest same-code timer or replace the oldest conflicting category member. |
| `refresh` | Same as the default. |
| `reject` | Fail before replacing any existing instance. |
| `replaceOldest`, `replaceNewest`, `replaceShortest` | Select by application order or remaining time. Category eviction releases all participating copies of the chosen code. |
| `replaceWeakest` | Select the lowest existing numeric rating. Set `comparisonValue` on all participants to make them comparable. |
| `suppress` | Keep excess instances waiting for a slot. |

A displaced permanent effect keeps its provider and can resume. If capacity falls, excess instances are suppressed and timed deadlines keep advancing. Suppressed effects do not pulse or contribute stats. Use `SetTagLimitModifier(target, "brew", source, bonus)` or `SetStackLimitModifier(target, code, source, bonus)` for a signed recipient bonus. Zero removes that provider's bonus. Reapply direct modifiers after login. Avoid counting the same talent twice.

## Operation contract

Call `aura.RegisterEffectType<MyOperation>("mymod:operation")` in server-side `Start`. The class must have a public parameterless constructor. See [Operations.cs](../src/Operations.cs). Validate settings in `Configure(JObject settings, bool periodic)`. Keep configuration side-effect free because it can run during storage, validation and restore. Store per-target state using `context.Key`. Each operation receives its own stable key. The target is `context.Host` in the existing operation interface. For stored applications, `context.Origin` describes the holder.

| Kind | Configuration | Implementation |
|---|---|---|
| Instant | Omit duration or specify `{"type":"instant"}` | One `IInstantOperation` with `CanApply` and `ApplyOnce` |
| Continuous | Timed, permanent or wear-limited equipment duration, optional `{"type":"whileEnabled"}` trigger | Implement `IAuraOperation.Activate` and undo only your own contribution in `Deactivate` |
| Periodic | Timed, permanent or wear-limited equipment duration and `"trigger":{"type":"interval","value":3,"unit":"seconds"}` | Handle `Pulse`. Missed intervals use `skip`. |

A timed duration uses `type: time` with a positive value and unit. Units are `milliseconds`, `seconds`, `minutes`, `hours`, `gameHours`, `gameDays`, `gameMonths` and `gameYears`. Calendar periods resolve once when their timer starts. A permanent duration is `{"type":"permanent"}`.

See [all 28 vanilla stat keys with example values](EffectTypes.md#vanilla-stat-keys) for `aura:modifyStat`.

The entity stat and capacity operations are `aura:modifyStat` and `aura:modifyStackLimit`. Both accept `value` or `valueByTier`. Stat contributions use addition. Limit modifiers accept integer values and either `scope: sameType` with `tag` or `scope: sameEffect` with `effect`. Give capacity providers their own code and omit their stacking dictionary to avoid circular dependencies.

Optional top-level fields include [`dispellable`](#cleansing) (boolean, defaults by duration and origin), [`persistThroughDeath`](#player-death) (boolean, default false), `icon` (asset path), `excludedHostTags` and `excludedTargetTags` (arrays). Host exclusions are checked by the storage API. Entity target exclusions use entity tags. Item modifiers check both exclusion lists against the supplied host tags. The HUD displays the supplied icon when the effect matches a bar filter. Your provider controls eligibility. Aura resolves the configured scaling sources and wear budgets.

## Item tooltips

Aura appends a section for each live stored effect when Vintage Story builds a standard item slot description. A provider only needs to store an effect on the stack. For example, store [Oil of Flexibility](../examples/specs/flexibility.json) on a finished piece of armor.

```csharp
aura.Storage(slot).Add("oil", spec);
```

With 87 points of wear left, the English description shows the effect name, **Wear remaining 87**, **Walking speed ×0.75** and **Durability loss ×1.3**. The first multiplier applies to the armor's own walking speed modifier. A walking speed penalty of −0.20 becomes −0.15.

For a consumable, **Lasts** describes the effect after application. **Storage expires in** describes a separate deadline on the item. Item-only modifiers show **Remaining** when timed. Timers use hours, minutes and seconds and follow the client's `UseGameTime` setting. They refresh when the game requests the description. The client also shows available charges, pulse interval, paused or disabled state and whether conditions apply.

Numbers describe the stored operations. Signed amounts are additions in the stat's own units, × indicates a multiplier and % indicates a percentage. Scaling shows the base value and source. Conditions, stacking, tier selection and recipient defenses can change the eventual result. A stored entry does not guarantee activation. Aura reads synchronized stack data without consuming charges, recompiling operations or asking the server for a preview.

### Provider localization

For effect code `example:flexibility`, add optional keys in `assets/example/lang/en.json` and corresponding language files.

```json
{
  "aura-effect-flexibility": "Oil of Flexibility",
  "aura-description-flexibility": "Reduces the speed penalty of this armor at the cost of faster wear.",
  "aura-operation-restoreHealth": "Restore health"
}
```

- `aura-effect-<path>` supplies the title. Without it Aura splits the effect code path into words.
- `aura-description-<path>` replaces the generated operation lines while keeping timers, charges and wear. Omit it to preserve the rolled numbers of individual items. This text is static for that effect code.
- `aura-operation-<path>` in the operation owner's domain supplies a label for a custom operation such as `example:restoreHealth`. Aura cannot infer the meaning of arbitrary custom parameters.

Players can disable all Aura item sections in **IMM → Aura status bars → Show item effect tooltips** or set `"ShowItemTooltips": false` in [aura-hud.json](../examples/hud/aura-hud.json). The default is true. This setting leaves the status bars, other mods' descriptions and gameplay intact. Custom interfaces that bypass the standard slot description and effects created only at consumption time have no automatic preview.

## Status bars

Provide descriptive tags and a client-accessible PNG on the specification. A provider with server-only C# code can distribute its art separately. The private status packet includes display fields and the active night vision settings. Each active copy is drawn independently.

```json
{
  "code": "example:diving",
  "tags": ["buff", "water"],
  "icon": "example:textures/effects/diving.png",
  "duration": { "type": "time", "value": 20, "unit": "minutes" },
  "operations": [{ "type": "aura:waterBreathing" }]
}
```

The client reads [aura-hud.json](../examples/hud/aura-hud.json) from ModConfig. [IMM](https://mods.vintagestory.at/show/mod/66824) edits `Filters.Buffs` and `Filters.Debuffs` as client-side strings. A positive tag must match. A tag prefixed with `-` vetoes that bar even if another tag matches. Each instance appears in its first matching bar. Unmatched entries are hidden. The list can be empty.

The top-level boolean `UseGameTime` defaults to `true`. IMM exposes it as **Show timers in game time**. Once per second the client converts the remaining unpaused milliseconds to game time using the current `SpeedOfTime × CalendarSpeedMul`. If the rate is unavailable, nonpositive or nonfinite, the HUD falls back to real time. Set the switch to `false` for real time at any calendar speed. Both modes round up to whole minutes. Calendar speed changes can shift a displayed estimate while the server keeps the original deadline. All bars share this setting.

| Bar setting | Meaning |
|---|---|
| `Filter` | Name in the top-level `Filters` dictionary. Each value is comma-separated text. |
| `Anchor` | `minimap` uses the left edge of an open upper-right minimap, otherwise the right screen edge. `left` and `right` use the corresponding screen edges. |
| `StartX` | Signed horizontal offset from the anchor. Leftward bars align their first icon's right edge here. Other directions align its left edge. |
| `StartY` | Offset down from the top of the screen or the bottom of the previous bar. |
| `FollowPrevious` | When true, use the previous bar's bottom, including wrapped rows. A bar reserves at least one row so the default debuff line stays in place. |
| `Growth` | `left`, `right`, `up` or `down`. Horizontal bars wrap downward. Vertical bars wrap rightward. |
| `IconSize`, `TextSize` | GUI units. Defaults are 40 and 13. Icons cap at 64 physical pixels. The standard VS font scales down for long timers. |
| `WrapCount`, `Gap` | Icons per row or column and spacing in GUI units. Defaults are 10 and 4. |

For a third bar, add `"Talents": "talent"` to `Filters` and append `{"Filter":"Talents","FollowPrevious":true,"StartY":4}` to `Bars`. To keep talents out of earlier bars, add `-talent` to those filters. Additional bars use the file directly. IMM's [descriptor](../assets/aura/config/imm.json) declares the client timer switch, both default filter strings and the separate server polling switch.

## Cleansing

Call `AuraSystem.Cleanse` on the server for the number removed. The following calls are independent alternatives.

```csharp
int removed = aura.Cleanse(player.Entity, tags: ["poison", "-buff"], count: 3);
```

```csharp
int removed = aura.Cleanse(player.Entity);
```

For a conditional dose, pass the [antidote spec](../examples/specs/antidote.json) to `ApplyDirect` or store it and use `storage.Apply`. Both return false if no eligible instance was removed. Consume the item only on success. Aura handles charges on the stored entry. Each removed instance raises `Changed` with reason `cleansed`. A successful instant operation also emits `instant`.

Use [selection and protection rules](EffectTypes.md#cleansing) to choose which effects are eligible. `status.Spec.Dispellable ?? (!status.IsGrant && status.RemainingMs.HasValue)` resolves the default for an applied status. Explicit provider removal, death and uninstall retain their own rules.

## Effect defenses

Use [effect immunity and resistance](EffectTypes.md#effect-immunity-and-resistance) for incoming effect tags. A blocked instant or independent timed application returns `false`. A suppressed permanent effect or grant is accepted. Check `IsImmuneSuppressed` on a retained status. The `immune` event reason indicates disposal of a timed effect. A change to a retained effect can emit `resistanceChanged`.

**Provider API change in 0.5.26.** Implement `IInstantOperation.ApplyOnce(Entity host, float magnitudeFactor)`. Rebuild providers that implement this interface. Multiply the final signed amount by the supplied factor. For a multiplier use `1 + (value - 1) * magnitudeFactor` and clamp to the operation's valid range. Leave nonnumeric actions unchanged. See [HealingProbe](../tests/SpecTests.cs).

Continuous and periodic operations receive `context.MagnitudeFactor` (default 1). When the factor changes, Aura deactivates the old contribution and activates the new one under the same key. Keep activation reversible. Do one-time work in an instant operation and recurring payouts in `Pulse`. Never mutate the shared definition with a recipient's factor.

## Editing durations

Call these methods on the server. Use the applied instance ID from `GetRetainedEffects`, or the stored entry ID on an `EffectStorage` view. Each call below is a separate example.

```csharp
aura.AddDuration(player, effect.Id, -5_000);                 // subtract five base seconds
aura.MultiplyDuration(player, effect.Id, 1.5);              // extend remaining time by 50%
aura.SetDuration(player, effect.Id, 30_000);                // thirty base seconds left
aura.SetExpiration(player, effect.Id, aura.NowMs + 60_000); // absolute simulation time
aura.SetDuration(player, effect.Id, null);                  // remove the deadline
aura.Storage(slot).AddDuration("example:oil", 300_000);     // extend the coating by five minutes
```

On an applied effect, `AddDuration` and `SetDuration` use **base milliseconds**. `MultiplyDuration` scales the remaining budget. `SetExpiration` sets an absolute simulation deadline at the current rate. Later changes to resistance can move that deadline. Inspect `BaseRemainingMs`, `DurationRate`, `RemainingMs` (actual time) and `MagnitudeFactor` on `EffectStatus`. A rate of 1.5 consumes 30 base seconds in 20 seconds.

All four methods on storage omit the entity argument. A linked status shares the stored entry's deadline with every other recipient. An edit follows the item through transfers. Use `Storage(slot)` for automatic dirty marking. A consumed dose has its own timer, independent of the bottle. Editing storage changes the entry's lifetime and leaves the duration of future doses as specified. To reward a talent only on new applications, calculate the bonus when creating each new dose or coating.

- Both setters accept `null` for no time limit. Either setter can time a permanent grant. Charges, wear limits, provider removal and other end conditions still apply.
- Addition and multiplication require a deadline. Multiplication rounds up to milliseconds. Zero remaining time or a past deadline expires immediately without a final pulse.
- Missing or expired IDs, negative or nonfinite factors and overflow return `false`. A successful edit returns `true`, including an unchanged deadline. Instant actions leave no editable status.
- Disabled, suppressed and protected effects are eligible. Paused timers retain the new delay until resume. Absolute deadlines are measured against `aura.NowMs` at the call. Disconnected players have no live status to edit.
- Changes preserve stack position, instance ID and pulse phase. Aura updates the saved timer, scheduler and HUD and emits `durationChanged` for changed live instances or `expired` on expiry. Read the updated `RemainingMs` from a fresh snapshot. The application spec stays unchanged.

## Inspection

Use `GetActiveEffects`, `GetRetainedEffects`, `GetEffect(target, id)`, `GetStackCount`, `GetStackLimit`, `GetTagCount` and `GetTagLimit`. Inspect `Spec`, `Origin`, `IsGrant`, `Enabled`, `IsSuppressed` and `RemainingMs` on status snapshots. Subscribe to `Changed` for lifecycle events. `RemoveInstance` removes one copy. `Remove(target, source)` removes that source's instances.

## Development releases

Until 1.0.0, Aura APIs and saved data formats may change between patch builds. Build against the current library and test on a copy of your world. Each [sample specification](../examples/specs) is input for your provider. Aura registers C# operation types and requires the complete specification on application. There is no effect file discovery or lookup by code.

## Server commands

Players with chat access can use `/aura list` and `/aura info 3` on themselves. Use the number shown in brackets by `list`. This shortcut lasts while the instance stays loaded. Look it up again after unloading or restarting. Commands also accept full instance IDs.

All other commands and other-target inspection require `auraadmin` or `controlserver`. Reserve these privileges for trusted operators. Only `controlserver` can run [uninstall and resume](Readme.md#removing-aura-from-a-world).

An omitted target means the caller. Use `@self`, `@look`, an online player name such as `@Ada`, or a loaded entity ID such as `#42`. The console needs an explicit target for recipient commands. For long inspection results put the page immediately after the command, as in `/aura list --page=2 @Ada`.

### Inspection and administration

Prefix each entry with `/aura`. Replace angle brackets with actual arguments and omit the square brackets.

| Command | Purpose |
| --- | --- |
| `list [target]` | Show timers and active, disabled, paused or suppressed instances. |
| `info <id> [target]` | Show stack count, tier, tags, timing, magnitude and flags. Administrators also see sources, full IDs and operation data. |
| `types` | List registered operation types, including other mods. |
| `equipment [target]` | Inspect character inventory storage and its applied links. |
| `stats [target]` | Show Aura stat contributions and blended values. |
| `resistances [target]` | Inspect active defenses. |
| `conditions <id> [target]` | Compare the stored activation state with live condition checks. This does not reactivate the effect. |
| `cycles [target]` | List detected circular defense groups. |
| `attribute <source> <key> [target]` | Read a case-sensitive path from `watchedAttribute`, `entityAttribute`, `stackAttribute` or `collectibleAttribute`. Item sources use the target's active hotbar slot. |
| `debug [target]` | Toggle server lifecycle logging for this recipient until toggled again or unloaded. |
| `remove <id> [target]` | Force removal of one instance. |
| `clear all [target]` | Force removal of all applied instances on one recipient, including grants. |
| `clear tag <tag> [target]`, `clear code <code> [target]`, `clear mod <domain> [target]` | Force removal by matching tag, exact code or effect code domain. |
| `cleanse [tags] [target]` | Respect normal dispel rules. Try `cleanse poison,-buff @Ada` or `cleanse - @Ada` for all dispellable instances. |
| `enable <id> [target]`, `disable <id> [target]` | Toggle a grant while keeping it registered. |
| `duration add <id> <time> [target]`, `duration set <id> <time> [target]` | Adjust or replace remaining time. For example, `duration add 3 -30s`. |
| `duration multiply <id> <factor> [target]`, `duration permanent <id> [target]` | Scale remaining time or remove the deadline. |

Bare times are milliseconds. Use `ms`, `s`, `m`, `h` or calendar units `gh`, `gd`, `gm`, `gy` for game hours, days, months and years. Aura resolves calendar units when the command runs. Only addition accepts negative times. Setting zero expires the effect. Changing a linked deadline also changes its shared item timer. Removing a recipient instance leaves the underlying item storage intact. A provider can grant an effect again.

### Held items

Use the caller's active hotbar slot. The ID here is the storage key shown by `/aura held`. Only `held apply` takes a target, which selects the recipient.

| Command | Purpose |
| --- | --- |
| `/aura held` | Show storage keys, effects and lifetime information. |
| `/aura held attributes`, `/aura held collectible` | Display the stack or collectible attribute tree. |
| `/aura held charges <id> <amount>` | Set a positive charge count or `unlimited`. |
| `/aura held duration <id> <time>` | Set stored time or use `permanent`. |
| `/aura held remove <id>`, `/aura held clear` | Delete one or all stored entries on this stack, including their links. |

### Inline testing

Turn on `EnableTestingCommands` in IMM under **Aura server settings** or in `ModConfig/aura-server.json`. It defaults to false. This gates four administrative commands. `validatejson` checks a specification without applying it. `applyjson [target] <json>` makes a real application. `held add [id] <json>` stores a specification under an optional key that defaults to its code. `held apply <id> [target]` uses normal charge handling. Turning off testing leaves existing changes in place.

Paste one complete JSON object on one line. The first two commands use [Stride](../examples/specs/command-test.json). The last command deals periodic damage to the caller.

```text
/aura validatejson {"code":"test:stride","tags":["buff","test"],"duration":{"type":"time","value":30,"unit":"seconds"},"operations":[{"type":"aura:modifyStat","stat":"walkspeed","value":0.1}]}
/aura applyjson @self {"code":"test:stride","tags":["buff","test"],"duration":{"type":"time","value":30,"unit":"seconds"},"operations":[{"type":"aura:modifyStat","stat":"walkspeed","value":0.1}]}
/aura held add heal {"code":"test:heal","operations":[{"type":"aura:modifyHealth","value":7}]}
/aura held charges heal 2
/aura held apply heal @self
/aura applyjson {"code":"example:bleeding","tags":["debuff"],"duration":{"type":"time","value":10,"unit":"seconds"},"trigger":{"type":"interval","value":3,"unit":"seconds"},"operations":[{"type":"aura:modifyHealth","value":-2}]}
```

### Scheduler diagnostics

Use `/aura status` for loaded recipients, effects, links, cycles and settings. Use `/aura schedule` for callback counts, distinct deadlines, scheduled polls and time to the next deadline.

The independent IMM switch `EnableTimingDiagnostics` defaults to false. When enabled, `/aura schedule` also reports sample count and last, mean, peak and total elapsed milliseconds for two measurements.

- Each deadline sample covers one scheduler dispatch, including queue work and non-poll callbacks. Aura subtracts the time spent inside recipient polls.
- Each polling sample covers one recipient's poll, including updates it triggers. A single dispatch can poll several recipients. Compare totals over the same window to see how much time each consumes.

Run `/aura schedule reset` before a measurement window to clear samples without changing deadlines. Turning timing off discards samples and skips stopwatch reads. It leaves the polling and testing switches unchanged.
