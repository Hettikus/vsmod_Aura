# Aura v1 contracts

Aura 0.5.76 freezes the provider API, effect JSON and save format in preparation for 1.0. The mod version stays on 0.5. The three contracts can evolve independently. Version 1 of the save format does not require adding a version to provider JSON.

## First public release

Aura 1.0 will be the first public release. Upgrades from private development worlds are outside its release scope. The 0.5.75 fixture provides sample data for automated save format checks.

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
| Block entity `auraStorage` | The [storage behavior](AuraStorage.md) serializes its passive tree with the block. |

Player offline time shifts personal deadlines once. Item and block deadlines continue on the world clock. Wear follows actual durability loss. Area membership is transient and rebuilt from loaded emitters. A saved provider grant waits for its owner to reconfirm it. Explicit uninstall remains destructive.

## Release and migration policy

For 1.x, patch releases preserve the contracts. Minor releases may add compatible functionality. Breaking provider or JSON changes require a new major release and migration guidance. Before 1.0 an intentional exception requires explicit review and a documented change to the candidate baseline.

A future incompatible save layout needs a new format number and a tested reader for the previous supported version. Validate before replacing data. Convert unloaded entities, blocks and stacks lazily with a durable way to distinguish unconverted records. Verify that a repeated load cannot apply the conversion twice. Preserve the uninstall generation, active identifiers, timer phase, charge budgets and accumulated wear. Never relabel a partly converted world as fully upgraded.

## Verification

- [Contract tests](../tests/ContractTests.cs) compare Aura's public signatures with the 0.5.75 baseline and exercise the compiled provider sample. They load [serialized trees](../contracts/save-v1.json) written by 0.5.75 on 1.22.8 using Vintage Story's attribute serializer. Each Base64 value is a vanilla binary attribute tree. The fixture starts at 10,000 ms in generation 7 with a 60-second speed brew, a tier-two grant, a coating with 17.5 wear spent out of 100 and a three-charge shrine expiring at 100,000 ms. The player checkpoint is 12,000 ms. Returning at 20,000 ms should leave 58 seconds on the brew and 80 seconds on the shrine. The world clock and generation are simulated.
- [Schema checks](../tests/verify_schema.py) compare canonical JSON fingerprints in [json-v1.json](../contracts/json-v1.json), validate effect and area examples, exercise a provider extension and reject invalid inputs. Existing runtime checks cover effect compilation, area geometry and HUD configuration.
- Review contract differences before changing the baselines. Preserve the original save fixture. Add separate fixtures for new formats. The compiled tests use simulated services.
