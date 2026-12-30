# Aura visuals and sound

For custom `whileActive` layers on entities and placed blocks, see [provider-defined presentations](ProviderEvents.md#register-custom-client-presentations). The guide covers registration, audiences, elapsed time, rendering resources and cleanup.

Aura supports `presentation.onCast`, `presentation.onTrigger` and [`presentation.whileActive`](#continuous-presentations) alongside `operations`. Each entry is a **layer**. A cast can combine 1–8 layers, including several of the same type.

[Creature highlights](#creature-highlights) · [Character animations](#character-animations) · [Placed blocks](#placed-blocks) · [Screen effects](#screen-effects) · [Fullscreen shaders](#fullscreen-shaders) · [Particles](#particles) · [Sound](#sound) · [Audience and range](#audience-and-range) · [Settings and troubleshooting](#settings-and-troubleshooting)

For [hit deflection](EffectTypes.md#hit-deflection), `presentation.onTrigger` accepts the same layers and audience rules as `onCast`. It plays once on a successful deflection, including the last charge. Failed rolls and blocked hits are silent. See [arrow catch](../examples/specs/arrow-catch.json).

For selective invisibility, add [`aura:hidePlayerShape`](EffectTypes.md#player-visibility) to `operations`. The [ghost armor example](../examples/specs/ghost-armor.json) keeps armor visible on a hidden player. Add `map` to the parts list to hide the vanilla map marker and hover name. The [map example](../examples/specs/hide-map.json) leaves the model visible. Visibility applies to observers even when continuous particles and sounds are disabled.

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

## Player voices

To hear a phrase while editing, open **Visuals** in the [Designer with voice preview](../designer/README.md#preview-a-player-voice) and press **Play**. The instrument, character pitch and preview volume are local listening controls. Use the layer’s `pitch`, `volume` and `speed` fields to change playback in the game.

`aura:voice` uses the recipient’s current instrument and pitch. Choose one vanilla `response` or supply `notes`. A voice can play in `onCast`, `onTrigger` or on a `whileActive` interval. The speaker must be a loaded player with a standard single-sample voice. Other recipients skip the voice and still receive the other layers. Use [sound](#sound) for a fixed OGG or an animation sound cue.

```json
{ "type": "aura:voice", "response": "Laugh", "pitchVariation": 0.04 }
```

The supported names are `Meet`, `Idle`, `IdleShort`, `Hurt`, `Hurt2`, `Smallhurt`, `Death`, `Purchase`, `Complain`, `Goodbye`, `Laugh`, `Thrust` and `Shrug`. The [laughter example](../examples/specs/voice-laugh.json) also plays a private response every ten seconds. Aura reproduces the vanilla response patterns in its own player. Normal speech continues independently. One server seed per event gives clients the same random choices. Playback begins on receipt, so network latency can shift the start time.

The [sigh example](../examples/specs/voice-sigh.json) uses two notes. Time is in seconds.

```json
{
  "type": "aura:voice",
  "delay": 0.2,
  "volume": 0.8,
  "notes": [
    { "duration": 0.15, "pitch": [0.8, 1.2], "volume": [0.3, 0.8] },
    { "duration": 0.65, "pitch": [1.2, 0.65], "volume": [0.8, 0.1],
      "vibrato": { "frequency": 5, "amplitude": 0.03 } }
  ]
}
```

| Layer field | Meaning |
| --- | --- |
| `response` or `notes` | Exactly one. Use the case-sensitive response name or 1–32 notes. |
| `pitch` | 0.1–4, default 1. Multiplies the player’s pitch and each note’s pitch. |
| `volume` | 0–1, default 1. Scales the voice before the client’s Aura sound volume. |
| `speed` | 0.1–4, default 1. At 2, note times and lengths halve. Delay and interval stay unchanged. |
| `pitchVariation` | 0–1, default 0. Each note gets a random factor within this fraction of 1. Both endpoints share the factor. |
| `delay` | 0–60 seconds for casts and triggers. Defaults to 0. |
| `interval` | Required for `whileActive`, 0.05–60 seconds. The first phrase waits one interval. Missed repetitions are skipped. Suppression and expiry cancel future repetitions. |
| `audience`, `rangeMultiplier` | Standard nearby, self or others audience. Range multiplier 0.01–10, default 1. |

Every note needs `duration` (0.01–10). An omitted `start` follows the preceding note’s end, starting at zero. An explicit `start` (0–60) sets an absolute offset in the phrase, allowing overlaps and pauses. The optional `pitch` (0.1–4) and `volume` (0–1) default to 1. A single value stays fixed. A pair glides linearly from the first value to the second, including downward glides. Optional `vibrato` adds a sine wave in pitch units with `frequency` (0.1–30 Hz, default 5) and `amplitude` (0–1, default 0). Final pitch stays within 0.1–4.

Custom notes repeat the instrument sample for the requested duration. Playback follows the speaker’s head and stops on unload, dimension change or mute. Periodic voices also respect the continuous effects switch. The client limits queued phrases and simultaneous notes to 32 each. It skips missed notes after long frames. There is no persistent voice state.

## Character animations

Use `aura:animation` on an entity presentation. It plays an animation the recipient’s model already supports. The [rage example](../examples/specs/animation-rage.json) starts a gesture with a stag roar and schedules a cough every five seconds. The [test provider](AuraTestProvider.md#try-a-single-preset) includes the same example.

Choose how broadly a sound should apply.

| Desired behavior | Where to define it |
|---|---|
| Give every use of a gesture a sound | Patch the entity’s existing `client.animations` entry with vanilla `animationSounds`. This also affects uses outside Aura. |
| Keep the original and provide a voiced variant | Add an entity animation entry with a unique `code` such as `mymod-poison-cough` and reuse `animation: "cough"`. Copy the relevant blend weights and first-person variant. Put vanilla `animationSounds` on the new definition. Reference the new **code** from Aura. |
| Give the gesture a different sound for each effect | Add `sounds` to the Aura layer. It replaces the embedded soundtrack on Aura’s private playback copy. Omitting `sounds` preserves the model’s own audio. |

Aura plays the clip directly. It never issues `/emote` or invokes that command’s extra voice responses. It leaves the original definition and shape keyframes untouched.

For example, a provider can append this definition to the player’s `client.animations` array with an asset patch. The `animation` field points to the existing shape clip. The code used in Aura is `mymod-poison-cough`. For matching first-person playback, add the corresponding `mymod-poison-cough-fp` entry referencing `cough-fp` and check its cue frame separately.

```json
{
  "code": "mymod-poison-cough",
  "animation": "cough",
  "animationSpeed": 1,
  "blendMode": "Add",
  "elementWeight": { "UpperArmR": 60, "LowerArmR": 60, "UpperTorso": 60 },
  "elementBlendMode": { "UpperArmR": "AddAverage", "LowerArmR": "AddAverage", "UpperTorso": "AddAverage" },
  "animationSounds": [{ "location": "mymod:sounds/poison-cough", "frame": 6 }]
}
```

In `onCast`, use `{"type":"aura:animation","animation":"mymod-poison-cough"}` to play that alias with its embedded sound. To change the original gesture globally, put the `animationSounds` array on the original definition instead. Check existing sound entries before replacing arrays owned by other mods.

### Playback modes

| Location | Mode | Timing |
|---|---|---|
| `onCast`, `onTrigger` | `once` | One attempt per qualifying cast or successful trigger. |
| `whileActive` with `interval` | `periodic` | First attempt after one interval in seconds (0.05–60). The server skips missed attempts. The next interval starts fresh after suppression, reapplication or reload. |
| `whileActive` without `interval` | `continuous` | Keep a looping animation or held pose while active. New observers start it locally. Suppression, removal and leaving range release the request. |

Omit `mode` to infer it from the table. Use a shape clip ending in `EaseOut` or `Stop` for one-shot and periodic gestures. Continuous layers require `Repeat` or `Hold`. Incompatible or missing clips are skipped with a client warning. The client continuous effects switch also covers periodic gestures. A one-shot already in progress can finish after the parent expires.

The following fragment uses two custom OGG files supplied by the provider. The cue at frame 6 follows the animation even when its speed changes.

```json
{
  "presentation": {
    "whileActive": [{
      "type": "aura:animation",
      "animation": "cough",
      "mode": "periodic",
      "interval": 10,
      "chance": 0.3,
      "speed": 1.15,
      "audience": "nearby",
      "sounds": [{
        "frame": 6,
        "sound": ["mymod:sounds/cough1", "mymod:sounds/cough2"],
        "volume": [0.7, 0.9],
        "pitch": [0.95, 1.05]
      }]
    }]
  }
}
```

For a custom looping clip, a complete layer could be `{"type":"aura:animation","animation":"mymod-shiver","mode":"continuous"}`.

| Layer field | Meaning |
|---|---|
| `animation` | Required entity animation configuration code, up to 128 characters. Use the base code. The local player can use a matching `-fp` or `-ifp` variant. |
| `speed` | Multiplier of configured playback speed, 0.1–4, default 1. |
| `chance` | Probability per attempt, 0–1, default 1. Omit for continuous playback. The same roll gates the gesture and its cues. |
| `skipWhileBusy` | Defaults to true. Clients skip an attempt during a hand action and pause requests for continuous gestures until hands are free. Observers can disagree briefly about a hand action. |
| `audience`, `rangeMultiplier` | [Standard visibility rules](#audience-and-range), default nearby and 1. The entity must be loaded on the client. |
| `sounds` | Optional list of 1–8 cues. Each requires `sound`, a path or list of paths without extension. |

A cue’s `frame` is a zero-based integer, default 0. Multiple cues can share a frame. Cues beyond the animation’s length never play. A repeated cycle replays its cues. An interrupt discards unreached cues. A cue uses the character’s position when it plays and accepts `head` (default), `body`, `center` or `feet` in `position`. Its optional `rangeMultiplier` controls attenuation within the animation’s audience. Use the existing [sound](#sound) parameters for volume and pitch. The server chooses variants and values once per attempt or continuous activation. Loop iterations reuse those choices. Client sound volume applies to Aura cues. Vanilla audio follows vanilla settings.

Use short cosmetic gestures. Avoid clips that other systems use to drive combat, death, sitting or item interactions. Vanilla tracks the underlying shape clip, so two aliases cannot play it independently. Aura leaves existing external playback alone. Simultaneous continuous requests share the first active playback until the final request disappears. The body and hands can blend differently on custom models. Missing animations do not cancel gameplay effects.

## Continuous presentations

Use `presentation.whileActive` on a lasting effect. It accepts 1–8 layers independently of `onCast`. The [active halo](../examples/specs/active-halo.json) combines a single flash, a private vignette and a public ring. Conditions, stacking, immunity and expiration control activation. Unchanged particle and ambient sound layers continue across refreshes. Suppression stops new emissions and loops. Existing particles and one-shot sounds finish naturally. A resumed layer starts again.

| Layer | Continuous behavior |
| --- | --- |
| [Animation](#character-animations) | Use an interval for periodic attempts or a looping or held clip for continuous playback. |
| [Creature highlights](#creature-highlights) | Outline or fill matching creatures for the viewer. |
| [Shader](#fullscreen-shaders) | Set a vanilla control or run a custom program for the active duration. |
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

Aura sends self layers in the private HUD snapshot. Public entity layers use the `aura:activeVisuals` watched attribute so observers entering tracking range can start playback. Only the presentation parameters are published. Clients enforce audience and distance at playback. Item layers use the synchronized stack and its active modifier selection. Particles and ambient sound loops run locally. Periodic character gestures use Aura’s server scheduler.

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

### Placed blocks

Use `"target": "block"` for a placed block's own effects. Attach [AuraStorage](AuraStorage.md#attach-storage-to-a-block) to the block entity. A single effect can change one cuboid's texture, give it vertex glow, emit particles and illuminate the surroundings. Use only the parts you need. See the [complete timed example](../examples/specs/block-forge.json).

In the block JSON, map an anchor to an element in the shape. This example starts a permanent glow on placement.

```json
{
  "entityClass": "Generic",
  "entityBehaviors": [
    {
      "name": "AuraStorage",
      "properties": {
        "anchors": { "core": { "element": "body/panel" } },
        "onPlaced": {
          "example:indicator": {
            "code": "example:indicator",
            "target": "block",
            "duration": { "type": "permanent" },
            "presentation": {
              "whileActive": [
                { "type": "aura:blockAppearance", "anchor": "core", "glow": 180 }
              ]
            }
          }
        }
      }
    }
  ]
}
```

Keep an existing block entity class. Use an exact element name or a slash-separated path from the shape root. The effect can use the path directly as its `anchor`. Aliases in `properties.anchors` accept the [tool mapping fields](#tool-anchors), including `elements` and `excludeFaces`. A native attachment point supplies a center for particles or light. Select cuboids for textures, glow or surface emission.

| Requested change | Configuration |
| --- | --- |
| Texture or vertex glow | Put `aura:blockAppearance` in `presentation.whileActive`. Omit `anchor` for the whole model. Use `texture`, `glow` (0–255), or both. Enabled faces keep their UVs. Optional `faces` uses local directions. Strongest glow wins, including original glow. Higher `priority` wins texture conflicts, with later layers winning ties. |
| Particles | Use `aura:particles` with `attachment: "block"`, a required `anchor` and optional `distribution` of `center`, `volume`, `surface` or `face`. Use `face: "up"` and `faceSpace: "world"` for upward-facing surfaces after rotation. Nearby clients share the continuous particle limits. |
| World lighting | Put [`aura:emitLight`](EffectTypes.md#emitted-light) in `operations`. The default cell is the controller. An optional `anchor` selects the cell containing the transformed anchor center. An offset cell must be a vanilla multiblock part pointing back to this controller. Light has block resolution even when the visible glow covers only one face. |

For a process controlled by a provider, omit `onPlaced`. Start the effect in the server's start handler and remove it in the stop handler. Here `spec` is an `EffectSpec` and `block` is the loaded `BlockEntity`.

```csharp
var storage = aura.Storage(block);
var result = storage.TryAdd("example:running", spec);
```

```csharp
aura.Storage(block).Remove("example:running");
```

A permanent entry lasts until removed or disabled. A timed entry expires on Aura's clock. To restart an existing timed entry, call `storage.SetDuration("example:running", 30000)` for 30 seconds. A second `TryAdd` with the same ID reports a conflict. Removing a layer returns the previous appearance immediately. There is no interpolated fade.

Use a static Vintage Story JSON shape with the standard terrain mesh. Rotation is supported. Alternate shapes, overlays, voxelized textures, non-unit shape scale and shape offsets are outside this path. A custom block entity must call the base behavior hooks and honor the return value of `base.OnTesselation`. A second renderer drawing the same model can cause overlapping faces. Aura does not reproduce a provider's custom material selection or moving liquid geometry. Disabling continuous visuals hides mesh changes and particles. World lighting remains independent of client preferences.

The `blocklighting` patch runs on `CollectibleObject.GetLightHsv`, the shared implementation inherited by `Block` and `Item`. It skips items and calls without a world position. A block overriding the getter must use the result of the base getter to receive Aura light. For example, a vanilla placed lantern with a valid lantern block entity returns its own light directly and bypasses this hook. The appearance and particle layers work independently of that getter.

### Hiding the HUD

World particles and active sounds continue when you hide the HUD. Status bars and HUD overlays stay hidden. [World shaders](#fullscreen-shaders) and [creature highlights](#creature-highlights) continue rendering. Their timers continue on the unpaused client clock, so showing the HUD again does not replay a missed effect. Use the IMM controls to disable particles separately.

In standard first person, Vintage Story hides your hands together with the HUD. For static tools Aura uses the current hand animation and item transform to emit from an invisible tool. This fallback uses the world camera projection. Positions can shift when the hand field of view differs from the camera field of view.

### Continuous limits

Clients prioritize the local player and then closer sources. Each frame allows 32 continuous particle emitters, 12 screen layers and eight sound layers. The particle slider sets a separate one-second budget. A conservative live limit of twice that budget counts each batch until its maximum lifetime. Missed or over-budget emissions are skipped.

With the default LOD start of 8 blocks, emission runs at full frequency below 8, half from 8, one quarter from 16, one eighth from 24 and stops at 32. The server's `NearbyRange` multiplied by the layer's `rangeMultiplier` also limits remote playback. LOD only changes particle frequency.

## Creature highlights

Use `aura:highlightEntities` in `presentation.whileActive` to outline or fill creatures on the recipient’s screen. This private layer can be the entire effect. A timed or permanent entity effect with a nonempty `whileActive` list can omit `operations` when its trigger is `whileEnabled` (the default). Equipment providers can put the same effect inside `wearerEffects`.

```json
{
  "code": "example:grass-sight",
  "duration": { "type": "permanent" },
  "presentation": {
    "whileActive": [{
      "type": "aura:highlightEntities",
      "tags": ["animal"],
      "maxGeneration": 0,
      "minRange": 0,
      "maxRange": 30,
      "mode": "outline",
      "occlusion": "vegetation",
      "color": "#FFCA52"
    }]
  }
}
```

[Wounded animals](../examples/specs/wounded-animals.json) outlines animals in red within 50 blocks when they have half their maximum HP or less. Set `conditions` on the highlight layer to check each animal. A root condition on the effect would check the viewer. To use different colors for wounded and healthy creatures, put the wounded layer first and a general layer second.

[Hunter vision by spawn group](../examples/specs/hunter-groups.json) uses three layers in one permanent status. Hostile creatures get red outlines, neutral creatures yellow and passive creatures green. All three share the same 50-block range, vegetation visibility and nearby search. Unclassified creatures have no outline in this example. Put a more specific layer first if it should take priority. For example, a layer matching `tags: ["animal"]` before the hostile layer gives wolves the animal color.

[Hunter vision](../examples/specs/hunter-vision.json) combines three adjacent bands. Distance is the straight-line distance between entity origins in blocks, including height. **The lower bound is inclusive and the upper bound is exclusive.** At exactly 10 blocks the second band takes over. At 50 the effect disappears.

| Range | Occlusion | Result in the example |
| --- | --- | --- |
| 0 to under 10 | `always` | Orange silhouettes through solid walls and vegetation |
| 10 to under 30 | `vegetation` | Gold outlines through grass when at least one sampled path is clear |
| 30 to under 50 | `visible` | Pale outlines on exposed surfaces only, fading from 45 blocks |

The fourth option, `occluded`, shows only surfaces hidden by the world depth buffer. [Hunter pulse](../examples/specs/hunter-pulse.json) uses this to reveal animals behind walls every eight seconds. Combine a warm silhouette with a [fullscreen shader](#fullscreen-shaders) for a thermal look. No temperature is sampled.

### Highlight fields

| Field | Default and behavior |
| --- | --- |
| `minRange`, `maxRange` | 0 and 40. Minimum ≥ 0, maximum 0.01–256, maximum strictly greater than minimum. |
| `mode`, `occlusion` | `outline` or `silhouette`, default `outline`. Occlusion defaults to `visible`. |
| `thickness` | 2 screen pixels, integer 1–8. The outline runs inside the projected model. |
| `color`, `opacity` | `#FFB347` and 0.9. Accepts `#RRGGBB` or `#RRGGBBAA`. Alpha multiplies opacity (0–1). |
| `distanceFade` | 1 disables fading. A value from 0 to 1 sets the fraction of the band where linear fading begins. |
| `maxTargets` | 24 per layer, integer 1–64. The client's overall cap also applies. |
| `life` | `alive` (default), `dead` or `both`. Only loaded creature entities with a usable model qualify. |
| `spawnGroups`, `excludedSpawnGroups` | [Runtime spawn classification](Reactions.md#entity-filters) from the server. Use `hostile`, `neutral`, `passive` or `unknown`. Aggression toward the viewer has no effect. |
| `tags`, `excludedTags` | Vanilla entity tags. Any included tag qualifies. Any exclusion vetoes the match. Omit for all. |
| `codes`, `excludedCodes` | Arrays of case-insensitive domain and path patterns, e.g. `["game:hare-*", "game:deer-*"]`. Supports `*` and `?`. Code and tag filters must both pass when supplied. |
| `minGeneration`, `maxGeneration` | Optional nonnegative integer bounds, **both inclusive**. Missing generation counts as 0. Use `"maxGeneration": 0` with `"tags": ["animal"]` to skip bred animals. Captured wild animals can still qualify. |
| `conditions` | [Watched entity conditions](Reactions.md#watched-entity-conditions) for each candidate. For example, `[{"source":"healthPercent","max":50}]`. |
| `includePlayers`, `includeMount` | Both false. Allow other players or the viewer’s mount through the normal filters. Self and spectators stay excluded. |
| `ignoreBlocks` | Only for `vegetation`. Replaces the default `["game:tallgrass-*","game:flower-*","game:crop-*"]`. Supply `[]` to clear it. |
| `ignoreMaterials` | Only for `vegetation`. Additional vanilla material names such as `["Leaves","Plant"]`. Empty by default. Broad selections can reveal animals behind hedges. |
| `pulse` | Omit for continuous highlighting. An object enables a repeating wave. `interval` defaults to 8 seconds, `speed` to 20 blocks/second and `duration` to 3 seconds. Interval and duration accept 0.1–3600 seconds. Duration cannot exceed interval. Speed accepts 0.1–1000. |

A pulse starts when the layer appears on the client. A target at 20 blocks with speed 20 first appears after one second. The last half-second fades out, shortened for brief pulses. Motion changes the delay because distance is evaluated at draw time. Pausing freezes the clock. A matching layer keeps its phase across ordinary HUD updates.

### Visibility and cost

The server sends the active layer privately. The first active layer using spawn groups also receives a table mapping entity type codes to their known groups. The client reuses this table for later layers during the same connection. Discovery, filtering and drawing use creatures already sent to the viewer. Aura performs one shared client partition query every 250 ms of unpaused time while enabled. It sorts by proximity, skips offscreen creatures and checks filters before spending the target budget. The first eligible layer wins for a creature. Use adjacent bands for predictable priority. Depth tests occur during drawing, so a fully hidden model in `visible` mode can still occupy a slot.

Layers with conditions cache accepted and rejected candidates separately for each layer until the next nearby scan. The client reads the watched attributes it already has. Aura adds no per-creature packets or subscriptions. A mod supplying a custom key must synchronize it to observers and mark changes dirty. An unsynchronized value can be missing or stale, so use server-side trigger or emitter conditions for gameplay decisions.

Only `vegetation` uses block selection rays. Aura checks the middle, upper and lower body from the player's current eye position, stopping at the first clear sample. The origin follows changes in posture and mount position. In third person, moving the camera around a wall cannot reveal an animal hidden from the player's eyes. It processes up to four creature checks per frame and caches the result briefly. If one sample passes, the entire model is eligible. A head above a low wall can therefore reveal the body. Fast movement, tiny openings, blocks with unusual selection boxes and transparent surfaces can produce different results from a pixel-perfect depth test.

The client draws the opaque animated shape into one shared mask and composites it before the HUD. Separate held items, custom renderers and unloaded creatures may be absent. Highlighting changes no AI behavior, combat rules or emitted light. The IMM controls **Show creature highlights** and **Maximum highlighted creatures** are independent of screen effects. Turning off all continuous effects disables highlighting too.

## Screen effects

For world image processing, see [fullscreen shaders](#fullscreen-shaders). Only the affected player sees the following overlay layers. They draw in array order, with later layers over earlier ones. They do not accept `audience` or `rangeMultiplier`.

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

## Fullscreen shaders

Use `aura:shader` for the affected player's world view. Both built-in controls and custom GLSL programs use the same presentation layer. The [complete example](../examples/specs/screen-shaders.json) combines brief vanilla frost with a longer ripple supplied by [AuraTestProvider](AuraTestProvider.md#try-a-single-preset).

```json
{
  "presentation": {
    "onCast": [
      { "type": "aura:shader", "shader": "game:frost", "strength": 0.7,
        "fadeIn": 0.5, "hold": 2, "fadeOut": 1 }
    ],
    "whileActive": [
      { "type": "aura:shader", "shader": "auratestprovider:ripple", "strength": 0.7,
        "fadeIn": 1, "parameters": { "waveSpeed": 3, "distortion": 0.008 } }
    ]
  }
}
```

- **Placement.** Use `onCast`, `onTrigger` or `whileActive` on an entity effect. A wearer effect can supply the layer. The presentation goes to the recipient alone. Omit `audience`, `rangeMultiplier` and `interval`.
- **Strength.** Use 0–1, default 1. Aura applies a linear fade to strength. A zero value contributes nothing. Custom programs decide how the value changes the image.
- **Timing.** Cast and trigger layers accept `fadeIn`, `hold` and `fadeOut` in seconds from 0 to 10 each. Defaults are 0.15, 0.15 and 0.6. At least one must be positive. Lasting layers accept only `fadeIn` and leave immediately on suppression or removal. An unchanged active layer retains elapsed time across HUD updates.
- **Client controls.** IMM `ShowScreenEffects` covers both kinds of shader. `EnableContinuousEffects` additionally gates lasting layers. Hiding the HUD leaves world shaders visible. Pausing freezes the Aura animation clock.

### Vanilla shader controls

The reserved `game` domain selects specific [vanilla rendering inputs](https://apidocs.vintagestory.at/api/Vintagestory.API.Client.DefaultShaderUniforms.html). An internal program name such as `game:final` is invalid. The controls affect rendering without writing watched attributes, changing player temperature, triggering intoxication or directly moving the camera.

| Shader | Input | Use |
|---|---|---|
| `game:frost` | `FrostVignetting` | Vanilla freezing edges. [`aura:frost`](#screen-effects) remains a separately tinted generated overlay. |
| `game:psychedelic` | `PsychedelicStrength` | Vanilla psychedelic coloration on supporting materials. |
| `game:glitch` | `GlitchStrength` | Temporal distortion and color changes. |
| `game:glitchWaviness` | `GlitchWaviness` | Temporal vertex warping. Combine with glitch if desired. |
| `game:nightVision` | `NightVisionStrength` | Temporary rendering contribution. Prefer the [night vision operations](EffectTypes.md#night-vision) for a gameplay bonus or Prosequor scaling. |
| `game:drunk` | Perception ID 2 and intensity | Drunk vertex distortion on supporting materials. |
| `game:perception` | Perception ID and intensity | Specify `"parameters": {"id": 2}` for the same input as drunk. Accepts integer IDs 1–65535. A renderer must consume the ID for it to have a visible result. |

Each scalar uses the highest requested strength or existing vanilla value. Night vision therefore shares the same input as goggles and Aura’s existing operation. Only one perception ID can be active. Highest requested strength wins, with later requests winning ties. When the current ID matches, Aura keeps the higher intensity. When the ID differs, the selected ID and strength temporarily take precedence.

Aura applies these inputs during world rendering and restores its changes at the pre-UI stage, preserving later writes by other renderers. Shader packs can ignore these inputs, and other renderers can read or change them during that window. Graphics settings such as vertex warping can affect visibility.

### Supplying a custom shader

Put a matched pair of files in the client mod. For `"shader":"mymod:vision/ripple"` use these paths.

```text
assets/mymod/shaders/vision/ripple.vsh
assets/mymod/shaders/vision/ripple.fsh
```

Use lowercase letters, digits, underscores and hyphens in the domain and path components. The shader reference omits extensions. The server sends a name and numeric settings. Each client reads the files from its installed assets. The provider needs no C# registration for this layer.

Start with the test provider's [vertex shader](../testprovider/assets/auratestprovider/shaders/ripple.vsh) and [fragment shader](../testprovider/assets/auratestprovider/shaders/ripple.fsh). The vertex shader receives clip-space XYZ at attribute location 0. Derive UV from XY. Return the complete pixel color from the fragment shader with alpha 1. Blend with the original scene inside your shader so strength 0 leaves the image unchanged.

| GLSL uniform | Type | Meaning |
|---|---|---|
| `scene` | `sampler2D` | Required. Current composed world image or previous custom pass, texture unit 0. |
| `strength` | `float` | Required. Current strength including the fade. |
| `time` | `float` | Optional. Elapsed unpaused seconds since local playback started. |
| `resolution` | `vec2` | Optional. Current viewport dimensions in pixels. |
| Provider names | `float` | Optional. Supply up to 16 finite numbers through `parameters`. Use case-sensitive GLSL identifiers up to 64 characters. Avoid the four names above and the reserved `gl_` prefix. |

Use both required uniforms in the output calculation so the compiler keeps them active. Unknown or optimized-out custom uniforms are ignored. Supply every parameter your program needs each time. Omitted values previously supplied by Aura reset to zero.

**Rendering order and cost.** Vanilla controls affect the world first. Aura takes the current image after the game blits it and before drawing the UI. Up to four custom passes run in order, first active effects in snapshot order, then casts and triggers from oldest to newest. Further passes wait until capacity opens and their timers keep running. Each pass copies the current image to a reusable RGBA8 texture and draws a fullscreen quad. At 1920×1080 the texture uses about 7.9 MiB. No server tick or per-frame network traffic is needed. When no custom pass is active, Aura skips the scene copy and shader draws.

**Troubleshooting.** Look in `client-main.log` for missing files, compilation failures or missing required inputs. A failed program is skipped until shader reload or world exit. Working programs are cached. Reload shaders after editing assets. Custom passes require the game's OpenGL client and GLFW function lookup. A failure to access scene capture disables the custom renderer until reload. Existing screen overlays and gameplay continue independently.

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
| `ShowEntityHighlights` | Client | `true` | Show creature outlines and silhouettes |
| `MaxHighlightedEntities` | Client | 24 | Global target cap, integer 1–64 |
| `ShowScreenEffects` | Client | `true` | Screen overlays, custom textures, vanilla shader controls and custom shader passes |
| `ShowCastParticles` | Client | `true` | World particle bursts |
| `SoundVolume` | Client | 100 | 0–100%. Zero mutes all Aura sounds. |

- **No overlay** — Check the affected player's screen settings and HUD visibility. The client retains the newest 12 screen layers. A missing PNG skips its layer.
- **Too few particles** — Each client accepts up to 256 cast particles per one-second budget window across all casts. Later layers can be reduced or skipped.
- **No sound** — Check range, audience, volume and the OGG path. Aura warns once per missing sound path per world session in `client-main.log`. The server does not check files.
- **Rejected specification** — Check spelling, field types, ordered ranges and the eight-layer limit. Unknown fields fail validation. A missing asset during playback does not undo a successful gameplay effect.

See the [frost cast](../examples/specs/frost-cast.json) for a timed gameplay effect with a short presentation and the [effect reference](EffectTypes.md) for available operations.
