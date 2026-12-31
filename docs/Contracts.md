# Aura v1 contracts

Aura 0.5.76 established the provider API, effect JSON and save format baselines for 1.0. Aura 1.0.0-rc.10 keeps the version 1 contracts. The three contracts can evolve independently. Version 1 of the save format does not require adding a version to provider JSON.

## First stable release

The public GitHub builds are release candidates. Aura 1.0.0 will be the first stable release. Upgrades from private development worlds are outside its release scope. The 0.5.75 fixture provides sample data for automated save format checks.

For [live persistence tests](AuraTestProvider.md#3-persistence), use the same Aura build on the server and clients. Save and restart the test world, reconnect and verify timers, charges and provider grants.

## Provider API

The [public API baseline](../contracts/public-api-v1.txt) records the exported Aura types and declared signatures. See the [provider guide](DEVELOPERS.md) and [compiled usage example](../examples/ProviderUsage.cs). The example adapts a brew on the output stack, applies a single portion and reconfirms or removes a grant. The provider owns inventory transactions. Only consume a portion on success.

- Preserve method names, overloads, parameter names, optional defaults, result conversions, enum values, record constructors and interface requirements. Treat a new mandatory provider method or a new overload that makes an existing call ambiguous as breaking.
- Retain the meaning of success, suppression, charge spending, timer units and event ordering documented by the API. Return values added to an enum may be unfamiliar to a provider. Handle unknown values conservatively.
- Register custom operations during server startup. Keep their namespaced IDs and payload readers stable across saves. Use a new ID for incompatible payloads and keep the old reader available for existing records. Aura cannot migrate data it does not own.
- Reconfirm grants and external links on login or host replacement. Reuse the same source and effect code. Active snapshots carry their own values. Changing a provider's template affects new applications.
- Vanilla determines stack merging. The standalone `StackValues.Merge` arithmetic helper never runs automatically on inventory transfers. Stacks with different stored values stay separate.

Internal classes, Harmony hooks, HUD packets, localized display strings and compiler-generated record helpers are outside the provider contract. A provider should use capability queries and structured results. Do not parse exception messages or access private save trees as a substitute for the API.

## JSON

Use the [effect schema](../schema/aura-effect.schema.json) and [validation guide](Validation.md). Preserve names, accepted values, units, defaults and operation order. The editor schema covers standalone specifications. Aura validates the same specifications at runtime, including provider-specific checks and combinations that depend on the target. [Area emitters](AreaEmitters.md) embed effects inside their block behavior. [HUD configuration](../examples/hud/aura-hud.json) is a separate document.

A compatible addition is optional and leaves the behavior of existing input unchanged. A renamed field, different default, newly required field or reinterpretation of an existing value needs a breaking-change review. Set the minimum Aura dependency when using newly added functionality. Older libraries can reject unknown fields.

### Player voices in RC.9

The optional [voice presentation](VisualsandSound.md#player-voices) adds a named response or a note sequence to entity casts, triggers and periodic layers. The internal cast packet can include a shared voice seed. Existing layers, public API and save format are unchanged. Use matching voice-capable builds on both ends. RC.8 itself predates this layer.

### Arrow breakage in RC.9

[`arrowBreakageReduction`](EffectTypes.md#arrow-breakage-reduction) is an additive stat for `modifyStat` on shooters and `modifyItemStat` on ammunition. The item schema adds one permitted stat with an optional `add` operation. The entity schema suggests the same key. Providers that already wrote this exact custom entity stat should check for unintended arrow bonuses. The public API and save format are unchanged.

### Watched entity filters in RC.9

The optional [entity filter conditions](Reactions.md#watched-entity-conditions) extend v1. The schema adds a recursive `entityCondition` definition and an optional `conditions` field on highlight layers and participant triggers. Emitter properties accept the same field in their block behavior. Omitting it preserves existing selection rules. The public API and save format are unchanged. Use matching builds on the server and client. RC.8 predates these fields.

### Combat and presentation APIs in RC.8

[Global and participant combat observers](ProviderEvents.md) and `IAuraCombatReaction` are additive. The new presentation registry accepts qualified provider types in `presentation.whileActive` for entity or block hosts. The server validates the host kind. Provider handlers and rendering resources are client-local. Block entries can carry an optional simulation start time. Existing saves require no conversion.

### Custom item and block operations in RC.8

The [public host interfaces](HostOperations.md) add `IAuraItemOperation`, `IAuraBlockOperation`, two typed contexts and `EffectStorage.Evaluate(string type, double value)`. Existing entity operation signatures and provider registration stay unchanged. These APIs require an Aura build containing this addition.

The schema now accepts namespaced operations in mixed item lists, on items with wearer effects and in block operation lists. The registry validates each host role. [Provider schema extensions](../schema/example.operations.json) constrain the same namespaced type in every permitted list. Saved specifications continue to use existing item and block rows, with no change to the save format.

### Host consumption in RC.8

The optional [`consumeHost`](Reactions.md#using-items-as-charges) trigger flag defaults to false. It applies to live wearer reactions and deflection. The item count supplies `RemainingCharges` for these effects. The cooldown uses the existing item budget. Public signatures and save formats remain unchanged.

### Effect count inputs in RC.8

The [effect count sources](EffectTypes.md#effect-counts) extend entity conditions and scaling with `effectCount` and `effectTagCount`. Counts are derived from active instances on the recipient. There is no new persisted state or public API signature. Providers using these sources require a build that supports them.

### Movement conditions in RC.8

The optional [movement source](EffectTypes.md#movement-conditions) extends the condition schema with twelve boolean states. Existing condition, trigger, save and public API contracts are unchanged. Providers using this source require a build containing the addition.

### Temporal stability drain in RC.7

[Temporal stability drain](EffectTypes.md#temporal-stability-drain) accepts multipliers above 1 and optional `scaling`. Existing values from 0 through 1 keep their meanings. The internal watched outputs `aura:temporalDrain` and `aura:temporalRecovery` are reserved against feedback. Read the vanilla `temporalStability` meter for scaling. The provider API and save format are unchanged.

### Map visibility in RC.7

The [map visibility example](../examples/specs/hide-map.json) uses the new optional `map` part of `aura:hidePlayerShape`. Earlier part names keep their meanings and bit assignments. Existing effects must explicitly add `map` to conceal their markers. The server uses vanilla tracking packets. No new provider API or save version is required.

### Shared entity filters in RC.7

[Entity filters](Reactions.md#entity-filters) extend participant triggers, creature highlights and area emitters. All additions are optional. Existing highlight tags, code patterns and generation bounds keep their semantics. The private HUD snapshot can carry an entity type lookup on first use. Public C# signatures and the save format remain unchanged.

### Creature highlights in 0.5.90

The JSON baseline adds private [creature highlighting](VisualsandSound.md#creature-highlights), presentation-only statuses, [generation filters](Reactions.md#generation-filters) and the host `generation` condition. Client settings add `ShowEntityHighlights` and `MaxHighlightedEntities`. The provider API and save format stay at v1.

### Terrain-dependent movement in 0.5.89

The JSON baseline adds two continuous operations, [`aura:groundSpeed` and `aura:terrainPenaltyResistance`](EffectTypes.md#terrain-dependent-movement). Both support optional terrain filters, mount selection and existing scaling. The provider API and save format stay at v1.

### Fullscreen shaders in 0.5.88

The optional [shader layer](VisualsandSound.md#fullscreen-shaders) extends presentation JSON. Custom programs use [a pair of client assets and named uniforms](VisualsandSound.md#supplying-a-custom-shader). No change to public C# signatures or the save format.

### Character animations in 0.5.87

The optional [animation layer](VisualsandSound.md#character-animations) extends presentation JSON. Provider API and save format versions stay unchanged. Animation poses and pending cosmetic attempts are transient. Active effects start new presentation intervals on restore.

### Partial cleansing in 0.5.86

The optional [cleanse reductions](EffectTypes.md#partial-cleansing) extend the JSON baseline. Existing requests with neither field retain full removal. [Provider methods](DEVELOPERS.md#editing-magnitude) add `PartialCleanse`, `SetMagnitude`, `MultiplyMagnitude`, `EffectStatus.InstanceMagnitude` and the optional `IMagnitudeOperation` interface. The original `Cleanse` signature is unchanged. Entity save rows can contain an optional float `instanceMagnitude` that defaults to 1. Version 1 remains readable.

### Gradual body temperature in 0.5.85

The [modifyBodyTemperature operation](EffectTypes.md#gradual-body-temperature) extends the JSON baseline for interval triggers. It accepts a signed nonzero `value` in °C per pulse and an optional `targetTemperature` from 31 to 45 °C. The provider API and save format are unchanged.

### Temporal stability recovery in 0.5.84

The [temporalStabilityRecovery operation](EffectTypes.md#temporal-stability-recovery) extends the JSON baseline with a nonnegative multiplier and optional scaling. Existing drain and instant operations keep their semantics. The provider API and save format are unchanged.

### Flat damage reduction in 0.5.83

The [damageReduction operation](EffectTypes.md#flat-damage-reduction) extends the JSON baseline. The [provider API](DEVELOPERS.md#resistance-queries) adds `GetFlatDamageReduction` and `GetLeastResistedDamageTypeForAmount`. Existing multiplier queries retain their original semantics. Mixed Aura damage now selects a type using the current hit amount. No save format change is required.

### Drop aggro in 0.5.82

The [dropAggro](EffectTypes.md#drop-aggro) operation extends the JSON baseline for standalone instant effects and reaction actions. The provider API and save format are unchanged.

### Player visibility in 0.5.81

Added the [hidePlayerShape operation](EffectTypes.md#player-visibility) and [RegisterPlayerShapePart](DEVELOPERS.md#registering-player-shape-parts) to the candidate JSON and provider contracts. The original effect stores logical keys. Re-register custom keys each startup so restored effects can resolve them. Watched visibility is derived from active sources. The v1 save format is unchanged.

### Blended stat inputs in 0.5.80

The optional [`stat` source](EffectTypes.md#blended-stat-inputs) extends numeric conditions and entity scaling. It uses `key` and optional `relativeTo`. The JSON schema fingerprint changes. The public API and save format stay unchanged. Runtime validation checks dependencies between fields that the editor schema cannot compare.

### Event reactions in 0.5.79

Adds `RegisterTrigger` and `FireTrigger` and the optional [event reaction syntax](Reactions.md). Existing deflection and instant specifications remain valid. The first cooldown and shared attempt count use the original fields. Additional cooldown slots are stored under the optional `reactions` subtree of the same owner. The declaration order identifies each slot. Providers should preserve that order across grant updates. The save format version remains 1.

### Placed block effects in 0.5.78

The optional `target: "block"` schema adds [placed block effects](VisualsandSound.md#placed-blocks). Existing entity and item input stays unchanged. `AuraStorageBehavior` now overrides additional Vintage Story lifecycle and mesh callbacks. Provider calls and the save version remain unchanged. A stored block row carries a `block` flag. The optional block entity field `aura:blockLight` records the previous light per cell so reload can remove stale emissions.

### Hot item permissions in 0.5.77

This pre-1.0 change replaces the combined `aura:heatResistantHands` operation in the [candidate JSON baseline](../contracts/json-v1.json). Replace each true `allowHolding` flag with `{"type":"aura:heatResistHold"}` and each true `allowCrafting` flag with `{"type":"aura:heatResistCraft"}`. Omit false flags. Use [distinct wearer effect codes](EffectTypes.md#heat-resistant-hands) for independent items or put both operations in one effect for a combined grant.

Require Aura 0.5.77 or later. The old operation is no longer registered. Update provider templates and reissue affected grants. Replace any stored specifications and reapply active snapshots that use the old operation. Existing saved JSON is not rewritten automatically. The C# API and save layout remain unchanged.

## Save format 1

| Location | Role |
| --- | --- |
| World `aura:schemaVersion` | Format marker written with world mode. An absent marker uses the original v1 layout. Unknown versions fail Aura initialization before loading the clock or registering world state. |
| World `aura:elapsedMs` | Persisted unpaused simulation time. Deadlines use this clock. Real time while the server is stopped contributes nothing. |
| World `aura:generation` and `aura:disabled` | Uninstall invalidation and administrative state. A format upgrade must preserve both. |
| Entity `aura` | Versioned active rows, source identities, full specifications, tiers, timer phase, snapshots and reaction budgets. An unknown entity schema is skipped and rejects new applications. |
| Item or entity `aura:stored` | Passive entries, enabled state, deadlines, charges, coating order, wear and wearer reaction budgets. The world format covers these trees without adding item attributes that would affect merging. |
| Block entity `auraStorage` | The [storage behavior](AuraStorage.md) serializes passive doses and block operations with the block. |

Player offline time shifts personal deadlines once. Item and block deadlines continue on the world clock. Wear follows actual durability loss. Area membership is transient and rebuilt from loaded emitters. A saved provider grant waits for its owner to reconfirm it. Explicit uninstall remains destructive.

## Release and migration policy

For 1.x, patch releases preserve the contracts. Minor releases may add compatible functionality. Breaking provider or JSON changes require a new major release and migration guidance. Before 1.0 an intentional exception requires explicit review and a documented change to the candidate baseline.

A future incompatible save layout needs a new format number and a tested reader for the previous supported version. Validate before replacing data. Convert unloaded entities, blocks and stacks lazily with a durable way to distinguish unconverted records. Verify that a repeated load cannot apply the conversion twice. Preserve the uninstall generation, active identifiers, timer phase, charge budgets and accumulated wear. Never relabel a partly converted world as fully upgraded.

## Verification

- [Contract tests](../tests/ContractTests.cs) compare Aura's public signatures with the 0.5.75 baseline and exercise the compiled provider sample. They load [serialized trees](../contracts/save-v1.json) written by 0.5.75 on 1.22.8 using Vintage Story's attribute serializer. Each Base64 value is a vanilla binary attribute tree. The fixture starts at 10,000 ms in generation 7 with a 60-second speed brew, a tier-two grant, a coating with 17.5 wear spent out of 100 and a three-charge shrine expiring at 100,000 ms. The player checkpoint is 12,000 ms. Returning at 20,000 ms should leave 58 seconds on the brew and 80 seconds on the shrine. The world clock and generation are simulated.
- [Schema checks](../tests/verify_schema.py) compare canonical JSON fingerprints in [json-v1.json](../contracts/json-v1.json), validate effect and area examples, exercise a provider extension and reject invalid inputs. Existing runtime checks cover effect compilation, area geometry and HUD configuration.
- Review contract differences before changing the baselines. Preserve the original save fixture. Add separate fixtures for new formats. The compiled tests use simulated services.
