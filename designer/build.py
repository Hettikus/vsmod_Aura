"""Bundle Aura's current schema, reference material and editor into one offline file."""
from pathlib import Path
import base64
import json
import re

HERE = Path(__file__).resolve().parent
AURA = HERE.parent


def read(path):
    return path.read_text(encoding="utf-8")


def catalogue():
    schema = json.loads(read(AURA / "schema/aura-effect.schema.json"))
    definitions = schema["definitions"]
    docs = read(AURA / "docs/EffectTypes.md")
    descriptions = dict(re.findall(
        r"^\| \[`(aura:\w+)`\].*?\| [^|]+\| [^|]+\| (.+?) \|$", docs, re.M))
    examples = {p.stem: json.loads(read(p)) for p in sorted((AURA / "examples/specs").glob("*.json"))}
    # Follow the duration/trigger branches that constrain operations by type.
    def allowlist(branch):
        return branch["properties"]["operations"]["items"]["properties"]["type"]["anyOf"][0]["enum"]

    timing = definitions["effectBody"]["allOf"][0]["else"]["allOf"][1]
    modes = dict(instant=allowlist(timing["then"]),
                 interval=allowlist(timing["else"]["then"]),
                 continuous=allowlist(timing["else"]["else"]))
    stat_hints = {name: f"Example {value} · {hint.replace(chr(96), '')}" for name, value, hint in re.findall(
        r"^\| [`](\w+)[`] \| [`](-?[.\d]+)[`] \| (.*?) \| \[VS\]", docs, re.M)}
    descriptions = {name: re.sub(r"\[([^]]+)\]\([^)]+\)", r"\1", text.replace("`", ""))
                    for name, text in descriptions.items()}
    builtins = {definitions[op["$ref"].split("/")[-1]]["title"]
                for op in definitions["operation"]["oneOf"] if not op["$ref"].endswith("/providerOperation")}
    if set.union(*map(set, modes.values())) != builtins:
        raise ValueError("Check effectBody trigger and duration rules against the designer")
    return dict(schema=schema, modes=modes, examples=examples, descriptions=descriptions, statHints=stat_hints,
                version=json.loads(read(AURA / "modinfo.json"))["version"])


def render():
    data = json.dumps(catalogue(), ensure_ascii=False, separators=(",", ":")).replace("<", "\\u003c")
    voices = {path.stem: base64.b64encode(path.read_bytes()).decode("ascii")
              for path in sorted((HERE / "voices").glob("*.ogg"))}
    html = read(HERE / "template.html").replace("/*LICENSES*/", read(AURA / "LICENSE") + "\n/*LICENSES*/")
    for marker, file in [("CSS", "styles.css"), ("SCENE", "scene.js"), ("HELP", "help.js"), ("EDITOR", "editor.js"),
                         ("LICENSES", "vendor/licenses.txt"), ("AJV", "vendor/ajv.min.js"),
                         ("VOICE_CREDITS", "voices/NOTICE.txt"), ("AUDIO", "audio.js")]:
        html = html.replace(f"/*{marker}*/", read(HERE / file))
    return (html.replace("/*DATA*/", data).replace("/*VOICE*/", read(HERE / "voice.js"))
            .replace("/*SAMPLES*/", json.dumps(voices)))


if __name__ == "__main__":
    output = HERE / "index.html"
    output.write_text(render(), encoding="utf-8")
    print(f"{output} ({output.stat().st_size:,} bytes)")
