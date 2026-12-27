# Event reactions

Aura 0.5.79 adds server-side reactions to lasting entity effects, including item grants in `wearerEffects`. A reaction listens for an event, checks filters, rolls once and runs its actions in order. It adds no polling loop. The parent’s existing conditions can still use polling-based inputs.

## Choosing a form

- Use a top-level event `trigger` and `operations` for one reaction. See [vampirism](../examples/specs/vampirism.json).
- Use a `reactions` array for several listeners or to combine listeners with a continuous operation, periodic pulse or existing deflection. Every entry has a `trigger` and nonempty `operations`. The parent owns one HUD entry and one stack position. See [berserker](../examples/specs/berserker.json).
- Use [a coated weapon](../examples/specs/poisoned-blade.json) to give its wielder a reaction. The item owns five attempts. Each successful hit applies an independent timed poison to the victim. Moving the weapon preserves the remaining attempts. Removing the coating leaves previously applied poison alone.
- Keep placed block and area emitter definitions separate. These event rules run on individual entity statuses.

## Combat events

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
| `event.remainingCharges` | Remaining parent attempts after the roll, for finite charges |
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
