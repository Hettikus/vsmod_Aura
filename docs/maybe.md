# Aura ideas for later

## AI tasks and targeting

**Deferred.** The filter names below are proposals. Aura does not currently accept them in JSON.

### What Aura can already do

- [Spawn groups](Reactions.md#entity-filters) describe how a creature spawns. A hostile creature can be idle, and a neutral creature can be chasing a player.
- [Watched entity conditions](Reactions.md#watched-entity-conditions) can read a state that a provider publishes. Vanilla has no universal watched attribute identifying the current pursuit target.
- [`aura:dropAggro`](EffectTypes.md#drop-aggro) checks active vanilla pursuit and melee tasks on the server and interrupts matching tasks once. A creature can immediately choose a new task. [Visual concealment](EffectTypes.md#player-visibility) and detection range remain separate.

### Possible shared filters

Use the same behaviour checks for [creature highlights](VisualsandSound.md#creature-highlights), [event participants](Reactions.md#entity-filters) and [area recipients](AreaEmitters.md#choose-recipients-and-effects). They should work for any creature whose AI exposes the relevant state.

| Proposed filter | Question it would answer |
| --- | --- |
| Behaviour category | Is the creature pursuing, attacking, fleeing, wandering or sleeping? Only expose categories the AI can identify reliably. |
| `aiTask` | Is a particular registered task running, such as `seekentity`, `meleeattack` or a mod-defined task? |
| `aggressive` | Does the creature have an active hostile action against anyone? |
| `targetingSelf` | Is the creature actively targeting the viewer or the effect owner? |

For hunter vision, put the most specific layer first. Show creatures targeting the viewer in red, creatures attacking someone else in orange, then disengaged hostile creatures in yellow. Two players looking at the same creature may need different colors.

For `onKill`, distinguish a kill in self-defense from killing an idle creature. Investigate when vanilla clears active tasks and whether Aura can capture the target before death. For block emitters there is no inherent viewer. Omit `targetingSelf` unless a reference entity is defined. Treat unavailable AI information as unknown, especially for negated checks.

### Identifying tasks across mods

Vintage Story [resolves a JSON task code to a C# class](https://github.com/anegostudios/vsessentialsmod/blob/f6e1a5bc38fb1e47d8a6c4ff264d81939e910dc1/Entity/AI/BehaviorTaskAI.cs#L75-L94). An individual task's `id`, its registered `code` and its runtime type serve different purposes.

- Use C# task families for broad categories. Include both legacy and refactored classes and their subclasses, as [DropAggro.cs](../src/Gameplay/DropAggro.cs) does. For example, [`AiTaskJealousSeekEntity`](https://github.com/anegostudios/vsessentialsmod/blob/f6e1a5bc38fb1e47d8a6c4ff264d81939e910dc1/Entity/AI/Tasks/Guard/AiTaskJealousSeekEntity.cs#L8) inherits from `AiTaskSeekEntity` despite its different code.
- Allow exact codes for specialized tasks. A renamed code can break an exact filter. Multiple codes can also resolve to one type, so the reverse lookup may lose the original code.
- Consider optional provider registration for unrelated custom classes. A provider could map a task to a category and supply its current target. Independent AI systems may need an adapter or a provider-published watched value.

### Tracking and synchronization

The server can inspect [`ActiveTasksBySlot`, `OnTaskStarted` and `OnTaskStopped`](https://github.com/anegostudios/vsessentialsmod/blob/f6e1a5bc38fb1e47d8a6c4ff264d81939e910dc1/Entity/AI/AiTaskManager.cs#L101-L116). Check all active slots. Confirm that a targeting task is aggressive so a friendly follower does not count as an attacker.

For one-off events, read the active tasks when needed. For ongoing filters, investigate task notifications plus a limited recheck for tasks that change targets without restarting. Test transitions between pursuit and attack, simultaneous tasks, retargeting, despawn and unload.

Highlights run on the client. Compare synchronizing a public behaviour flag with sending private target changes only to relevant viewers. Avoid exposing another player's identity unnecessarily. Measure server work, packet volume and stale highlights in crowded areas before choosing an approach.

### Compatibility questions

Revisit [enemy AI compatibility](TODO.md#enemy-ai-compatibility) with Opttage IA, Expanded AI Tasks and Outlaw Mod on supported versions. Check ranged attacks, threat memory, pack alerts and reacquisition after `dropAggro`. Verify that interrupting one creature's attack leaves unrelated targets, fleeing, guard duties and friendly following intact.
