"""Assemble the runtime ZIP, then exercise that ZIP through the portable test runner."""
import hashlib
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import zipfile


def package(output, games):
    if not games:
        raise ValueError("A game installation is required to test the package")
    output.mkdir(parents=True, exist_ok=True)
    version = json.loads(Path("modinfo.json").read_text())["version"]
    runner = Path("tests/bin/Release/net10.0")
    with tempfile.TemporaryDirectory(dir=output) as tmp:
        candidate = Path(tmp) / f"aura_{version}.zip"
        files = {name: Path(name) for name in ("modinfo.json", "modicon.png", "LICENSE")}
        files["Aura.dll"] = Path("bin/Release/net10.0/Aura.dll")
        for path in sorted(Path("assets/aura").rglob("*")):
            if path.is_file() and path.suffix in {".json", ".png"}:
                files[path.as_posix()] = path
        with zipfile.ZipFile(candidate, "w", zipfile.ZIP_DEFLATED) as z:
            for name, path in files.items():
                z.write(path, name)
        portable = Path(tmp) / f"aura-tests-{version}.zip"
        with zipfile.ZipFile(candidate) as mod, zipfile.ZipFile(portable, "w", zipfile.ZIP_DEFLATED) as suite:
            if mod.testzip() or set(mod.namelist()) != files.keys():
                raise ValueError("Invalid Aura ZIP contents")
            for image in ("modicon.png", "assets/aura/textures/effects/question.png"):
                if not mod.read(image).startswith(b"\x89PNG\r\n\x1a\n"):
                    raise ValueError(f"Invalid PNG header in {image}")
            for name in mod.namelist():
                suite.writestr("fixture/" + name, mod.read(name))
            for folder in ("hud", "specs", "areas"):
                for path in sorted(Path("examples", folder).glob("*.json")):
                    suite.write(path, f"fixture/{folder}/{path.name}")
            for name in ("Aura.Tests.dll", "Aura.Tests.deps.json", "Aura.Tests.runtimeconfig.json", "invalid-effects.json"):
                suite.write(runner / name, "fixture/" + name)
            suite.write("tests/run-tests.py", "run-tests.py")
            suite.write("docs/WindowsTests.md", "WindowsTests.md")
        print("Candidate SHA-256", hashlib.sha256(candidate.read_bytes()).hexdigest(), flush=True)
        with zipfile.ZipFile(portable) as suite:
            suite.extractall(tmp)
        subprocess.run([sys.executable, "-B", str(Path(tmp) / "run-tests.py"), *games], check=True)
        for path in (candidate, portable):
            path.replace(output / path.name)
            print(output / path.name)


if __name__ == "__main__":
    subprocess.run([sys.executable, "-B", "tests/verify_schema.py"], check=True)
    package(Path("dist"), sys.argv[1:])
