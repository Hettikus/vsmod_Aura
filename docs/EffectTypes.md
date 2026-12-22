# Aura 0.5.29 effect reference

Aura provides **twenty-six built-in operations**. Your mod supplies each effect’s `code` and chooses one or more operations by `type`. For example, a speed brew and a pair of boots can both use `aura:modifyStat` with different values, durations and stacking rules.

**Looking for `aura:modifyStat` values?** [Jump to the 28 vanilla stat keys](#vanilla-stat-keys).

[Watched attributes](#watched-attributes) · [Stack attributes](#stack-attributes) · [Entity attributes](#entity-attributes) · [Collectible attributes](#collectible-attributes)

## Built-in operations

| Operation | Status | Duration | What it does |
|---|---|---|---|
| [`aura:effectImmunity`](#effect-immunity-and-resistance) | Implemented | Continuous | Reject or suppress statuses matching the tag filter. |
| [`aura:effectResistance`](#effect-immunity-and-resistance) | Implemented | Continuous | Adjust the strength and timer speed of matching effects independently. |
| [`aura:cleanse`](#cleansing) | Implemented | Instant | Remove all eligible statuses or up to a specified number, filtered by effect tags. |
| [`aura:allowCharacterSelection`](#character-selection) | Implemented | Instant | Grant one use of vanilla `.charsel` to a player. |
| [`aura:modifyHealth`](#health) | Implemented | Instant or interval | Heal or injure by a fixed amount of HP. |
| [`aura:modifyHealthPercent`](#health) | Implemented | Instant or interval | Heal or injure by a percentage of current maximum HP. |
| [`aura:modifyMaxHealth`](#health) | Implemented | Continuous | Add a fixed number of maximum HP. |
| [`aura:modifyMaxHealthPercent`](#health) | Implemented | Continuous | Add a percentage of maximum HP measured at application. |
| [`aura:modifyTemporalStabilityPercent`](#temporal-stability) | Implemented | Instant | Adds or removes percentage points of temporal stability. |
| [`aura:emitLight`](#emitted-light) | Implemented | Timed or permanent | Merges colored light into the target entity’s light. |
| [`aura:temporalStabilityDrain`](#temporal-stability-drain) | Implemented | Timed or permanent | Multiplies environmental stability loss on a player. |
| [`aura:damageResistance`](#damage-resistance-and-immunity) | Implemented | Timed or permanent | Reduce or amplify incoming amounts for selected damage types, including Heal. |
| [`aura:damageImmunity`](#damage-resistance-and-immunity) | Implemented | Timed or permanent | Zero matching amounts in the vanilla health callback. |
| [`aura:healingMultiplier`](#healing-multiplier) | Implemented | Timed or permanent | Multiplies incoming instant heals and healing ticks. Natural regeneration stays unchanged. |
| [`aura:naturalRegenMultiplier`](#natural-regeneration) | Implemented | Timed or permanent | Scales passive HP recovery and its vanilla saturation cost. |
| [`aura:oxygenDeprivation`](#oxygen-deprivation) | Implemented | Timed or permanent | Stop the air supply. Water breathing overrides this effect. |
| [`aura:waterBreathing`](#water-breathing) | Implemented | Timed or permanent | Supplies air while the target’s eyes are underwater. |
| [`aura:heatResistantHands`](#heat-resistant-hands) | Implemented | Timed or permanent | Allow a player to handle hot items, craft with them or both. |
| [`aura:preventFreezing`](#freeze-protection) | Implemented | Timed or permanent | Maintains normal body temperature and prevents weather frost damage. |
| [`aura:nightVision`](#night-vision) | Implemented | Timed or permanent | Sets a minimum strength for the vanilla goggles shader. |
| [`aura:nightVisionProsequor`](#night-vision) | Implemented, requires Prosequor for visuals | Timed or permanent | Sets adaptive Cat Eyes capacity using the player's Perception plus a signed bonus. |
| [`aura:modifyEntityProperty`](#entity-property-modifiers) | Implemented, off by default | Continuous | Modify one of 11 entity fields. Requires server opt-in. |
| [`aura:modifyItemStat`](#item-stat-modifiers) | Implemented | Time, durability or permanent | Changes a property of the individual item stack. |
| [`aura:silentArmor`](#silent-armor) | Implemented | Time, durability or permanent | Mutes one armor piece’s additional footstep sounds. |
| [`aura:modifyStat`](#stat-contribution) | Implemented | Timed, permanent or wear-limited link | Adds a signed contribution to a named entity stat. |
| [`aura:modifyStackLimit`](#stack-limit-modifier) | Implemented | Timed or permanent | Changes capacity for one effect code or one stacking category. |

## Self-contained specifications

Complete specifications have a top-level `code`. Place individual operation examples inside `operations`. Pass it to `EffectSpec.Parse` and use the [developer guide](DEVELOPERS.md) to store, link or apply it. The example codes belong to the sample provider. Aura does not register them automatically.

- **Instant effects** use exactly one operation. Omit `duration`, `trigger` and `stacking`. They execute once and leave no HUD icon or timer.
- **Continuous effects** require a `duration` of `time`, `permanent` or, for items and equipment links, `durability`. The trigger defaults to `whileEnabled`. Multiple continuous operations can share one effect, deadline, icon and stacking decision. Health changes support interval execution. Providers can also register periodic operations.
- **Player death** dispels player-owned effects by default. Put `"persistThroughDeath": true` alongside `code` to retain the effect and pause its timer until respawn. External item and block effects stay with their hosts. See [player death](DEVELOPERS.md#player-death).
- **HUD visibility** depends on the active effect’s descriptive `tags`. The default bars match `buff` and `debuff`. Add a top-level `icon` such as `"icon": "example:textures/effects/diving.png"` and ship the PNG to clients. Missing art uses initials. Timed entries show `HH:MM` rounded up to the next minute. IMM defaults to in-game time and lets each player switch all bars to real time. Permanent entries have no countdown. See [status bars](DEVELOPERS.md#status-bars).
- **Stacking** uses a separate `stacking` dictionary. Each retained code starts with one identity slot. Category keys such as `brew` are provider-defined. See [stacking policies](DEVELOPERS.md#stacking).
- **Eligibility** can be restricted with `excludedHostTags` and `excludedTargetTags`. A target must support every protection in a combined effect.

## Nested attribute paths

Scaling and conditions share a numeric reader for `watchedAttribute`, `entityAttribute`, `stackAttribute` and `collectibleAttribute`. Use a case-sensitive dot-separated `key` for a nested value. Omit `relativeTo` for the raw value. To calculate a ratio, set `relativeTo` to a second path in the same attribute tree. The paths can start under different parents. Dots separate levels and empty segments are invalid. The watched `stats` subtree is reserved.

```json
{
  "code": "example:protein-strength",
  "duration": { "type": "permanent" },
  "operations": [
    {
      "type": "aura:modifyStat",
      "stat": "meleeWeaponsDamage",
      "value": 0.3,
      "scaling": {
        "source": "watchedAttribute",
        "key": "hunger.proteinLevel",
        "relativeTo": "hunger.maxsaturation"
      }
    }
  ]
}
```

[Protein strength](../examples/specs/protein-strength.json) grants +15% melee damage at 750 protein out of 1500 and +30% at full protein. For another food group substitute `hunger.fruitLevel`, `hunger.vegetableLevel`, `hunger.grainLevel` or `hunger.dairyLevel`. These inputs read existing values without changing food or nutrient gain.

[Last stand](../examples/specs/last-stand.json) combines a grain requirement with reverse health scaling. This condition admits exactly half or more of the current maximum.

```json
{
  "source": "watchedAttribute",
  "key": "hunger.grainLevel",
  "relativeTo": "hunger.maxsaturation",
  "min": 0.5
}
```

- **Units.** The ratio is the raw quotient, so 0.5 means half. Scaling clamps the resulting strength to 0–1. Conditions compare the raw quotient against inclusive bounds. The named `healthPercent` and `saturationPercent` conditions retain their 0–100 units.
- **Invalid input.** Missing paths, nonnumeric or nonfinite values, and zero or negative divisors fail conditions and give zero scaling strength, even on reversed curves. A multiplier then contributes 1. A valid numerator of zero still follows the curve.
- **Updates.** Aura listens to each distinct watched parent used by a ratio. When writing nested watched values, mark the root dirty, for example `entity.WatchedAttributes.MarkPathDirty("hunger")`. Vanilla already does this for nutrient updates. For private entity data, call `NotifyAttributeChanged(entity, key)` with a changed leaf or parent path. For linked item data call `NotifyAttributeChanged(slot)`. No additional polling is required.

## Attribute comparisons

Use these operators with a required `key` on any of the four [attribute sources](#vanilla-attribute-reference). A `stackAttribute` belongs to one stack. A `collectibleAttribute` reads the shared `attributes` object of its item or block definition. Start the path inside that object. The two sources never fall back to each other.

| Field | Example | Passes when |
|---|---|---|
| `equals` | `"equals": true` | A boolean, string or number matches exactly |
| `oneOf` | `"oneOf": ["iron", "steel"]` | A scalar matches a listed string or number |
| `contains` | `"contains": "forged"` | An array contains the specified element |
| `containsAny` | `"containsAny": ["iron", "steel"]` | At least one requested element occurs |
| `containsAll` | `"containsAll": ["forged", "tempered"]` | Every distinct requested element occurs |
| `exists` | `"exists": false` | The path is absent, including a missing parent. Use `true` for presence, including zero, false and empty arrays. |
| `min`, `max` | `"min": 1, "max": 5` | A finite number falls inside the inclusive range |

Choose one comparison per leaf. Only `min` and `max` may be combined or used with `relativeTo`. List operands must be nonempty and contain one kind of value. Array membership accepts strings, booleans or finite numbers. It checks whole elements, so `contains` never matches a substring. String comparisons are case-sensitive. Numeric equality is exact. Use a range for approximate floating-point comparisons. Aura never converts a boolean to 0 or 1 or a numeric string to a number.

Add `"negate": true` to a leaf to invert a valid result, including a range or a built-in boolean check. Missing values fail even when negated unless you use `exists`. A wrong type, a non-object parent, a nonfinite number or unavailable environmental reading still fails. Use [groups](#condition-groups) to combine comparisons. No new polling is required.

```json
{
  "conditions": [
    { "source": "healthPercent", "max": 50 },
    { "any": [
      { "source": "characterClass", "key": "blackguard", "value": true },
      { "source": "watchedAttribute", "key": "example:berserker", "equals": true }
    ] }
  ]
}
```

[Scout stride](../examples/specs/scout-stride.json) combines a nested skill flag, a stance and additional traits. Reading `extraTraits` only checks the stored array. Use the dedicated `trait` source to include class traits. [Tempered blade](../examples/specs/tempered-blade.json) combines the collectible's material with marks and a missing damage flag on the individual stack. Providers supply the `example:` attributes. Both examples run in [attribute tests](../tests/AttributeTests.cs).

## Numerical activation conditions

Add a top-level `conditions` array. Attribute conditions support [nested keys and ratios](#nested-attribute-paths). The top level requires every entry to pass. Use [condition groups](#condition-groups) for alternatives. Each numeric entry takes a `source` and at least one finite, inclusive `min` or `max`. Use both bounds with the same value for equality. Missing or nonnumeric inputs fail. Omit the array for unconditional effects.

```json
{
  "code": "example:recovery",
  "tags": ["buff"],
  "duration": { "type": "time", "value": 20, "unit": "seconds" },
  "trigger": { "type": "interval", "value": 2, "unit": "seconds", "missedExecution": "skip" },
  "conditions": [{ "source": "healthPercent", "max": 50 }],
  "operations": [{ "type": "aura:modifyHealthPercent", "percent": 5 }]
}
```

[Recovery](../examples/specs/recovery.json) heals 5% of maximum HP every two seconds while HP is at or below half. Above half, the effect keeps its deadline and stacking slots. It stops contributing bonuses, disappears from the HUD and skips pulses until eligible again. It resumes on its original interval boundaries. An instant effect that fails returns false and keeps its charge.

| Source | Units or key | When evaluated for lasting effects |
|---|---|---|
| `healthPercent`, `saturationPercent` | 0–100 relative to current maximum | Watched health or hunger changes |
| `temporalStability` | 0–1 | Watched stability changes |
| `bodyTemperature` | °C | Watched body temperature changes |
| `watchedAttribute` | Required `key` in watched attributes | When either watched parent is marked dirty |
| `entityAttribute` | Required `key` in recipient attributes | Provider calls `NotifyAttributeChanged(entity, key)` |
| `collectibleAttribute` | Required `key` in the item or block definition’s attributes | Sampled with the item |
| `stackAttribute` | Required `key` in item attributes | Provider calls `NotifyAttributeChanged(slot)` for linked items |
| `durability` | 0–1 remaining, falling back to clothing condition | Wear or a slot notification |
| `altitude` | −1 at bottom, 0 at sea level, 1 at top | Polling-based |
| `light` | Block light or daylight adjusted for time of day, whichever is brighter, one block above the feet | Polling-based |
| `sunlight` | Sky light independent of time. Zero means no sky light, including inside sealed buildings | Polling-based |
| `daylight` | Sky light adjusted for time of day | Polling-based |
| `blockLight` | Block light alone | Polling-based |
| `maxLight` | Higher of raw sky light and block light, independent of time | Polling-based |
| `underwater` | Boolean `value`, optional `liquids` filter at eye height | Polling-based |
| `trait` | Boolean `value` and `key` for class traits or extra traits | Watched class and extra trait changes |
| `characterClass` | Boolean `value` and `key` for the actual class code | Watched class changes |
| `temperature` | Local climate in °C at the recipient | Polling-based |
| `hourOfDay`, `month`, `dayOfYear` | Current world calendar values, fractional hours and integer month or day | Polling-based |

### Condition groups

`conditions` is an implicit AND. Use a nonempty `any` array for OR and a nonempty `all` array for AND. Nest up to 16 groups. Evaluation stops when the result is known. Put cheap checks first. This example requires half health or less and either submersion or very little sky light.

```json
{
  "conditions": [
    { "source": "healthPercent", "max": 50 },
    { "any": [
      { "source": "underwater", "value": true },
      { "source": "sunlight", "max": 4 }
    ] }
  ]
}
```

- **Lighting.** Use `{"source":"light","min":10}` for illumination from either daylight or blocks. These are [vanilla light readings](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.EnumLightLevelType.html) one block above the feet. A torch-lit cave can pass both `sunlight` at zero and `light` at ten or higher. Dynamic light rendered by the client may differ. These inputs are conditions only.
- **Submersion.** Aura checks the liquid surface against standing or swimming eye height, independently of oxygen and water breathing. The default list is `["water","saltwater","boilingwater"]`. Supply `liquids` to replace it with a single liquid code or a nonempty list. A false value requires the eyes to be outside the selected liquids.
- **Players.** Use `{"source":"characterClass","key":["hunter","malefactor"],"value":true}` to allow either class. Use `{"source":"trait","key":"frail","value":false}` to exclude a trait. Codes are case-sensitive. True requires at least one match, false requires none. Both checks fail on nonplayers and before class selection. Providers changing `extraTraits` must call `WatchedAttributes.MarkPathDirty("extraTraits")` after writing the array. A trait acquired separately can pass a trait check without changing the class.
- **Polling.** Lasting effects share a two-second scheduler entry per recipient. Each environmental reading is reused across effects within a poll. With [polling disabled](Readme.md#server-polling-switch), every polling-based leaf fails, including negative checks. Other alternatives remain live. Instant actions still sample once. Calendar ranges use normal numeric ordering. Use `any` with two hour ranges across midnight.
- **Items.** Pure item operations only accept `durability`, `stackAttribute` and `collectibleAttribute` leaves, even in nested groups. Durability cannot gate maximum durability. Consuming a dose freezes the item branches. A failed item check rejects the dose only if it makes the whole condition impossible. Remaining recipient branches stay live. Equipment links keep both inputs live.

See [Cave diver](../examples/specs/cave-diver.json) for a complete nested example.

## Survival operations

Health and temporal stability percentage changes take a signed numeric `percent` from −100 to 100, excluding zero. Use `25` for 25%. Dead targets, missing behaviors and changes already at the relevant bound are rejected.

### Effect immunity and resistance

Use [poison ward](../examples/specs/effect-immunity.json) or [antitoxin](../examples/specs/effect-resistance.json) on the recipient. Both operations require a continuous effect and an array containing at least one positive tag. Match any included tag. A minus-prefixed tag excludes the whole effect from that operation, even when other tags match. Other providers still apply.

```json
{ "type": "aura:effectImmunity", "tags": ["poison", "disease", "-divine"] }
```

| Matching effect | Immunity behavior |
|---|---|
| Instant action | Reject before execution. Stored charges remain available. |
| Independent timed status | Reject on application or discard when immunity appears, even with `dispellable: false`. |
| Independent permanent status, grant or equipment link | Suppress all operations and release stacking slots. Resume under normal stacking rules once immunity ends. Existing deadlines and wear limits still apply. |
| Direct item modifier or stored coating | Wearer immunity has no effect on the item. When a dose is applied, check its recipient. |

Place `ignoresImmunity` or `ignoresResistance` in the **affected specification's top-level tags** to bypass either mechanism. The latter bypasses both resistance and vulnerability. Immunity takes precedence over vulnerability. Untagged effects have no match. Damage immunity, damage resistance and cleansing follow separate rules.

```json
{ "type": "aura:effectResistance", "tags": ["poison", "-divine"], "magnitude": 0.5, "duration": 0.25 }
```

Supply at least one of `magnitude` and `duration`. Each accepts a finite signed number up to 1. Negative values increase strength or slow time. For each matching tag and each supplied channel, combine sources as `1 − product(1 − resistance)`. Two 50% sources give 75%. A 50% bonus and a −50% vulnerability give 25%. Choose the highest combined resistance separately for each channel. Ignore tags with no contribution to that channel. An operation matching two tags never applies twice to the same payout.

- **Magnitude** scales final signed contributions by `1 − resistance` after tier and scaling calculations. A +0.1 contribution becomes +0.05 at 50%. Multipliers scale their distance from 1, so 1.2 becomes 1.1 and 0.8 becomes 0.9. Nonnegative multipliers stop at zero. Numeric effects include stats, numeric entity properties, health, stability, maximum HP, damage resistance, regeneration, healing, tag resistance, night vision and light brightness. Boolean permissions, immunities, hue, saturation, trigger intervals, conditions, charges, wear, stack capacity and cleanse counts stay unchanged. Zero magnitude still permits a status and its nonnumeric operations.
- **Duration** consumes `max(0.1, 1 + resistance)` base milliseconds per elapsed simulation millisecond. At 50%, a minute lasts 40 seconds. At −50%, it lasts two minutes. Changes preserve the unspent base time and the next pulse. HUD countdowns show actual time until expiration in the selected display units. A shared item or block deadline always stays on its owner's clock.
- **Compounding** is intentional. A 10 HP heal tagged `healing` with 50% magnitude resistance pays 5 HP. A separate 0.8 healing multiplier reduces the payout to 4 HP. Duration resistance can also reduce the number of pulses.
- **Cycles** are checked per recipient when defenses change. Tarjan's algorithm identifies groups whose members can affect one another in a loop, including self-targeting. Aura ignores interactions within each cyclic group and warns with effect codes and sources. External interactions remain active. A bounded reconciliation loop guards against feedback through other operations.

### Cleansing

Use `{"type":"aura:cleanse"}` as the only operation to clear all eligible Aura statuses on one recipient. For a selective cleanse, put the filter **inside the operation**. Top-level `tags` describe the cleanser itself.

```json
{
  "code": "example:antidote",
  "operations": [
    { "type": "aura:cleanse", "tags": ["poison", "-buff"], "count": 3 }
  ]
}
```

[Antidote](../examples/specs/antidote.json) removes up to three instances tagged `poison`. A status tagged both `poison` and `buff` stays.

| Operation fields | Result |
|---|---|
| Omit `tags` and `count` | All eligible effects, including untagged ones |
| `"tags": ["debuff"]` | All eligible debuffs |
| `"tags": ["poison", "disease", "-buff"], "count": 2` | Up to two poisons or diseases, excluding buffs |
| `"tags": ["-buff"]` | Every eligible effect except buffs |
| `"count": 1` | One eligible instance of any kind |

Tags match exactly and are case-sensitive. Any included tag qualifies. A matching exclusion always wins. Omit the filter to match everything. Empty arrays and nonpositive or fractional counts are rejected.

**Selection order.** Active instances come first, followed by suppressed or conditionally suspended ones. Within each group, the shortest remaining timer goes first, then permanent effects. Ties keep encounter order. Each stack counts separately. Aura chooses the entire batch before rebalancing, so a surviving suppressed effect may wake up. Expired and explicitly disabled instances are skipped.

**Protection.** Set the optional top-level boolean `dispellable` on the effect being removed. Only independently applied timed effects are dispellable by default. Permanent effects, talent grants and live links are protected. Set `"dispellable": true` to allow cleansing a protected effect or `"dispellable": false` to protect a timed effect. Cleansing a link leaves its storage intact. A provider can grant or link it again. Cleansing never edits stored items, passive definitions or item modifiers. Death uses the separate `persistThroughDeath` flag.

**Result.** An instant cleanse succeeds if it removes at least one instance. A stored dose spends one charge on success, regardless of the count. No match returns false and keeps the charge. The provider handles any physical consumable. See the [C# API](DEVELOPERS.md#cleansing).

### Character selection

```json
{
  "code": "example:character-selection",
  "operations": [{ "type": "aura:allowCharacterSelection" }]
}
```

[Character selection](../examples/specs/character-selection.json) grants a living player one use of `.charsel` to change appearance and class. The operation takes no parameters. It sets the same watched boolean, `allowcharselonce`, that vanilla checks. The player opens the dialog manually. Vanilla clears the permission when an existing character confirms a selection. The effect can then be granted again.

Creative players already have access. Aura rejects them, nonplayers, dead players and anyone with a pending grant, including one from a server administrator or world setting. A rejected application keeps the stored charge. Consume the item only when the application succeeds. The permission belongs to vanilla after the grant. It has no Aura timer, HUD entry or active instance to dispel.

See the vanilla selection handlers in [1.22.7](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/Character/Character.cs#L684-L726) and [1.23 pre.4](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/Character/Character.cs#L695-L736).

### Health

[Health draught](../examples/specs/health-percent.json) requests 8 HP of healing for a target with 32 maximum HP, regardless of current HP. Use `-25` to request 8 HP of internal injury damage instead. Damage can kill. Vintage Story applies its normal health rules and other mods can modify or cancel the request.

```json
{
  "code": "example:health-draught",
  "operations": [{ "type": "aura:modifyHealthPercent", "percent": 25 }]
}
```

[Flat health](../examples/specs/flat-health.json) uses `{"type":"aura:modifyHealth","value":7}`. Positive values request `Heal`. Negative values default to `Injury`. Flat values can be fractional and must be nonzero. The same vanilla modifiers apply once per payout, including `healingMultiplier` and damage resistance.

#### Choosing damage types

For negative `aura:modifyHealth` and `aura:modifyHealthPercent`, supply one or more names in `damageTypes`. See [mixed damage](../examples/specs/mixed-damage.json) and the [damage type list](#damage-resistance-and-immunity).

```json
{ "type": "aura:modifyHealthPercent", "percent": -10, "damageTypes": ["Fire", "Poison"] }
```

Aura deals one hit using the type with the highest combined incoming damage multiplier. With 75% fire resistance and 20% poison resistance, a 10 HP hit deals 8 HP of poison damage before any other modifiers. Vulnerabilities can raise the multiplier above 1. Immunity reduces it to zero. Ties use the first listed type. Each pulse compares the recipient's current Aura modifiers again. Vanilla armor and third-party callbacks process the selected hit normally and do not participate in the comparison.

Use exact names. Empty lists, `Heal`, unknown names and `damageTypes` on healing are invalid. On 1.22.8 include at least one supported type alongside `Lava` or `Tearing`. Aura skips unavailable candidates and rejects a list with no supported type.

#### Periodic health changes

For periodic healing or injury, add a duration and an interval trigger as in [Bleeding](../examples/specs/bleeding.json) or [Recovery](../examples/specs/recovery.json). Each value is the amount **per pulse**. Percentage pulses read the current maximum HP each time. The first pulse comes after one interval. Missed intervals never generate catch-up bursts. A pulse exactly at expiry runs before removal. Healing at full health skips that pulse. These scheduled operations require no polling.

#### Maximum HP

[Vitality](../examples/specs/vitality.json) combines `{"type":"aura:modifyMaxHealth","value":4}` and `{"type":"aura:modifyMaxHealthPercent","percent":20}`. Both take positive amounts and require a continuous duration. At 40 maximum HP the bonus is 4 + 8 = 12 HP. The percentage uses the maximum reported by the game when the instance is created, including existing bonuses. Refreshes, tier updates, suspension and reloads preserve that snapshot. Each independent stack takes its own snapshot.

Both contribute to `maxhealthExtraPoints`. Adding the same bonus with `modifyStat` counts it twice. Vanilla controls when maximum and current HP update. Aura removes only its own contribution and never forces a health recalculation.

### Temporal stability

[Stability cost](../examples/specs/stability-percent.json) takes a player from 60% to 50%. Use a positive value to restore stability. The result stays within 0–100%. The world must have temporal stability enabled.

```json
{
  "code": "example:stability-cost",
  "operations": [{ "type": "aura:modifyTemporalStabilityPercent", "percent": -10 }]
}
```

### Damage resistance and immunity

[Fire resistance](../examples/specs/damage-resistance.json) turns 8 points of matching damage into 2. [Poison immunity](../examples/specs/damage-immunity.json) blocks poison HP loss. Each operation below can go in a timed or permanent spec.

```json
{ "type": "aura:damageResistance", "damageTypes": ["Fire", "Heat", "Lava"], "value": 0.75 }
```

```json
{ "type": "aura:damageImmunity", "damageTypes": ["Poison"] }
```

The target needs the vanilla health behavior. Supply a nonempty array of exact damage type names. Duplicate names count once. Resistance applies the multiplier `1 − value` to positive incoming amounts. Values must be finite and at most 1. Negative resistance increases the amount. Immunity takes no value and is equivalent to resistance 1. Independent contributions multiply, so two 50% reductions leave 25% of the original amount. Immunity wins over vulnerability.

| Supported versions | Case-sensitive names |
|---|---|
| [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Combat/EnumDamageType.cs) and 1.23 previews | `Gravity`, `Fire`, `BluntAttack`, `SlashingAttack`, `PiercingAttack`, `Suffocation`, `Heal`, `Poison`, `Hunger`, `Crushing`, `Frost`, `Electricity`, `Heat`, `Injury`, `Acid` |
| [1.23 previews](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Combat/EnumDamageType.cs) | `Tearing`, `Lava` |

On 1.22.7, `Tearing` and `Lava` are ignored. If these are the only entries, the effect can still appear in the HUD but has no damage callback. Unknown names, numeric IDs and empty arrays are invalid.

**Interactions with other operations**

- `Heal` uses the same callback as `aura:healingMultiplier`. A resistance of 0.2 is equivalent to a healing multiplier of 0.8. A resistance of −0.2 is equivalent to 1.2. Applying both versions of a bonus compounds them. Heal immunity blocks ordinary treatment, including healing ticks. Natural regeneration, direct HP writes and revival bypass it.
- `Gravity` resistance applies after the game's `fallDamageFactor` calculation. `Frost` immunity covers all frost damage. Use `aura:preventFreezing` to maintain body temperature. `Suffocation` immunity leaves the air meter alone. Use `aura:waterBreathing` to supply air underwater.
- These operations change health amounts only. Fire immunity allows ignition and the [forced drop of hot items](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Inventory/InventoryBase.cs#L715-L730). Poison immunity leaves any other effects of a poison in place. Damage types are independent of Aura tags.

### Choosing fall protection

**Use `aura:modifyStat` with `fallDamageFactor` for ordinary fall damage reduction.** For example, `{"type":"aura:modifyStat","stat":"fallDamageFactor","value":-0.25}` changes the default factor from 1 to 0.75. Pick one mechanism per intended bonus. Combining that stat with 25% Gravity resistance reduces a 10 HP fall to 5.625 HP instead of 7.5 HP, before other modifiers.

| Control | When to use it |
|---|---|
| `aura:modifyStat` → `fallDamageFactor` | Adjust the damage calculated for a landing. Contributions add to the existing factor. |
| `aura:modifyStat` → `fallDamageThreshold` | Change the minimum fall distance and downward speed required to take damage. |
| `aura:damageResistance` → `Gravity` | Multiply all incoming Gravity damage, including falling into the void. |
| `aura:damageImmunity` → `Gravity` | Block all incoming Gravity damage, including void damage. |
| Vanilla `EntityProperties.FallDamage` | Enables or disables the landing damage calculation. Requires the [entity property switch](Readme.md#entity-property-switch). |
| Vanilla `EntityProperties.FallDamageMultiplier` | Scales effective distance after the initial checks and before threshold subtraction. The result can differ from scaling damage by the same percentage. Requires the [entity property switch](Readme.md#entity-property-switch). |

Compare the landing calculation and void damage in [1.22.7 landing](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L372-L425), [1.22.7 void](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L582-L592), [1.23 pre.4 landing](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorHealth.cs#L394-L447) and [1.23 pre.4 void](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorHealth.cs#L620-L630).

### Healing multiplier

[Reduced healing](../examples/specs/healing-multiplier.json) makes an incoming 10 HP heal restore 8 HP. The same multiplier applies to each healing tick while the effect is active.

```json
{
  "code": "example:reduced-healing",
  "tags": ["debuff"],
  "duration": { "type": "time", "value": 60, "unit": "seconds" },
  "operations": [{ "type": "aura:healingMultiplier", "value": 0.8 }]
}
```

`value` is a finite nonnegative multiplier. Use 0 to block healing, 1 for no change and 1.25 for 25% more. Active multipliers combine by multiplication, so 0.8 and 1.5 give 1.2. The target needs the vanilla health behavior. The modifier affects the recipient, including instant and periodic healing from `aura:modifyHealth` and `aura:modifyHealthPercent`.

Vintage Story [queues timed heals before running damage delegates](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L322-L337). Aura uses the [individual payouts](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorHealth.cs#L742-L779), so an effect can expire halfway through treatment. The vanilla pending-heal preview uses the original queued amounts. **Natural regeneration, revival, injuries and direct writes to Health are unaffected.** Providers should use `EnumDamageType.Heal` for treatment intended to respect this modifier.

### Natural regeneration

[Fast recovery](../examples/specs/natural-regeneration.json) increases natural HP recovery by 50% for one minute.

```json
{
  "code": "example:fast-recovery",
  "tags": ["buff"],
  "duration": { "type": "time", "value": 60, "unit": "seconds" },
  "operations": [{ "type": "aura:naturalRegenMultiplier", "value": 1.5 }]
}
```

Use a finite nonnegative `value` with a continuous effect. Zero stops passive regeneration, 0.5 halves it and 1 leaves it unchanged. Active multipliers combine by multiplication. This operation requires a health behavior and uses the existing vanilla regeneration update. It needs no Aura polling or interval.

The multiplier applies to the player's configured `playerHealthRegenSpeed` or the creature's watched `regenSpeed`. A disabled vanilla rate stays zero. Low satiety still slows recovery. Vanilla charges saturation in proportion to the calculated regeneration before capping HP at the maximum. The default cost is 75 saturation per calculated HP before hunger modifiers and food delays. At twice the rate, a wounded player normally spends twice as much per second for the same cost per HP. The final update can be capped by the remaining injury.

Use `hungerrate` for general hunger changes. A +25% hunger rate and doubled regeneration produce 2.5 times the baseline regeneration cost per second under otherwise identical conditions. The [healing multiplier](#healing-multiplier), Heal resistance and Heal immunity apply to treatment separately. Passive regeneration does not change healing items, Aura healing pulses or revival.

See the vanilla calculations in [1.22](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L616-L644) and [1.23 pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorHealth.cs#L654-L680).

### Temporal stability drain

[Steady mind](../examples/specs/temporal-stability-drain.json) reduces environmental stability drain by 20%. The player needs the vanilla temporal stability behavior.

```json
{
  "code": "example:steady-mind",
  "tags": ["buff"],
  "duration": { "type": "permanent" },
  "operations": [{ "type": "aura:temporalStabilityDrain", "value": 0.8 }]
}
```

`value` ranges from 0 to 1. Zero stops environmental loss and 1 preserves the current rate. Recovery, instantaneous stability costs and direct changes to the meter remain unchanged. The effect leaves world configuration intact.

Active multipliers combine multiplicatively. [Prosequor’s Adaptation patch](https://github.com/Hyomoto/prosequor/blob/308183e42da50cd068aa0ef6d577d845e6589e0e/src/Ability/TemporalStabilityRatePatch.cs) adjusts the divisor in the [vanilla tick](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L331-L343). Aura scales the negative input to that calculation. A Prosequor rate of 75% and Aura value of 0.8 yield 60% of vanilla drain. Prosequor is optional.

### Emitted light

[Lantern glow](../examples/specs/emit-light.json) adds dynamic light to an entity. For glowing armor, link a permanent version of the effect to its wearer. The stored item alone does not illuminate a room.

```json
{
  "code": "example:lantern-glow",
  "tags": ["buff"],
  "duration": { "type": "time", "value": 90, "unit": "seconds" },
  "operations": [{ "type": "aura:emitLight", "lightHSV": [7, 7, 10] }]
}
```

The exact key is `lightHSV`. Supply three integers in Vintage Story light units. Aura accepts hue 0–63, saturation 0–7 and brightness 0–31. A brightness of 0 contributes no light. Active sources are combined in application order using [ColorUtil.MergeLightHSV](https://github.com/anegostudios/vsapi/blob/63d33f7001/Math/ColorUtil.cs#L456-L471). Colors blend and the brighter level wins. The result merges with existing entity and held light. Removing the effect preserves other lights. Spectator players stay dark. Clients receive the combined Aura light through watched attributes, independently of HUD filters.

### Oxygen deprivation

[Airless](../examples/specs/oxygen-deprivation.json) cuts off fresh air to a target with the vanilla breathing behavior. Place this operation in a timed or permanent spec.

```json
{ "type": "aura:oxygenDeprivation" }
```

The existing reserve drains at the vanilla rate. An empty reserve leads to normal `Suffocation` damage. The operation has no strength, interval or scaling parameter. It uses the game’s breathing checks and stays available when Aura polling is disabled. Creative and spectator players retain vanilla breathing.

**Water breathing overrides deprivation** on land and underwater, regardless of application order. The last active water breathing source must end before any remaining deprivation resumes. A solid obstruction can still suffocate the target. Removing deprivation rechecks the environment. Oxygen recovers naturally where air is available. Immunity to `Suffocation` prevents HP loss while oxygen can still drain.

### Water breathing

[Diving](../examples/specs/water-breathing.json) supplies air for 90 seconds. It requires the breathing behavior and follows the game’s eye position and liquid surface check. Salt water qualifies. Lava and solid obstructions can still cause suffocation. Normal oxygen recovery applies.

```json
{
  "code": "example:diving",
  "tags": ["buff"],
  "duration": { "type": "time", "value": 90, "unit": "seconds" },
  "operations": [{ "type": "aura:waterBreathing" }]
}
```

### Freeze protection

[Insulation](../examples/specs/prevent-freezing.json) warms a cold target to its normal body temperature and prevents further cooling below that level. It requires the body-temperature behavior. Heat, wetness and non-weather frost attacks remain unaffected. Removing the effect allows future cooling.

```json
{
  "code": "example:insulation",
  "tags": ["buff"],
  "duration": { "type": "permanent" },
  "operations": [{ "type": "aura:preventFreezing" }]
}
```

Both protections accept only `type` in the operation object. Suppression, disabling, expiry and removal release that instance’s protection. Other active copies continue working.

The implementation uses the game's [breathing check](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorBreathe.cs#L115-L219), [health pipeline](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L323-L358), [body temperature](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorBodyTemperature.cs#L288-L316) and [stability meter](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L43-L47). See [survival tests](../tests/SurvivalTests.cs) for the automated coverage.

### Heat-resistant hands

[Smith’s hands](../examples/specs/heat-resistant-hands.json) grants hot item handling to a player. Enable both permissions for a smith who can also use hot ingredients in the crafting grid.

```json
{
  "type": "aura:heatResistantHands",
  "allowHolding": true,
  "allowCrafting": true
}
```

Each omitted flag defaults to false. Enable at least one. Active sources combine independently. Removing a source leaves any permission granted by another active source intact.

| Flag | Vanilla check bypassed |
|---|---|
| `allowHolding` | Hot-item checks outside the crafting grid, including the offhand tongs requirement. |
| `allowCrafting` | Hot-item checks in the crafting grid, even when the player has no tongs. Other slots still use the holding rule. |

Aura skips the server’s `InventoryBase.DropSlotIfHot` for permitted slots. That prevents the heat warning, contact damage and forced drop together. See [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Inventory/InventoryBase.cs#L709-L730) and [1.23-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Inventory/InventoryBase.cs#L724-L745). The operation leaves item temperature, recipe requirements, separate interaction checks and other fire damage unchanged. It does not retrieve dropped items or eject held items when a grant ends. Subsequent checks use the current permissions.

## Night vision

Both operations require a player target and a timed or permanent `whileEnabled` effect. The server sends the strongest active value of each kind with the player's status update. Suppressed and disabled sources contribute nothing. A hidden HUD icon has no effect on rendering.

```json
{ "type": "aura:nightVision", "strength": 0.6 }
```

`strength` takes a finite number from 0 to 1. The [vanilla goggles](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/JonasDevices/ItemNightVisionDevice.cs#L78-L88) reach 0.8. Aura preserves a stronger goggles value. The game refreshes that value each frame. See the [timed example](../examples/specs/night-vision.json).

```json
{ "type": "aura:nightVisionProsequor", "perceptionBonus": 2 }
```

`perceptionBonus` takes a signed 32-bit integer. Aura adds it to live Perception for Cat Eyes only. Zero still grants the minimum. The highest active bonus wins. For the [default Prosequor 1.1.7 curve](https://github.com/Hyomoto/prosequor/blob/308183e42da50cd068aa0ef6d577d845e6589e0e/assets/prosequor/config/prosequor/stats/perception.json#L4-L13), capacity is `(clamp(PER + perceptionBonus, 14, 18) - 13) / 18`. The [adaptive renderer](https://github.com/Hyomoto/prosequor/blob/308183e42da50cd068aa0ef6d577d845e6589e0e/src/Client/CatEyes/CatEyesRenderer.cs) controls the visible brightness.

| PER plus bonus | Cat Eyes capacity |
|---|---|
| 14 or lower | 1/18 |
| 15 | 2/18 |
| 16 | 3/18 |
| 17 | 4/18 |
| 18 or higher | 5/18 |

The [permanent example](../examples/specs/night-vision-prosequor.json) can coexist with vanilla night vision. Without Prosequor the status can still appear but the operation has no visual effect. While active, Aura overrides the result of `CatEyesStation.ResolveCapacity` for the local player. This uses the stock curve even if a modpack changes it. Other patches to the same method can affect the result. Losing the last source restores Prosequor's own calculation.

## Entity property modifiers

**Off by default.** Turn on [Enable entity property effects](Readme.md#entity-property-switch) on the server. Use the exact case-sensitive names below with `aura:modifyEntityProperty`. Supply a continuous duration such as time, permanent or wear-limited equipment. Use `value` or `valueByTier`. The latter maps positive tier numbers to values. A missing tier contributes nothing.

```json
{
  "code": "example:sure-footed",
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:modifyEntityProperty", "property": "knockbackResistance", "operation": "add", "value": 0.25 },
    { "type": "aura:modifyEntityProperty", "property": "canClimb", "operation": "set", "value": true },
    { "type": "aura:modifyEntityProperty", "property": "canClimbAnywhere", "operation": "set", "value": true }
  ]
}
```

[Sure-footed](../examples/specs/sure-footed.json) adds 25 percentage points of incoming knockback resistance and requests both climbing flags. Outgoing weapon knockback is a separate [item stat](#item-stat-modifiers).

| Numeric property | Effect |
|---|---|
| `knockbackResistance` | Resistance to incoming impacts. 1 blocks standard knockback. |
| `weight` | Mass in kg. **Leave this unchanged unless you understand its effects on AI target selection, physics and incoming and outgoing knockback in 1.23.** |
| `fallDamageMultiplier` | Scales effective fall distance. For a simple reduction prefer [fallDamageFactor](#choosing-fall-protection). |
| `climbTouchDistance` | Reach for climbing checks. Requires climbing to be enabled. |
| `eyeHeight` | Standing eye height in blocks. Camera behavior depends on pose and entity type. |
| `swimmingEyeHeight` | Eye height used for swimming and submersion checks. |
| `idleSoundChance` | Base chance used for idle sounds. |

Numeric operations support `add` (default) and `multiply`. Aura sums additions with the captured baseline before applying all multipliers. A baseline of 10 with +2 and ×1.5 yields 18. Use [scaling](#scaling) for numeric values, including reverse scaling. [Climbing reach](../examples/specs/climbing-reach.json) gives a ×1.5 multiplier at full durability and ×1.25 at half. The example uses a timed snapshot applied from a stored item. Use a permanent linked effect to track wear live.

| Boolean property | Effect |
|---|---|
| `canClimb` | Enables climbing checks. |
| `canClimbAnywhere` | Allows climbing ordinary surfaces when `canClimb` is true. |
| `rotateModelOnClimb` | Requests model rotation during climbing where supported by the renderer. |
| `fallDamage` | Enables landing damage. Disabling it leaves void damage unchanged. |

Booleans accept only `set` (default) and JSON `true` or `false`. Scaling is unavailable. If both values are requested, the entity’s original value wins regardless of order or vote count. Otherwise the unanimous value applies. Aura captures each field just before its first contribution and restores it when the last contribution ends. Other mods writing the same field can have their changes overwritten. Eye height does not resize collision or selection boxes.

**Performance.** Prefer fixed values. Without changing conditions or scaling they need no periodic checks. Frequent scaling changes can increase server CPU use and client synchronization traffic. For example, altitude-scaled weight uses **polling-based** height checks every two unpaused seconds and can cause repeated weight updates to nearby clients while climbing. It requires both server switches. The server skips unchanged snapshots.

## Item stat modifiers

Use `aura.Storage(slot).Add(id, spec)` on the server. An enabled item modifier applies directly to the stack. It creates no player status. Put player bonuses in a separate specification and link them to the wearer. See [provider code](DEVELOPERS.md#item-modifiers).

The [flexibility example](../examples/specs/flexibility.json) reduces a −20% movement modifier to −15% and increases incoming wear by 30%. A positive +20% modifier would become +15%. The provider selects eligible armor.

```json
{
  "code": "example:flexibility",
  "tags": ["buff", "debuff", "armor-oil"],
  "stacking": { "armor-oil": 0 },
  "duration": { "type": "durability", "fraction": 0.1 },
  "operations": [
    { "type": "aura:modifyItemStat", "stat": "walkSpeed", "operation": "multiply", "value": 0.75 },
    { "type": "aura:modifyItemStat", "stat": "durabilityLoss", "operation": "multiply", "value": 1.3 }
  ]
}
```

Use a finite numeric `value` with `add` (default) or `multiply`. Keys are case-sensitive. Numeric getters change the value returned by the vanilla calculation. Mods that override a getter and skip the vanilla implementation may bypass that hook.

| Item stat | Behavior |
|---|---|
| `attackPower` | Melee attack power before the attacker's damage multipliers. Vanilla attack modes in 1.23 call this getter. |
| `walkSpeed` | Signed modifier on this wearable. No Aura contribution on broken armor. The entity stat is spelled `walkspeed`. |
| `rangedWeaponsSpeed` | Signed aiming speed modifier on the wearable. Projectile velocity is unchanged. |
| `rangedWeaponsAcc` | Signed ranged accuracy modifier on the wearable. |
| `healingeffectivness` | Changes application time for armor-sensitive healing items used by the wearer. Legacy poultices can also scale HP restored. |
| `hungerrate` | Signed hunger rate modifier. Positive values increase hunger consumption. |
| `warmth` | Maximum clothing warmth in °C, floored at zero when modified. Vanilla applies condition afterward. Armor is excluded. |
| `durabilityLoss` | Nonnegative multiplier only. Fractional points carry over on the stack. Applies to vanilla wear and negative clothing condition changes. |
| `attackRange` | Attack reach returned by the collectible. |
| `miningSpeed` | Mining speed returned for a block and player. |
| `toolTier` | Tool tier rounded to an integer. |
| `maxDurability` | Changes the maximum on durable items, rounded with a minimum of 2. Does not rewrite stored current durability. Cannot scale from durability. |
| `knockbackStrength` | Vanilla knockback getter on 1.23. No effect on 1.22.7. |

The five signed wearable modifiers follow the same rules as `walkSpeed`. Aura skips their contributions on broken armor. Multiplying a −20% penalty by 0.75 produces −15%. Use addition to introduce a contribution where the vanilla value is zero. An entity-wide `modifyStat` on the corresponding key can compound with the item contribution.

Use the vanilla spelling `healingeffectivness`. Both [1.22.7](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/CollectibleBehaviorHealingItem.cs#L206-L227) and [1.23](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/CollectibleBehavior/CollectibleBehaviorHealingItem.cs#L206-L227) read the user's stat for application time. [Legacy poultices](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Legacy/Item/ItemPoultice.cs#L61-L62) read the recipient’s stat for healing amount. Use `aura:healingMultiplier` for general incoming healing.

For example, `{"type":"aura:modifyItemStat","stat":"warmth","operation":"add","value":2}` raises a 4°C garment to 6°C. At 25% condition that yields 3°C. Full warmth starts at 50% condition. Explicit durability scaling compounds with this curve. Vanilla also uses maximum warmth for condition initialization and repair eligibility.

### Silent armor

Store `{"type":"aura:silentArmor"}` on each finished armor piece to mute. Other equipment, terrain footsteps and creature detection remain unchanged. No parameters or scaling are needed. The [quiet armor example](../examples/specs/quiet-armor.json) also halves the piece’s ranged accuracy modifier for ten minutes. Both operations share the same conditions, suppression and expiry.

### Wear duration

Choose exactly one form. Use `{"type":"durability","value":100}` for a positive integer number of points or `{"type":"durability","fraction":0.1}` for a fraction above zero and up to one. Aura resolves the latter once against the maximum at attachment, rounds down and grants at least one point. Clothing with initialized `condition` uses fractions of full condition directly.

Each item stores a shared cumulative loss counter. Each wear-limited row stores its own expiry on that counter. Repairs restore effectiveness without refunding spent wear. Disabled and suppressed rows still age with the item. On a 1,000-point item the oil lasts for 100 actual durability lost. Ten one-point hits at 1.3× normally consume 13 points. Other vanilla modifiers and rounding can change the final loss. The entire triggering hit uses the active modifiers. Aura measures combined armor at its [finished carrier](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs#L72-L133). Aura removes expired rows afterward and discards the counter when the last wear deadline is gone.

### Scaling

Add `scaling` to `aura:modifyStat`, `aura:modifyItemStat` or a numeric `aura:modifyEntityProperty` operation. Omit it for constant strength. [Craftsmanship](../examples/specs/craftsmanship.json) grants +3 damage at a value of 75.

```json
{
  "type": "aura:modifyItemStat",
  "stat": "attackPower",
  "operation": "add",
  "value": 4,
  "scaling": { "source": "stackAttribute", "key": "craftsmanship", "zeroEffectAt": 0, "fullEffectAt": 100 }
}
```

| Source | Read from | Updates |
|---|---|---|
| `durability` | Remaining divided by maximum for durable gear, otherwise clothing condition. Omit `key`. | Live on item reads and links. [Warmth curve example](../examples/specs/condition.json). |
| `collectibleAttribute` | A numeric path in the shared item or block attributes | Sampled with the stack |
| `stackAttribute` | A numeric key on the individual stack | Live on item reads. Mark the slot dirty after edits for linked stats. |
| `entityAttribute` | A numeric key in the recipient's server attributes | Call `aura.NotifyAttributeChanged(entity, key)`. See [rage](../examples/specs/rage.json). |
| `altitude` | Recipient’s height relative to sea level from −1 to +1. Omit `key`. | **Polling-based.** One shared check every two unpaused seconds per affected entity. |
| `watchedAttribute` | A numeric path in the recipient’s watched attributes | Aura listens for changes to the parent keys of the numerator and optional denominator. |

Attribute sources support [nested keys and ratios](#nested-attribute-paths). Item modifiers can read the three item sources. Entity stat and numeric property contributions can read all six. An item source requires a stored item. `Apply` snapshots its value and `Link` tracks it live. Attribute keys accept integer, long, float or double values. A missing, nonnumeric or nonfinite input gives zero effectiveness. The watched `stats` tree is reserved. A numeric zero still uses the configured curve.

The default endpoints are 0 and 1. The endpoints must differ. Set `zeroEffectAt` above `fullEffectAt` to reverse scaling on any supported source. For example, [Unstable Fury](../examples/specs/unstable-fury.json) grants +0% melee damage at full stability, +25% at half stability and +50% at zero stability. Aura clamps `(input - zeroEffectAt) / (fullEffectAt - zeroEffectAt)` to 0–1. At factor `f`, additions use `value × f` and multipliers use `1 + (value − 1) × f`. A 0.75 multiplier becomes 0.875 at half strength. Scaling never rewrites the original value or restarts a deadline.

#### Altitude scaling

Use `altitude` with `aura:modifyStat` or numeric `aura:modifyEntityProperty`. The server samples the recipient’s feet at activation and floors the Y coordinate to a whole block. Sea level is 0. The bottom block is −1 and the top block is +1. Each side uses its own distance to sea level, so a custom world height or sea level needs no JSON adjustment. Values outside the map clamp to the endpoints. An unavailable or invalid sea level gives zero effectiveness. Terrain above a cave does not change this calculation.

```json
{
  "type": "aura:modifyStat",
  "stat": "miningSpeedMul",
  "value": 0.5,
  "scaling": { "source": "altitude", "zeroEffectAt": 0, "fullEffectAt": -0.8 }
}
```

[Deep Mining](../examples/specs/deep-mining.json) grants 25% at 40% depth and 50% at 80% depth or deeper. Set `fullEffectAt` to a positive height for a mountain bonus. Item links use the wearer’s elevation. Individual item properties have no recipient and cannot use altitude.

**Polling-based.** The [server switch](Readme.md#server-polling-switch) controls altitude operations. Movement can take up to one two-second sampling interval to register under normal server operation. The scheduler skips missed samples, unchanged block heights and redundant stat writes. Disabled and suppressed effects release their place in the shared check. Player death suspends altitude checks until respawn. Unloading the recipient cancels the check.

## Stat and limit operations

Supply either `value` or `valueByTier`. Tier keys are positive integers written as strings. Each tier specifies its total contribution. A missing tier contributes nothing.

### Stat contribution

[Speed brew](../examples/specs/brew.json) adds 0.2 to `walkspeed` for one minute. It allows one copy of this effect and two distinct brew codes.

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

[Boots](../examples/specs/boots.json) add 0.1 to the same stat. Link this permanent effect on equip and unlink it on unequip. The distinct codes and stacking categories let the boots and brew coexist.

```json
{
  "code": "example:boots",
  "tags": ["buff", "speed"],
  "duration": { "type": "permanent" },
  "stacking": { "example:footwear": 0 },
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.1 }
  ]
}
```

The only supported arithmetic operation is `add`, which is the default. Negative values reduce the stat. Aura accepts any nonempty stat name. The game or another mod must read that stat for it to have a gameplay effect.

### Vanilla stat keys

These are the **28 case-sensitive stat keys** read by name in the published Vintage Story API, Essentials and Survival sources checked for 1.22.7 and 1.23.0-pre.4. The list is the same in both revisions. Copy the first column into `stat` and the second into `value`.

```json
{
  "code": "example:light-step",
  "tags": ["buff"],
  "duration": { "type": "time", "value": 60, "unit": "seconds" },
  "operations": [
    { "type": "aura:modifyStat", "stat": "walkspeed", "value": 0.10 },
    { "type": "aura:modifyStat", "stat": "fallDamageFactor", "value": -0.25 }
  ]
}
```

**How to read the values.** Aura adds a contribution to the blended stat. Most multipliers start at 1, so `0.10` takes 1 to 1.10. If other bonuses already bring it to 1.20, it becomes 1.30. The examples below assume the vanilla baseline. HP, gear costs, probabilities and caps use the units described in their rows. Values are examples, not enforced limits.

**Spelling matters.** Use `healingeffectivness` exactly as written. Aura accepts custom keys, so a typo can silently create an unused stat. For immediate healing or stability changes, use the [instant operations](#survival-operations).

#### Movement and survival

See [choosing fall protection](#choosing-fall-protection) before combining fall stats and Gravity resistance.

| `stat` | Example `value` | Gameplay effect | Source |
|---|---:|---|---|
| `walkspeed` | `0.10` | Adds 10% of base movement speed. | [VS](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityPlayer.cs#L671) |
| `jumpHeightMul` | `0.21` | Gives 10% more upward jump velocity. The game takes the square root of the multiplier and floors it at 1. | [VS](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Physics/Normal/PModuleOnGround.cs#L107) |
| `gliderSpeedMax` | `0.05` | Raises the normal glide speed cap from 0.20 to 0.25. The game subtracts 0.8 from the blended stat. | [VS](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Physics/Player/PModulePlayerInAir.cs#L57) |
| `gliderLiftMax` | `-0.90` | Lowers the upper bound on the pitch term from 1 to 0.10. This is a cap, not a lift percentage. | [VS](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Physics/Player/PModulePlayerInAir.cs#L60) |
| `hungerrate` | `-0.10` | Reduces the saturation loss multiplier by 0.10. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L295) |
| `maxhealthExtraPoints` | `5` | Adds 5 maximum HP when the game recalculates max health. This does not grant 5 HP of instant healing. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L491) |
| `healingeffectivness` | `0.20` | Shortens application time for healing items affected by armor. It does not scale all healing received. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/CollectibleBehaviorHealingItem.cs#L212) |
| `fallDamageThreshold` | `0.20` | Raises the distance and downward-motion thresholds for taking fall damage by 20%. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L379) |
| `fallDamageFactor` | `-0.25` | Reduces calculated fall damage by 25%. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L412) |

#### Combat and equipment

| `stat` | Example `value` | Gameplay effect | Source |
|---|---:|---|---|
| `meleeWeaponsDamage` | `0.20` | Increases melee damage by 20%. | [VS](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityAgent.cs#L404) |
| `rangedWeaponsDamage` | `0.20` | Increases damage on attacks that use the ranged damage multiplier. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entities/EntityProjectileBase.cs#L275) |
| `mechanicalsDamage` | `0.25` | Adds a separate damage multiplier against targets flagged `isMechanical`. It combines multiplicatively with the applicable weapon multiplier. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entities/EntityProjectileBase.cs#L279) |
| `rangedWeaponsAcc` | `0.30` | Raises the accuracy ceiling and reduces some aim penalties. This is not a flat increase to hit chance. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorAimingAccuracy.cs#L148) |
| `rangedWeaponsSpeed` | `0.15` | Increases the rate at which aim accuracy builds by 15%. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorAimingAccuracy.cs#L152) |
| `bowDrawingStrength` | `0.20` | Increases launch velocity by 20% for bows and other consumers such as thrown spears. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Item/ItemBow.cs#L214) |
| `armorDurabilityLoss` | `-0.15` | Reduces durability loss on qualifying armor by 15% before randomized rounding. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/BehaviorWearable.cs#L574) |
| `armorWalkSpeedAffectedness` | `-0.25` | Reduces negative wearable movement penalties by 25%. A −20% penalty becomes −15%. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/WearableStats.cs#L317) |

#### Gathering and wildlife

| `stat` | Example `value` | Gameplay effect | Source |
|---|---:|---|---|
| `miningSpeedMul` | `0.10` | Increases mining speed for stone and ore materials by 10%. | [VS](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L770) |
| `oreDropRate` | `0.20` | Adds 0.20 to the drop quantity multiplier for ore blocks. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockOre.cs#L43) |
| `forageDropRate` | `0.10` | Increases qualifying forage yields, including mushrooms and fruiting bushes. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockMushroom.cs#L61) |
| `wildCropDropRate` | `0.20` | Increases crop drop quantity when the plant has no farmland underneath. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockCrop.cs#L167) |
| `animalSeekingRange` | `-0.35` | Reduces how far away affected AI tasks can detect the player by 35%. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/AI/AiTaskBaseTargetable.cs#L266) |
| `animalHarvestingTime` | `-0.25` | Shortens carcass harvesting time by 25%. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHarvestable.cs#L204) |
| `animalLootDropRate` | `0.10` | Increases eligible animal loot quantities. Mechanical carcasses skip this modifier. | [VS](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHarvestable.cs#L491) |

#### Loot and repairs

| `stat` | Example `value` | Gameplay effect | Source |
|---|---:|---|---|
| `vesselContentsDropRate` | `0.15` | Increases the quantity of eligible contents rolled for loot vessels. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockLootVessel.cs#L124) |
| `wholeVesselLootChance` | `0.12` | Gives a 12% chance for a vessel to drop intact instead of spilling its contents. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockLootVessel.cs#L213) |
| `rustyGearDropRate` | `0.10` | Gives a 10% gear roll on metal part piles. Drops configured with this key can also use it as a quantity multiplier. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockMetalPartPile.cs#L109) |
| `temporalGearTLRepairCost` | `-1` | Reduces the temporal gear cost of repairing a translocator by one gear. Fractional changes are randomly rounded. | [VS](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/BlockEntity/BEStaticTranslocator.cs#L138) |

The player constructor registers 26 of these keys in [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityPlayer.cs#L314-L344) and [1.23.0-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Entity/EntityPlayer.cs#L313-L343). The health behavior reads both fall-damage keys directly. [EntityStats](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityStats.cs#L123-L223) also supports additional keys supplied by mods or drop data.

**When changes take effect.** Aura writes and removes its own stat contribution immediately. Derived values such as maximum HP and wearable penalties depend on when the game recalculates them. The table documents source usage, not an in-game test of every stat.

### Stack limit modifier

[Tolerance](../examples/specs/talent.json) uses `scope: sameType` with a `tag`. Tier 1 permits one extra distinct brew code and tier 2 permits two extra codes. The sample has no descriptive tags, so the default HUD hides it.

```json
{
  "code": "example:tolerance",
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:modifyStackLimit", "scope": "sameType", "tag": "brew", "valueByTier": { "1": 1, "2": 2 } }
  ]
}
```

To permit extra copies of a single code, use `scope: sameEffect` with `effect`. This is the default scope. The following grant adds one slot specifically for the speed brew.

```json
{
  "code": "example:speed-training",
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:modifyStackLimit", "scope": "sameEffect", "effect": "example:speed-brew", "value": 1 }
  ]
}
```

Limit modifiers take signed integers. Omit stacking on the modifier itself. The effective limit starts at one, adds the largest participating instance bonus and adds all recipient modifiers. The minimum is one. Increasing capacity never creates new instances.

## Custom operation example

[Flat healing](../examples/specs/heal.json) uses `example:restoreHealth` with `amount: 7`. This example requires a provider to register its own operation. The [test provider](../tests/SpecTests.cs) records the requested amount for verification. For standard healing use the [built-in health operations](#health).

## Vanilla attribute reference

Use these case-sensitive paths as `key` in [conditions](#condition-groups) or [scaling](#scaling). Copy the path exactly, including capital letters. The `source` selects the tree. For example, use `health.currenthealth` without a `WatchedAttributes.` prefix.

| JSON source | Vanilla tree | When Aura reads changes |
|---|---|---|
| `watchedAttribute` | `Entity.WatchedAttributes` | A lasting effect listens to the top-level watched key. Nested writes must mark that key dirty. |
| [`collectibleAttribute`](#collectible-attributes) | `ItemStack.Collectible.Attributes` | Static JSON shared by stacks of this collectible. See [attribute comparisons](#attribute-comparisons). |
| `stackAttribute` | `ItemStack.Attributes` | Item modifiers read on use. A consumed effect samples once. A linked effect refreshes on slot changes or `aura.NotifyAttributeChanged(slot)`. |
| `entityAttribute` | `Entity.Attributes` | Private entity changes have no automatic listener. Call `aura.NotifyAttributeChanged(entity, key)` for a live update. |

**Reading numbers.** Aura accepts stored integers, longs, floats and doubles. A missing, nonnumeric or nonfinite value fails the condition and gives zero scaling strength. Vanilla getters sometimes supply defaults that are absent from the tree. A missing key therefore fails even a `"max": 0` check. See [Aura’s numeric reader](../src/NumericInput.cs).

**Reading fractions.** Set `relativeTo` to a positive numeric path in the same tree. A quotient of `0.25` means 25%. The named `healthPercent` and `saturationPercent` conditions use 0–100 instead. A stored timestamp is an absolute reading. Aura does not subtract it from the current calendar time.

The tables cover gameplay values written by vanilla behaviors. Availability depends on the entity, item, installed behaviors and whether the value has been initialized. Source links use the published 1.22.7 reference for the 1.22.8 baseline. Internal keys can change between versions. This is a practical reference, not a registry of every runtime key.

### Watched attributes

Use `"source": "watchedAttribute"`. This condition passes at or below 25% of the recipient’s oxygen capacity.

```json
{ "source": "watchedAttribute", "key": "oxygen.currentoxygen", "relativeTo": "oxygen.maxoxygen", "max": 0.25 }
```

#### Health, hunger and nutrition

| Key | Stored value | Vanilla source |
|---|---|---|
| `regenSpeed` | Passive regeneration factor on nonplayers. Vanilla assumes 1 when absent. Players use the world setting instead. | [Health](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L623) |
| `health.currenthealth` | Current HP. Divide by `health.maxhealth` for the fraction remaining. | [Health](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L101-L157) |
| `health.maxhealth` | Maximum HP including applied bonuses at the last recalculation. | [Health](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L101-L157) |
| `health.basemaxhealth` | Base maximum HP before bonuses. | [Health](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L101-L157) |
| `health.futureHealth` | Projected HP while queued changes exist. Vanilla can remove this key. | [Health](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L101-L157) |
| `health.previousHealthValue`, `health.healthChangeRate` | Previous HP and the health behavior’s change rate. These are transient bookkeeping values. | [Health](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L101-L157) |
| `oxygen.currentoxygen`, `oxygen.maxoxygen` | Remaining and maximum air in milliseconds. Use `underwater` for physical submersion. | [Breathe](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorBreathe.cs#L32-L62) |
| `hunger.currentsaturation`, `hunger.maxsaturation` | Current and maximum satiety points. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `hunger.fruitLevel` | Fruit nutrition points. Divide by `hunger.maxsaturation` for a fraction. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `hunger.vegetableLevel` | Vegetable nutrition points. Divide by `hunger.maxsaturation` for a fraction. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `hunger.grainLevel` | Grain nutrition points. Divide by `hunger.maxsaturation` for a fraction. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `hunger.proteinLevel` | Protein nutrition points. Divide by `hunger.maxsaturation` for a fraction. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `hunger.dairyLevel` | Dairy nutrition points. Divide by `hunger.maxsaturation` for a fraction. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `hunger.saturationlossdelayfruit`, `hunger.saturationlossdelayvegetable`, `hunger.saturationlossdelaygrain`, `hunger.saturationlossdelayprotein`, `hunger.saturationlossdelaydairy` | Category-specific depletion delay counters. These do not measure nutrition. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L38-L120) |
| `intoxication`, `psychedelic` | Separate alcohol and psychedelic effect strengths. Both can exceed 1. | [Hunger](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHunger.cs#L270-L285) |

#### Temperature, stability and life state

| Key | Stored value | Vanilla source |
|---|---|---|
| `bodyTemp.bodytemp` | Body temperature in °C. Use the `temperature` condition for the surrounding climate. | [BodyTemperature](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorBodyTemperature.cs#L61-L91) |
| `bodyTemp.nearHeatSourceStrength` | Local heat-source strength used by the temperature behavior. | [BodyTemperature](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorBodyTemperature.cs#L61-L91) |
| `wetness` | Wetness from 0 to 1. This is a top-level key. | [BodyTemperature](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorBodyTemperature.cs#L61-L91) |
| `bodyTemp.bodyTempUpdateTotalHours`, `lastWetnessUpdateTotalHours` | Last body temperature and wetness updates in calendar hours. | [BodyTemperature](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorBodyTemperature.cs#L61-L91) |
| `freezingEffectStrength` | Freezing effect strength from 0 to 1. | [BodyTemperature](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorBodyTemperature.cs#L301-L306) |
| `temporalStability` | Personal temporal stability from 0 to 1 when the behavior is present. | [Stability](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L38-L47) |
| `entityDead` | Integer flag. 1 means dead and 0 means alive when written. | [Life state](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Entity.cs#L480-L488) |
| `deathTotalHours` | Calendar hour of death. | [Death](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Entity.cs#L2240-L2252) |
| `deathReason`, `deathDamageType` | Numeric damage source and damage type IDs recorded on death. Avoid hardcoding IDs across game versions. | [Death](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Entity.cs#L2240-L2252) |
| `lastReviveTotalHours` | Calendar hour of the player’s last revival. | [Revival](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityPlayer.cs#L117-L125) |

#### Creatures and mounts

| Key | Stored value | Vanilla source |
|---|---|---|
| `generation` | Breeding generation. Wild creatures may have no stored value. | [Grow](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorGrow.cs#L145-L165) |
| `birthTotalDays` | Calendar day recorded when the adult entity was created. | [Grow](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorGrow.cs#L145-L165) |
| `grow.age` | Growth progress on juveniles. The behavior applies an offset. | [Grow](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorGrow.cs#L145-L165) |
| `grow.timeSpawned` | Growth start in calendar hours. | [Grow](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorGrow.cs#L60-L87) |
| `hunger.saturation` | Animal feeding portions used for breeding. Player satiety uses `hunger.currentsaturation`. | [Multiply](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorMultiply.cs#L264-L296) |
| `multiply.totalDaysLastBirth`, `multiply.totalDaysPregnancyStart` | Calendar days of last birth and pregnancy start. | [Multiply](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorMultiply.cs#L101-L114) |
| `animalWeight` | Animal body condition factor used for harvesting. Physical mass is a separate entity property. | [Harvestable](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHarvestable.cs#L138-L161) |
| `lastWeightUpdateTotalHours` | Calendar hour of the last animal weight update. | [Harvestable](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHarvestable.cs#L138-L161) |
| `stressLevel` | Current stress recorded by the emotion behavior. | [EmotionStates](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorEmotionStates.cs#L330-L346) |
| `lastMilkedTotalHours` | Calendar hour of the last milking. | [Milkable](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorMilkable.cs#L30-L36) |
| `remainingSaddleBreaksRequired` | Remaining saddle-breaking count. | [Rideable](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorRideable.cs#L140-L173) |
| `lastSaddlebreakTotalDays`, `lastDismountTotalHours` | Last saddle-breaking time in days and last dismount time in hours. | [Rideable](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Entity/Behavior/BehaviorRideable.cs#L140-L173) |
| `despawnTotalDays` | Scheduled despawn time in calendar days. | [Despawn](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorDespawn.cs#L100-L106) |

### Stack attributes

Use `"source": "stackAttribute"`. This scaling object gives zero strength at 0% clothing condition and full strength at 50%.

```json
{ "source": "stackAttribute", "key": "condition", "zeroEffectAt": 0, "fullEffectAt": 0.5 }
```

| Key | Stored value | Vanilla source |
|---|---|---|
| `durability` | Raw remaining points. A pristine stack can omit this key. Prefer `{"source":"durability"}` for a normalized value that also respects collectible behaviors and clothing condition. | [Durability](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L505-L520) |
| `condition` | Clothing condition from 0 to 1, independent of maximum warmth. | [Clothing](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/BehaviorWearable.cs#L348-L365) |
| `temperature.temperature` | Last stored temperature in °C. Reading the attribute does not run vanilla cooling. | [Temperature](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L3260-L3284) |
| `temperature.temperatureLastUpdate` | Calendar hour of the last temperature update. | [Temperature](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L3260-L3284) |
| `transitionstate.createdTotalHours`, `transitionstate.lastUpdatedTotalHours` | Creation and update timestamps in calendar hours. Spoilage progress uses arrays and cannot be read as a scalar here. | [Transitions](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L2975-L2990) |
| `fuelHours` | Remaining night vision device fuel in hours. | [Goggles](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/JonasDevices/ItemNightVisionDevice.cs#L97-L109) |
| `quantityServings` | Servings left on a portioned food stack. May be fractional. | [Food](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockPie.cs#L476-L496) |
| `pieSize`, `bakeLevel` | Pie size and baking stage codes on applicable stacks. | [Baking](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockClayOven.cs#L78-L90) |
| `wateringSeconds` | Remaining watering time in seconds. | [Watering can](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockWateringCan.cs#L312-L322) |
| `juiceableLitresLeft`, `juiceableLitresTransfered` | Litres remaining and transferred. Vanilla spells the second key with one r in `Transfered`. | [Fruit press](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/BlockEntity/BEFruitpress.cs#L124-L144) |
| `units` | Stored metal units in a smelted container. | [Molten metal](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Block/BlockSmeltedContainer.cs#L235-L243) |
| `shatterchance`, `powervalue`, `durationbonus` | Stored quench shatter chance, power and duration bonuses on eligible items. | [Quenching](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/CollectibleBehavior/CollectibleBehaviorQuenchable.cs#L107-L120) |
| `statechangetotalhours` | Metalworking state change timestamp in hours. | [Quenching](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/CollectibleBehavior/CollectibleBehaviorQuenchable.cs#L107-L120) |
| `quenchIteration`, `temperIteration` | Quenching and tempering iteration counts. | [Treatment](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/CollectibleBehavior/CollectibleBehaviorQuenchable.cs#L228-L232) |
| `selectedRecipeId`, `rotation` | Selected recipe ID and rotation on an anvil work item. | [Anvil](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/BlockEntity/BEAnvil.cs#L623-L634) |
| `materialId`, `toolMode` | Selected material ID and chisel mode index. | [Chisel](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Item/ItemChisel.cs#L499-L513) |
| `toolmode` | Hacking spear mode. This key uses a lowercase m. | [Spear](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Item/ItemHackingSpear.cs#L140-L148) |
| `totalDaysCaught` | Capture timestamp on a filled creature container, adjusted for recovery time. | [Capture](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/BlockBehavior/BehaviorCreatureContainer.cs#L293-L302) |

### Entity attributes

Use `"source": "entityAttribute"` for the recipient’s private data. This condition checks a positive stored aiming flag.

```json
{ "source": "entityAttribute", "key": "aiming", "min": 1 }
```

These fields belong to specific actions and behaviors. Vanilla can change them without notifying Aura. Prefer an instant check for short-lived flags unless the provider can report changes.

| Key | Stored value | Vanilla source |
|---|---|---|
| `tempStabChangeVelocity` | Signed stability change input before gain or loss conversion. For the actual meter use watched `temporalStability`. | [Stability](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L330-L343) |
| `aiming`, `aimingCancel` | Integer action flags used by participating throwable items. They do not cover every weapon. | [Throwing](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/CollectibleBehavior/CollectibleBehaviorThrowable.cs#L44-L88) |
| `aimingAccuracy` | Calculated accuracy while aiming. This can retain the last calculated value. | [AimingAccuracy](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorAimingAccuracy.cs#L72-L84) |
| `didattack` | Attack animation flag. A value of 1 does not confirm a hit. | [Attack](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/CollectibleBehavior/BehaviorAnimationAuthoritative.cs#L93-L161) |
| `wanderRangeMul` | AI wandering range multiplier. | [Wandering](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/AI/Tasks/AiTaskWander.cs#L30-L100) |
| `failedConsecutivePathfinds` | Consecutive failed pathfinding attempts. | [Wandering](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/AI/Tasks/AiTaskWander.cs#L30-L100) |
| `spawnX`, `spawnY`, `spawnZ` | Stored AI spawn coordinates. These belong to the wandering entity, separate from a player’s respawn position. | [Wandering](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/AI/Tasks/AiTaskWander.cs#L30-L100) |
| `lastFailedPathSearchTotalMs`, `lastGoodPathSearchTotalMs` | Timestamps of failed and successful path searches in milliseconds. | [Fleeing](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/AI/Tasks/AiTaskFleeEntity.cs#L210-L226) |
| `totalDaysCaught`, `totalDaysReleased` | Calendar-day timestamps copied or set on a released creature. | [Release](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/BlockBehavior/BehaviorCreatureContainer.cs#L333-L343) |
| `diedTotalHours`, `reviveWaitHours` | Calendar hour of death and revival delay in hours on creatures with this behavior. | [ReviveOnDeath](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorReviveOnDeath.cs#L36-L50) |
| `deathTime` | Accumulated death timer in seconds on entities with despawn behavior. | [Despawn](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorDespawn.cs#L55-L68) |
| `minsecondsToDespawn` | Minimum despawn delay in seconds on a dropped item entity. The stack inside has a separate attribute tree. | [Dropped item](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Inventory/InventoryBasePlayer.cs#L85-L93) |

**Other data types.** Use the [class and trait conditions](#condition-groups) for `characterClass` and `extraTraits`. Strings, booleans, arrays and whole trees cannot serve as numeric inputs. The watched `stats` tree is reserved. See [vanilla stat keys](#vanilla-stat-keys) for entity stats and [item stat modifiers](#item-stat-modifiers) for properties such as attack power, mining speed and warmth. Use [collectible attributes](#collectible-attributes) for static item and block JSON. `TempAttributes` remains outside these sources.

### Collectible attributes

Use `"source": "collectibleAttribute"` to read the shared JSON `attributes` of the item or block in an `ItemStack`. Start `key` inside that object. For example, this condition accepts bags with at least eight slots.

```json
{ "source": "collectibleAttribute", "key": "backpack.quantitySlots", "min": 8 }
```

The tables give examples from the Survival `itemtypes` and `blocktypes` assets shipped with **1.22.8** and **1.23.0-pre.4**. They are a lookup guide, not a closed list. Mods can add keys, patch values or remove them. Check the resolved variant. For example, a bow's `damageByType` becomes `damage` on the collectible. See [CollectibleObject.Attributes in 1.22](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L163-L165), [1.23 pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Collectible/Collectible.cs#L171-L173) and [Aura's path reader](../src/NumericInput.cs).

- **Scope.** Root definition fields such as `code`, `tags`, `tool`, `durability`, `attackPower` and `variantgroups` are outside this source. A variant named `material` does not create an attribute named `material`. Neither vanilla Survival asset set defines a general `attributes.material` key. The [tempered blade](../examples/specs/tempered-blade.json) example relies on provider data.
- **State.** Use [stack attributes](#stack-attributes) for the individual item's current condition, remaining durability or stored temperature. A block stack exposes its definition here, not the state of a placed block entity.
- **Types.** Use numbers for [scaling](#scaling) or ranges, `equals` for flags and strings, and `contains`, `containsAny` or `containsAll` for primitive arrays. Use `exists` for an object or any optional key. Paths are case-sensitive. Missing flags do not imply `false`. See [attribute comparisons](#attribute-comparisons).

#### Clothing, armor and bags

These values describe the definition. A piece's final warmth, protection or movement penalty may also depend on condition, assembled parts or behaviors. See [vanilla wearable attributes](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/BehaviorWearable.cs#L40-L100) and [warmth](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/BehaviorWearable.cs#L678).

| Key | Example JSON values | Where to look |
|---|---|---|
| `clothescategory` | `"head"`, `"face"`, `"neck"`, `"shoulder"`, `"upperbody"`, `"upperbodyover"`, `"arm"`, `"hand"`, `"waist"`, `"lowerbody"`, `"foot"`, `"emblem"`, `"armorhead"` | Clothing and night vision device |
| `clothesCategory` | `"armorhead"`, `"armorbody"`, `"armorlegs"` | Armor definitions, including combined wearables in 1.23. Note the capital C. |
| `warmth` | `0`, `0.5`, `1.5`, `3.5`, `4` | Base warmth in °C |
| `rainProtectionPerc` | `0.5`, `0.7`, `0.85`, `0.9` | Head and shoulder wear, as a fraction |
| `eyeprotective` | `true` | Protective face wear |
| `wearableAttachment` | `true` | Wearable attachments such as backpacks |
| `attachableToEntity.categoryCode` | `"backpack"`, `"shield"`, `"bowshort"`, `"bowlong"`, `"lantern"`, `"saddle"` | Attachment category |
| `backpack.quantitySlots` | `3`, `5`, `6`, `8`, `10`, `12`, `14` | Handbasket, linen sack, backpacks, quiver and mining bags |
| `backpack.storageFlags` | Mining bag `4` → `"Metallurgy"`. Quiver `512` → `"Arrow"`. | 1.22.8 → 1.23 pre.4. Other bags may omit this or use a different number. |
| `backpack.slotBgColor` | `"#c2ffe8"`, `"#b3975b"` | Specialized bag slot colors |
| `footStepSound` | `"wearable/leather*"`, `"wearable/plate*"` | Armor sound code. The asterisk is literal in an Aura comparison. |
| `statModifiers.walkSpeed` | `-0.02`, `-0.05`, `-0.14` | Signed armor movement modifier |
| `statModifiers.healingeffectivness` | `-0.04`, `-0.1`, `-0.17` | Armor healing modifier. Preserve the vanilla spelling. |
| `statModifiers.hungerrate` | `0.02`, `0.08`, `0.12` | Armor hunger modifier |
| `statModifiers.rangedWeaponsAcc` | `-0.02`, `-0.03`, `-0.07` | Armor accuracy modifier |
| `statModifiers.rangedWeaponsSpeed` | `-0.03`, `-0.07`, `-0.14` | Armor ranged speed modifier |
| `protectionModifiers.protectionTier` | `0`, `1`, `2`, `3`, `4` | Armor with explicit protection data |
| `protectionModifiers.flatDamageReduction` | `0`, `0.25`, `0.5` | Flat reduction |
| `protectionModifiers.relativeProtection` | `0.4`, `0.55`, `0.7` | Fractional protection |
| `protectionModifiers.highDamageTierResistant` | `true` | Optional armor flag |

For mining bags across both versions, use separate branches for the different JSON types. A single mixed `oneOf` list is invalid.

```json
{
  "any": [
    { "source": "collectibleAttribute", "key": "backpack.storageFlags", "equals": 4 },
    { "source": "collectibleAttribute", "key": "backpack.storageFlags", "equals": "Metallurgy" }
  ]
}
```

#### Weapons, shields and tools

See [bow and arrow damage](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Item/ItemBow.cs#L179-L205), [bow accuracy](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Item/ItemBow.cs#L237-L241) and [shield absorption](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/WearableStats.cs#L243-L255).

| Key | Example JSON values | Where to look |
|---|---|---|
| `damage` | `3`, `3.25`, `3.75`, `4` | Crude, simple, long and recurve bows respectively. Projectiles can have their own values. |
| `damageTier` | `0`, `1`, `2` | Bows and spears |
| `statModifier.rangedWeaponsAcc` | `-0.05`, `0`, `0.2`, `0.3` | Bow accuracy. The parent is singular here. |
| `aimAnimation` | `"bowaim"`, `"bowaimlong"`, `"bowaimrecurve"` | Bow animation |
| `breakChanceOnImpact` | `0.07`, `0.1`, `0.25`, `1` | Projectile break probability |
| `rangedWeaponsSpeedMul` | `0.5` | Spear |
| `shield.damageAbsorption` | `3`, `4`, `4.5`, `5`, `5.5` | Shield melee absorption |
| `shield.projectileDamageAbsorption` | `3`, `6`, `7`, `10`, `12` | Shield projectile absorption |
| `shield.protectionChance.active` | `0.9` | Active block probability |
| `shield.protectionChance.passive` | `0.2` | Passive block probability |
| `heatResistant` | `true` | Metal tongs |
| `slotRefillIdentifier` | `"pickaxe"`, `"propick"` | Pickaxe and prospecting pick |
| `paddlingTool` | `true` | Oar |
| `writingTool` | `true` | Ink and quill |

#### Food, liquids and containers

| Key | Example JSON values | Where to look |
|---|---|---|
| `foodTags` | `["egg"]`, `["meat"]`, `["fruitmash"]` | Food classification array |
| `baitTag` | `"bait-meat"`, `"bait-fishtiny"`, `"bait-stinkdough"` | Bait classification string |
| `eatHealthEffectDurationSec` | `10` | Fruit health effect duration in seconds |
| `eatHealthEffectTicks` | `10` | Fruit health effect tick count |
| `bakingProperties.temp` | `160` | Dough baking temperature |
| `bakingProperties.levelFrom`, `bakingProperties.levelTo` | `0`, `0.25`, `0.5`, `0.75`, `1` | Baking stage boundaries |
| `crockable` | `true` | Pickled foods |
| `canSealCrock` | `true` | Rendered fat |
| `allowHeating` | `true` | Cooking pot |
| `waterTightContainerProps.containable` | `true` | Liquid portions and other container contents |
| `waterTightContainerProps.itemsPerLitre` | `1`, `2`, `4`, `100` | Portion conversion factor |
| `waterTightContainerProps.allowSpill` | `true` | Spillable contents |
| `waterTightContainerProps.isOpaque`, `waterTightContainerProps.isopaque` | `true`, `false` | Check the exact spelling used by the definition. |
| `liquidContainerProps.capacityLitres` | `1`, `3`, `10`, `30` | Container capacity, for example 3 on a jug |
| `liquidContainerProps.transferSizeLitres` | `0.1`, `0.3`, `1` | Volume per transfer |
| `capacityLitres` | `50` | Barrel, directly under `attributes` |
| `spoilSpeedMulByFoodCat.normal.grain` | `0.5` | Storage vessel grain spoilage factor |
| `spoilSpeedMulByFoodCat.normal.vegetable` | `0.75` | Storage vessel vegetable spoilage factor |

#### Crafting, materials and blocks

| Key | Example JSON values | Where to look |
|---|---|---|
| `clothingRepairStrength` | `0.1`, `0.5`, `0.75` | Clothing repair materials |
| `forgable` | `true`, `false` | Metalworking materials. Preserve the vanilla spelling. |
| `workableTemperature` | `0`, `700` | Ingot or iron bloom |
| `requiresAnvilTier` | `2`, `3` | Materials with an anvil requirement |
| `reinforcementStrength` | `25`, `50`, `150`, `300`, `800`, `1200` | Reinforcement materials |
| `riftwardFuel`, `corpseReturnFuel` | `true` | Gear variants |
| `fertilizerProps.n`, `fertilizerProps.p`, `fertilizerProps.k` | `40`, `8`, `8` respectively | Compost nutrient values |
| `pannable` | `true` | Sand |
| `canChisel` | `true`, `false` | Chiseling flag on blocks |
| `supportsUnstableRock` | `true` | Support blocks |
| `airtight` | `true`, `false` | Doors and other blocks |
| `allowedDresstypes` | `["head","face"]` | Mannequin slot groups |
| `sleepEfficiency` | `0.58333333`, `0.70833333`, `0.79166666` | Beds |
| `blastRadius`, `blastType` | Radius `4`, types `0`, `1`, `2` | Bombs |
| `temperature` | `1200` | Lava definition temperature, separate from a stack’s live temperature |
| `damageType` | Lava uses `"Fire"` in 1.22.8 and `"Lava"` in 1.23 pre.4. Boiling water uses `"Acid"` in both. | Liquid block definitions |
| `smothersFire` | `true` | Water and salt water |
