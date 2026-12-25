# Companion mod proposals

This document collects larger gameplay systems outside Aura’s scope. Each proposal describes a potential separate mod and how it could use Aura. Track changes to Aura itself in the [investigation backlog](TODO.md).

## Oxygen system

Aura provides [oxygen deprivation](EffectTypes.md#oxygen-deprivation) and [water breathing](EffectTypes.md#water-breathing). Water breathing overrides the binary air cutoff. A separate mod could manage how quickly oxygen drains and how much air a player can store.

- [ ] Investigate variable depletion rates, including slower and faster than vanilla. Define whether a factor of zero restores normal recovery and how overlapping sources combine. Preserve ordinary underwater and solid-block suffocation. Check that a weak artificial effect cannot make either safer.
- [ ] Scale the oxygen depletion **rate** with altitude. An [altitude condition](EffectTypes.md#numerical-activation-conditions) can already switch deprivation on or off at a threshold. Reuse the shared two-second check and server polling switch for gradual changes.
- [ ] Evaluate a separate lung capacity modifier. Respect world configuration, other mods and player-specific maximum oxygen. Decide how changes should affect the current reserve.
- [ ] Evaluate resistance to artificial depletion. Keep it separate from resistance to Suffocation damage, which changes HP loss after the reserve runs out. Preserve the water breathing override.
- [ ] For variable rates, check whether synchronizing the resolved rate at changes is sufficient for a smooth client meter. Verify recovery, stacked effects, reconnects and revival on a dedicated server. Avoid a second per-tick simulation.

The vanilla breathing behavior manages both the oxygen meter and suffocation in [1.22.7](https://github.com/anegostudios/vsessentialsmod/blob/06673b6731/Entity/Behavior/BehaviorBreathe.cs#L93-L222) and [1.23-pre.4](https://github.com/anegostudios/vsessentialsmod/blob/81c063ad72/Entity/Behavior/BehaviorBreathe.cs#L93-L222).
