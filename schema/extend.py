"""Combine provider operation schemas with Aura's editor schema, without a game install."""
import argparse
import json
import re
from copy import deepcopy
from pathlib import Path


def extend(base, extensions):
    result = deepcopy(base)
    definitions = result["definitions"]
    known = set()
    for extension in extensions:
        for code, rule in extension.items():
            if not re.fullmatch(r"(?!aura:)[\w.-]+:[\w.-]+", code) or code in known:
                raise ValueError(f"Invalid, reserved or duplicate operation {code}")
            if rule.get("properties", {}).get("type") != {"const": code}:
                raise ValueError(f"Declare properties.type.const as {code}")
            known.add(code)
            # Constrain the shared provider branch wherever it appears, including
            # mixed item lists and block operations. C# enforces the host role.
            definitions["providerOperation"].setdefault("allOf",[]).append({
                "if":{"properties":{"type":{"const":code}}}, "then":rule})
    return result


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("extensions", nargs="+", type=Path)
    parser.add_argument("-o", "--output", required=True, type=Path)
    args = parser.parse_args()
    base = Path(__file__).with_name("aura-effect.schema.json")
    if args.output.resolve() in {p.resolve() for p in [base,*args.extensions]}:
        parser.error("Choose a separate output file")
    combined = extend(json.loads(base.read_text(encoding="utf-8")),
                      [json.loads(p.read_text(encoding="utf-8")) for p in args.extensions])
    args.output.write_text(json.dumps(combined,indent=2,ensure_ascii=False)+"\n",encoding="utf-8")
