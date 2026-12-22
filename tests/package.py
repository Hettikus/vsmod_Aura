"""Test one candidate ZIP with each supplied game install before publishing it."""
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

version = json.loads(Path("modinfo.json").read_text())["version"]
output = Path("dist") / f"aura_{version}.zip"
output.parent.mkdir(exist_ok=True)
runner = Path("tests/bin/Release/net10.0")

with tempfile.TemporaryDirectory(dir=output.parent) as tmp:
    candidate = Path(tmp) / output.name
    with zipfile.ZipFile(candidate, "w", zipfile.ZIP_DEFLATED) as package:
        package.write("bin/Release/net10.0/Aura.dll", "Aura.dll")
        package.write("modinfo.json")
        package.write("modicon.png")
        package.write("LICENSE")
        for asset in sorted(Path("assets/aura").rglob("*.json")):
            package.write(asset, asset.as_posix())
    print("Candidate SHA-256", hashlib.sha256(candidate.read_bytes()).hexdigest(), flush=True)
    for index, directory in enumerate(sys.argv[1:]):
        game = Path(directory).resolve()
        print("Checking", game, flush=True)
        sandbox = Path(tmp) / str(index)
        with zipfile.ZipFile(candidate) as package:
            package.extractall(sandbox)
        shutil.copytree("examples/hud", sandbox / "hud")
        # Test self-contained sample specifications against the packaged library.
        shutil.copytree("examples/specs", sandbox / "specs")
        for name in ("Aura.Tests.dll", "Aura.Tests.deps.json", "Aura.Tests.runtimeconfig.json"):
            shutil.copyfile(runner / name, sandbox / name)
        for name in ("VintagestoryAPI.dll", "Lib/0Harmony.dll", "Lib/Newtonsoft.Json.dll", "Lib/protobuf-net.dll", "Mods/VSEssentials.dll", "Mods/VSSurvivalMod.dll"):
            shutil.copyfile(game / name, sandbox / Path(name).name)
        for pattern in ("MonoMod*.dll", "Mono.Cecil*.dll"):
            for lib in (game / "Lib").glob(pattern):
                shutil.copyfile(lib, sandbox / lib.name)
        subprocess.run(["dotnet", "Aura.Tests.dll"], cwd=sandbox, check=True)

    candidate.replace(output)
print(output)
