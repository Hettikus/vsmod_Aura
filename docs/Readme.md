# Aura for Vintage Story

Aura is a library for mods that add status effects, equipment bonuses, [placed block visuals](VisualsandSound.md#placed-blocks) and area effects. It manages their lifetimes, stacking, storage and display. Other mods decide what gives a player an effect.

**Release candidate 1.0.0-rc.10** · [Server setup](Server.md) · [Developer guide](DEVELOPERS.md) · [43 operations](EffectTypes.md) · [Event reactions](Reactions.md) · [Changelog](CHANGELOG.md) · [MIT license](../LICENSE)

## Aura Designer

[Open Aura Designer](https://hettikus.github.io/vsmod_Aura/) to build an effect in the browser. Choose **Examples**, select a sample and edit its settings, then use **Export JSON**. Your work stays in the current tab. Save it before closing or reloading. The [offline version and guide](../designer/README.md) also work without a running game.

You can [preview a player voice](../designer/README.md#preview-a-player-voice) under **Visuals**. The [voice samples](../designer/voices/NOTICE.txt) have separate licensing from Aura’s code.

A mod still has to apply the effect. The editor checks the JSON structure. Test the result in Vintage Story with the required assets and provider mods installed.

## Installation

1. Use the same game version on the server and all clients. The current test targets are **1.22.8** and **1.23.0-rc.1**. The same Aura ZIP serves both.
2. Place `aura_1.0.0-rc.10.zip` in the `Mods` folder of each installation's data directory. Leave it zipped and remove duplicate versions.
3. Install your gameplay mods and their dependencies. Start the game and check the mod list. Use `/aura list` in chat to see your effects. An empty list is normal until a mod grants something.

**Fall damage changes by default.** Aura uses impact speed for entities with vanilla health, even without an active effect. Gliders keep vanilla behavior. In single-player or on your server, disable **Use impact speed for fall damage** under **Movement and actions** to restore vanilla calculations. See the [damage tables](EffectTypes.md#velocity-based-fall-damage).

The [sample mod](MinimalProvider.md) and [test provider](AuraTestProvider.md) are optional development tools. Leave them out of a regular installation.

## Inspect an effect

Use `/aura list` to find an instance ID, then `/aura info <id>` to inspect it. Mods can store a dose on a potion or a coating on gear. A stored dose can appear on the item before it gives you any status. An equipment bonus may require a particular hand or slot.

## Player status HUD

Aura displays a question mark if a status icon is missing or its crop is unusable. Enable **IMM → HUD and tooltips → Show effect notifications** for private chat messages when statuses appear, disappear or change stack count. Notifications default to off.

Release the cursor and hover over an icon to inspect its base effects, conditions, charges, stacks and timers. [Provider documentation](DEVELOPERS.md#status-bars) covers localization.

Buffs appear above debuffs beside the upper-right minimap. If the minimap is closed or moved to another corner, the screen's right edge becomes the anchor. Each bar starts on the right, fills leftward and wraps after ten icons. Extra buff rows move the debuff bar down. The HUD ignores mouse and keyboard input.

The client draws each active instance once, in the first matching bar. Only descriptive tags participate. Stored, disabled, suppressed and instant effects have no icon. Timers refresh locally once a second in the standard Vintage Story font. `HH:MM` means hours and minutes, rounding a partial minute up. A permanent effect has no timer.

Timers use **in-game time** by default. In IMM, open **HUD and tooltips** and turn off **Show timers in game time** to see real hours and minutes on all bars. You can also set `"UseGameTime": false` in `ModConfig/aura-hud.json`. At 30× calendar speed, two real minutes remaining appear as `01:00` in game time or `00:02` in real time. Changing the display leaves effect durations and pause rules unchanged.

### Filters and layout

The client creates `ModConfig/aura-hud.json` on first use. The [default file](../examples/hud/aura-hud.json) contains an ordered list of bars and a filter dictionary. Edit the file directly or change **Buff tags** and **Debuff tags** in the optional [Integrated Mod Manager](https://mods.vintagestory.at/show/mod/66824). The client reads saved changes without restarting.

- `buff,blessing,-hidden` accepts either positive tag and excludes any effect tagged `hidden`. Matching is exact and case-sensitive. Spaces around entries are ignored. Empty filters match nothing.
- The defaults are `buff` and `debuff`. A mixed effect appears once in the buff bar. Set the buff filter to `buff,-debuff` to move mixed effects to the debuff bar.
- Each bar has its own start position, growth direction, icon size, text size, gap and wrap count. See [the layout options](DEVELOPERS.md#status-bars) for additional bars. The timer switch also applies to custom bars.

## Item tooltips

Hover over an item with stored Aura effects to see what it does, how long it lasts and any remaining charges or wear. Turn off **IMM → HUD and tooltips → Show item effect tooltips** to hide all Aura item sections on your client. This is enabled by default. See [provider localization and examples](DEVELOPERS.md#item-tooltips).

## IMM settings

[Integrated Mod Manager](https://mods.vintagestory.at/show/mod/66824) is optional. Your client saves settings in `ModConfig/aura-hud.json`.

| Section | What you can change |
| --- | --- |
| HUD and tooltips | Timer units, tag filters, private notifications and item details |
| Visuals and sound | Screen effects, particles, continuous effects, particle limit, distance for reduced detail and sound volume |

Use **Show creature highlights** to turn [hunter vision](VisualsandSound.md#creature-highlights) on or off when a mod grants it. Lower **Maximum highlighted creatures** to draw fewer creatures in crowded areas. Hiding the HUD leaves highlights visible.

To disable Aura’s [fullscreen shaders](VisualsandSound.md#fullscreen-shaders) and overlays, turn off **Show Aura screen effects**. Hiding the HUD leaves world shaders active. These settings affect your display and audio. The [server](Server.md#imm-settings) controls gameplay for everyone. Some visuals and sounds require assets from the mod that supplied the effect.

## Timers and reconnects

The server clock advances during simulation. Pausing the world stops it. Opening a menu while a multiplayer server keeps running does not pause the world. The server converts calendar durations once when the effect starts. Changing calendar speed later can change the displayed game time while the original deadline stays fixed.

Player effects pause offline by default. An item in a chest can use up its coating while the world runs, even if its chunk is unloaded. An area bonus ends when you leave or when its source unloads. A temporarily suppressed effect can keep counting down.

## Player death

Death normally clears effects attached directly to your player. A mod can mark an effect to survive death. Its timer and periodic actions pause until respawn. Equipment and blocks keep their own stored effects. See [ownership and death](DEVELOPERS.md#player-death).

## Merging and splitting item stacks

Vintage Story compares stored item attributes during normal inventory merges. Two otherwise compatible potions can stack when their stored effect records match. A 10 HP potion stays separate from a 5 HP potion. Different stacking bonuses, durations, deadlines or remaining charges also keep stacks separate. Splitting copies the stored effects to each resulting stack. Aura does no averaging or extra comparison during transfers.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| A status has no icon | Check `/aura list` and your bar filters. A question mark indicates missing or unusable art. |
| A bonus disappears after an equipment swap | Check the required slot, its remaining charges or wear, and whether a conflicting effect is already active. |
| Gameplay differs between servers | Ask the operator to check [server settings and patch availability](Server.md). Include the game version, mod versions and steps to reproduce. |
| You want to remove Aura | Check which mods require it and follow the [world cleanup instructions](Server.md#removing-aura-from-a-world). |

## Known issues

If a melee weapon breaks before a provider checks `DidAttack`, the provider can miss the weapon effect on that hit. This is an accepted limitation for outgoing attacks. [Incoming deflection](EffectTypes.md#hit-deflection) uses a separate check.

## For mod authors

The [provider event guide](ProviderEvents.md) covers combat subscriptions, hit context and client-side presentations for entities and placed blocks.

For provider-defined mechanics on individual tools and placed workstations, see [Custom item and block operations](HostOperations.md). It covers storage, on-demand calculations, callbacks and unload behavior.

Start with the [small working provider](MinimalProvider.md). The [API guide](DEVELOPERS.md), [JSON schema](Validation.md), [effect reference](EffectTypes.md), [visuals and audio](VisualsandSound.md), [block storage](AuraStorage.md) and [area emitters](AreaEmitters.md) cover the full library. For testing and packaging see [release checks](Release.md).
