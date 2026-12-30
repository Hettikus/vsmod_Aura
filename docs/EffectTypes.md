# Aura effect reference

[Aura Designer](https://hettikus.github.io/vsmod_Aura/) · [Editor schema](../schema/aura-effect.schema.json) · [Validation diagnostics, sample commands and third-party extensions](Validation.md)

Check [operation availability](DEVELOPERS.md#operation-discovery) with the server API or `/aura types <operation>` before relying on an optional integration.

Aura provides **forty-three built-in operations**. Your mod supplies each effect’s `code` and chooses gameplay operations by `type`. A lasting visual-only entity status can omit operations. For example, a speed brew and a pair of boots can both use `aura:modifyStat` with different values, durations and stacking rules.

[Event reactions](Reactions.md) add triggers, event targets, dynamic health amounts and the reaction-only action `aura:applyEffect`. Use the latter to apply a complete independent child effect. It is validated inside a reaction and does not appear in the standalone operation registry.

**Looking for `aura:modifyStat` values?** See the [28 vanilla stat keys](#vanilla-stat-keys) and Aura's [arrow breakage reduction](#arrow-breakage-reduction).

[Watched attributes](#watched-attributes) · [Stack attributes](#stack-attributes) · [Entity attributes](#entity-attributes) · [Collectible attributes](#collectible-attributes)

## Built-in operations

| Operation | Status | Duration | What it does |
|---|---|---|---|
| [`aura:dropAggro`](#drop-aggro) | Implemented | Instant | Interrupt nearby pursuit and melee tasks targeting the recipient. |
| [`aura:teleport`](#teleport) | Implemented | Instant | Recall a player to spawn or their last death within the normal world. |
| [`aura:deflect`](#hit-deflection) | Implemented | On hit | Cancel remaining attack damage after armor. |
| [`aura:modifyWatchedAttribute`](#modify-watched-attribute) | Implemented | Instant only | Change an existing watched number or set a boolean once. No automatic reversal. |
| [`aura:groundSpeed`](#terrain-dependent-movement) | Implemented | Continuous | Multiply ground travel speed for the recipient, its controlled mount or both. |
| [`aura:terrainPenaltyResistance`](#terrain-dependent-movement) | Implemented | Continuous | Reduce selected terrain penalties while preserving road bonuses. |
| [`aura:fallGravity`](#fall-gravity) | Implemented | Continuous | Multiply gravitational acceleration during descent. |
| [`aura:wallClimbing`](#climbing) | Implemented | Continuous | Let players grip ordinary walls under configurable conditions. |
| [`aura:climbingSpeed`](#climbing) | Implemented | Continuous | Multiply vertical climbing speed on ladders and walls. |
| [`aura:stepHeight`](#stepping) | Implemented | Continuous | Add blocks to automatic step height or multiply it. |
| [`aura:stepUpSpeed`](#stepping) | Implemented | Continuous | Multiply upward speed during automatic steps. |
| [`aura:actionSpeed`](#action-speed) | Implemented | Continuous | Change a player's hand hammer speed at an anvil, including welding. |
| [`aura:effectImmunity`](#effect-immunity-and-resistance) | Implemented | Continuous | Reject or suppress statuses matching the tag filter. |
| [`aura:effectResistance`](#effect-immunity-and-resistance) | Implemented | Continuous | Adjust the strength and timer speed of matching effects independently. |
| [`aura:cleanse`](#cleansing) | Implemented | Instant | Remove or [weaken](#partial-cleansing) eligible statuses, filtered by tags and count. |
| [`aura:allowCharacterSelection`](#character-selection) | Implemented | Instant | Grant one use of vanilla `.charsel` to a player. |
| [`aura:modifyHealth`](#health) | Implemented | Instant or interval | Heal or injure by a fixed amount of HP. |
| [`aura:modifyHealthPercent`](#health) | Implemented | Instant or interval | Heal or injure by a percentage of current maximum HP. |
| [`aura:modifyMaxHealth`](#health) | Implemented | Continuous | Add a fixed number of maximum HP. |
| [`aura:modifyMaxHealthPercent`](#health) | Implemented | Continuous | Add a percentage of maximum HP measured at application. |
| [`aura:modifyTemporalStabilityPercent`](#temporal-stability) | Implemented | Instant | Adds or removes percentage points of temporal stability. |
| [`aura:emitLight`](#emitted-light) | Implemented | Timed or permanent | Illuminates an entity or a placed block. |
| [`aura:temporalStabilityDrain`](#temporal-stability-drain) | Implemented | Timed or permanent | Multiplies environmental stability loss on a player. |
| [`aura:temporalStabilityRecovery`](#temporal-stability-recovery) | Implemented | Timed or permanent | Multiplies a player's environmental stability gain. |
| [`aura:damageReduction`](#flat-damage-reduction) | Implemented | Timed or permanent | Subtract a fixed HP amount per matching hit or healing event. |
| [`aura:damageResistance`](#damage-resistance-and-immunity) | Implemented | Timed or permanent | Reduce or amplify incoming amounts for selected damage types, including Heal. |
| [`aura:damageImmunity`](#damage-resistance-and-immunity) | Implemented | Timed or permanent | Zero matching amounts in the vanilla health callback. |
| [`aura:healingMultiplier`](#healing-multiplier) | Implemented | Timed or permanent | Multiplies incoming instant heals and healing ticks. Natural regeneration stays unchanged. |
| [`aura:naturalRegenMultiplier`](#natural-regeneration) | Implemented | Timed or permanent | Scales passive HP recovery and its vanilla saturation cost. |
| [`aura:oxygenDeprivation`](#oxygen-deprivation) | Implemented | Timed or permanent | Stop the air supply. Water breathing overrides this effect. |
| [`aura:waterBreathing`](#water-breathing) | Implemented | Timed or permanent | Supplies air while the target’s eyes are underwater. |
| [`aura:heatResistHold`](#heat-resistant-hands) | Implemented | Timed or permanent | Hold hot items without tongs outside the crafting grid. |
| [`aura:heatResistCraft`](#heat-resistant-hands) | Implemented | Timed or permanent | Use hot items in the crafting grid without tongs. |
| [`aura:modifyBodyTemperature`](#gradual-body-temperature) | Implemented | Interval | Warms or cools by a signed amount in °C up to a target. |
| [`aura:preventFreezing`](#freeze-protection) | Implemented | Timed or permanent | Maintains normal body temperature and prevents weather frost damage. |
| [`aura:hidePlayerShape`](#player-visibility) | Implemented, live rendering verification pending | Timed or permanent | Hides selected model parts, the overhead name or the vanilla map marker from other players. |
| [`aura:nightVision`](#night-vision) | Implemented | Timed or permanent | Sets a minimum strength for the vanilla goggles shader. |
| [`aura:nightVisionProsequor`](#night-vision) | Implemented, requires Prosequor for visuals | Timed or permanent | Sets adaptive Cat Eyes capacity using the player's Perception plus a signed bonus. |
| [`aura:modifyEntityProperty`](#entity-property-modifiers) | Implemented, off by default | Continuous | Modify one of 11 entity fields. Requires server opt-in. |
| [`aura:modifyItemStat`](#item-stat-modifiers) | Implemented | Time, durability or permanent | Changes a property of the individual item stack. |
| [`aura:silentArmor`](#silent-armor) | Implemented | Time, durability or permanent | Mutes one armor piece’s additional footstep sounds. |
| [`aura:modifyStat`](#stat-contribution) | Implemented | Timed, permanent or wear-limited link | Adds a signed contribution to a named entity stat. |
| [`aura:modifyStackLimit`](#stack-limit-modifier) | Implemented | Timed or permanent | Changes capacity for one effect code or one stacking category. |

## Fullscreen shaders

Use [`aura:shader`](VisualsandSound.md#fullscreen-shaders) on the recipient’s client for vanilla world shader controls or a provider’s GLSL program. [The example](../examples/specs/screen-shaders.json) combines vanilla frost with a custom ripple. `game:nightVision` shares a rendering input with [night vision](#night-vision). `game:frost` and the generated `aura:frost` overlay are independent.

## Character animations

Use [`aura:highlightEntities`](VisualsandSound.md#creature-highlights) in `presentation.whileActive` to reveal animals through grass or walls. See [hunter vision](../examples/specs/hunter-vision.json), [color by spawn group](../examples/specs/hunter-groups.json) and [hunter pulse](../examples/specs/hunter-pulse.json). These are private layers on a timed or permanent status.

Use [`aura:animation`](VisualsandSound.md#character-animations) in `presentation.onCast`, `onTrigger` or `whileActive` on an entity. It plays an existing animation by code and can attach frame-timed sound cues. See [rage and coughing](../examples/specs/animation-rage.json). This presentation layer is independent of [smithing speed](#action-speed).

## Continuous presentation

Use [`presentation.whileActive`](VisualsandSound.md#continuous-presentations) for recurring particles, lasting screen layers and looping or repeated sounds. See [active halo](../examples/specs/active-halo.json) and [dripping spear](../examples/specs/dripping-spear.json). Static held items use [logical anchors](VisualsandSound.md#tool-anchors). [`aura:itemAppearance`](VisualsandSound.md#item-appearance) replaces textures and sets native face glow on active item modifiers. See the [gilded spear](../examples/specs/gilded-spear.json). Client IMM settings control ongoing playback, particles per second and LOD start distance.

## Cast presentation

Add `presentation.onCast` alongside `operations` in an entity effect. It accepts 1–8 layers. See the [complete frost cast](../examples/specs/frost-cast.json). Screen layers draw in list order on the affected player's client. Particles appear in the world at the recipient's position at cast time. The screen envelope and particle lifetime are independent of gameplay duration.

```json
{
  "code": "example:healing-light",
  "operations": [{ "type": "aura:modifyHealth", "value": 4 }],
  "presentation": {
    "onCast": [
      { "type": "aura:vignette", "color": "#45E894", "opacity": 0.55, "fadeIn": 0.12, "hold": 0.25, "fadeOut": 0.9 },
      { "type": "aura:particles", "color": "#98FFC5", "shape": "ring", "position": "feet", "quantity": 24, "velocity": { "y": [0.6, 1.2] } }
    ]
  }
}
```

Successful instant operations and active direct applications, new stacks and reapplication refreshes play once. A successful operation can have no visible gameplay change, such as healing a player at full HP. Rejections, suppressed applications, grants, equipment links, periodic pulses, condition changes, timer edits and restoration do not play casts. Item-only modifiers cannot carry this section. A stored dose can carry it on its entity effect. Malformed definitions fail validation. A missing texture skips that layer and never reverses gameplay.

### Cast sounds

Use `aura:sound` inside `presentation.onCast`. One layer plays one positional sound. Add more layers for simultaneous or delayed sounds. See [splash-cast.json](../examples/specs/splash-cast.json) for a working specification using vanilla assets.

```json
{
  "type": "aura:sound",
  "sound": ["game:sounds/effect/water-fill", "game:sounds/effect/water-pour"],
  "volume": [0.7, 0.9],
  "pitch": [0.95, 1.05],
  "rangeMultiplier": 0.5,
  "audience": "nearby",
  "position": "head",
  "delay": 0.1
}
```

| Field | Meaning |
| --- | --- |
| `sound` | Required lowercase namespaced path or nonempty array. Ship `assets/example/sounds/effect/healing.ogg` as `example:sounds/effect/healing`. Omit the extension. |
| `volume` | 0–1, default 1. A fixed number or ordered [min, max] pair. |
| `pitch` | 0.1–4, default 1. A fixed number or ordered [min, max] pair. |
| `position` | `feet`, `center` (default) or `head` at 0%, 50% or 90% of the target's selection box height. |
| `delay` | 0–60 seconds after receipt, default 0. The sound stays at the cast location. Leaving the world cancels pending sounds. |
| `audience`, `rangeMultiplier` | Shared with particles, described below. |

The server chooses the variant, volume and pitch once per layer per cast. Clients play the chosen sound through vanilla audio. The client IMM slider **Aura sound volume (%)** (`SoundVolume` in `ModConfig/aura-hud.json`) multiplies all Aura sounds by 0–100%, default 100%. Zero mutes playback. Vanilla distance attenuation and audio settings still apply.

Only the client checks whether the selected OGG exists. A missing sound skips that layer and produces one Aura warning per path per world session in `client-main.log`. There is no server asset check, report or charge refund. The server still validates JSON structure and path syntax.

### Nearby range for particles and sounds

**IMM → Effect processing → Nearby range (blocks)** controls `NearbyRange` in `ModConfig/aura-server.json`. The default is 50 blocks, adjustable from 1 to 256. New casts use the current setting. Each sound or particle layer may set `rangeMultiplier` from 0.01 to 10, default 1. At the default baseline, 0.5 reaches 25 blocks and 1.5 reaches 75. Choose large multipliers carefully as more observers receive packets.

- `nearby` (default) includes the player recipient and observers in the same dimension inside the layer's radius, including the boundary.
- `others` excludes the recipient. `self` reaches only the affected player.
- Distance is measured in 3D from the entity at cast time. The server queries once at the widest public radius and groups observers by eligible layers. Private casts need no proximity search.
- The sound radius also sets the vanilla attenuation range, where volume falls to about 1%. Screen layers always remain private.

### Screen layers

| Type | Appearance |
| --- | --- |
| `aura:tint` | Uniform full-screen color |
| `aura:screenFlash` | Tint with instant onset by default |
| `aura:vignette` | Smooth tinted edges fading to a clear center |
| `aura:frost` | Procedural icy edge pattern, pale blue by default. Leaves vanilla temperature, shivering and frost rendering alone. |
| `aura:texture` | A provider PNG with optional color tint and a fitting mode |

Colors use `#RRGGBB` or `#RRGGBBAA`, default white except for frost (`#C6E9FF`). Screen `opacity` (0–1, default 0.35) multiplies the color and texture alpha. The linear envelope uses seconds of unpaused client time. Defaults are `fadeIn` 0.15 (0 for flash), `hold` 0.15 and `fadeOut` 0.6. Each accepts 0–10 seconds and the total must be positive. Avoid repeated flashes. HUD hiding also hides overlays.

### Fullscreen texture preparation

```json
{ "type": "aura:texture", "texture": "example:textures/effects/mist.png", "fit": "cover", "opacity": 0.6 }
```

Ship this example's art as `assets/example/textures/effects/mist.png`. Use a lowercase namespaced PNG path. Use RGBA with transparency wherever the scene should show through. The 64 px icon guideline does not apply. Start with 1920×1080 for soft artwork or 2560×1440 for fine detail. These are recommendations. A 1920×1080 RGBA texture occupies about 8 MiB uncompressed before mipmaps. Reuse art with different tints when possible.

| Fit | Behavior | Best use |
| --- | --- | --- |
| `cover` (default) | Scale uniformly to fill, crop equally on opposite sides | Clouds, mist and other art with expendable edges |
| `contain` | Scale uniformly to fit, leave the rest of the scene visible | Symbols or artwork that must stay complete |
| `stretch` | Fit width and height independently | Soft borders that must reach all four edges |

For 16:9 art in `cover` mode, keep important details inside the middle 70% of the width and 50% of the height for screens from 4:3 to 32:9. At 4:3 only 75% of the width survives. At 32:9 only half the height survives. For a simple tinted border the built-in vignette needs no image.

### Cast particles

The [golden ring example](../examples/specs/golden-ring.json) scatters 40–64 quads around the recipient. Each quad starts 0.7–0.9 blocks from the ring axis and 0.2–0.6 blocks above the feet, then rises at the same speed.

```json
{
  "type": "aura:particles",
  "shape": "ring",
  "model": "quad",
  "position": "feet",
  "quantity": [40, 64],
  "radius": [0.7, 0.9],
  "offset": { "y": [0.2, 0.6] },
  "velocity": { "y": 0.8 }
}
```

Except for paired streams, each client rolls the count once per layer, then samples each particle's radius and offsets independently. Ring angles stay evenly spaced even if the remaining particle budget reduces the count. Use a fixed radius for a thin circle. Use only a Y offset to preserve the chosen horizontal radius. X and Z offsets shift the particle horizontally as well.

| Field | Values and defaults |
| --- | --- |
| `audience`, `rangeMultiplier` | [Shared range settings](#nearby-range-for-particles-and-sounds), default `nearby` and 1. |
| `model`, `color` | `quad` (default) or `cube`. One hex color per layer. |
| `quantity` | Integer or inclusive [min, max] integer pair from 1 to 128. Default 20. |
| `position` | `center` (default), `head` (90% of height), `body` (random height), `feet` or `ground` (both at the base, no terrain search) |
| `shape` | `burst` (default) flies outward in all three dimensions from the origin or a [starting shell](VisualsandSound.md#starting-a-burst-outside-the-wearer). `implosion` flies inward from a spherical shell. `point`, `sphere`, `box`, `ring` and `spiral` place particles at once. The spiral rises two turns over one recipient height. [`plane`](VisualsandSound.md#directional-plane) emits from a rectangle using `width`, `height`, `direction`, optional `normal`, `duration`, `attachment` and optional `attachmentPoint`. [`twinStreams`](VisualsandSound.md#translocator-warm-up) emits a pair of rotating, descending streams with its own defaults. |
| `radius` | Number or [min, max] from 0 to 8 blocks, default 0 for burst and 0.45 otherwise. Sets the starting radius for burst, ring, spiral and implosion. For box and sphere it sets the sampled outer extent, so particles may appear closer to the center. Point ignores radius. Plane rejects it. |
| `offset` | Optional object with world-axis `x`, `y`, `z` spawn offsets in blocks. Each accepts a number or [min, max] from −8 to 8, default 0. Applies to every shape without changing velocity. |
| `speed` | Burst, implosion and plane speed 0–20, default 1. Plane also accepts a range. |
| `velocity` | Optional object with `x`, `y`, `z` components added to radial motion. Each accepts a number or [min, max] from −20 to 20, default 0. |
| `size`, `lifetime` | Number or [min, max]. Size 0.01–8, default 0.3. Lifetime 0.01–10 seconds, default 0.7. |
| `gravity`, `windInfluence`, `sizeChange` | Vanilla particle gravity and linear size change −10 to 10, wind 0–1. All default to 0. |
| `glow` | Integer 0–255, default 0. Brightens particles without casting light. |
| `fadeOut`, `terrainCollision` | Booleans, default true and false respectively. Particle fade uses the particle lifetime. |

Each client keeps the newest 12 screen layers and accepts up to 256 cast particles per one-second budget window. Particle positions can vary across clients. Toggle `ShowScreenEffects` and `ShowCastParticles` separately in IMM or `ModConfig/aura-hud.json`. Both default to true.

## Teleport

Use one operation per instant effect. See [spawn](../examples/specs/recall-spawn.json) and [last death](../examples/specs/recall-last-death.json).

```json
{ "type": "aura:teleport", "destination": "spawn" }
```

| Destination | Server lookup |
|---|---|
| `spawn` | Personal spawn or the global fallback. Preserves limited respawn uses. |
| `lastDeath` | The last position recorded by the vanilla corpse return teleporter. Leaves the record intact. |

Requires a living server player. The player, mount if present and destination must be in the normal world when requested. Vanilla handles the mount and asynchronous chunk loading. Aura uses the exact position without checking whether the landing is safe.

A missing player record in a working death tracker rejects last-death recall and preserves the dose. Other failures after eligibility checks, including blocked dimension changes and tracker errors, spend the dose. A successful application signals consumption and can play cast effects even if movement fails. Providers should consume the item once on acceptance.

## Modify watched attribute

**Instant only. Aura never undoes this write.** A watched attribute can change again through ordinary gameplay or another mod. Restoring an old snapshot would erase those later changes. For example, if a player eats after a protein dose, resetting protein to its earlier value would discard that meal's contribution. Expiration, cleansing, death cleanup and uninstall do not restore the previous value. Vanilla can still recalculate or reset the field.

[Protein dose](../examples/specs/protein-dose.json) adds 100 points to the recipient's existing protein level.

```json
{
  "code": "example:protein-dose",
  "operations": [
    { "type": "aura:modifyWatchedAttribute", "key": "hunger.proteinLevel", "operation": "add", "value": 100 }
  ]
}
```

Look up case-sensitive paths in the [vanilla watched attribute reference](#watched-attributes). Use exactly one operation and omit duration and trigger. This operation accepts no scaling object or interval.

| Operation | Value | Example with a starting value of 100 |
| --- | --- | --- |
| `add` | Signed number | `-20` gives 80 |
| `multiply` | Numeric factor | `1.5` gives 150 |
| `set` | Number or matching boolean | `30` gives 30 |

- Aura preserves the existing VS type. Supported numbers are int, long, float and double. Boolean targets accept only `set` with `true` or `false`. Missing paths, mismatched types, strings, arrays, trees, overflows and unchanged results fail without consuming an Aura storage charge. The `stats` tree and `aura:` roots are reserved.
- Normal instant conditions and effect immunity apply. Magnitude resistance scales the numerical **change** from the old value. At 50% resistance, setting 100 to 30 gives 65. Integer changes round to the nearest whole number with halves away from zero. Boolean writes are unaffected by magnitude.
- A successful write marks the top-level watched key dirty so clients and condition listeners receive the change. It creates no timer or HUD entry.
- **Direct writes bypass gameplay rules.** Aura enforces [known vanilla limits](#automatic-watched-attribute-limits), but adding protein skips food consumption logic. Changing `health.currenthealth` directly skips the normal damage and healing pipeline. Prefer [health operations](#health), [temporal stability](#temporal-stability) and [stat contributions](#stat-contribution) when they cover the intended behavior. Never depend on a raw life-state flag to perform a death or revive.

## Terrain-dependent movement

Use [Trail rider](../examples/specs/trail-rider.json) for one minute of faster road travel and reduced snow penalties. These operations apply during standard ground movement. Changing surfaces keeps the same timer, stacking slots and HUD entry. Other operations in the effect continue to work independently.

```json
{
  "operations": [
    {
      "type": "aura:groundSpeed",
      "value": 1.2,
      "subject": "both",
      "terrain": { "layer": "below", "minSpeed": 1.01 }
    },
    {
      "type": "aura:terrainPenaltyResistance",
      "value": 0.5,
      "subject": "both",
      "terrain": { "blocks": ["game:snowlayer-*"] }
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `groundSpeed.value` | Positive multiplier. Optional `operation` is `multiply`. Multiply matching bonuses once each, even if both blocks match. Player `walkspeed`, sprint and mount gait still contribute. |
| `terrainPenaltyResistance.value` | Fraction from 0 to 1. Omit `operation`. Two 50% protections leave 25% of the original penalty. Road bonuses, zero-speed blocks and ice traction remain unchanged. |
| `subject` | `self` (default) affects the recipient's own movement. `mount` affects the land mount it controls. `both` allows either. The mount's own `self` rules can combine with its driver's rules. Passengers contribute nothing. |
| `terrain` | Optional filter on the operation. Omit for all ground. Use the moving entity's feet, including the mount's feet while riding. |
| `terrain.layer` | `below` samples Y − 0.05, `inside` samples Y + 0.01 and `both` (default) uses both. A single block occupying both positions counts once. |
| `terrain.blocks` | Nonempty list of domain-qualified block codes. `*` matches zero or more characters and `?` matches one. For example, `["game:stonepath*", "roads:paved-*"]`. |
| `terrain.materials` | Nonempty list of case-sensitive vanilla block materials, for example `["Sand", "Gravel"]`. See [the editor schema](../schema/aura-effect.schema.json) for the complete list. |
| `terrain.minSpeed`, `terrain.maxSpeed` | Inclusive nonnegative limits on the original terrain multiplier. With `both`, compare the product before any Aura changes. Specify `below` to detect a road even when snow covers it. |
| `scaling` | Optional [standard scaling](#scaling). Ground speed scales from 1. Resistance scales from 0 and clamps to 0–1. |

List entries are alternatives. When both lists are present, one block must match both. Resistance restores only the matching layers. For example, on a 1.30× stone path with a 0.75× snow layer the sample yields 1.30 × 1.20 × 0.875 = **1.365×** ordinary ground speed. Creative players already ignore terrain penalties.

Aura reuses the blocks read by vanilla ground physics on each side. Wildcard results are cached as block types are encountered. There is no terrain timer, extra block lookup or terrain-change packet. Independently selected scaling sources and ordinary effect conditions keep their usual update schedules. The terrain filter cannot be used in the top-level `conditions` array.

Use standard land physics, including vanilla rideable animals. Boats, swimming and custom movement controllers that bypass vanilla ground physics are outside this hook. Changes to movement speed do not change the gait's animation clip. Verify the `groundmovement` group with `/aura patches groundmovement`.

## Fall gravity

```json
{ "type": "aura:fallGravity", "operation": "multiply", "value": 0.5 }
```

This halves the downward acceleration added by vanilla gravity at the apex and during descent. It preserves jump ascent, horizontal motion, drag and knockback impulses. An entity already falling fast keeps that momentum when the effect starts. Expiry restores normal gravity from the current velocity.

Use a positive `value`. The only operation is `multiply` and it can be omitted. Values above 1 accelerate falls. [Scaling](#scaling) and magnitude resistance move each factor toward 1 as strength falls. Aura multiplies active factors and clamps their product to **0.05–3.0×**. A 0.5× effect and a 1.5× effect yield 0.75×.

Players and creatures using vanilla [controlled gravity](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Physics/Normal/PModuleGravity.cs#L39-L50) are supported. Grounded entities, upward motion, feet in liquid, swimming, climbing, flying and gliding are excluded. Apply the effect directly to a mount to change its descent. Dropped items and projectiles using separate physics are outside this operation's scope.

[Feather falling](../examples/specs/feather-falling.json) couples 0.5× gravity with a separate −0.5 contribution to `fallDamageFactor` for 60 seconds. Remove the stat operation to change acceleration alone. The [server landing formula](#velocity-based-fall-damage) can already reduce damage for a slower impact. The stat combines additively with other modifiers such as Prosequor Resilience. Gravity damage resistance would also affect void damage.

## Velocity-based fall damage

**Enabled by default for the whole server.** In IMM, open **Movement and actions** and toggle **Use impact speed for fall damage**. Saving the setting changes subsequent landings, including for entities already in the air. To restore vanilla landing calculations using the server file, set `"EnableVelocityFallDamage": false` in `ModConfig/aura-server.json` and restart. Neither option disables `aura:fallGravity`. The two settings below illustrate the difference.

| Server switch | Landing damage input | Effect on falling motion |
|---|---|---|
| On | Downward impact speed converted to an equivalent vanilla fall height | None |
| Off | Actual height fallen and downward impact speed, as in vanilla | None |

This covers all entities using vanilla health's landing callback, even without an Aura effect. Gliders keep the original vanilla calculation. Aura substitutes the distance only inside the server health callback, leaving other landing behaviors, the recorded fall origin and void damage alone. Vanilla still applies its damage checks, modifiers and normal Gravity damage pipeline. This preserves [fall protection](#choosing-fall-protection) and stat bonuses such as Prosequor's Resilience. A hard downward launch can cause damage even after a short drop. Applying feather falling late can still leave enough speed to take damage.

### Formula

Use the downward speed supplied at landing, `v = max(0, -60 × withYMotion)`, in blocks per second. Vanilla takes the faster downward sample of the two preceding physics ticks. For a standard fall from rest at 60 Hz, the recurrence is `vNext = 0.983^(33/60) × (v + 0.37 + 0.015 × v/60)`. Inverting this sequence and summing travel gives the equivalent vanilla height below. The estimate includes half the next tick's displacement for the landing tick. The reference stays fixed when actual gravity changes.

```text
v = 0             h = 0
0 < v < 39.8      h = -72.81517828 × ln(1 - v / 40.10842904) - 1.79888048 × v + 0.00305439
v >= 39.8         h = 282.86097577 + 234.28517304 × (v - 39.8)
```

The final segment follows the tangent to the height curve at 39.8 blocks/s. It preserves the slope there and avoids a logarithm of zero or a negative number at or above terminal speed. There is no damage cap. The steep slope means impacts above vanilla terminal speed can deal thousands of HP.

For ordinary landings, let `T` be the blended `fallDamageThreshold`, `M` the entity's `FallDamageMultiplier` and `F` the blended `fallDamageFactor`. All default to 1. The game skips damage if the entity has fall damage disabled, `h < 3.5 × T` or `v < 11.4 × T`. Otherwise it calculates the following before any downstream resistance.

```text
x = max(0, h × M - 3.5 × T)
loss = max(0, 0.041 × x^0.75 + 0.22 - v/60)
damage = max(0, x - 20 × loss) × F
```

Source references include [gravity](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Physics/Normal/PModuleGravity.cs#L39-L50), [drag](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/Physics/Normal/PModuleMotionDrag.cs#L26-L45), [landing samples](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorControlledPhysics.cs#L532-L543) and health calculations in [1.22](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorHealth.cs#L372-L424) and [1.23-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorHealth.cs#L394-L447).

### Ordinary falls at default gravity

The tables are calculated estimates with unmodified stats, no armor effects, no gliding and no additional impulses. Distance examples assume an uninterrupted fall from rest onto solid ground at 60 Hz. Server position sampling and physics timing can change the measured impact speed. Values are rounded after calculation.

| Drop (blocks) | Speed (blocks/s) | Vanilla (HP) | Velocity formula (HP) |
|---:|---:|---:|---:|
| 4 | 11.551 | 0.00 | 0.00 |
| 5 | 12.832 | 0.27 | 0.26 |
| 6 | 13.816 | 1.07 | 1.02 |
| 8 | 15.678 | 2.79 | 2.73 |
| 10 | 17.408 | 4.56 | 4.65 |
| 15 | 20.328 | 8.76 | 8.69 |
| 20 | 22.714 | 12.96 | 12.94 |
| 25 | 24.671 | 17.14 | 17.24 |
| 30 | 26.153 | 21.24 | 21.12 |
| 50 | 30.618 | 37.70 | 37.61 |
| 100 | 35.916 | 78.83 | 78.70 |
| 200 | 39.126 | 162.11 | 161.84 |
| 283 | 39.799 | 232.31 | 232.06 |

### Impact speed reference

| Speed (blocks/s) | km/h at 1 m/block | Equivalent height (blocks) | Damage (HP) |
|---:|---:|---:|---:|
| 11.4000 | 41.04 | 3.84 | 0.00 |
| 12.4500 | 44.82 | 4.67 | 0.00 |
| 15.0000 | 54.00 | 7.13 | 2.07 |
| 20.0000 | 72.00 | 14.30 | 8.18 |
| 25.0000 | 90.00 | 26.12 | 18.05 |
| 30.0000 | 108.00 | 46.39 | 34.75 |
| 35.0000 | 126.00 | 87.09 | 68.19 |
| 39.0000 | 140.40 | 191.15 | 154.68 |
| 39.8000 | 143.28 | 282.86 | 232.20 |
| 40.0000 | 144.00 | 329.72 | 272.21 |
| 40.1084 | 144.39 | 355.12 | 294.01 |
| 41.0000 | 147.60 | 564.00 | 475.31 |
| 45.0000 | 162.00 | 1501.14 | 1310.83 |

### Gravity multipliers over a 100-block drop

Only `aura:fallGravity` changes here. The optional landing protection in the feather-falling sample is excluded.

| Gravity | Terminal speed (blocks/s) | Impact speed (blocks/s) | Vanilla (HP) | Velocity formula (HP) |
|---:|---:|---:|---:|---:|
| 0.10× | 3.92 | 3.92 | 0.00 | 0.00 |
| 0.25× | 9.83 | 9.82 | 0.00 | 0.00 |
| 0.28× | 11.02 | 10.99 | 0.00 | 0.00 |
| 0.29× | 11.41 | 11.38 | 0.00 | 0.00 |
| 0.30× | 11.81 | 11.77 | 70.78 | 0.00 |
| 0.31× | 12.21 | 12.16 | 70.91 | 0.00 |
| 0.32× | 12.60 | 12.55 | 71.04 | 0.06 |
| 0.50× | 19.79 | 19.34 | 73.30 | 7.19 |
| 0.75× | 29.88 | 28.03 | 76.20 | 27.00 |
| 1.00× | 40.11 | 35.92 | 78.83 | 78.70 |
| 1.50× | 60.99 | 49.87 | 83.48 | 2349.88 |
| 2.00× | 82.45 | 61.98 | 87.51 | 4969.99 |
| 3.00× | 127.22 | 83.10 | 94.55 | 9601.74 |

At default stats the vanilla velocity check begins at 11.4 blocks/s. The velocity formula yields positive damage above approximately 12.454 blocks/s after vanilla's motion correction. At 60 Hz the corresponding gravity multipliers for a fall from rest are about 0.290× and 0.316× respectively. Prior momentum or a downward impulse can exceed these speeds.

## Climbing

[Wall climber](../examples/specs/wall-climber.json) combines the following independent operations. Either can appear alone in a continuous effect.

```json
[
  {
    "type": "aura:wallClimbing",
    "requireJump": true,
    "requireForward": true,
    "touchDistance": 0.1,
    "allowFallCatch": false,
    "allowHanging": true
  },
  { "type": "aura:climbingSpeed", "operation": "multiply", "value": 1.5 }
]
```

**Wall climbing** applies to players. All options above show their defaults. Hold Forward towards a wall and press Jump to grip it. Hold Jump to ascend, release it to hang, use Sneak to descend and move backwards to let go. Losing contact, losing the effect or disabling the server switch can cause a fall. The player must have vanilla `canClimb` enabled, as vanilla players do by default.

| Field | Behavior |
|---|---|
| `requireJump` | Require Jump when starting a grip. |
| `requireForward` | Require Forward and movement towards the surface when starting. Disabling both input requirements allows passive attachment. |
| `touchDistance` | Maximum horizontal gap in blocks from the player's collision box to the wall face, from 0 to 1. Zero requires contact within collision tolerance. |
| `allowFallCatch` | Allow starting a grip while descending in midair. Consider the fall damage implications before enabling this. |
| `allowHanging` | Stay attached without Jump or Sneak. When false, release both to let go. |

When multiple wall effects are active, any one qualifying rule can allow the grip. A grip uses the vanilla climbing state, so enhanced stepping pauses while climbing. Vanilla ladder detection takes priority and retains its usual reach. Avoid combining this effect with `canClimbAnywhere`. That property independently enables unrestricted vanilla climbing and bypasses Aura's wall rules.

**Climbing speed** takes a positive `value`. Its only operation is `multiply`, which can be omitted. Aura multiplies active factors and limits the combined result to 0.5–2.0×. This applies to vanilla ascent, descent and upward ladder collision movement, including modded ladders using these paths. It grants no wall access. Wall climbing alone preserves normal speed. Speed supports [scaling](#scaling) and magnitude resistance around 1.

### Server wall exclusions

In **Movement and actions** in IMM, **Enable climbing effects** (`EnableClimbingEffects`, on by default) controls both operations independently of the stepping and entity property switches. **Blocks excluded from wall climbing** (`WallClimbingExclusions` in `aura-server.json`) accepts a comma-separated string. Saving a new list replaces the old one and updates active wall grants. Append your entries to retain the defaults.

```text
game:rockpolished-*, game:polishedrockold-*, game:polishedrockslab-*, game:lichenrockpolished-*, game:mossyrockpolished-*, game:ice-*, game:lakeice, game:glacierice, game:packedglacierice, game:glass-*, game:glassslab-*, game:glasspane-*, game:metalblock-*, game:metalsheet-*, game:tile-*, game:tileslab-*
```

Matching uses the entire block code, ignoring case. `*` matches any sequence and `?` matches one character. Omitted domains default to `game:`. Use `mymod:ceramic-*` for one mod or `*:ceramic-*` across domains. An empty string clears the list. A single `*` excludes every Aura wall while preserving ladders. Aura caches matches by block type. Chiseled blocks and custom surfaces use their registered block codes, regardless of the visible texture.

## Stepping

[High step](../examples/specs/high-step.json) gives a vanilla player a 1.1-block step and 50% faster ascent. Both operations apply while sneaking, walking and sprinting. To pause the bonus while sneaking, add the [movement condition](#movement-conditions) `{"source":"movement","key":"sneaking","value":false}`. To change a mount's automatic steps, apply the effect to the mount.

```json
[
  { "type": "aura:stepHeight", "operation": "add", "value": 0.5 },
  { "type": "aura:stepUpSpeed", "operation": "multiply", "value": 1.5 }
]
```

### Vanilla player reference

| Movement | Step height (blocks) | Base ascent (blocks/s) | Ascent at ×1.5 (blocks/s) |
|---|---:|---:|---:|
| Sneaking | 0.6 | 1.5 | 2.25 |
| Walking | 0.6 | 3 | 4.5 |
| Sprinting | 0.6 | 6 | 9 |

The table shows nominal upward rates during a step. Clearance and the remaining rise can shorten the movement. Vanilla uses the same height limit and different speed factors in [1.22](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorPlayerPhysics.cs#L428-L544) and [1.23-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorPlayerPhysics.cs#L736-L779). Other entities using controlled physics can have their own base values.

- `stepHeight` accepts `add` (default, signed blocks) or `multiply` (nonnegative factor). Aura computes `(current height + sum of additions) × product of multipliers` and clamps the result to 0–3.1251 blocks. Adding 0.5 works across all three modes.
- `stepUpSpeed` accepts only `multiply` (default). Use a positive `value`. Aura clamps the product of its speed factors to 0.5–2.0× and applies it to the current ascent rate. This preserves the relative speeds of all three modes.
- Both operations support [scaling](#scaling) and effect resistance. Multipliers approach 1 as strength falls. The server-only IMM switch **Enable stepping effects** (`EnableSteppingEffects` in `aura-server.json`) defaults to on. Disabling it suspends stepping bonuses and penalties while timers continue.
- Aura leaves climbing and vanilla edge protection in place. Enhanced height excludes climbable block candidates. On 1.23, height also affects steps onto dynamic colliders. Vanilla controls slope traversal.
- Aura restores the live physics fields after each step calculation. A height bonus can exceed another mod's configured cap or reintroduce a bonus where StepUp Advanced reduced height. Verify mod combinations in-world.

## Action speed

[Master smith](../examples/specs/master-smith.json) changes how quickly a player swings a hand hammer while working a piece or welding an anvil. Hammer attacks against creatures, breaking blocks and mechanical helve hammers are unaffected.

```json
{ "type": "aura:actionSpeed", "actions": ["smithing"], "multiplier": 1.5 }
```

- Use a lasting effect with `whileEnabled`. The required `actions` array currently accepts only `"smithing"`. Empty arrays, duplicates and unknown actions are rejected.
- Supply a finite positive `multiplier`. At 1.5× speed a swing takes about two thirds of its original time. At 0.5× it takes twice as long.
- Optional [scaling](#scaling) and magnitude resistance adjust the difference from 1. A 1.5× bonus at half strength gives 1.25×. Multiply active contributions together, then clamp Aura's combined multiplier to **0.5× through 2×**. The limit applies to Aura's contribution only. Ordinary stacking rules still decide which effects participate.
- Each swing uses the synchronized multiplier at its start. Gaining or losing a bonus during a swing affects the next swing. Vanilla schedules the sound and impact by animation frame and handles the workpiece and tool wear.
- In IMM, **Movement and actions → Enable action speed effects** maps to `EnableActionSpeedEffects` in `ModConfig/aura-server.json` and defaults to true. Turning it off suppresses speed-only effects while their durations continue. Other enabled operations in a mixed effect still work.
- Fixed values add no polling. Altitude scaling uses the existing polling switch. The synchronized output `aura:smithingSpeed` is reserved to prevent feedback through conditions or scaling. Mods that replace vanilla anvil interactions may bypass Aura's hook.

## Self-contained specifications

Complete specifications have a top-level `code`. Place individual operation examples inside `operations`. Pass it to `EffectSpec.Parse` and use the [developer guide](DEVELOPERS.md) to store, link or apply it. The example codes belong to the sample provider. Aura does not register them automatically.

- **Instant effects** use exactly one operation. Omit `duration`, `trigger` and `stacking`. They execute once and leave no HUD icon or timer.
- [**Event reactions**](Reactions.md) use a top-level event trigger or a `reactions` list. An eligible reaction may execute several instant actions in order. Parent charges are shared. Each reaction tracks its own cooldown.
- [**Hit reactions**](#hit-deflection) use `onHitReceived` with a timed or permanent status.
- **Continuous effects** require a `duration` of `time`, `permanent` or, for items and equipment links, `durability`. The trigger defaults to `whileEnabled`. Multiple continuous operations can share one effect, deadline, icon and stacking decision.
- **Periodic effects** use the same duration options with an `interval` trigger. Each scheduled pulse can combine [health changes](#periodic-health-changes), [body temperature changes](#gradual-body-temperature) and provider-defined periodic operations.
- **Player death** dispels player-owned effects by default. Put `"persistThroughDeath": true` alongside `code` to retain the effect and pause its timer until respawn. External item and block effects stay with their hosts. See [player death](DEVELOPERS.md#player-death).
- **HUD visibility** depends on the active effect’s descriptive `tags`. The default bars match `buff` and `debuff`. Add a top-level `icon` such as `"icon": "example:textures/effects/diving.png"` and ship the PNG to clients. Optional `iconUV` selects `[left, top, right, bottom]` in pixels from the top left, excluding the right and bottom edges. Omitted or unavailable art uses the bundled question mark. Timed entries show `HH:MM` rounded up to the next minute. IMM defaults to in-game time and lets each player switch all bars to real time. Permanent entries have no countdown. See [status bars](DEVELOPERS.md#status-bars).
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
- **Updates.** Aura listens to each distinct watched parent used by a ratio. When writing nested watched values, mark the root dirty, for example `entity.WatchedAttributes.MarkPathDirty("hunger")`. Vanilla already does this for nutrient updates. By default, [deferred watched attributes](Server.md#deferred-watched-attributes) combine scaling updates for `hunger` and `temporalStability` over one second. Conditions remain immediate. For private entity data, call `NotifyAttributeChanged(entity, key)` with a changed leaf or parent path. For linked item data call `NotifyAttributeChanged(slot)`. No additional polling is required.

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

**Whose values are checked?** Top-level conditions check the recipient. [Watched entity conditions](Reactions.md#watched-entity-conditions) on a trigger, highlight layer or area emitter check the other participant, highlighted candidate or prospective area member. You can combine both scopes in the same effect.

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

[Recovery](../examples/specs/recovery.json) heals 5% of maximum HP every two seconds while HP is at or below half. Above half, the effect keeps its deadline and stacking slots. It stops contributing bonuses, disappears from the HUD and skips pulses until eligible again. It resumes on its original interval boundaries. A failed instant condition reports `ConditionsFailed` and preserves the charge.

| Source | Units or key | When evaluated for lasting effects |
|---|---|---|
| `generation` | Host breeding generation, default 0 when absent | Watched `generation` changes. For the other participant use [event filters](Reactions.md#generation-filters). |
| `healthPercent`, `saturationPercent` | 0–100 relative to current maximum | Watched health or hunger changes |
| `temporalStability` | 0–1 | Watched stability changes |
| `bodyTemperature` | °C | Watched body temperature changes |
| `watchedAttribute` | Required `key` in watched attributes | When either watched parent is marked dirty |
| `entityAttribute` | Required `key` in recipient attributes | Provider calls `NotifyAttributeChanged(entity, key)` |
| `collectibleAttribute` | Required `key` in the item or block definition’s attributes | Sampled with the item |
| `stackAttribute` | Required `key` in item attributes | Provider calls `NotifyAttributeChanged(slot)` for linked items |
| `durability` | 0–1 remaining, falling back to clothing condition | Wear or a slot notification |
| `stat` | [Blended entity stat](#blended-stat-inputs) with an exact `key` and optional `relativeTo`. | Read immediately on application, then once per one-second change window. |
| [`effectCount`](#effect-counts) | Other active Aura instances on this recipient with the exact effect code in `key`. | On changes to active effects |
| [`effectTagCount`](#effect-counts) | Other active Aura instances with the exact descriptive tag in `key`. | On changes to active effects |
| `external` | Public numeric behavior property, e.g. `thirst:CurrentHydration`. Optional `relativeTo` uses the same syntax. | [Shared two-second samples](DEVELOPERS.md#external-numeric-sources) for lasting effects, with optional immediate notifications. Instant conditions read once. |
| `altitude` | −1 at bottom, 0 at sea level, 1 at top | Polling-based |
| `light` | Block light or daylight adjusted for time of day, whichever is brighter, one block above the feet | Polling-based |
| `sunlight` | Sky light independent of time. Zero means no sky light, including inside sealed buildings | Polling-based |
| `daylight` | Sky light adjusted for time of day | Polling-based |
| `blockLight` | Block light alone | Polling-based |
| `maxLight` | Higher of raw sky light and block light, independent of time | Polling-based |
| `underwater` | Boolean `value`, optional `liquids` filter at eye height | Polling-based |
| [`movement`](#movement-conditions) | One movement `key` and a boolean `value` on a player or creature | Polling-based, 100 ms |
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
- **Polling.** Lasting effects share one scheduled callback per recipient. Environmental checks use a two-second interval. Movement uses 100 ms. Each environmental reading is reused across effects within a poll. With [polling disabled](Server.md#server-polling-switch), every polling-based leaf fails, including negative checks. Other alternatives remain live. Instant actions still sample once. Calendar ranges use normal numeric ordering. Use `any` with two hour ranges across midnight.
- **Items.** Pure item operations only accept `durability`, `stackAttribute` and `collectibleAttribute` leaves, even in nested groups. Durability cannot gate maximum durability. Consuming a dose freezes the item branches. A failed item check rejects the dose only if it makes the whole condition impossible. Remaining recipient branches stay live. Equipment links keep both inputs live.

See [Cave diver](../examples/specs/cave-diver.json) for a complete nested example.

### Effect counts

Use `effectCount` for one qualified effect code and `effectTagCount` for a family of effects. Both accept one case-sensitive `key`. A missing match gives **zero**. Use `min: 1` for presence, `max: 0` for absence, or negate a range. Combine several checks with [`all` or `any`](#condition-groups).

The [Cornered example](../examples/specs/cornered.json) grants +5% melee damage per active debuff, up to +15%. Exhaustion suspends the entire bonus.

```json
{
  "conditions": [
    { "source": "effectTagCount", "key": "debuff", "min": 1 },
    { "source": "effectCount", "key": "example:exhausted", "min": 1, "negate": true }
  ]
}
```

Each active instance counts once, regardless of its operation count. Three stacks of poison tagged `debuff` contribute three even when they share one stacking slot. Tag matching uses the top-level `tags` array. The reading instance excludes itself, so another stack of the same code still counts.

Disabled, suppressed, expired and condition-failing instances contribute zero. A stored dose starts counting only after application to the entity. Equipment can grant a count-based effect through `wearerEffects`. Item-only and block-only effects have no entity recipient to query.

Aura checks instant effects on use and updates lasting effects during normal effect resolution without polling. A closed gate keeps its timer and reserved slots. Use [condition reactions](Reactions.md#lifecycle-and-conditions) for one action on crossing a threshold. Initial evaluation is silent.

Avoid circular activation rules such as A requiring B and B requiring A to be absent. Aura diagnoses the loop and suppresses the dependent effects until the loop is broken. Two bonuses can safely scale from each other's presence when neither controls the other's activation.

### Movement conditions

Use `movement` to gate an effect on its recipient's current state. [Sneaking hunter](../examples/specs/sneaking-hunter.json) outlines animals within 50 blocks through vegetation while the player crouches in place. Remove the second condition to keep the outlines while moving in a crouch.

```json
{
  "conditions": [
    { "source": "movement", "key": "sneaking", "value": true },
    { "source": "movement", "key": "moving", "value": false }
  ]
}
```

Each condition takes one case-sensitive key. States can overlap. Use `any` to allow multiple modes, `all` to require a combination and `negate` to invert a leaf. The source supports players and other `EntityAgent` recipients. A missing agent fails either boolean test. For a piece of equipment put the check on its `wearerEffects` child.

| Key | When true |
|---|---|
| `sneaking` | Sneak is active, including at rest. Descending a ladder, diving, flying, gliding, floor sitting and riding are excluded. |
| `sprinting` | Sprint and a movement direction are active in normal travel. Pushing against a wall can still pass. Sneaking takes precedence. |
| `walking` | Directional input and actual horizontal motion on the ground during ordinary travel. Sneaking and sprinting are excluded. |
| `moving` | The recipient's own motion in any direction exceeds the vanilla animation threshold. Includes falling and knockback. A seated rider can have zero motion on a moving mount. |
| `swimming` | Vanilla swimming state. Use `underwater` for eye submersion. |
| `climbing` | Vanilla climbing state, including ladders and Aura wall climbing. |
| `flying` | Flight or player free movement, excluding gliding. |
| `gliding` | Gliding is active. |
| `falling` | Airborne with vertical motion below −0.05 in vanilla motion units. Liquid contact, swimming, climbing, flight, gliding, sitting and riding are excluded. |
| `onGround` | The recipient's vanilla ground contact flag is set. |
| `mounted` | The recipient occupies a mount or vehicle seat. |
| `sitting` | Sitting on the floor. Use `mounted` for seats. |

**Polling-based.** The server checks immediately on application and every 100 ms of unpaused time for recipients with lasting movement conditions. Only effects using a changed state need another check. A brief transition between samples can be missed. If a condition fails, Aura suspends the effect while its timer runs and its stacking slots stay reserved. Reactivation uses the same instance. For a one-time action on a transition see [condition events](Reactions.md#lifecycle-and-conditions).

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

- **Magnitude** scales final signed contributions by `1 − resistance` after tier and scaling calculations. A +0.1 contribution becomes +0.05 at 50%. Multipliers scale their distance from 1, so 1.2 becomes 1.1 and 0.8 becomes 0.9. Nonnegative multipliers stop at zero. Numeric effects include stats, numeric entity properties, health, stability, body temperature steps, maximum HP, flat damage reduction, damage resistance, regeneration, healing, tag resistance, night vision and light brightness. Boolean permissions, immunities, hue, saturation, trigger intervals, conditions, charges, wear, stack capacity and cleanse counts stay unchanged. Zero magnitude still permits a status and its nonnumeric operations.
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

**Result.** A full cleanse succeeds if it removes at least one instance. A stored dose spends one charge on success, regardless of the count. No match reports `NoApplicableEffect` and keeps the charge. The provider handles any physical consumable. See the [C# API](DEVELOPERS.md#cleansing).

#### Partial cleansing

Supply either reduction inside `aura:cleanse` to change existing instances. Omit both to keep the original full cleanse. The [partial antidote](../examples/specs/partial-antidote.json) selects up to two eligible poisons, skipping any tagged `buff`.

```json
{
  "code": "example:partial-antidote",
  "operations": [{
    "type": "aura:cleanse",
    "tags": ["poison", "-buff"],
    "count": 2,
    "magnitudeReduction": 0.5,
    "durationReduction": 0.25
  }]
}
```

| Field | Range | Result |
|---|---|---|
| `magnitudeReduction` | 0–1 | Reduces the current instance multiplier. Two doses of 0.5 leave 25% strength. At 1, numeric contributions become neutral and the status stays. |
| `durationReduction` | 0–1 | Reduces remaining time. At 1 a timed instance is fully cleansed. A permanent instance has no time to shorten. |

A poison dealing 4 HP every 5 seconds with 60 seconds left now deals 2 HP every 5 seconds with 45 seconds left. The next pulse stays scheduled. Magnitude resistance still applies independently. A later dose of poison starts at full instance strength, including when it refreshes the old stack.

- Selection uses the same tags, exclusions, `dispellable` and ordering as full cleansing. A target that cannot change uses no slot. Zero reductions do nothing. If no target changes, a stored dose keeps its charge.
- Partial cleansing skips all live storage links, including explicitly dispellable ones. An independent snapshot from drinking a potion is eligible. A permanent effect or grant needs `dispellable: true` to be weakened.
- Magnitude affects the same numeric contributions as [magnitude resistance](#effect-immunity-and-resistance). Multipliers approach 1. Boolean permissions, immunity, stack capacity, charges and cooldowns stay unchanged. A strength-only cleanser skips a purely boolean status. Reducing the duration can still shorten its timer.
- A weakened effect keeps its ID, stack order, pulse phase and specification. Its instance multiplier survives saves, suppression, provider reconfirmation and death when the effect persists. Future applications remain independent.
- Only a full removal by cleansing fires `onCleanse`. A shortened timer that runs out later uses normal expiry. [Provider methods](DEVELOPERS.md#editing-magnitude) can also strengthen or restore one instance.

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

For a one-use safeguard against lethal damage, see [Preventing death from damage](Reactions.md#preventing-death-from-damage). The example reacts as HP crosses zero and sets it to 1 before vanilla checks for death. It cannot intercept direct `Die()` calls.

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

Aura deals one hit using the type with the highest remaining damage for the current HP amount, including both Aura multipliers and [flat reduction](#flat-damage-reduction). With 75% fire resistance and 20% poison resistance, a 10 HP hit deals 8 HP of poison damage before any other modifiers. Vulnerabilities can raise the multiplier above 1. Immunity reduces it to zero. Ties use the first listed type. Each pulse compares the recipient's current Aura modifiers again. Vanilla armor and third-party callbacks process the selected hit normally and do not participate in the comparison.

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

### Hit deflection

Use [arrow catch](../examples/specs/arrow-catch.json) for a player talent or status and [deflecting armor](../examples/specs/deflecting-armor.json) for an item coating. The following status gets five attempts. At 25% saturation or less, a qualifying projectile has a 50% chance of dealing zero HP damage.

```json
{
  "code": "example:arrow-catch",
  "tags": ["buff"],
  "duration": { "type": "permanent" },
  "charges": 5,
  "conditions": [{ "source": "saturationPercent", "max": 25 }],
  "trigger": {
    "type": "onHitReceived",
    "attackType": "projectile",
    "chance": 0.5,
    "cooldown": { "value": 10, "unit": "seconds" }
  },
  "operations": [{ "type": "aura:deflect" }]
}
```

Use exactly one operation. All trigger fields except `type` are optional.

| Field | Default | Meaning |
|---|---|---|
| `attackType` | `any` | `projectile` uses an `IProjectile` source. `melee` uses a direct non-projectile agent. `any` accepts either. |
| `damageTypes` | All attack types | Nonempty list of [damage names](#damage-resistance-and-immunity), e.g. `["PiercingAttack"]`. Healing is excluded. |
| `spawnGroups`, `excludedSpawnGroups` | Unrestricted | [Spawn groups](Reactions.md#entity-filters) of the attacker or shooter. |
| `tags`, `excludedTags`, `codes`, `excludedCodes` | Unrestricted | Attacker entity tags and wildcard code patterns. Exclusions win. |
| `minGeneration`, `maxGeneration` | Unrestricted | Inclusive [generation bounds](Reactions.md#generation-filters) for the attacker or shooter. |
| `minimumDamage`, `maximumDamage` | 0 and unbounded | Inclusive damage bounds before the health delegate chain applies shields, armor and resistances. |
| `chance` | 1 | Probability from 0 to 1. Zero always fails and still costs an attempt. |
| `priority` | 0 | Integer. Higher goes first within a stage, then application order. |
| `cooldown` | None | Positive duration using the usual time units. Calendar units resolve to milliseconds at creation. |
| Top-level `charges` | Unlimited | Positive integer attempts per instance. Separate from a stored consumable's application doses. |
| [`consumeHost`](Reactions.md#using-items-as-charges) | `false` | On a wearer trigger, spend one item from its original stack on success. Omit `charges`. Failed rolls keep the item and start cooldown. |

**Resolution order.** The server handles direct player or entity attacks that reach the vanilla health delegates. Vanilla shields and armor resolve normally, including wear. [Flat reduction](#flat-damage-reduction) applies before the roll. Zero remaining damage costs nothing. Equipment damage immunity then prevents all rolls. Only the struck armor piece can attempt its wearer effects. Personal damage immunity comes next, followed by personal effects. A matching Aura damage multiplier of zero counts as immunity. Other damage modifiers retain their usual delegate order.

Each eligible effect rolls once per damage event until one succeeds. Both outcomes start that effect's cooldown. With explicit `charges`, either outcome spends an attempt. With `consumeHost`, only a successful deflection takes an item. A failed armor roll lets a talent try. Separate projectile damage events resolve independently. Cooldowns, false conditions, suppression and nonmatching filters skip the attempt entirely. Deflection cancels the remaining HP damage. It leaves projectile handling, knockback and item wear to the game. Damage that bypasses the health delegates cannot trigger this operation.

**Armor.** Put the reaction in `wearerEffects`. Aura observes the [1.22 armor wear call](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Systems/WearableStats.cs) or [1.23 finished armor wear call](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/WearableStats.cs). Without a matching wear call and a still-active wearer effect, armor cannot roll. Set `stacking.sameEffect` to 2 to allow all three pieces to be active simultaneously. The struck piece still has to match. A shield with [held activation](DEVELOPERS.md#item-activation) supplies a personal reaction. Vanilla blocking still resolves first.

**State.** For explicit `charges`, the remaining attempts and cooldowns survive suppression and refresh. Player timers pause offline. Wearer budgets stay with the coating across transfers and use world time. The last attempt removes the reaction, even on failure. If all wearer effects have spent their charges and the coating has no item operations, Aura removes the coating immediately and frees its stacking slot. A suppressed coating can then resume. Remaining charges, unlimited wearer effects or independent item operations keep a mixed coating in place. Its normal wear or time limit still ends the entire coating. Reapplying a fresh coating or granting a new instance supplies a new budget. For a permanent talent with recurring attempts, omit `charges`. Area emitters do not accept hit triggers.

**Feedback.** Inspect `EffectStatus.RemainingCharges` and `CooldownRemainingMs`. With `consumeHost`, the remaining count comes directly from the stack. [Item tooltips](DEVELOPERS.md#item-tooltips) show remaining attempts per wearer effect alongside any remaining coating wear. The HUD draws the charge count in the upper right, a shrinking shaded overlay and cooldown seconds over the icon. The duration label stays below. Cooldowns use deadline comparisons without polling or countdown packets. Providers receive `attempted` for failure and `triggered` for success. The last attempt also produces `depleted`. Only success plays `presentation.onTrigger` layers.

### Damage resistance and immunity

Use the [read-only resistance queries](DEVELOPERS.md#resistance-queries) to inspect active Aura multipliers or select the least resisted type.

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

### Flat damage reduction

Use [`aura:damageReduction`](../examples/specs/damage-reduction.json) on a player or creature with the vanilla health behavior. Use a lasting `whileEnabled` effect, including a wearer effect for equipment. Coverage applies to the whole recipient, regardless of which piece armor damage lands on. The operation changes neither armor stats nor armor wear.

```json
{
  "type": "aura:damageReduction",
  "damageTypes": ["BluntAttack", "PiercingAttack", "SlashingAttack"],
  "value": 2
}
```

Choose one or more [damage types](#damage-resistance-and-immunity). Repeating a name has no extra effect. The required `value` is a finite, nonzero HP amount. Positive values subtract HP from incoming damage. Negative values increase it. Each active source contributes its signed value adjusted by Aura tag resistance. Contributions add together.

Aura subtracts the total from the positive amount remaining after vanilla armor, shields and percentage modifiers. The result stops at zero. A fully absorbed hit costs no deflection attempt. Negative reduction cannot turn an already blocked hit or immunity into damage. Each damage pulse is a separate event, so a modest flat reduction can block repeated small hits completely.

| Incoming hit | After 50% resistance | After 2 HP flat reduction as well |
| ---: | ---: | ---: |
| 2 | 1 | 0 |
| 6 | 3 | 1 |
| 10 | 5 | 3 |

**Healing.** Explicitly selecting `Heal` reduces each positive healing event after `healingMultiplier` and Heal resistance. A 10 HP heal with a 0.8 multiplier and 2 HP reduction restores 6 HP. A negative reduction adds healing. Natural regeneration and revival bypass this operation.

**Mixed damage.** With 50% Fire resistance and 3 HP of Poison reduction, a 4 HP hit selects Fire (2 versus 1 HP). A 10 HP hit selects Poison (5 versus 7 HP). Ties keep the first listed type. See [choosing damage types](#choosing-damage-types) and [provider queries](DEVELOPERS.md#resistance-queries).

### Choosing fall protection

**Use `aura:modifyStat` with `fallDamageFactor` for ordinary fall damage reduction.** For example, `{"type":"aura:modifyStat","stat":"fallDamageFactor","value":-0.25}` changes the default factor from 1 to 0.75. Pick one mechanism per intended bonus. Combining that stat with 25% Gravity resistance reduces a 10 HP fall to 5.625 HP instead of 7.5 HP, before other modifiers.

| Control | When to use it |
|---|---|
| `aura:modifyStat` → `fallDamageFactor` | Adjust the damage calculated for a landing. Contributions add to the existing factor. |
| `aura:modifyStat` → `fallDamageThreshold` | Change the distance and speed thresholds. The [velocity formula](#velocity-based-fall-damage) uses equivalent distance. |
| `aura:damageResistance` → `Gravity` | Multiply all incoming Gravity damage, including falling into the void. |
| `aura:damageImmunity` → `Gravity` | Block all incoming Gravity damage, including void damage. |
| Vanilla `EntityProperties.FallDamage` | Enables or disables the landing damage calculation. Requires the [entity property switch](Server.md#entity-property-switch). |
| Vanilla `EntityProperties.FallDamageMultiplier` | Scales effective distance after the initial checks and before threshold subtraction. The result can differ from scaling damage by the same percentage. Requires the [entity property switch](Server.md#entity-property-switch). |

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

Use a finite, nonnegative `value` with `whileEnabled`. Zero stops environmental loss, 1 preserves the current rate and 1.5 increases loss by 50%. The multiplier only applies when stability is already draining. It leaves recovery, instantaneous costs, direct meter changes and world settings alone.

Optional [scaling](#scaling) and magnitude resistance adjust the difference from 1. The [exposure example](../examples/specs/temporal-stability-drain-scaled.json) uses a provider-supplied watched attribute named `exampleExposure`. At 0, 0.5 and 1 the player loses stability at 1×, 1.5× and 2× the usual rate. With 50% magnitude resistance to the effect, those rates become 1×, 1.25× and 1.5×. A fixed multiplier uses the existing stability tick without additional polling.

Active multipliers multiply together. A 1.5× curse and 0.8× protection yield 1.2× drain. [Prosequor’s Adaptation patch](https://github.com/Hyomoto/prosequor/blob/308183e42da50cd068aa0ef6d577d845e6589e0e/src/Ability/TemporalStabilityRatePatch.cs) adjusts the divisor in the [vanilla tick](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/TemporalStability/BehaviorTemporalStabilityAffected.cs#L331-L343). Aura scales the negative input to that calculation. A Prosequor rate of 75% and Aura value of 0.8 yield 60% of vanilla drain. Prosequor is optional.

### Temporal stability recovery

The [recovery example](../examples/specs/temporal-stability-recovery.json) speeds up environmental recovery by 50%. The player needs the vanilla temporal stability behavior. This operation only changes an existing positive rate. It cannot generate stability in an unstable area.

```json
{
  "code": "example:temporal-stability-recovery",
  "tags": ["buff"],
  "duration": { "type": "permanent" },
  "operations": [{ "type": "aura:temporalStabilityRecovery", "value": 1.5 }]
}
```

Use a nonnegative `value` with `whileEnabled`. Zero stops recovery, 0.5 halves it and 1 keeps the existing rate. The vanilla meter still caps at 100%. [Drain](#temporal-stability-drain), temporal gears and [direct stability changes](#temporal-stability) are independent.

Optional [scaling](#scaling) and magnitude resistance adjust the distance from 1. At half strength, 1.5 becomes 1.25. Active multipliers combine by multiplication. With [Prosequor recovery](https://github.com/Hyomoto/prosequor/blob/308183e42da50cd068aa0ef6d577d845e6589e0e/src/Ability/PlayerInteractionStation.cs#L272-L286) at 150%, a full-strength 1.5 gives 225% of vanilla recovery. Aura uses the existing stability tick. Only a chosen scaling source or condition can require additional sampling.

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

| Operation | Behavior |
|---|---|
| `"operation": "set"` (default) | Brightest active set source supplies the base level. |
| `"operation": "add"` with `lightHSV` | Adds the specified brightness and contributes color. |
| `"operation": "add"` with `value` | Adds 0–31 whole brightness levels without changing color. Requires another active Aura light. |

Omitting both `lightHSV` and `value` gives [white light at brightness 10](../examples/specs/default-light.json) (`[0, 0, 10]`) in either mode. Explicit `lightHSV` requires three integers in Vintage Story light units (hue 0–63, saturation 0–7, brightness 0–31). Zero brightness contributes nothing. Only `add` accepts `value`. Choose either `value` or `lightHSV` per operation.

[Stacking light](../examples/specs/stacking-light.json) works as a wearer effect on multiple pieces of equipment. With `"stacking": {"sameEffect": 2}`, three independent active copies can each contribute 7 for a total of 21. Give each copy a distinct source. The operation controls how active lights combine. It does not grant extra stacking slots.

```json
{ "type": "aura:emitLight", "operation": "add", "lightHSV": [7, 7, 7] }
```

A talent can enhance existing Aura lights with a brightness-only operation.

```json
{ "type": "aura:emitLight", "operation": "add", "value": 5 }
```

After magnitude modifiers, Aura takes the highest set brightness, adds the additive contributions and caps the result at 31. With a positive additive light source, Aura blends the colors of all contributing set and additive lights in RGB, weighted by individual brightness before the cap. A brightness-only boost has no color weight. Without additive color sources, set colors use [ColorUtil.MergeLightHSV](https://github.com/anegostudios/vsapi/blob/63d33f7001/Math/ColorUtil.cs#L456-L471) in application order.

The final Aura result merges with existing entity and held light using vanilla rules. A boost alone cannot brighten a held torch. Removing a source recalculates the result from the remaining sources. Spectator players stay dark. Clients receive the combined Aura light through watched attributes, independently of HUD filters.

For a [placed block](VisualsandSound.md#placed-blocks), use `"target":"block"` on the specification. An optional `anchor` on each `emitLight` selects a cell within the owning multiblock. Aura mixes its sources separately in each cell before merging with vanilla block light. A brightness-only addition needs an Aura light in that same cell. Use `aura:blockAppearance` for visible surface glow without world light.

### Gradual body temperature

[Warming](../examples/specs/body-warming.json) adds up to 0.25 °C every five seconds until the recipient reaches its normal temperature. [Cooling](../examples/specs/body-cooling.json) uses a negative step and an explicit target.

```json
{
  "code": "example:body-cooling",
  "tags": ["debuff", "chill"],
  "duration": { "type": "time", "value": 30, "unit": "seconds" },
  "trigger": { "type": "interval", "value": 5, "unit": "seconds" },
  "operations": [
    { "type": "aura:modifyBodyTemperature", "value": -0.5, "targetTemperature": 35 }
  ]
}
```

| Field | Meaning |
|---|---|
| `value` | Required finite, nonzero °C per pulse. Positive only warms. Negative only cools. Magnitude resistance scales this step. |
| `targetTemperature` | Optional limit in °C, inclusive from 31 to 45. Omit it to use the recipient’s current `NormalBodyTemperature`, usually 37 °C. |

The example cools 35.2 °C to 35 °C in one pulse. At 34 °C it does nothing. If the recipient warms above 35 °C before expiry, cooling resumes on the next pulse. Each active effect applies its own step and limit. Avoid relying on the order of simultaneous opposing pulses.

The recipient needs the vanilla body temperature behavior. Aura uses its [public temperature setter](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Entity/Behavior/BehaviorBodyTemperature.cs#L62-L66). The first pulse waits one interval. Missed intervals skip catch-up. The scheduler works with Aura polling disabled. Removal stops future pulses and preserves previous changes.

Vanilla continues to handle ambient conditions, freezing visuals and frost damage. [Freeze protection](#freeze-protection) maintains its normal-temperature floor even during cooling. A warming pulse alone grants no frost immunity. The operation changes the recipient's body temperature only. It leaves local climate and wetness alone.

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

Both operations require a player and a timed or permanent `whileEnabled` effect. Each takes only its `type`. For two items, put the [holding effect](../examples/specs/heat-resist-hold.json) in the first item's `wearerEffects` and the [crafting effect](../examples/specs/heat-resist-craft.json) in the second.

```json
{
  "code": "example:heat-resist-hold",
  "duration": { "type": "permanent" },
  "operations": [{ "type": "aura:heatResistHold" }]
}
```

```json
{
  "code": "example:heat-resist-craft",
  "duration": { "type": "permanent" },
  "operations": [{ "type": "aura:heatResistCraft" }]
}
```

The distinct effect codes let both items work together with default stacking. Reusing the same wearer effect code makes the two grants compete for the same slot even when their operations differ. Removing an item withdraws only the permissions it supplied. Another active source can still grant the same permission.

Holding covers hot-item checks outside the grid, including the offhand tongs check. Crafting covers only the grid. A player with only crafting permission may still need tongs to carry a hot ingredient to the grid. To grant both together from one item or talent, include both operations in the same effect.

```json
{
  "code": "example:smith-hands",
  "duration": { "type": "permanent" },
  "operations": [
    { "type": "aura:heatResistHold" },
    { "type": "aura:heatResistCraft" }
  ]
}
```

Aura skips the server’s `InventoryBase.DropSlotIfHot` for permitted slots. That prevents the heat warning, contact damage and forced drop together. See [1.22.7](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Inventory/InventoryBase.cs#L709-L730) and [1.23-pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Inventory/InventoryBase.cs#L724-L745). The operation leaves item temperature, recipe requirements, separate interaction checks and other fire damage unchanged. It does not retrieve dropped items or eject held items when a grant ends. Subsequent checks use the current permissions.

## Drop aggro

[Example](../examples/specs/drop-aggro.json) for a smoke bomb or escape ability.

```json
{ "type": "aura:dropAggro", "radius": 20 }
```

The optional `radius` defaults to 20 blocks. Use a positive number up to 128. Aura searches once in a sphere centered on the living recipient, in the same dimension. The recipient can be a player or another living agent. Only living non-player agents can have tasks interrupted.

Aura stops matching active slots in the vanilla `AiTaskSeekEntity`, `AiTaskMeleeAttack`, `AiTaskSeekEntityR` and `AiTaskMeleeAttackR` families. The task must report aggressive targeting and target the recipient. Other targets, fleeing, ranged tasks and projectiles already in flight are left alone. There is no timer, ongoing suppression or polling. Enemies can immediately reacquire a target through normal detection or retaliation.

With no matching tasks the standalone operation returns `NoApplicableEffect` and preserves the stored dose. Preview performs its own read-only search. An [event reaction](Reactions.md#reaction-actions) captures the matching slots and queues one callback so the current AI tick can finish. It rechecks task and target identity before stopping each slot. A reaction attempt follows normal reaction charge rules.

[Visual concealment](#player-visibility) and the `animalSeekingRange` stat remain independent. To combine them, give a lasting effect `aura:hidePlayerShape` and a separate `onApply` reaction running `aura:dropAggro`. Add a `modifyStat` operation only when the design also calls for reduced detection.

For example, this effect hides the player for 30 seconds and attempts to interrupt pursuit once when applied. The visibility effect still works when there are no pursuers. A refresh does not fire `onApply` again.

```json
{
  "code": "example:vanish",
  "duration": { "type": "time", "value": 30, "unit": "seconds" },
  "operations": [
    { "type": "aura:hidePlayerShape", "parts": ["player", "armor", "worn", "backpack", "held", "tag", "map"] }
  ],
  "reactions": [
    {
      "trigger": { "type": "onApply" },
      "operations": [{ "type": "aura:dropAggro", "radius": 20 }]
    }
  ]
}
```

## Player visibility

Use `aura:hidePlayerShape` on a player with a lasting `whileEnabled` effect, including a wearer effect from equipment. The [ghost armor example](../examples/specs/ghost-armor.json) leaves only animated armor visible to other players for 30 seconds.

```json
{ "type": "aura:hidePlayerShape", "parts": ["player", "worn", "backpack", "held", "tag"] }
```

Supply one or more distinct, case-sensitive part names. To hide all standard parts in the example above, also include `armor` and `map`.

| Part | Hidden from other clients |
| --- | --- |
| `player` | Body, skin, hair and other base model geometry. Joints and attachment points remain available for gear. |
| `armor` | Gear in the head, body and leg armor slots |
| `worn` | Clothing and accessories in regular outfit slots, including vanilla clothing painted on skin |
| `backpack` | Visible gear from the backpack inventory |
| `held` | Items rendered in either hand |
| `tag` | Overhead name tag. The map marker stays visible under normal tracking rules. |
| `map` | Vanilla map and minimap marker, including the player name shown on hover. The wearer keeps their own marker. |
| `modid:part` | A [registered group of named elements](DEVELOPERS.md#registering-player-shape-parts) and their descendants |

Aura combines parts from every active source after stack and condition resolution. If a potion hides `player` and `tag` and a ring hides `tag`, the name stays hidden when the potion expires. Give independent sources different effect codes or allow both through normal stacking rules. Multiple parts in one effect share its timer and HUD entry.

Use [map concealment](../examples/specs/hide-map.json) to hide just the marker for 30 seconds.

```json
{ "type": "aura:hidePlayerShape", "parts": ["map"] }
```

The server removes the marker from other players' vanilla trackers, including players in the same group. The last active source ending restores vanilla tracking rules for distance, groups, spectators and the world's map settings. No extra polling is needed. A mod with its own position tracking can still show the player. Nearby clients still receive ordinary entity updates.

The wearer sees their usual local model, including in third person. The operation leaves hitboxes, sounds, light, AI and separate renderers alone. Clothing painted directly on hidden skin disappears with it. A custom model can bake equipment into its base shape. Use a named part to hide a specific subtree on an otherwise visible model. Test appearance with the models and renderers you ship.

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

**Off by default.** Turn on [Enable entity property effects](Server.md#entity-property-switch) on the server. Use the exact case-sensitive names below with `aura:modifyEntityProperty`. Supply a continuous duration such as time, permanent or wear-limited equipment. Use `value` or `valueByTier`. The latter maps positive tier numbers to values. A missing tier contributes nothing.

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

Use `aura.Storage(slot).Add(id, spec)` on the server. An enabled item modifier applies directly to the stack. Add [wearerEffects and activation](DEVELOPERS.md#item-activation) for automatic player bonuses from equipped armor or clothing. A wearer-only parent may omit `operations`. See [quiet coating](../examples/specs/quiet-coating.json).

[Item stacking](DEVELOPERS.md#item-conflict-resolution) favors the newest application. Permanent modifiers resume when space opens. By default a newly displaced time or durability modifier is removed. Use `"overflow": "suppress"` on the incoming modifier to keep that displaced row instead.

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
| `arrowBreakageReduction` | Add only. A value of `0.05` on the ammunition reduces the break chance by five percentage points. [Combines with the shooter's bonus](#arrow-breakage-reduction). |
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
| `knockbackStrength` | Requires the vanilla getter on 1.23. On 1.22.8 the application returns `Unavailable`. [Check the specific stat](DEVELOPERS.md#operation-discovery). |

The five signed wearable modifiers follow the same rules as `walkSpeed`. Aura skips their contributions on broken armor. Multiplying a −20% penalty by 0.75 produces −15%. Use addition to introduce a contribution where the vanilla value is zero. An entity-wide `modifyStat` on the corresponding key can compound with the item contribution.

Use the vanilla spelling `healingeffectivness`. Both [1.22.7](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/CollectibleBehavior/CollectibleBehaviorHealingItem.cs#L206-L227) and [1.23](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/CollectibleBehavior/CollectibleBehaviorHealingItem.cs#L206-L227) read the user's stat for application time. [Legacy poultices](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Legacy/Item/ItemPoultice.cs#L61-L62) read the recipient’s stat for healing amount. Use `aura:healingMultiplier` for general incoming healing.

For example, `{"type":"aura:modifyItemStat","stat":"warmth","operation":"add","value":2}` raises a 4°C garment to 6°C. At 25% condition that yields 3°C. Full warmth starts at 50% condition. Explicit durability scaling compounds with this curve. Vanilla also uses maximum warmth for condition initialization and repair eligibility.

### Arrow breakage reduction

The Aura stat `arrowBreakageReduction` works on both the shooter and the ammunition. Use `add` or omit `operation`. Positive values reduce breakage. Negative values increase it.

| Source | Operation | Example | Break chance for a flint arrow |
|---|---|---|---|
| Plain arrow | None | — | 25% |
| [Shooter talent](../examples/specs/arrow-recovery.json) | `aura:modifyStat` | `0.10` | 15% |
| [Reinforced arrows](../examples/specs/reinforced-arrows.json) | `aura:modifyItemStat` | `0.05` | 20% |
| Both together | Both contributions | `0.10 + 0.05` | 10% |

At launch the server adds the active bonuses to the projectile's existing `DropOnImpactChance` and clamps the result to 0–1. For example, an arrow with 7% base breakage and a 10 percentage point bonus has 0% breakage. The shooter's blended stat starts at 1, so only the difference from 1 contributes. Later changes to the shooter or the remaining stack have no effect on that shot.

The [vanilla bow](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/Item/ItemBow.cs#L189-L204) derives the initial chance from the arrow's `breakChanceOnImpact`. Aura leaves that shared definition and the vanilla tooltip's base value intact. Aura's item tooltip shows the stack bonus separately. The change applies to the [entity impact roll](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entities/EntityProjectileBase.cs#L234-L247). It does not change block collisions, durability damage or pickup rules.

Put the item modifier on the [crafted arrows](DEVELOPERS.md#crafted-arrows). For a bow-specific bonus, give its holder a `modifyStat` wearer effect while the bow is in hand. The server recognizes `ItemArrow`, `arrow-*` ammunition and ammunition launched by `ItemBow`, including tagged ammunition in 1.23. Vanilla thrown spears and sling stones are unaffected.

### Silent armor

Store `{"type":"aura:silentArmor"}` on each finished armor piece to mute. Other equipment, terrain footsteps and creature detection remain unchanged. No parameters or scaling are needed. The [quiet armor example](../examples/specs/quiet-armor.json) also halves the piece’s ranged accuracy modifier for ten minutes. Both operations share the same conditions, suppression and expiry.

### Wear duration

Choose exactly one form. Use `{"type":"durability","value":100}` for a positive integer number of points or `{"type":"durability","fraction":0.1}` for a fraction above zero and up to one. Aura resolves the latter once against the maximum at attachment, rounds down and grants at least one point. Clothing with initialized `condition` uses fractions of full condition directly.

Each item stores a shared cumulative loss counter. Each wear-limited row stores its own expiry on that counter. Repairs restore effectiveness without refunding spent wear. Disabled and suppressed rows still age with the item. On a 1,000-point item the oil lasts for 100 actual durability lost. Ten one-point hits at 1.3× normally consume 13 points. Other vanilla modifiers and rounding can change the final loss. The entire triggering hit uses the active modifiers. Aura measures combined armor at its [finished carrier](https://github.com/anegostudios/vssurvivalmod/blob/7870ec0f3e/Systems/CombinedWearables/CollectibleBehaviors/CollectibleBehaviorCombinedArmor.cs#L72-L133). Aura removes expired rows afterward and discards the counter when the last wear deadline is gone.

### Scaling

See [Hydrate Or Diedrate compatibility](Compatibility.md#hydrate-or-diedrate) for normal and reverse scaling using player hydration.

Add `scaling` to `aura:fallGravity`, `aura:climbingSpeed`, `aura:stepHeight`, `aura:stepUpSpeed`, `aura:actionSpeed`, `aura:temporalStabilityDrain`, `aura:temporalStabilityRecovery`, `aura:modifyStat`, `aura:modifyItemStat` or a numeric `aura:modifyEntityProperty` operation. Omit it for constant strength. [Craftsmanship](../examples/specs/craftsmanship.json) grants +3 damage at a value of 75.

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
| `stat` | [Blended entity stat](#blended-stat-inputs) by exact name, optionally divided by another stat. | One deferred notification listener per recipient. |
| [`effectCount`, `effectTagCount`](#effect-counts) | Active instances on this entity by exact code or tag. Use one `key` and omit `relativeTo`. | Updated during effect resolution without polling. |
| `external` | Case-sensitive `behavior:Property` on the recipient. Optional `relativeTo` divides by a positive property. | **Polling-based.** One shared read per key per recipient every two unpaused seconds. [Registered notifications](DEVELOPERS.md#optional-change-notifications) can also trigger immediate updates when [deferral](Server.md#defer-external-notifications) is off. |
| `altitude` | Recipient’s height relative to sea level from −1 to +1. Omit `key`. | **Polling-based.** One shared check every two unpaused seconds per affected entity. |
| `watchedAttribute` | A numeric path in the recipient’s watched attributes | Aura listens for changes to the parent keys of the numerator and optional denominator. The [server setting](Server.md#deferred-watched-attributes) controls scaling deferral per root. |

Attribute sources support [nested keys and ratios](#nested-attribute-paths). Item modifiers can read the three item sources. Entity stat and numeric property contributions can read all ten. An item source requires a stored item. `Apply` snapshots its value and `Link` tracks it live. Attribute keys accept integer, long, float or double values. A missing, nonnumeric or nonfinite attribute gives zero effectiveness. Missing stat inputs suppress the effect. The watched `stats` tree is reserved. Use `temporalStability` for the player's meter. Aura rejects its internal `aura:temporalDrain` and `aura:temporalRecovery` multipliers in both `key` and `relativeTo` to prevent feedback loops. A numeric zero still uses the configured curve.

The default endpoints are 0 and 1. The endpoints must differ. Set `zeroEffectAt` above `fullEffectAt` to reverse scaling on any supported source. For example, [Unstable Fury](../examples/specs/unstable-fury.json) grants +0% melee damage at full stability, +25% at half stability and +50% at zero stability. Aura clamps `(input - zeroEffectAt) / (fullEffectAt - zeroEffectAt)` to 0–1, then raises the result to `exponent` to obtain the final factor. At factor `f`, additions use `value × f` and multipliers use `1 + (value − 1) × f`. A 0.75 multiplier becomes 0.875 at half strength. Scaling never rewrites the original value or restarts a deadline.

#### Blended stat inputs

Use `"source": "stat"` to read a vanilla or modded stat on the recipient. Use `aura:modifyStat` to write a contribution. The [complete example](../examples/specs/stat-speed.json) gates a speed bonus on `damageDealt` and scales it from zero at 1.0 to +10% at 1.5. At 1.25 the bonus is +5%.

```json
{
  "type": "aura:modifyStat",
  "stat": "walkspeed",
  "value": 0.1,
  "scaling": {
    "source": "stat",
    "key": "damageDealt",
    "zeroEffectAt": 1,
    "fullEffectAt": 1.5
  }
}
```

- **Value.** Aura reads the existing category's [blended value](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Entity/EntityStats.cs#L172-L242), including contributions from other mods. Keys are case-sensitive and dots are literal. Use `relativeTo` to divide by a second finite, positive blended stat. Any later caps, offsets or formulas applied by the consuming mod remain outside this reading.
- **Conditions.** `{"source":"stat","key":"damageDealt","min":1.25}` passes at 1.25 or higher. Missing or nonfinite values and invalid divisors fail that branch even with `negate`. Another branch of `any` can still pass. Failed conditions reject instant applications and suspend lasting effects. A missing scaling input suspends the entire effect, including its other operations. The timer continues and the instance retains its stack reservation. An existing stat at its base value of 1 is valid.
- **Updates.** Application and preview read immediately. A change to `stats` starts a one-second window on the unpaused clock. Each affected recipient reads each requested stat once when the window closes. Only changed inputs trigger updates. A chain of effects can take another window per link. The server polling switch and watched attribute deferral list do not control this source.
- **Cycles.** An effect cannot read a stat it also writes, including `maxhealthExtraPoints` through maximum HP bonuses. Validation checks both keys and nested conditions. Indirect loops across enabled effects on the same recipient suppress all members until the loop breaks. This includes temporarily inactive branches and reserved effects. Check `/aura cycles` for groups. Aura cannot infer hidden dependencies inside third-party code.

#### Power scaling

Set `scaling.exponent` to a positive finite JSON number. Omit it or use `1` for linear scaling. Values below 1 give more strength early in the range. Values above 1 concentrate the bonus near `fullEffectAt`. The same rule works with reversed endpoints. Missing or invalid inputs still contribute zero strength. Conditions use the original input.

| Progress from zero to full effect | Exponent 0.5 | Exponent 1 | Exponent 2 | Exponent 3 |
|---:|---:|---:|---:|---:|
| 0% | 0% | 0% | 0% | 0% |
| 25% | 50% | 25% | 6.25% | 1.56% |
| 50% | 70.71% | 50% | 25% | 12.5% |
| 75% | 86.60% | 75% | 56.25% | 42.19% |
| 100% | 100% | 100% | 100% | 100% |

[Low Health Fury](../examples/specs/low-health-fury.json) uses this scaling object for a maximum melee damage bonus of 50%. At half health the player gains 12.5% melee damage. At one quarter health the bonus reaches 28.125%.

```json
{
  "source": "watchedAttribute",
  "key": "health.currenthealth",
  "relativeTo": "health.maxhealth",
  "zeroEffectAt": 1,
  "fullEffectAt": 0,
  "exponent": 2
}
```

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

**Polling-based.** The [server switch](Server.md#server-polling-switch) controls altitude operations. Movement can take up to one two-second sampling interval to register under normal server operation. The scheduler skips missed samples, unchanged block heights and redundant stat writes. Disabled and suppressed effects release their place in the shared check. Player death suspends altitude checks until respawn. Unloading the recipient cancels the check.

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

Providers can register a [combat action](ProviderEvents.md#read-the-same-context-from-a-json-reaction) with the full event context. Custom [entity and block presentations](ProviderEvents.md#register-custom-client-presentations) have their own registry and may run without gameplay operations.

Providers can also register [operations on the stack or block entity itself](HostOperations.md). [Tool yield](../examples/specs/tool-yield.json) combines a custom `IAuraItemOperation` with `aura:modifyItemStat`. [Station speed](../examples/specs/station-speed.json) uses `IAuraBlockOperation` with `"target": "block"`. Both require the [example provider types](../examples/HostOperations.cs). Their names are examples, outside the built-in catalog.

[Flat healing](../examples/specs/heal.json) uses `example:restoreHealth` with `amount: 7`. This example requires a provider to register its own operation. The [test provider](../tests/SpecTests.cs) records the requested amount for verification. For standard healing use the [built-in health operations](#health).

## Vanilla attribute reference

Use these case-sensitive paths as `key` in [conditions](#condition-groups) or [scaling](#scaling). Copy the path exactly, including capital letters. The `source` selects the tree. For example, use `health.currenthealth` without a `WatchedAttributes.` prefix.

| JSON source | Vanilla tree | When Aura reads changes |
|---|---|---|
| `watchedAttribute` | `Entity.WatchedAttributes` | A lasting effect listens to the top-level watched key. Nested writes must mark that key dirty. |
| [`collectibleAttribute`](#collectible-attributes) | `ItemStack.Collectible.Attributes` | Static JSON shared by stacks of this collectible. See [attribute comparisons](#attribute-comparisons). |
| `stackAttribute` | `ItemStack.Attributes` | Item modifiers read on use. A consumed effect samples once. A linked effect refreshes on slot changes or `aura.NotifyAttributeChanged(slot)`. |
| `entityAttribute` | `Entity.Attributes` | Private entity changes have no automatic listener. Call `aura.NotifyAttributeChanged(entity, key)` for a live update. |

**Reading numbers.** Aura accepts stored integers, longs, floats and doubles. A missing, nonnumeric or nonfinite value fails the condition and gives zero scaling strength. Vanilla getters sometimes supply defaults that are absent from the tree. A missing key therefore fails even a `"max": 0` check. See [Aura’s numeric reader](../src/Scaling/NumericInput.cs).

**Reading fractions.** Set `relativeTo` to a positive numeric path in the same tree. A quotient of `0.25` means 25%. The named `healthPercent` and `saturationPercent` conditions use 0–100 instead. A stored timestamp is an absolute reading. Aura does not subtract it from the current calendar time.

The tables cover gameplay values written by vanilla behaviors. Availability depends on the entity, item, installed behaviors and whether the value has been initialized. Source links use the published 1.22.7 reference for the 1.22.8 baseline. Internal keys can change between versions. This is a practical reference, not a registry of every runtime key.

### Watched attributes

These keys describe known vanilla storage paths. They are also candidates for [instant watched attribute writes](#modify-watched-attribute) when a matching numeric or boolean value exists. Some are internal bookkeeping. Check the owning behavior before writing. **A direct write can be difficult to reverse and Aura never rolls it back.**

Use `"source": "watchedAttribute"`. This condition passes at or below 25% of the recipient’s oxygen capacity.

```json
{ "source": "watchedAttribute", "key": "oxygen.currentoxygen", "relativeTo": "oxygen.maxoxygen", "max": 0.25 }
```

#### Automatic watched attribute limits

`aura:modifyWatchedAttribute` clamps the final result **after magnitude resistance** for these exact paths. All lower bounds are zero. The registered type is float except for `temporalStability` (double). Other paths retain the normal type and overflow checks without extra limits. This registry applies only to Aura writes.

| Watched path | Inclusive upper bound |
| --- | --- |
| `intoxication` | 1.1 |
| `psychedelic` | 2 |
| `wetness`, `freezingEffectStrength`, `temporalStability` | 1 |
| `health.currenthealth` | `health.maxhealth` |
| `oxygen.currentoxygen` | `oxygen.maxoxygen` |
| `hunger.currentsaturation`, `hunger.fruitLevel`, `hunger.vegetableLevel`, `hunger.grainLevel`, `hunger.proteinLevel`, `hunger.dairyLevel` | `hunger.maxsaturation` |

Aura reads the recipient’s current maximum at each write. Missing, mistyped, negative or nonfinite maxima reject the write. A clamped result equal to the old value leaves the charge intact and sends no notification. For example, the [protein dose](../examples/specs/protein-dose.json) adds only 30 at 1470 of 1500 and consumes one charge. A second dose at 1500 consumes none.

```json
{ "type": "aura:modifyWatchedAttribute", "key": "intoxication", "operation": "add", "value": -0.5 }
```

With no resistance, this reduces 0.2 to zero. It has no effect on a sober player.

#### Health, hunger and nutrition

| Key | Stored value | Vanilla source |
|---|---|---|
| `generation` | Breeding generation. Use the named `generation` condition to treat missing values as wild (0). | [Breeding](https://github.com/anegostudios/vsessentialsmod/blob/master/Entity/Behavior/BehaviorMultiply.cs) |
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

The tables give examples from the Survival `itemtypes` and `blocktypes` assets shipped with **1.22.8** and **1.23.0-pre.4**. They are a lookup guide, not a closed list. Mods can add keys, patch values or remove them. Check the resolved variant. For example, a bow's `damageByType` becomes `damage` on the collectible. See [CollectibleObject.Attributes in 1.22](https://github.com/anegostudios/vsapi/blob/63d33f7001/Common/Collectible/Collectible.cs#L163-L165), [1.23 pre.4](https://github.com/anegostudios/vsapi/blob/d0919cfa0a/Common/Collectible/Collectible.cs#L171-L173) and [Aura's path reader](../src/Scaling/NumericInput.cs).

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
