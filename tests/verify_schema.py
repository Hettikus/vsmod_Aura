"""Check the published schema, extension example and fixtures shared with the C# runner."""
import hashlib
import json
from pathlib import Path
import re
import sys
from jsonschema import Draft7Validator

sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from schema.generate import render
from schema.extend import extend


def load(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def verify():
    file = Path("schema/aura-effect.schema.json")
    if file.read_text(encoding="utf-8") != render():
        raise ValueError("Stale schema. Run python3 schema/generate.py")
    # Freeze the published schema and the separately parsed HUD and area examples.
    # Object order and whitespace are irrelevant. Arrays retain their gameplay order.
    for path, expected in load("contracts/json-v1.json").items():
        canonical = json.dumps(load(path), sort_keys=True, separators=(",", ":")).encode()
        if hashlib.sha256(canonical).hexdigest() != expected:
            raise ValueError(f"{path} changed. Review v1 compatibility in docs/Contracts.md")
    schema = load(file)
    Draft7Validator.check_schema(schema)
    validator = Draft7Validator(schema)
    definitions = schema["definitions"]
    names = [entry["$ref"].split("/")[-1] for entry in definitions["operation"]["oneOf"]]
    operations = {definitions[name]["properties"]["type"]["const"] for name in names if name!="providerOperation"}
    registered = set(re.findall(r'Register<\w+>\("(aura:\w+)"\)',Path("src/Core/Definition.cs").read_text()))
    if not registered or operations != registered:
        raise ValueError(f"Registration/schema mismatch: {operations ^ registered}")
    examples = list(Path("examples/specs").glob("*.json"))
    for path in examples:
        try:
            validator.validate(load(path))
        except Exception as error:
            raise ValueError(f"{path}: {error}") from error
    for path in Path("examples/areas").glob("*.json"):
        for behavior in load(path)["entityBehaviors"]:
            if behavior["name"] == "AuraEmitter":
                for spec in behavior["properties"]["effects"]:
                    validator.validate(spec)
    invalid = load("tests/invalid-effects.json")
    for name, spec in invalid.items():
        if validator.is_valid(spec):
            raise ValueError(f"Editor accepted invalid example {name}")
    extended = extend(schema,[load("schema/example.operations.json")])
    Draft7Validator.check_schema(extended)
    custom = Draft7Validator(extended)
    for spec, field in [("tool-yield","bonus"),("station-speed","factor")]:
        host = load(f"examples/specs/{spec}.json")
        custom.validate(host)
        host["operations"][0][field] = -1
        if custom.is_valid(host):
            raise ValueError(f"{spec} skipped its provider schema")
    example = load("examples/specs/heal.json")
    custom.validate(example)
    example["operations"][0]["amount"] = "invalid"
    validator.validate(example)
    if custom.is_valid(example):
        raise ValueError("Provider fallback bypassed extension")
    example["operations"] = [{"type":"other:operation","options":{"anything":True}}]
    custom.validate(example)
    example["duration"] = {"type":"permanent"}
    example["operations"] = [{"type":"aura:modifyStat","stat":"example:customStat","value":2}]
    custom.validate(example)
    print(f"Schema passed: {len(operations)} built-ins, {len(examples)} examples, {len(invalid)} negative cases and provider extension")


if __name__ == "__main__":
    verify()
