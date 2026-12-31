# Recording Aura for ModDB

Use the optional **Aura Showcase 0.1.6** with **Aura 1.0.0-rc.10**. Each scene applies real effects to the player running the command. The add-on plays the scene and leaves recording to your usual capture software.

## First recording

1. Extract `aura-showcase-kit_0.1.6.zip` once. With the game and server stopped, put `aura_1.0.0-rc.10.zip` and `aurashowcase_0.1.6.zip` in the Mods folder on the server and each client. Keep these two ZIPs intact and remove duplicate versions. An existing RC.10 installation needs only the showcase ZIP.
2. Use a test world and a character with `auraadmin`. Single-player works for the solo scenes. AuraTestProvider, Simple Alchemy, IMM and Aura's testing switch are optional.
3. At dusk, stand on level ground with a stone or wooden wall behind you. Switch to a front-facing third-person view. Leave room around the whole body, keep both hands free and start recording.
4. Type `/aurashow reel`, close chat and hide the HUD. Stay still for the first cast. The three shots play automatically. With a fixed camera, each clean gap gives you a matching frame for a loop.

| Time after command | Shot |
| --- | --- |
| 0–6 s | Settle the camera and capture the untreated scene |
| 6–18 s | Sunfire gesture, orange embers and actual light on nearby surfaces |
| 21–33 s | Mint and violet streams rotating in opposite directions |
| 36–48 s | A gold circle with repeated icy spirals and sparks |
| 48–51 s | Let the last particles fade |

The times are approximate. Pausing the world or a slow server tick can delay a cue. No countdown messages appear during a successful take. Leave Aura's effect notifications off for clean shots.

## Commands

- `/aurashow list` shows the scene names.
- `/aurashow streams 3` plays the same shot three times. Choose 1–5 takes. For `reel`, the count repeats the entire sequence.
- `/aurashow stop` cancels queued cues and removes your showcase statuses. Other players and other effect providers are untouched. Starting another valid scene also clears the previous one. Already launched particles, cast overlays and one-shot animations can finish naturally.
- Each command starts after six seconds. Each shot lasts up to twelve seconds. Repeats start fifteen seconds apart. Death and disconnect cancel pending cues. Rejoining clears any restored showcase effects.

## Shot list

| Command | Camera and setup | What to capture |
| --- | --- | --- |
| `/aurashow fire` | Front third person at dusk, dark wall behind the character | The opening gesture and burst, followed by a moving light source and rising embers. Try walking past a post. |
| `/aurashow streams` | Third person, stationary, full body | Two descending streams. Trim a steady middle segment of about two seconds for one rotation. |
| `/aurashow ward` | Third person, slightly elevated with clear floor space | A golden ring, a rising spiral and a burst every two seconds. |
| `/aurashow frost` | First person, **HUD visible**, looking toward trees or a building | Ice and blue edges fade in and out over the vanilla frost shader. A nearby observer can film the recurring ice bursts. |
| `/aurashow hunt` | First person, with animals behind tall grass or leaves within 36 blocks | Gold outlines through vegetation. Pan past a solid wall for contrast. |
| `/aurashow echo` | First person, animals behind a wall within 32 blocks | An orange silhouette sweeps across hidden surfaces every four seconds. Put two animals at different distances to show the delay. |
| `/aurashow climb` | Third person at a low, rough stone wall. Keep server climbing enabled. | Try the wall before activation, then hold forward and jump against it. Green motes trail your feet. Reach a ledge before expiry. Fall damage still applies. |
| `/aurashow hud` | **HUD visible**, normal game-time timers, short crop around the status bars | Fleetfoot builds to three stacks, Iron Skin joins it and Frostbite appears in the debuff row. Hover over Fleetfoot to show its stack count. Film the staggered expirations. |
| `/aurashow ghost` | **Record from a second client.** The actor wears visible armor, preferably chain. | Body, outfit, backpack, held items and name disappear. The armor keeps walking. The actor always sees their own character normally. |
| `/aurashow deflect` | A second player shoots weak arrows in a PvP-enabled test world. Record from the side. | Eligible projectile hits trigger blue shards and a gold ring. Fire during the active window only. The effect cancels damage, and the arrow does not bounce back. |

HUD hiding leaves world particles, creature highlights and shaders visible. Keep continuous visuals, cast particles and highlights enabled. Keep a second camera within eight blocks of the actor for full particle density. Hunt and echo affect the command player's view. They use already loaded animals of any breeding generation. The showcase spawns no creatures and places no blocks.

## After recording

Run `/aurashow stop` on each actor before leaving. Remove the showcase ZIP when finished. Only the Aura runtime belongs on Aura's ModDB download page.

The three HUD icons come from the maintainer's Simple Alchemy artwork library and are bundled with the add-on. The scene definitions are in `showcase/scenes.json`. To rebuild with the matching Aura release already in `dist` and `bin/Release/net10.0`, run `python3 -B showcase/build.py` from the repository root.
