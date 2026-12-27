"""Stage packaged mods and run the complete ordered Atlas suite once per game installation."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
STAGE = HERE / "obj" / "staged"


def stage():
    STAGE.mkdir(parents=True, exist_ok=True)
    for project in (ROOT, ROOT / "testprovider"):
        info = json.loads((project / "modinfo.json").read_text())
        mod = info["modid"]
        package = ROOT / "dist" / f"{mod}_{info['version']}.zip"
        with zipfile.ZipFile(package) as archive:
            if json.loads(archive.read("modinfo.json")) != info or archive.testzip():
                raise ValueError(f"Bad package or metadata mismatch in {package}")
            if mod == "aura":
                (STAGE / "Aura.dll").write_bytes(archive.read("Aura.dll"))
        shutil.copyfile(package, STAGE / f"{mod}.zip")
        print("Staged", package.name, flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("games", type=Path, nargs="+")
    args = parser.parse_args()
    stage()
    failed = []
    for i, folder in enumerate(args.games):
        game = folder.resolve()
        if not all((game / name).is_file() for name in
                   ("VintagestoryAPI.dll", "VintagestoryLib.dll", "assets/game/lang/languages.json")):
            parser.error(f"Pass a complete game installation: {game}")
        if (game.parent.parent / "assets").is_dir():
            print(f"Warning: VS may load developer assets from {game.parent.parent / 'assets'}. "
                  "Use a separate installation to isolate this server.", file=sys.stderr)
        # xUnit discovery may load the API before Atlas can redirect it. Keep
        # test binaries isolated even for two different forks of the same version.
        variant = hashlib.sha256((game / "VintagestoryAPI.dll").read_bytes()).hexdigest()[:16]
        print("Testing", game, flush=True)
        cmd = ["dotnet", "test", "Aura.Integration.csproj", "-c", "Release",
               f"-p:OutputPath=bin/{variant}/Release/", f"-p:IntermediateOutputPath=obj/{variant}/",
               "--logger", "console;verbosity=detailed", "--logger", f"trx;LogFileName=server-{i+1}.trx",
               "--results-directory", str(HERE / "obj" / "results")]
        if subprocess.run(cmd, cwd=HERE, env=dict(os.environ, VINTAGE_STORY=str(game))).returncode:
            failed.append(str(game))
    if failed:
        sys.exit("Failed Atlas installations: " + ", ".join(failed))


if __name__ == "__main__":
    main()
