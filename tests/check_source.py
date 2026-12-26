"""Checks that also run on hosted CI without Vintage Story binaries."""
import json
import re
from pathlib import Path
from urllib.parse import unquote
from xml.etree import ElementTree
from jsonschema import Draft7Validator
from verify_schema import verify

ROOT = Path(__file__).resolve().parents[1]
PROJECTS = ("Aura.csproj", "examples/MinimalProvider/AuraSample.csproj", "testprovider/AuraTestProvider.csproj")


def load(path):
    return path.read_text(encoding="utf-8")


def metadata():
    versions = {}
    for entry in PROJECTS:
        path = ROOT / entry
        info = json.loads(load(path.parent / "modinfo.json"))
        version = ElementTree.parse(path).findtext("PropertyGroup/Version")
        if info["version"] != version or not re.fullmatch(r'\d+\.\d+\.\d+(?:-rc\.[1-9][0-9]*)?', version):
            raise ValueError(f"{path} and modinfo.json must have the same release version")
        if entry != PROJECTS[0] and info["dependencies"]["aura"] != versions["aura"]:
            raise ValueError(f"Update the Aura dependency in {path.parent}/modinfo.json")
        versions[info["modid"]] = version
    return versions


def operations(spec):
    for operation in spec.get("operations", []):
        yield operation["type"]
    for child in spec.get("wearerEffects", []):
        yield from operations(child)


def content(versions):
    for path in ROOT.glob("assets/**/*.json"):
        json.loads(load(path))
    validator = Draft7Validator(json.loads(load(ROOT / "schema/aura-effect.schema.json")))
    presets = json.loads(load(ROOT / "testprovider/presets.json"))
    for preset in presets.values():
        validator.validate(preset)
    registered = set(re.findall(r'Register<\w+>\("(aura:\w+)"\)', load(ROOT / "src/Core/Definition.cs")))
    covered = {op for spec in presets.values() for op in operations(spec) if op.startswith("aura:")}
    if registered != covered:
        raise ValueError(f"Missing or unknown test provider operations: {registered ^ covered}")
    instructions = load(ROOT / "docs/AuraTestProvider.md")
    for mod in ("aura", "auratestprovider"):
        if f"{mod}_{versions[mod]}.zip" not in instructions:
            raise ValueError(f"Stale {mod} version in AuraTestProvider.md")
    if f"Ready with {len(presets)} presets" not in instructions:
        raise ValueError("Update the preset count in AuraTestProvider.md")
    print(f"Checked {len(presets)} provider presets and all mod versions")


def documentation():
    # Project docs use simple inline Markdown links and GitHub heading anchors.
    errors = []
    for path in sorted((ROOT / "docs").glob("*.md")):
        if path.name.endswith("comparison.md"):
            continue
        body = re.sub(r'```.*?```', '', load(path), flags=re.S)
        for link in re.findall(r'\]\(([^)\s]+)\)', body):
            if re.match(r'^\w+:', link):
                continue
            part, _, anchor = unquote(link).partition('#')
            target = path.parent / part if part else path
            if not target.exists():
                errors.append(f"{path.name} missing {link}")
            elif anchor and target.suffix == ".md":
                headings = re.findall(r'^#+ +(.+)$', load(target), re.M)
                ids = {re.sub(r'[^\w -]', '', h.lower()).replace(' ', '-') for h in headings}
                if anchor not in ids:
                    errors.append(f"{path.name} unknown heading {link}")
    if errors:
        raise ValueError("\n".join(errors))
    print("Documentation links passed")


if __name__ == "__main__":
    import os
    os.chdir(ROOT)
    verify()
    content(metadata())
    documentation()
