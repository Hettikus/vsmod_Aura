# Event reactions

Aura 0.5.79 adds server-side reactions to lasting entity effects, including item grants in `wearerEffects`. A reaction listens for an event, checks filters, rolls once and runs its actions in order. It adds no polling loop. The parent’s existing conditions can still use polling-based inputs.

## Choosing a form

- Use a top-level event `trigger` and `operations` for one reaction. See [vampirism](../examples/specs/vampirism.json).
- Use a `reactions` array for several listeners or to combine listeners with a continuous operation, periodic pulse or existing deflection. Every entry has a `trigger` and nonempty `operations`. The parent owns one HUD entry and one stack position. See [berserker](../examples/specs/berserker.json).
- Use [a coated weapon](../examples/specs/poisoned-blade.json) to give its wielder a reaction. The item owns five attempts. Each successful hit applies an independent timed poison to the victim. Moving the weapon preserves the remaining attempts. Removing the coating leaves previously applied poison alone.
- Keep placed block and area emitter definitions separate. These event rules run on individual entity statuses.

## Combat events

For server-wide or per-entity subscriptions without a status, see [combat observers](ProviderEvents.md#observe-combat-without-applying-an-effect). A custom JSON action can also read the same context through [`IAuraCombatReaction`](ProviderEvents.md#read-the-same-context-from-a-json-reaction).

| Trigger | When it runs | Other targets |
| --- | --- | --- |
| `onHitReceived` | Existing interception stage after armor, before HP loss. Keep exactly one `aura:deflect` as the top-level operation. | See [deflection order](EffectTypes.md#hit-deflection) |
| `onAttack` | A direct attack or projectile reaches the health pipeline, including blocked contact. A swing into empty air does not qualify. | `victim`, `sourceItem` |
| `onBlock` | Vanilla shield protection reduced the hit, even partially. | `attacker` |
| `onDeflect` | Aura successfully deflected a hit. Damage immunity alone does not count. | `attacker` |
| `onDamageReceived` | The recipient lost HP through the damage pipeline. | `attacker` |
| `onDamageDealt` | A victim lost HP and the game supplied a responsible entity. | `victim`, `sourceItem` |
| `onHealReceived` | The health pipeline restored HP. Excludes overhealing, revival and passive regeneration. | — |
| `onDeath` | Vanilla reports death, before Aura removes player statuses. | `killer`, `attacker` |
| `onKill` | Vanilla attributes a death to the listener’s entity. | `victim`, `sourceItem` |

For damage events, `attackType` accepts `any`, `melee` or `projectile`. Omit it to include environmental damage on the recipient. `damageTypes` filters by a nonempty array of vanilla damage names excluding Heal. `minimumDamage` and `maximumDamage` are inclusive and use incoming damage. Healing has its own event. The existing `onHitReceived` filters retain their [direct attack rules](EffectTypes.md#hit-deflection).

### Preventing death from damage

[Last chance](../examples/specs/last-chance.json) saves a living recipient **once** when damage takes their HP to zero or below. Apply it while the recipient has positive HP. It stays dormant until the threshold is crossed, then spends its only charge and leaves the recipient at 1 HP.

```json
{
  "code": "example:last-chance",
  "tags": ["ignoresResistance"],
  "duration": { "type": "permanent" },
  "charges": 1,
  "conditions": [{ "source": "healthPercent", "max": 0 }],
  "trigger": { "type": "onConditionMet" },
  "operations": [
    { "type": "aura:modifyWatchedAttribute", "key": "health.currenthealth", "operation": "set", "value": 1 }
  ]
}
```

The [vanilla damage handler](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L341-L358) subtracts HP, then checks whether the entity should die. The health write immediately notifies Aura. This lets `onConditionMet` set HP before that check. `onDamageReceived` and `onDeath` run too late to cancel the death.

- Use `max: 0` to catch overkill too. If a 15 HP hit leaves a 4 HP player at −11, setting HP to 1 saves them. Adding 1 HP would still leave them below the survival threshold.
- The [direct write](EffectTypes.md#modify-watched-attribute) bypasses normal healing modifiers. `ignoresResistance` keeps Aura tag resistance from reducing the write. The original hit still happens, including any armor wear. A subsequent hit can kill immediately.
- This listens for an HP transition. Other writes crossing zero can spend the charge too. It cannot cancel an explicit `Die()` call or revive a dead entity. Applying it when HP is already zero does not trigger a reaction.
- A charge belongs to this effect instance. If a provider grants a fresh instance after depletion, that grants another save. For one save per physical item use [Last chance charm](#using-items-as-charges).

### Using items as charges

The [Last chance charm](../examples/specs/last-chance-charm.json) uses the same HP check, but takes one charm from the player's inventory for each save. Store the complete parent on the item with `aura.Storage(stack).Add("charm", spec)`. Use the usual [item activation](DEVELOPERS.md#item-activation) settings to limit the effect to equipped, held, hotbar or backpack items.

```json
{
  "code": "example:last-chance-charm",
  "activation": { "location": "inventory" },
  "duration": { "type": "permanent" },
  "wearerEffects": [
    {
      "code": "example:charm-save",
      "tags": ["ignoresResistance"],
      "duration": { "type": "permanent" },
      "conditions": [{ "source": "healthPercent", "max": 0 }],
      "trigger": { "type": "onConditionMet", "consumeHost": true },
      "operations": [
        { "type": "aura:modifyWatchedAttribute", "key": "health.currenthealth", "operation": "set", "value": 1 }
      ]
    }
  ]
}
```

Set `consumeHost` on a trigger inside `wearerEffects`. It defaults to `false`. A stack of three charms grants one listener with three uses. Omit `charges` on that child. Combining both counters on the same child is invalid.

| What happens | Items spent | Cooldown |
|---|---:|---|
| Ineligible event, cooldown active, missing or locked source | 0 | Unchanged |
| Eligible roll fails | 0 | Starts |
| Eligible roll succeeds | 1 | Starts on the remaining stack |

- Each successful listener pays once before its actions, even if it runs several operations. An action that has no effect does not refund the item. If several consuming listeners succeed, each takes one item while supplies last.
- Aura checks the original slot and stack. It never searches for a replacement. A nonempty bag implementing `IHeldBag` cannot be spent. Consuming the final item withdraws all its wearer grants. The triggering actions still run.
- Deflection, combat, healing, condition transitions, suppression, resumption and custom events support consumption. `onApply` does not run for gear links. Removal and expiry listeners have no live slot to charge. Direct entity grants and stored doses cannot opt in.
- The HUD, item tooltip and `EffectStatus.RemainingCharges` show the remaining stack quantity. A consuming listener can read `event.remainingCharges` after payment. The stack has no separate charge budget to reset and emptying it does not fire `onDeplete`.

### Entity filters

A trigger checks the **other participant** before rolling, spending a charge or starting a cooldown. A missing participant fails any configured restriction, including an exclusion. The same fields select recipients in [area emitters](AreaEmitters.md#choose-recipients-and-effects) and candidates for [hunter vision](VisualsandSound.md#creature-highlights). Omit a field to leave it unrestricted.

| Event | Participant checked |
| --- | --- |
| `onAttack`, `onDamageDealt`, `onKill` | Victim |
| `onHitReceived`, `onDamageReceived`, `onBlock`, `onDeflect`, `onDeath` | Attacker, shooter or killer |
| `onHealReceived` | Other entity responsible for healing, if supplied |
| Provider event | The provider’s `other` entity |

All supplied filters must pass. Within each inclusion list any one match is enough. An exclusion always wins.

| Fields | Match |
| --- | --- |
| `spawnGroups`, `excludedSpawnGroups` | Nonempty arrays of `hostile`, `neutral`, `passive` or `unknown`. |
| `tags`, `excludedTags` | Game entity tags such as `animal`, `ferocious` and `rust-creature`. The top-level effect's `tags` still control Aura stacking and classification. |
| `codes`, `excludedCodes` | Case-insensitive `domain:code` patterns. Use `*` for any sequence and `?` for one character, for example `["game:drifter-*","othermod:guard-?"]`. |
| `minGeneration`, `maxGeneration` | Inclusive generation bounds. |
| `conditions` | [Watched values](#watched-entity-conditions) on the other participant. Each entry must pass. |

The server reads the type's `server.spawnConditions.runtime.group`. The [vanilla group](https://apidocs.vintagestory.at/api/Vintagestory.API.Common.Entities.BaseSpawnConditions.html) describes spawning. A wolf still counts as hostile while idle and a provoked boar still counts as neutral. A missing or nonstandard group counts as `unknown`, including for most players and many modded creatures. Use tags or codes for exceptions. Aura never queries AI targets for these filters.

The [hostile kill example](../examples/specs/hostile-kills.json) heals the killer by 2 HP for a drifter. It skips neutral animals and hostile animals such as wolves. Remove `excludedTags` to count wolves too.

```json
{
  "trigger": {
    "type": "onKill",
    "spawnGroups": ["hostile"],
    "excludedTags": ["animal"]
  },
  "operations": [{ "type": "aura:modifyHealth", "value": 2 }]
}
```

### Watched entity conditions

Place `conditions` on the object that selects an entity. The following example heals the attacker by 1 HP on a hit against a target that has at most half its health and carries a mod's tracking mark. The event reads the victim's values at the time Aura handles the event. They can already reflect the hit.

```json
{
  "code": "example:marked-prey",
  "duration": { "type": "permanent" },
  "trigger": {
    "type": "onDamageDealt",
    "conditions": [
      { "source": "healthPercent", "max": 50 },
      { "source": "watchedAttribute", "key": "tracker.marked", "equals": true }
    ]
  },
  "operations": [{ "type": "aura:modifyHealth", "value": 1 }]
}
```

| Where to put `conditions` | Entity checked | When |
| --- | --- | --- |
| Effect root | Effect recipient, with the [full condition set](EffectTypes.md#numerical-activation-conditions) | Usual effect activation and suspension rules |
| `trigger` or `reactions[].trigger` on the events above | Other participant | Once per event, before spending an attempt |
| [Highlight layer](VisualsandSound.md#creature-highlights) in `presentation.whileActive` | Each candidate seen by the client | Cached until the next nearby scan, normally 250 ms |
| [AuraEmitter properties](AreaEmitters.md#choose-recipients-and-effects) | Each player or creature inside the area | Player samples every 250 ms and creature scans every second |

The last three locations accept a nonempty array. All entries must pass. Nest `any` and `all` groups to combine alternatives. A leaf can use `negate`. Existing tag, code, generation and spawn group restrictions still apply.

- Use `healthPercent` or `saturationPercent` for percentages, `bodyTemperature` for °C, `temporalStability` for the 0–1 fraction, and `generation` for the breeding generation. Bounds are inclusive. Missing generation counts as zero.
- Use `watchedAttribute` with a case-sensitive [dotted path](EffectTypes.md#nested-attribute-paths). Numeric `min` and `max` accept an optional `relativeTo` divisor in the same tree. A health ratio of `0.5` equals `healthPercent` of `50`. A missing, nonnumeric or nonpositive divisor fails the check.
- For other comparisons use one of `exists`, `equals`, `oneOf`, `contains`, `containsAny` or `containsAll`. Missing or incompatible values fail ordinary comparisons even with `negate`. Use `"exists": false` for an absent path. A missing participant always fails.
- Use values the entity actually publishes. `tracker.marked` above is an example key a provider would supply. Private attributes, item data, stats, external getters, effect counts and environmental queries are unavailable in these filters. Existing restrictions on watched paths such as `stats` apply.

### Generation filters

`minGeneration` and `maxGeneration` are optional, inclusive nonnegative integers. An entity missing the watched `generation` key counts as zero. A generation check alone can include players and wild animals kept in pens.

For example, `"trigger": {"type":"onKill","maxGeneration":0}` skips kills of bred animals. Use `"conditions":[{"source":"generation","min":1,"max":3}]` on a parent to restrict the host itself. This also works for interval and continuous effects. [Creature highlights](VisualsandSound.md#creature-highlights) apply the same bounds to each candidate.

### Action targets

Actions default to `self`. The alias `host` refers to the same entity, including the wearer of an item grant. Projectiles use the responsible shooter when available. `sourceItem` accepts an `aura:applyEffect` action with an item modifier and requires an identifiable main-hand melee stack still in the same slot. Aura never guesses the launching weapon from the item held when a projectile lands. Actions with a missing target are skipped. A listener with no available target spends no charge.

## Reaction actions

Use any instant operation, including registered provider operations, or `aura:applyEffect` with a complete child specification in `effect`. The latter is a reaction-only action. The child goes through normal application checks with its own tags, duration, stacking and defenses. Each execution uses a fresh source identity. The parent's strength modifier applies to its direct numerical actions. The child calculates its own resistance separately. A child rejection never refunds an attempt.

[`aura:dropAggro`](EffectTypes.md#drop-aggro) can be used as an instant action. It queues the interruption after the current call so an enemy cannot finish the same attack twice during a damage callback. A successful reaction roll spends its attempt even if there is no pursuit to interrupt.

For a signed HP amount, `aura:modifyHealth` can replace `value` with `valueFrom`. The event value is multiplied by the supplied nonzero multiplier. A negative multiplier deals damage. The result still goes through the target’s damage or healing modifiers.

~~~json
{
  "code": "example:thorns",
  "duration": { "type": "permanent" },
  "trigger": { "type": "onDamageReceived", "attackType": "melee", "chance": 0.5 },
  "operations": [{
    "type": "aura:modifyHealth",
    "target": "attacker",
    "valueFrom": { "source": "event.damage", "multiplier": -0.25 },
    "damageTypes": ["PiercingAttack"]
  }]
}
~~~

| Input | Meaning |
| --- | --- |
| `event.rawDamage` | Damage entering the vanilla health method |
| `event.damage` | Damage after mitigation, including overkill |
| `event.healthLost` | Actual HP lost, capped at pre-hit health |
| `event.absorbedDamage` | Positive difference between incoming and resolved damage |
| `event.healing` | HP gained by a successful heal |
| `event.remainingCharges` | Remaining parent attempts after the roll, or the remaining item count after a consuming listener pays |
| `event.value` | Number passed to a provider-defined event |

For a 20 HP strike against an enemy with 2 HP left, 15% lifesteal grants 0.3 HP using `event.healthLost`, or 3 HP using `event.damage`, before healing modifiers. Death events without a corresponding health call have zero damage values.

## Lifecycle and conditions

| Event | Behavior |
| --- | --- |
| `onApply` | First active, independent application. Refresh, restoration, relinking and tier updates do not replay it. |
| `onExpire` | Time reaches zero, including explicit duration reduction to zero. |
| `onCleanse` | Cleansing removes the status, including a 100% duration reduction on a timed effect. [Partial reductions](EffectTypes.md#partial-cleansing) that leave the status present do not fire this trigger. |
| `onDeplete` | The last charge is spent, including a failed roll. |
| `onRemove` | Specify `reasons` from `expired`, `cleansed`, `depleted`, `removed` and `replaced`. |
| `onConditionMet` / `onConditionLost` | The combined parent conditions change from false to true or true to false while the status holds its slot. Initial evaluation is silent. |
| `onSuppress` / `onResume` | A previously active effect loses or regains its slot through stacking or immunity. |

For a reaction on gaining a second poison stack, set the parent condition to `{"source":"effectCount","key":"example:poison","min":2}`. Use `onConditionMet` when the count rises to two or higher and `onConditionLost` when it falls below two. Going from two stacks to three keeps the same result and fires neither reaction. Use [`effectTagCount`](EffectTypes.md#effect-counts) to count poison from several effect codes.

Removal actions run for active effects after cleanup. They roll their own chance without consuming another charge or starting a cooldown. Refresh, administrative removal, player death cleanup, unloading and uninstall do not count as ordinary removal. No catch-up actions run when a saved timer has already elapsed during unload.

~~~json
{
  "code": "example:second-wind",
  "duration": { "type": "permanent" },
  "conditions": [{ "source": "healthPercent", "max": 20 }],
  "trigger": {
    "type": "onConditionMet",
    "cooldown": { "value": 60, "unit": "seconds" }
  },
  "operations": [{ "type": "aura:modifyHealth", "value": 5 }]
}
~~~

The player must cross back above 20% and drop again. A crossing during cooldown is skipped. Existing deferred inputs observe transitions between samples. Very short changes can be missed.

For a one-time reaction when a player starts sneaking, use `onConditionMet` with `conditions: [{"source":"movement","key":"sneaking","value":true}]`. Use `onConditionLost` for leaving the stance. Both observe the **whole condition group**. For a continuous bonus while crouched use the default `whileEnabled` with the same [movement condition](EffectTypes.md#movement-conditions).

## Attempts and recursion

An `onDeflect` listener observes successful deflections while it is active. The interceptor’s final charge removes it before post-hit listeners run. Use `onDeplete` for the final attempt or a separate active listener for successful deflections.

Each event listener has its own `chance` (0–1, default 1), optional `cooldown` and integer `priority` (default 0, higher first). Equal priorities follow application order and then declaration order. Eligible listeners run independently. Deflection retains its first-success rule.

Top-level `charges` are shared across the parent. Every eligible roll spends one charge and starts that listener’s cooldown, even on failure. Ineligible events spend nothing. The last attempt removes the effect. Successful attempts use `presentation.onTrigger`. The HUD and single cooldown API field represent the first listener or the primary deflection. Cooldowns follow declaration order across refreshes. Keep listener order stable when updating grants.

Combat and healing caused synchronously by reactions skip further combat and healing listeners unless the receiving listener sets `allowTriggered` to true. A reaction instance runs at most once per synchronous chain. The server IMM setting `MaxReactionDepth` defaults to 8 and accepts 1–32. Scheduled pulses are separate events.

## Provider events

Register during server startup before `AssetsLoaded`. Raise the event on the server thread when your mod observes it.

~~~csharp
aura.RegisterTrigger("example:drink");
// Later, after the provider confirms consumption
int successes = aura.FireTrigger(player, "example:drink", value: 4f);
~~~

Use `"trigger": { "type": "example:drink" }` in a lasting status. The provider can supply a second entity via `other`, available as the `other` action target. The numeric value is available as `event.value`. The return value counts successful rolls. Inventory transactions remain with the provider.
