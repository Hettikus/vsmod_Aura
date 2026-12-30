"""Assemble the portable benchmark ZIP from existing Release and Profile builds."""
import argparse
import ast
import json
from pathlib import Path
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[1]
BIN = Path("benchmarks/bin")
BINARY_FILES = ("Aura.dll", "Aura.Benchmarks.dll", "Aura.Benchmarks.deps.json",
                "Aura.Benchmarks.runtimeconfig.json")


def package(artifacts=None):
    version = json.loads((ROOT / "modinfo.json").read_text(encoding="utf-8"))["version"]
    dist = ROOT / "dist"
    dist.mkdir(exist_ok=True)
    suffix = "-dev" if artifacts else ""
    artifacts = artifacts or dist
    paths = [Path(p) for p in ("modinfo.json", "LICENSE", "benchmarks/run.py",
                               "docs/Performance.md", "docs/WindowsTests.md", "docs/PerfOpt.md",
                               "docs/Reactions.md", "docs/benchmarks/aura-0.5.68.md",
                               "docs/benchmarks/aura-0.5.68.json")]
    for group in ("specs", "areas"):
        paths.extend(p.relative_to(ROOT) for p in sorted((ROOT / "examples" / group).glob("*.json")))
    for mode in ("Release", "Profile"):
        paths.extend(BIN / mode / "net10.0" / file for file in BINARY_FILES)
    with tempfile.TemporaryDirectory(dir=dist) as temp:
        path = Path(temp) / f"aura-benchmarks-{version}{suffix}.zip"
        with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as archive:
            archive.write(ROOT / "benchmarks/README.md", "README.md")
            for entry in paths:
                archive.write(ROOT / entry, entry.as_posix())
        with (zipfile.ZipFile(path) as archive,
              zipfile.ZipFile(artifacts / f"aura_{version}.zip") as mod,
              zipfile.ZipFile(artifacts / f"aura-tests-{version}.zip") as tests):
            if archive.testzip() or len(set(archive.namelist())) != len(paths)+1:
                raise ValueError("Invalid benchmark archive")
            ast.parse(archive.read("benchmarks/run.py"))
            if archive.read("modinfo.json") != mod.read("modinfo.json"):
                raise ValueError("Inconsistent mod metadata")
            for mode in ("Release", "Profile"):
                prefix = f"benchmarks/bin/{mode}/net10.0/"
                deps = json.loads(archive.read(prefix + "Aura.Benchmarks.deps.json"))
                if f"Aura/{version}" not in deps["libraries"]:
                    raise ValueError(f"Stale {mode} dependencies")
                if archive.read(prefix + "Aura.dll") != (ROOT / "bin" / mode / "net10.0/Aura.dll").read_bytes():
                    raise ValueError(f"Stale {mode} library")
            if not (archive.read("benchmarks/bin/Release/net10.0/Aura.dll") ==
                    mod.read("Aura.dll") == tests.read("fixture/Aura.dll")):
                raise ValueError("Release DLL differs from mod or test archive")
            if archive.read("benchmarks/bin/Profile/net10.0/Aura.dll") == mod.read("Aura.dll"):
                raise ValueError("Profile build lacks separate instrumentation")
        dest = dist / path.name
        path.replace(dest)
        print("Verified", dest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--artifacts", type=Path, help="Verify against an isolated mod and test ZIP pair and label the output -dev")
    package(parser.parse_args().artifacts)
