# Aura next release

1. [x] **Fix downhill animal outlines in RC.5.** With `aura:highlightEntities` and `occlusion: "vegetation"`, [ClearSight](../src/Presentation/HighlightTargets.cs#L101) now starts all three samples at the player's position plus the current `LocalEyePos`. Both camera modes use the player's eyes. The range, target filters, cache, four checks per frame and separate `occluded` mode are unchanged.

   The maintainer reported a single animal in water losing its outline in first person on Stratum. In the [downhill regression test](../tests/HighlightSightTests.cs), the animal stands 20 blocks away and about six blocks below the viewer. A ray from the viewer's feet hits the block underfoot. Using the dynamic eye offset clears the hill on land and over water, matching vanilla [rift visibility](https://github.com/anegostudios/vssurvivalmod/blob/849fa8cad9e392368566efc7474e73db6404a145/Systems/Rifts/Rift.cs#L50-L57). A solid wall still blocks the rays.

2. [x] **Confirm the reported downhill fix on Stratum.** The maintainer retested RC.5 in game and confirmed the fix on December 26, 2026.

   Additional coverage for [step 10](checklist1.0.md#step-10-live-verification) remains open. Clear any overlapping `always` effect. Run [`/aurashow hunt`](AuraShowcase.md#shot-list) looking downhill at an animal in water within 36 blocks. Repeat in first and third person and while crouching. Follow the animal across open ground, tall grass or configured leaves, a solid wall and open ground again. Only the wall should hide the outline.

   Check a crowded scene separately. Distinguish the target cap from stale sight results. Each result becomes eligible for refresh after 250 ms and expires at 500 ms.
