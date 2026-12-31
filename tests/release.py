"""Build and check local Aura release candidates. Never download or redistribute the game."""
import argparse
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile

from check_source import ROOT, PROJECTS, content, documentation, metadata, verify
from package import package
from testprovider import build as testprovider


def compile_project(project, game, output=None):
    cmd = ["dotnet", "build", str(project), "-c", "Release", "-warnaserror",
           "-p:UseSharedCompilation=false", f"-p:GameDir={game}"]
    if output:
        cmd.extend(["-o", str(output)])
    subprocess.run(cmd, check=True)


def sample_archives(folder, version):
    sample = ROOT / "examples/MinimalProvider"
    with zipfile.ZipFile(folder / f"aurasample_{version}.zip", "w", zipfile.ZIP_DEFLATED) as z:
        z.write(sample / "bin/Release/net10.0/AuraSample.dll", "AuraSample.dll")
        z.write(sample / "modinfo.json", "modinfo.json")
        z.write("LICENSE")
    with zipfile.ZipFile(folder / f"aurasample-source-{version}.zip", "w", zipfile.ZIP_DEFLATED) as z:
        for name in ("AuraSample.csproj", "Stride.cs", "modinfo.json"):
            z.write(sample / name, name)
        z.write("docs/MinimalProvider.md", "MinimalProvider.md")
        z.write("LICENSE")


def check_archives(folder, versions):
    hashes = []
    for path in sorted(folder.glob("*.zip")):
        with zipfile.ZipFile(path) as z:
            if z.testzip() or len(set(z.namelist())) != len(z.namelist()):
                raise ValueError(f"Invalid archive {path}")
            if "modinfo.json" in z.namelist():
                import json
                info = json.loads(z.read("modinfo.json"))
                if versions[info["modid"]] != info["version"]:
                    raise ValueError(f"Wrong mod version in {path}")
            if path.name.startswith("aura-test-kit_"):
                for mod in ("aura", "auratestprovider"):
                    name = f"{mod}_{versions[mod]}.zip"
                    if z.read(name) != (folder / name).read_bytes():
                        raise ValueError(f"Wrong {mod} in test kit")
        hashes.append(f"{hashlib.sha256(path.read_bytes()).hexdigest()}  {path.name}")
    (folder / "SHA256SUMS").write_text("\n".join(hashes) + "\n", encoding="ascii")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stable", type=Path, default=Path(".refs/1.22.8/vintagestory"))
    parser.add_argument("--preview", type=Path, default=Path(".refs/vs-1.23.0-rc.1/game/vintagestory"))
    args = parser.parse_args()
    games = [args.stable.resolve(), args.preview.resolve()]
    os.chdir(ROOT)
    for game in games:
        if not (game / "VintagestoryAPI.dll").is_file():
            parser.error(f"Missing VintagestoryAPI.dll under {game}")
    if (games[0] / "VintagestoryAPI.dll").read_bytes() == (games[1] / "VintagestoryAPI.dll").read_bytes():
        parser.error("Supply separate 1.22.8 and current 1.23 game installations")
    versions = metadata()
    verify()
    content(versions)
    documentation()
    dist = ROOT / "dist"
    dist.mkdir(exist_ok=True)
    with tempfile.TemporaryDirectory(dir=dist) as temp:
        staging = Path(temp)
        compile_project("tests/Aura.Tests.csproj", games[0])
        for project in PROJECTS[1:]:
            compile_project(project, games[0])
            compile_project(project, games[1], staging / "preview" / Path(project).stem)
        package(staging, games)
        sample_archives(staging, versions["aurasample"])
        testprovider.pack(staging)
        testprovider.kit(staging)
        check_archives(staging, versions)
        for archive in sorted(staging.glob("*.zip")):
            archive.replace(dist / archive.name)
            print("Verified", dist / archive.name)
        (staging / "SHA256SUMS").replace(dist / "SHA256SUMS")


if __name__ == "__main__":
    main()
