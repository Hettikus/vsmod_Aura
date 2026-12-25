# Aura visuals and sound

Aura supports `presentation.onCast`, `presentation.onTrigger` and [`presentation.whileActive`](#continuous-presentations) alongside `operations`. Each entry is a **layer**. A cast can combine 1–8 layers, including several of the same type.

[Screen effects](#screen-effects) · [Particles](#particles) · [Sound](#sound) · [Audience and range](#audience-and-range) · [Settings and troubleshooting](#settings-and-troubleshooting)

For [hit deflection](EffectTypes.md#hit-deflection), `presentation.onTrigger` accepts the same layers and audience rules as `onCast`. It plays once on a successful deflection, including the last charge. Failed rolls and blocked hits are silent. See [arrow catch](../examples/specs/arrow-catch.json).

## A complete cast

This example restores 4 HP. The recipient sees green edges fade away. At the default server range, players within 50 blocks see a rising ring and those within 25 blocks can hear the splash. The only external asset is a vanilla sound.

```json
{
  "code": "example:healing-splash",
  "operations": [
    { "type": "aura:modifyHealth", "value": 4 }
  ],
  "presentation": {
    "onCast": [
      {
        "type": "aura:vignette",
        "color": "#45E894",
        "opacity": 0.5,
        "fadeIn": 0.12,
        "hold": 0.25,
        "fadeOut": 0.9
      },
      {
        "type": "aura:particles",
        "model": "quad",
        "shape": "ring",
        "position": "feet",
        "quantity": [40, 64],
        "radius": [0.7, 0.9],
        "offset": { "y": [0.2, 0.6] },
        "velocity": { "y": 0.8 },
        "color": "#98FFC5",
        "lifetime": 1.5
      },
      {
        "type": "aura:sound",
        "sound": "game:sounds/effect/water-pour",
        "volume": 0.8,
        "pitch": [0.95, 1.05],
        "rangeMultiplier": 0.5
      }
    ]
  }
}
```

Cast layer examples below are individual objects. Insert each one inside the `onCast` array. Use the [developer guide](DEVELOPERS.md) to apply the complete specification from a provider mod.

### When it plays

| Event | Plays once? |
| --- | --- |
| Successful instant operation, including an applied stored dose | Yes |
| Active direct application of a timed or permanent effect | Yes |
| Accepted active stack or refresh through reapplication | Yes |
| Rejection, immunity or suppression at application | No |
| Talent grant, equipment link or later activation after suppression | No |
| Periodic pulse, timer edit, restoration or removal | No |

A cast signals that Aura accepted the application. For example, an accepted heal can play even if the player already has full health. A stored item can deliver an entity effect with a presentation. Item-only modifiers can use continuous tool particles and [item appearance](#item-appearance).

Cast layers use the recipient as their origin. The server selects listeners at cast time. The client handles rendering and playback. A long gameplay duration does not extend or repeat the presentation.

## Continuous presentations

Use `presentation.whileActive` on a lasting effect. It accepts 1–8 layers independently of `onCast`. The [active halo](../examples/specs/active-halo.json) combines a single flash, a private vignette and a public ring. Conditions, stacking, immunity and expiration control activation. An unchanged refresh continues playback. Suppression stops new emissions and loops. Existing particles and one-shot sounds finish naturally. A resumed layer starts again.

| Layer | Continuous behavior |
| --- | --- |
| Screen | Use the screen types below with `opacity` and optional `fadeIn`. Omit `hold`, `fadeOut` and `interval`. The screen clears when the effect stops. |
| Particles | `quantity` per batch every `interval` seconds, 0.05–60, default 0.25. For `twinStreams` the default is 0.05 with quantity per side. For `plane` each batch launches together. Omit `duration` and fixed cast attachments. |
| Sound | Omit `interval` for a positional loop following the recipient. Supply 0.05–60 seconds for repeated one-shots. Omit `delay`. Each listener samples variants, volume and pitch locally. |

```json
{
  "presentation": {
    "whileActive": [
      { "type": "aura:sound", "sound": "mymod:sounds/ward", "volume": 0.3 },
      { "type": "aura:particles", "shape": "ring", "interval": 0.25, "quantity": 3 }
    ]
  }
}
```

Aura sends self layers in the private HUD snapshot. Public entity layers use the `aura:activeVisuals` watched attribute so observers entering tracking range can start playback. Only the presentation parameters are published. Clients enforce audience and distance at playback. Item layers use the synchronized stack and its active modifier selection. There is no per-emission server timer.

### Tool anchors

Store [dripping-spear.json](../examples/specs/dripping-spear.json) on an item as a lasting item modifier. The example adds 2 attack power for 60 seconds and drips orange cubes from the blade. The particles are cosmetic. The vanilla generic copper, tin bronze, bismuth bronze, black bronze, iron, meteoric iron and steel spears have [tip and blade mappings](../assets/aura/config/auramodels/spears.json).

Place additional mappings in `assets/<domain>/config/auramodels/*.json`. Use exact item codes and case-sensitive element names. Aura loads its own files first, followed by other files in ordinal asset order. A later valid definition replaces the same anchor. A compatibility mod can provide a new file or patch an existing JSON mapping.

```json
{
  "mymod:spear-iron": {
    "anchors": {
      "blade": { "elements": ["Blade", "Point"], "excludeFaces": ["Point.west"] },
      "tip": { "element": "Point", "offset": { "y": 0.25 } },
      "rune": { "attachmentPoint": "Rune" }
    }
  }
}
```

Aura caches the static base shape and nested transforms at level initialization and texture reload. A native point or an invisible marker can supply a center. Mapping `offset` adjusts the center in model units (16 per block) along model axes. Missing anchors skip the emitter. Surface sampling skips disabled and zero-area faces. It cannot infer intersections or texture transparency. Exclude internal faces with `element.face` or exclude a face name across all selected elements.

| Tool particle field | Meaning |
| --- | --- |
| `attachment`, `anchor` | Use `"item"` and the logical anchor name. Omit `shape` or use `point`. Omit `position`. |
| `distribution` | `center` uses the average of selected centers. `volume` chooses a cuboid uniformly and a random point inside it. `surface` samples faces by area. `face` requires a face selector. |
| `face` | Optional on `surface`. Choose `up`, `down`, `north`, `south`, `east` or `west`. |
| `faceSpace` | `local` selects the named cuboid face. `world` weights faces by area projected toward the requested direction at emission. A downward drip changes faces during a swing. |
| `velocitySpace` | `world` (default) or `local` for the supplied `velocity` vector. `normal` launches outward from a surface with `speed` 0–20 plus optional world velocity. Particle `offset` remains in world blocks. |

The tool particle path targets static held meshes in either hand. It follows movement and swings through the held-item matrix. Separate animated meshes, custom renderers, dropped tools, projectiles and inventory thumbnails are outside this path. Item-only effects accept anchored particles and appearance layers. Apply screen layers and sounds to the recipient through an entity effect.

### Item appearance

Use `aura:itemAppearance` in `presentation.whileActive` on a lasting item modifier. The [gilded spear](../examples/specs/gilded-spear.json) adds 2 attack power for 60 seconds. Its blade uses the vanilla gold texture and the tip glows more strongly. Remove `texture` to keep the original material.

```json
{
  "type": "aura:itemAppearance",
  "anchor": "blade",
  "texture": "game:textures/block/metal/ingot/gold.png",
  "glow": 150,
  "uvMode": "preserve",
  "priority": 1
}
```

Supply at least one of `texture` and `glow`. The client resolves each eligible face independently.

| Field | Behavior |
| --- | --- |
| `anchor` | Optional [logical anchor](#tool-anchors). Omit to target the entire item. Named anchors respect `excludeFaces`. Missing anchors and point-only markers have no eligible surfaces. |
| `faces` | Optional nonempty array of local cuboid sides such as `["north","south"]`. Also accepts `east`, `west`, `up` and `down`. Disabled and absent faces always stay untouched. |
| `texture` | Namespaced PNG path. This replaces the underlying pixels, so transparent areas can create holes. If the winning texture cannot load, Aura keeps the original texture and logs a client warning. |
| `uvMode` | Defaults to `preserve`, the only accepted mode. Retains UV coordinates, rotation and logical texture dimensions. |
| `glow` | Integer 0–255. The highest value across the original face and all applicable layers wins. Native glow brightens the surface without illuminating nearby blocks. Bloom and environment can affect its appearance. |
| `priority` | Integer, default 0. Higher texture priority wins. Ties favor the later item application, then the later layer within one application. Glow-only layers leave texture priority unchanged. |

Aura selects the variant during standard static item rendering in hands, inventory and dropped stacks. Custom meshes, separately animated models, voxelized textures, composite overlays, alternates, shape-level offsets or scaling, racks and armor stands are outside this path. Suppression, expiration or disabling continuous effects restores the normal appearance. The particle budget and LOD sliders have no effect on appearance. The client shares up to 128 mesh variants and frees them on texture reload or world exit.

### Hiding the HUD

World particles and active sounds continue when you hide the HUD. Status bars and fullscreen layers stay hidden. Their timers continue on the unpaused client clock, so showing the HUD again does not replay a missed effect. Use the IMM controls to disable particles separately.

In standard first person, Vintage Story hides your hands together with the HUD. For static tools Aura uses the current hand animation and item transform to emit from an invisible tool. This fallback uses the world camera projection. Positions can shift when the hand field of view differs from the camera field of view.

### Continuous limits

Clients prioritize the local player and then closer sources. Each frame allows 32 continuous particle emitters, 12 screen layers and eight sound layers. The particle slider sets a separate one-second budget. A conservative live limit of twice that budget counts each batch until its maximum lifetime. Missed or over-budget emissions are skipped.

With the default LOD start of 8 blocks, emission runs at full frequency below 8, half from 8, one quarter from 16, one eighth from 24 and stops at 32. The server's `NearbyRange` multiplied by the layer's `rangeMultiplier` also limits remote playback. LOD only changes particle frequency.

## Screen effects

Only the affected player sees screen layers. They draw in array order, with later layers over earlier ones. They do not accept `audience` or `rangeMultiplier`.

| Type | Appearance | Example use |
| --- | --- | --- |
| `aura:tint` | Uniform color over the screen | Brief underwater tint |
| `aura:screenFlash` | Uniform tint with immediate onset by default | Short impact cue |
| `aura:vignette` | Tinted edges easing smoothly to a clear center | Poison, healing or a warning |
| `aura:frost` | Procedurally generated icy edges | Cold spell without temperature changes or camera shake |
| `aura:texture` | Provider-supplied PNG with optional tint | Runes, cracks or mist |

| Field | Default | Accepted values |
| --- | --- | --- |
| `color` | `#FFFFFF`, or `#C6E9FF` for frost | `#RRGGBB` or `#RRGGBBAA` |
| `opacity` | 0.35 | 0–1, multiplied by color alpha and any texture alpha |
| `fadeIn` | 0.15, or 0 for flash | 0–10 seconds to reach full configured opacity |
| `hold` | 0.15 | 0–10 seconds at full configured opacity |
| `fadeOut` | 0.6 | 0–10 seconds to disappear |
| `texture` | Required for `aura:texture` only | Lowercase namespaced PNG path including `.png` |
| `fit` | `cover` | Texture only. Choose `cover`, `contain` or `stretch`. |

The three timing fields must add up to more than zero. Fades are linear in unpaused client time. The vignette's soft transition toward the center is spatial and independent of these times. Use low opacity and avoid repeated flashes.

```json
{ "type": "aura:tint", "color": "#24689D", "opacity": 0.18, "hold": 1, "fadeOut": 1.5 }
```

```json
{ "type": "aura:screenFlash", "color": "#FFE3A0", "opacity": 0.2, "hold": 0, "fadeOut": 0.3 }
```

```json
{ "type": "aura:frost", "opacity": 0.8, "fadeIn": 0.25, "hold": 0.5, "fadeOut": 1.25 }
```

### Preparing overlay textures

```json
{ "type": "aura:texture", "texture": "example:textures/effects/mist.png", "fit": "cover", "opacity": 0.6 }
```

Ship this file at `assets/example/textures/effects/mist.png`. Use RGBA PNG with transparent areas where the world should show through. The 64 px HUD icon guideline does not apply. Start with 1920×1080 for soft art or 2560×1440 for fine detail. Other image sizes also work.

| Fit | What happens when the screen has a different aspect ratio |
| --- | --- |
| `cover` | Keeps proportions, fills the screen and crops equally from opposite edges. Good for mist. |
| `contain` | Keeps proportions and shows the complete image. The scene remains visible in any unused space. Good for symbols. |
| `stretch` | Scales each axis separately to reach every edge. Good for soft borders. Circles can become ovals. |

For a 16:9 image using `cover`, a 4:3 screen shows the middle 75% of the width. A 32:9 screen shows the middle 50% of the height. Keep essential artwork inside the central 70% of the width and 50% of the height to accommodate both.

## Particles

Use `"type": "aura:particles"`. A `quad` is a flat, camera-facing square in the world. A `cube` is three-dimensional. Both support every pattern.

### Patterns

| `shape` | Initial placement | Built-in movement |
| --- | --- | --- |
| `point` | One origin | None |
| `box` | Random points inside a cube with half-width `radius` | None |
| `sphere` | Random points throughout a sphere | None |
| `ring` | Even angles around a horizontal circle | None |
| `spiral` | Two turns rising one recipient height from the chosen origin | None |
| `burst` | Spherical shell at `radius`, or the origin if omitted | Radially outward in **3D**, including up and down |
| `implosion` | Random directions on a spherical shell | Radially inward toward the center |
| `plane` | Uniform random points on a rectangle | [Parallel launch over a configurable interval](#directional-plane) |
| `twinStreams` | Two opposite points rotating around a vertical axis | Emits descending particles every 50 ms during a short warm-up |

Except for `plane` and `twinStreams`, all particles spawn together. A spiral traces a shape at spawn and does not orbit. An implosion can pass through the center. A ring has no automatic expansion. Set `velocity.y` to lift it or `offset.y` to change its starting height.

### Particle fields

A **range** accepts a single number or an ordered pair such as `[0.2, 0.6]`. The client rolls quantity once per layer, or once per paired emission for `twinStreams`. For single bursts each particle gets its own radius, offsets, velocity components, size and lifetime. Different observers can see different samples.

| Field | Default | Values and behavior |
| --- | --- | --- |
| `model` | `quad` | `quad` or `cube` |
| `shape` | `burst` | Any pattern above |
| `position` | `center` | `feet` and `ground` use the entity base without a terrain search. `center` uses 50% of selection box height, `head` 90%, and `body` a random height per particle. |
| `quantity` | 20 | Integer or inclusive integer pair, 1–128 |
| `radius` | 0 for burst, 0.45 otherwise | Range, 0–8 blocks. Burst, ring, spiral and implosion use the sampled distance. Box and sphere use it as their outer extent. Point ignores it. Plane uses width and height instead. |
| `offset` | Zero on all axes | Object with optional `x`, `y`, `z`. Each accepts a range from −8 to 8 blocks along world axes. |
| `velocity` | Zero on all axes | Same object format. Each axis accepts a range from −20 to 20, added to any radial movement. |
| `speed` | 1 | Fixed 0–20. Radial speed for burst and implosion. Plane accepts a range. See below for streams. |
| `gravity` | 0 | −10 to 10. Positive pulls down. |
| `windInfluence` | 0 | 0–1 |
| `terrainCollision` | `false` | Boolean. Enable collision with terrain. |
| `color` | `#FFFFFF` | One `#RRGGBB` or `#RRGGBBAA` color per layer. Keep red first. Aura converts to the game’s BGRA particle format internally. Combine layers for multiple colors. |
| `glow` | 0 | Integer 0–255. Brightens particles without lighting the world. |
| `size` | 0.3 | Range, 0.01–8 |
| `sizeChange` | 0 | Fixed −10 to 10. Negative shrinks, positive grows. |
| `lifetime` | 0.7 | Range, 0.01–10 seconds |
| `fadeOut` | `true` | Boolean. Fade over the particle's lifetime. Screen layers use a number here instead. |
| `audience`, `rangeMultiplier` | `nearby`, 1 | See [audience and range](#audience-and-range). |

### Directional plane

[Rising sparks](../examples/specs/plane-cast.json) launches 48 quads upward over 1.5 seconds from a horizontal rectangle just above the recipient’s feet. To launch from a moving hand instead, use this layer in `presentation.onCast`. The plane stays horizontal while the sparks fly diagonally.

```json
{
  "type": "aura:particles",
  "shape": "plane",
  "model": "quad",
  "attachmentPoint": "RightHand",
  "offset": { "y": 0.05 },
  "width": 0.3,
  "height": 0.2,
  "direction": { "x": 1, "y": 1 },
  "normal": { "y": 1 },
  "speed": [1, 2],
  "duration": 0.8,
  "quantity": 24,
  "lifetime": 0.6
}
```

| Field | Default | Behavior |
| --- | --- | --- |
| `width`, `height` | 1 each | Full side lengths in blocks, 0.01–64 each. A horizontal plane spans X and Z respectively. Omit `radius`. |
| `direction` | `{"y":1}` | Travel direction. Aura normalizes vectors. Omitted axes are zero and at least one component must be nonzero. |
| `normal` | Same as `direction` | The plane is perpendicular to this vector. Omit it for straight outward emission. |
| `speed` | 1 | Launch speed along the direction, 0–20 or a range sampled per particle. Omit additive `velocity` for parallel launches. |
| `duration` | 1 | Seconds from first to last spawn, 0–60. Zero emits everything immediately. Each particle has its own `lifetime`. |
| `quantity` | 20 | Total count, 1–128 or an inclusive range rolled once. Spawns are evenly spaced in time, subject to frame timing. A single particle spawns immediately. |
| `attachment` | `recipient` | Follow the recipient during emission. Use `"cast"` to freeze the origin at the original cast location. |
| `attachmentPoint` | Omitted | Case-sensitive native body attachment name on the recipient’s model. Use in place of `position` with `recipient` only. If the entity or requested pose is unavailable, emission stops. |

Only the center follows the attachment. Orientation, direction and offset use world axes. Aura samples ranged offsets and the random height for `position: "body"` once per plane. Particles already in flight move independently. Clients keep the newest 12 plane layers and share the cast particle budget across patterns. The server sends one cast event.

### Translocator warm-up

```json
{ "type": "aura:particles", "shape": "twinStreams" }
```

This layer recreates the [static translocator warm-up](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9/BlockEntity/BEStaticTranslocator.cs#L227-L262). Two emitters orbit opposite each other. Seen from the side they trace crossing sine waves. Each pulse sends particles down and slightly inward. Previously emitted particles continue on their own paths. The effect stays at the cast location and performs no teleportation. See [translocator-streams.json](../examples/specs/translocator-streams.json) for a complete example.

| Field | Default for `twinStreams` | Behavior |
| --- | --- | --- |
| `duration` | 4.4 | Seconds of emission, 0.05–30. Independent of the gameplay duration. |
| `angularSpeed` | 5 | Radians per second, −40 to 40. Negative reverses the orbit and zero holds it still. |
| `position`, `offset` | `feet`, `{"y":[1.9,2.1]}` | The pair shares one origin per pulse. Supplying an offset object replaces the default offset. |
| `radius` | 0.35 | Distance from the axis in blocks, sampled once per pair. |
| `quantity` | 3 | Particles per side per pulse. The pair shares a single count roll. |
| `speed`, `velocity` | 0.175, `{"y":[-1.5,-1]}` | Inward speed plus directional velocity. Supplying a velocity object replaces the default descent. |
| `model`, `color`, `size` | `quad`, `#35DDAC32`, `[0.1,0.2]` | Small translucent quads using the vanilla packed particle color. |
| `lifetime`, `fadeOut` | `[0.035,0.535]`, `false` | Seconds per particle. Opacity increases during descent by default. Set `fadeOut` to true for a fade instead. |

At 20 pulses per second the default pair uses 120 particles per second. Clients retain up to 12 stream layers, skip missed pulses and share the regular particle budget. The server sends only the initial cast. A `burst` in the same cast starts immediately. For a departure burst at the end, have the provider apply a separate effect at departure.

### Starting a burst outside the wearer

```json
{
  "type": "aura:particles",
  "shape": "burst",
  "position": "center",
  "radius": [1.1, 1.3],
  "speed": 1.5,
  "quantity": 32,
  "color": "#CAF4FF"
}
```

Each particle starts 1.1–1.3 blocks from the recipient's center and flies outward along that same direction. Use `"radius": 1.1` for one thin shell, as in the [frost cast](../examples/specs/frost-cast.json). Omit `radius` or set it to zero to start at the origin. Changing the starting radius leaves speed and lifetime unchanged.

The shell extends above and below the origin. Choose its minimum radius to clear the model in every direction. A larger radius can put the lowest particles below ground. Aura measures from the chosen origin, including any offset, without checking the character mesh or terrain.

### Tuning a ring

Start with the [golden ring](../examples/specs/golden-ring.json). Raise `quantity` for a denser circle. Doubling both radius and count roughly preserves spacing. Use a fixed `radius` for a thin circle or `[0.7, 0.9]` for a band 0.2 blocks thick. Keep X and Z offsets at zero to preserve the band. Set `position` to `feet` and `offset.y` to `[0.2, 0.6]` for a band around the ankles. Using `body` would also randomize the base height.

### Falling embers

This layer scatters glowing cubes around the recipient's midsection. The negative vertical velocity starts them moving downward. Gravity accelerates them as they fall.

```json
{
  "type": "aura:particles",
  "model": "cube",
  "shape": "point",
  "position": "center",
  "quantity": [12, 20],
  "offset": { "x": [-0.3, 0.3], "y": [0, 0.2], "z": [-0.3, 0.3] },
  "velocity": { "y": [-0.5, -0.1] },
  "gravity": 0.7,
  "terrainCollision": true,
  "size": [0.08, 0.15],
  "color": "#FF6900",
  "glow": 255,
  "lifetime": [0.4, 0.9]
}
```

## Sound

Use `aura:sound` for one positional playback of a complete OGG file. For a custom asset at `assets/example/sounds/effect/healing.ogg`, write `example:sounds/effect/healing`. Use lowercase namespaced paths and **omit the file extension**. Use OGG Vorbis for provider assets.

```json
{
  "type": "aura:sound",
  "sound": ["game:sounds/effect/water-fill", "game:sounds/effect/water-pour"],
  "volume": [0.7, 0.9],
  "pitch": [0.95, 1.05],
  "position": "head",
  "delay": 0.1,
  "audience": "nearby",
  "rangeMultiplier": 0.5
}
```

| Field | Default | Accepted values |
| --- | --- | --- |
| `sound` | Required | One path or a nonempty array. An array selects one variant. Use separate layers to play multiple sounds. |
| `volume` | 1 | Number or ordered pair, 0–1 |
| `pitch` | 1 | Number or ordered pair, 0.1–4. A value of 1 preserves the original pitch. |
| `position` | `center` | `feet`, `center` or `head` at 0%, 50% or 90% of the recipient's selection box height |
| `delay` | 0 | 0–60 seconds after the client receives the cast. Playback starts at the beginning of the file. |
| `audience`, `rangeMultiplier` | `nearby`, 1 | See [audience and range](#audience-and-range). |

The server chooses the variant, volume and pitch once per layer. All listeners receive the same choices. Each client applies its own volume preference and vanilla audio settings. Delayed sounds remain at the original cast location. Leaving the world cancels pending sounds.

## Audience and range

These settings apply separately to each particle or sound layer. The recipient is the entity receiving the gameplay effect, which may be different from the caster.

| `audience` | Recipients |
| --- | --- |
| `nearby` | The affected player, if any, plus players within range in the same dimension |
| `self` | Only the affected player. A creature target has no self client. |
| `others` | Nearby players excluding the affected player |

**Effective range in blocks = server `NearbyRange` × layer `rangeMultiplier`.** The multiplier accepts 0.01–10. Distance is measured in 3D at cast time and includes the boundary. For sounds this also sets vanilla attenuation, so volume falls to roughly 1% at that distance. Particle `radius` controls geometry independently of audience range.

| Multiplier | 50-block baseline | 100-block baseline |
| --- | ---: | ---: |
| 0.5 | 25 | 50 |
| 1 | 50 | 100 |
| 1.5 | 75 | 150 |

The [splash example](../examples/specs/splash-cast.json) uses 0.5 for sound and 1.5 for particles. At the default baseline, an observer 40 blocks away sees the particles and receives no sound.

## Settings and troubleshooting

In Integrated Mod Manager (IMM), open **Visuals and sound** for client controls and **Effect processing** for the server’s nearby range. The server file is `ModConfig/aura-server.json`. Client settings are in `ModConfig/aura-hud.json`.

| Setting | Side | Default | Control |
| --- | --- | --- | --- |
| `NearbyRange` | Server | 50 | 1–256 blocks, controls casts and continuous range |
| `EnableContinuousEffects` | Client | `true` | All continuous playback, independent of gameplay and casts |
| `ContinuousParticleBudget` | Client | 256 | 0–2048 particles per second in steps of 16 |
| `ParticleLodStart` | Client | 8 | 1–128 blocks to the first frequency reduction |
| `ShowScreenEffects` | Client | `true` | Screen overlays, including custom textures |
| `ShowCastParticles` | Client | `true` | World particle bursts |
| `SoundVolume` | Client | 100 | 0–100%. Zero mutes all Aura sounds. |

- **No overlay** — Check the affected player's screen settings and HUD visibility. The client retains the newest 12 screen layers. A missing PNG skips its layer.
- **Too few particles** — Each client accepts up to 256 cast particles per one-second budget window across all casts. Later layers can be reduced or skipped.
- **No sound** — Check range, audience, volume and the OGG path. Aura warns once per missing sound path per world session in `client-main.log`. The server does not check files.
- **Rejected specification** — Check spelling, field types, ordered ranges and the eight-layer limit. Unknown fields fail validation. A missing asset during playback does not undo a successful gameplay effect.

See the [frost cast](../examples/specs/frost-cast.json) for a timed gameplay effect with a short presentation and the [effect reference](EffectTypes.md) for available operations.
