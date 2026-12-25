"""Run precompiled Aura functional tests using local game libraries."""
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parent
if len(sys.argv) < 2:
    raise SystemExit("Pass one or more Vintage Story server directories.")
for arg in sys.argv[1:]:
    game = Path(arg).resolve()
    print("Checking", game, flush=True)
    with tempfile.TemporaryDirectory() as tmp:
        target = Path(tmp) / "test"
        shutil.copytree(root / "fixture", target)
        for name in ("VintagestoryAPI.dll", "Lib/0Harmony.dll", "Lib/Newtonsoft.Json.dll",
                     "Lib/protobuf-net.dll", "Mods/VSEssentials.dll", "Mods/VSSurvivalMod.dll"):
            shutil.copyfile(game / name, target / Path(name).name)
        for pattern in ("MonoMod*.dll", "Mono.Cecil*.dll"):
            for lib in (game / "Lib").glob(pattern):
                shutil.copyfile(lib, target / lib.name)
        subprocess.run(["dotnet", "Aura.Tests.dll"], cwd=target, check=True)
