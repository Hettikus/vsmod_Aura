# Validating Aura effects

[Aura Designer](https://hettikus.github.io/vsmod_Aura/) bundles the current schema. Import or paste one effect at a time. For a block behavior such as `AuraEmitter`, edit an individual entry in `effects`, then put the exported JSON back into the behavior. A valid document can still refer to a missing asset, operation or presentation handler. Use [the offline editor](../designer/README.md) from the matching release when targeting an older schema.

Use the [draft-07 schema](../schema/aura-effect.schema.json) while authoring JSON. Use the server API when loading effect specifications from JSON or C#. The game never loads the editor schema. Server and client installations need only the mod ZIP.

The [v1 contract](Contracts.md#json) covers the published schema and existing defaults. Keep format metadata outside the specification. Providers can continue passing complete specifications directly through C#.

## VS Code setup

Copy `aura-effect.schema.json` into your project's `schema` folder. Add this association to `.vscode/settings.json`. Adjust the pattern to select your standalone effect files.

```json
{
  "json.schemas": [
    {
      "fileMatch": ["/examples/specs/*.json"],
      "url": "./schema/aura-effect.schema.json"
    }
  ]
}
```

Open [a sample](../examples/specs/low-health-fury.json) and request completions within an operation. Select the operation type before its parameters. For `aura:modifyItemStat`, the schema limits `stat` to supported item keys. For `aura:modifyStat`, it suggests [vanilla stat names](EffectTypes.md#vanilla-stat-keys) while accepting your own keys. Try changing the sample's `exponent` to `-2` to check the association.

The schema describes one complete effect per document. Keep editor metadata outside gameplay data. An inline `$schema` property is an unknown effect field. If your mod embeds effects in a larger JSON file, reference the Aura schema from the appropriate field in your mod's editor schema. For example, a wrapper schema next to the Aura schema can use the following structure.

```json
{
  "$schema": "http://json-schema.org/draft-07/schema#",
  "type": "object",
  "properties": {
    "effects": {
      "type": "array",
      "items": { "$ref": "./aura-effect.schema.json" }
    }
  }
}
```

## Validation at configuration load

The editor can validate [custom item and block parameters](../schema/example.operations.json) with the provider extension. Only the server registry knows which host interface a type implements. Validate a full specification before shipping it. A storage preview can check conflicts without running [provider callbacks](HostOperations.md#selection-persistence-and-limits).

After server operation registration finishes, call `ValidateJson` once for each JSON specification. Retain the returned immutable `EffectSpec` for later application. The optional provider argument identifies the mod reporting the error.

```csharp
EffectSpec LoadEffect(AuraSystem aura, string json, ICoreAPI api)
{
    try
    {
        return aura.ValidateJson(json, provider: "salchemy");
    }
    catch (AuraValidationException error)
    {
        api.Logger.Error("{0}", error.Message);
        throw;
    }
}
```

For C# specifications, call `aura.Validate(spec)` or `aura.Validate(spec, provider: "salchemy")`. Include construction of `EffectSpec` inside your error handler because parsing and presentation validation can fail before the call. `ValidateJson` covers both stages. Avoid an explicit validation call immediately before every application. Application already compiles the specification. A valid specification can still be unavailable or fail a recipient condition. Use [operation discovery](DEVELOPERS.md#operation-discovery) and [previews](DEVELOPERS.md#application-previews) for those checks.

## Diagnostics

`AuraValidationException` inherits from `ArgumentException`. Its message and properties describe the first reported error. A negative exponent on a nested wearer effect can produce the following diagnostic.

```text
Invalid Aura specification
Provider: salchemy
Effect: shared:gift
Operation: aura:modifyStat
Path: wearerEffects[0].operations[1].scaling.exponent
Expected: A positive finite number
Received: -2
```

| Property | Meaning |
|---|---|
| `Provider` | Explicit provider ID when supplied. Otherwise the effect code domain is a fallback. It cannot identify the calling assembly. |
| `EffectCode` | The effect containing the invalid setting, including a child effect when available |
| `OperationType` | Operation being configured, when applicable |
| `Path` | Zero-based path from the specification root. A rule involving multiple fields can identify the owning object. `$` means the root. |
| `Expected` | Constraint or validation message |
| `Received` | JSON representation of the input, abbreviated for long values. A missing field gives C# null and displays as `<missing>`. A literal JSON null gives the string `null`. |

For malformed JSON, syntax diagnostics include the reader's location when available. The effect code can be unknown at this stage. Duplicate keys are invalid. The runtime checks relationships that the schema cannot fully verify, such as unequal scaling endpoints, increasing ranges, registered operation types and custom configuration rules.

Administrators can enable **Debug → Enable testing commands** and try the following intentionally invalid command. It does not apply the effect.

```text
/aura validatejson {"code":"test:heal","operations":[{"type":"aura:modifyHealth","value":"bad"}]}
```

Expect `operations[0].value`. The same exception is reported by JSON application and preview commands. A valid `/aura applyjson` executes the effect.

## Third-party operations

The base schema reserves the `aura:` namespace for known built-ins. It accepts other qualified operation types with their own fields. Providers must still [register their operations](DEVELOPERS.md#operation-discovery) in C#. Provide field-level errors from `Configure` using the original settings object so Aura can retain the path.

```csharp
if (settings["amount"]?.Type != JTokenType.Integer)
    throw AuraValidationException.ForField(settings, "amount", "An integer");
```

A plain `ArgumentException` from `Configure` is reported against the operation object. Use `ForField` on a nested settings object to identify a deeper field.

To offer editor support, distribute a JSON object mapping each qualified operation code to a draft-07 schema. See [the example extension](../schema/example.operations.json) for [example:restoreHealth](../examples/specs/heal.json). Set `properties.type.const` to the exact map key. Each operation can describe required fields, types, descriptions and defaults. Use self-contained definitions since the tool embeds each rule directly into the combined schema.

Run this command from the Aura repository root. Supply additional extension files as extra positional arguments. The helper uses only the Python standard library.

```sh
python3 schema/extend.py schema/example.operations.json -o schema/my-mod.schema.json
```

Point the editor association at the generated file. For a registered extension code, the provider rule replaces the open fallback everywhere, including wearer effects. Other domains remain open. The tool rejects duplicate extension codes and overrides of Aura built-ins. Regenerate the combined schema after updating Aura or the provider's rules.

## Maintaining the schema

Edit [generate.py](../schema/generate.py), regenerate the standalone JSON and commit both files. The schema checks require Python 3 and the `jsonschema` package (4.x) in the build environment.

```sh
python3 schema/generate.py
python3 -B tests/verify_schema.py
```

[Packaging](../tests/package.py) runs the schema checks before publishing a ZIP. They check the draft, generated file, built-in registration coverage, example specifications, [invalid fixtures](../tests/invalid-effects.json) and provider extension behavior. The C# suite compiles the same examples and rejects the same fixtures on both supported game versions. Update both the runtime and schema when changing a contract.
