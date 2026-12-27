# Running an Aura server

Install matching [Aura builds](Readme.md#installation) on both sides. Check [tested configurations](Compatibility.md) before changing server distributions. Back up your world before changing its mod set.

## Who controls what

| Component | Responsibility |
| --- | --- |
| Gameplay mod | Supplies the specification and triggering action, chooses the recipient, handles inventory consumption and reconfirms persistent grants. |
| Aura on the server | Validates and applies effects, resolves conflicts, tracks charges and wear, schedules expiry and pulses, and saves authoritative state. |
| Aura on each client | Renders its player's HUD, predicts supported movement and shows synchronized visuals and sounds. It updates displayed timers locally. |
| Operator | Controls server options, privileges, diagnostics and removal. A client cannot re-enable a disabled server feature. |

Use `/aura patches` to inspect the 24 server patch groups, then `/aura types` to check availability. These commands require `auraadmin` or `controlserver`. Look for a failed patch group before replacing items or granting an effect again. Affected operations can be unavailable even while other groups work. Check [patch isolation](DEVELOPERS.md#harmony-patch-isolation) and [server commands](DEVELOPERS.md#server-commands) for recovery and privileges.

## IMM settings

Open Aura in Integrated Mod Manager (IMM). The five sections share two files under `ModConfig`. Existing settings keep their keys and values. No migration is needed.

| Side | Section | Controls |
| --- | --- | --- |
| Client | HUD and tooltips | Timer units, buff and debuff tag filters, chat notifications and item tooltips |
| Client | Visuals and sound | Screen effects, cast particles, continuous effects, [creature highlights and target cap](VisualsandSound.md#creature-highlights), particle budget, level of detail distance and volume |
| Server | Effect processing | Polling, deferred watched attributes and external notifications, nearby range, [maximum reaction depth](Reactions.md#attempts-and-recursion) and entity property effects |
| Server | Movement and actions | Stepping, climbing, excluded blocks, fall damage and action speed |
| Server | Debug | Testing commands, detailed application reports, patch and timing diagnostics, watched attribute logging and thresholds |

Client preferences live in `aura-hud.json`. Edit the [bar layout](Readme.md#player-status-hud) directly in that file. Server settings live in `aura-server.json`. Debug switches default to off. Keep testing commands disabled on normal servers. Preview commands require `auraadmin`.

## Entity property switch

**Off by default.** Enable **Effect processing → Enable entity property effects** in IMM or set `"EnableEntityPropertyEffects": true` in `ModConfig/aura-server.json` and restart. This controls [seven numeric and four boolean properties](EffectTypes.md#entity-property-modifiers). Switching off restores original values. Property-only effects stay suspended with their existing timers and reserved slots. Other operations in mixed effects keep working.

Fixed values are generally inexpensive. Frequently changing values can increase server work and network traffic. For example, altitude-scaled weight requires polling and can send new weights to nearby clients as players climb. Leave weight alone unless you understand its effects on AI and physics.

## Stationary area emitters

[Attach AuraEmitter to a block](AreaEmitters.md) to grant permanent effects inside a cuboid, full-height column or vanilla room. Opt in players and living creatures separately. Area grants end when the recipient leaves or the source unloads. The server polling switch controls this feature.

## Server polling switch

In Integrated Mod Manager, open **Effect processing** and toggle **Enable polling effects**. The server creates `ModConfig/aura-server.json` with `"EnablePollingEffects": true` and `"EnableEntityPropertyEffects": false`. Aura reads the file at server startup and on the server’s IMM save event. For manual edits, restart the server.

Turning this off makes movement, external property, altitude, light, underwater, climate and calendar checks fail on lasting effects. An `any` group can still pass through another branch such as a class or trait. Their timers keep running. Instant checks and scheduled health pulses without polling conditions still work. Disabling polling cancels sampling and removes altitude and external scaling contributions, including those with registered notifications. Other operations in the same effect remain active. The instance, stacking rules and timer remain in place. Turning it back on resamples the inputs. Expired effects stay expired. Scheduled actions, vanilla breathing and non-polling effects continue normally.

[Movement conditions](EffectTypes.md#movement-conditions) share one check every 100 ms per affected player or creature. The server compares state flags even for a stationary player. This leaves the two-second environmental sampling interval unchanged. Removing the last movement condition stops the faster checks.

### Deferred watched attributes

In **Effect processing**, **Deferred watched attributes** defaults to `"DeferredWatchedAttributes": "temporalStability,hunger"`. Enter comma-separated, case-sensitive top-level names. Spaces around names and duplicates are ignored. Use an empty string to make all watched scaling immediate.

The first change to a listed root starts a shared one-second window on Aura's unpaused clock. At the deadline each affected effect reads the latest values once. More changes do not postpone the deadline. The scheduler stays idle when nothing changes. Removing a name in IMM processes outstanding changes for that name immediately.

For example, vanilla may mark `hunger` dirty several times when updating nutrition. A speed bonus scaled by satiety then recalculates once. Initial application, condition checks and unlisted roots such as `health` remain immediate. Disabling polling does not disable these event notifications.

[Blended stat inputs](EffectTypes.md#blended-stat-inputs) always share a one-second change window per recipient. This applies to both scaling and conditions, independently of the watched attribute list and polling switch. Use `/aura cycles` to investigate mutually dependent grants.

### Finding frequently updated attributes

Enable **Watched attribute diagnostics** in the server IMM **Debug** section. Run `/aura watched` to see notification rates per entity and the current scaling deferral for each root. Use `/aura watched reset` to start a fresh measurement. Both commands require `auraadmin` or `controlserver`.

By default the server logs one summary every 60 unpaused seconds if any player exceeds five notifications for a root in a one-second window. A root with six notifications on one player qualifies. Six players with one notification each do not. [Profiler settings and interpretation](DEVELOPERS.md#watched-attribute-diagnostics) explain how to include non-player entities or change the threshold. Turn diagnostics off when finished to remove the hook and release the counters.

### Defer external notifications

In **Effect processing**, **Defer external notifications** defaults to on (`"DeferExternalNotifications": true` in `ModConfig/aura-server.json`). Changes apply when IMM saves the server settings.

| Setting | Registered external notifications |
|---|---|
| On | Combine changes to each key and read its latest value at the next two-second sample. Intermediate values can be skipped. |
| Off | Read the changed property immediately and update dependent scaling and conditions if its value changed. Switching off also processes pending changes. |

The switch applies only to [registered external notifications](DEVELOPERS.md#optional-change-notifications). Watched scaling has its [own setting](#deferred-watched-attributes). External properties without a subscription keep their two-second interval. **Enable polling effects** still controls all lasting external inputs. Frequent notifications can make immediate mode more expensive.

## Movement and actions

Stepping, climbing and smithing speed operations are enabled by default. They require a provider to grant the corresponding effects. Use **Movement and actions** to disable them independently or edit the wall-climbing exclusion list. The [impact-speed fall damage formula](EffectTypes.md#velocity-based-fall-damage) applies by default even without a grant. Set `EnableVelocityFallDamage` to false for vanilla fall damage.

## Performance and diagnostics

| Work | When it costs time | Practical control |
| --- | --- | --- |
| Timed effects | The server arms a callback for the earliest pending work. Many expirations or pulses due together can still take one long tick. | Avoid synchronizing large numbers of periodic effects. Use a permanent grant for continuous equipment bonuses. |
| Scaling and conditions | Changes to watched attributes can recalculate effects. Environmental and external inputs can need recurring samples. | Start with the default deferred roots. Inspect `/aura watched` before changing them. |
| Area emitters | Nearby recipients need position and membership checks. Room changes can invalidate cached boundaries. | Restrict shape, radius and recipient types. Sources stop granting when unloaded. |
| Synchronization | Frequent changes to status, movement or physical properties increase updates. | Prefer fixed property changes. Check observer behavior when using scaling. |
| Graphics and sound | Sustained particle emission, screen layers and nearby audio use client resources. | Lower client particle budgets or reduce detail sooner. Server `NearbyRange` defaults to 50 blocks and scales supported presentation ranges. |

For a slow tick, enable timing diagnostics temporarily and run [`/aura schedule`](DEVELOPERS.md#scheduler-diagnostics). Compare deadline work and polling separately. Disable diagnostics again after collecting evidence. The [measurements](PerfOpt.md) describe particular workloads and machines. They cannot establish a safe player count. [Live checks](Performance.md#live-follow-up-for-step-10) cover network traffic, client resources and tick latency.

## Compatibility limits

- A provider may require both client assets and server logic. Keep providers installed for their saved operations. A missing provider can leave records dormant. Reinstall it before assuming a missing effect was erased.
- Movement and armor mods may patch the same methods as Aura. A clean startup alone cannot confirm correct prediction, wear or hit behavior. See [Stratum and Tungsten](Compatibility.md#dedicated-server-checks).
- An area source must be loaded. A room uses vanilla room detection. [Recall](EffectTypes.md#teleport) supports the normal world. Mods that change the same physical properties or supply custom held-item renderers need separate testing.

## Removing Aura from a world

These commands require `controlserver` and work from the server console or an administrator account. They affect only Aura. Keep Aura installed until cleanup has been saved.

1. Back up the world. Identify mods that depend on Aura and plan to remove or update them at the same time.
2. Run `/aura uninstall` to see the current mode and confirmation instructions. This command alone changes nothing.
3. Run **`/aura uninstall confirm`** once. It blocks new effects and provider grants, cancels timers, calls deactivation hooks and removes active, disabled and dormant Aura records from loaded hosts. This is a one-time scan of loaded entities.
4. Save the world and stop the server normally. Remove Aura and any incompatible dependent mods on the server and clients before restarting.

Loaded block effects lose their light and timers immediately. Load any affected offline chunks with Aura still installed to reconcile old light. The command advances a world generation number. Stored item and block records become invalid and are discarded on subsequent Aura access. It does not scan every chest. Offline players and unloaded creatures retain old attributes on disk, but those records are invalid. If Aura is installed when a host returns, it discards stale records before restoration. The disabled flag and generation survive saves and reinstalls.

To keep or reinstall Aura, run `/aura resume` to allow new applications. Previously cleared effects stay removed. Providers may grant bonuses again from their own progression data. The command cannot undo past damage or changes stored independently by another mod. It never forces chunks to load or rewrites offline player files.
