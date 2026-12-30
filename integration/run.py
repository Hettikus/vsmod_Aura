"""Run Aura's Atlas suite or a separate compatibility profile per game installation."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import socket
import subprocess
import sys
import zipfile

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent


def check_stratum_ipc(game):
    """Diagnose restricted Linux runners before Stratum starts retrying its local pipe."""
    if not sys.platform.startswith("linux") or not (game / "StratumServer").is_file():
        return
    try:
        with socket.socket(socket.AF_UNIX, socket.SOCK_STREAM):
            pass
    except PermissionError:
        print("Warning: this environment denies Unix socket creation. Stratum's metrics pipe will fail. "
              "Run this test with local Unix sockets allowed. See docs/Atlas.md.", file=sys.stderr)


def stage(profile):
    dest = HERE / "obj" / "compat" / profile if profile else HERE / "obj" / "staged"
    dest.mkdir(parents=True, exist_ok=True)
    projects = (ROOT,) if profile else (ROOT, ROOT / "testprovider")
    for project in projects:
        info = json.loads((project / "modinfo.json").read_text())
        mod = info["modid"]
        package = ROOT / "dist" / f"{mod}_{info['version']}.zip"
        with zipfile.ZipFile(package) as archive:
            if json.loads(archive.read("modinfo.json")) != info or archive.testzip():
                raise ValueError(f"Bad package or metadata mismatch in {package}")
            if mod == "aura":
                (dest / "Aura.dll").write_bytes(archive.read("Aura.dll"))
        shutil.copyfile(package, dest / f"{mod}.zip")
        print("Staged", package.name, flush=True)
    return dest


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("games", type=Path, nargs="+")
    parser.add_argument("--compat", choices=["control", "arl", "pml", "both"],
                        help="Run the optional compatibility scenarios in place of the ordinary suite")
    parser.add_argument("--mods", type=Path, help="Directory with the requested third-party ZIPs")
    parser.add_argument("--strict", action="store_true", help="Fail on known compatibility log findings too")
    args = parser.parse_args()
    if not args.compat and (args.mods or args.strict):
        parser.error("--mods and --strict require --compat")
    if args.compat and args.compat != "control" and not (args.mods and args.mods.is_dir()):
        parser.error("Pass --mods with the directory of third-party packages")
    dest = stage(args.compat)
    if args.compat:
        from compatibility import check_report, stage_mods
        try:
            stage_mods(args.compat, args.mods, dest)
        except ValueError as exc:
            parser.error(str(exc))
    failed = []
    results = HERE / "obj" / "results"
    for i, folder in enumerate(args.games):
        game = folder.resolve()
        if not all((game / name).is_file() for name in
                   ("VintagestoryAPI.dll", "VintagestoryLib.dll", "assets/game/lang/languages.json")):
            parser.error(f"Pass a complete game installation: {game}")
        check_stratum_ipc(game)
        if (game.parent.parent / "assets").is_dir():
            print(f"Warning: VS may load developer assets from {game.parent.parent / 'assets'}. "
                  "Use a separate installation to isolate this server.", file=sys.stderr)
        # xUnit discovery may load the API before Atlas can redirect it. Keep
        # test binaries isolated even for two different forks of the same version.
        variant = hashlib.sha256((game / "VintagestoryAPI.dll").read_bytes()).hexdigest()[:16]
        if args.compat:
            variant = f"compat-{args.compat}-{variant}"
        report = results / (f"{variant}.trx" if args.compat else f"server-{i+1}.trx")
        print("Testing", game, flush=True)
        cmd = ["dotnet", "test", "Aura.Integration.csproj", "-c", "Release",
               f"-p:OutputPath=bin/{variant}/Release/", f"-p:IntermediateOutputPath=obj/{variant}/",
               "--logger", "console;verbosity=detailed", "--logger", f"trx;LogFileName={report.name}",
               "--results-directory", str(results)]
        if args.compat:
            cmd.append(f"-p:Compatibility={args.compat}")
        previous = report.stat().st_mtime_ns if report.exists() else None
        run = subprocess.run(cmd, cwd=HERE, env=dict(os.environ, VINTAGE_STORY=str(game)))
        ok = run.returncode == 0
        if args.compat:
            if report.exists() and report.stat().st_mtime_ns != previous:
                ok = check_report(report, args.compat, args.strict) and ok
            else:
                print("Missing fresh Atlas report", report, file=sys.stderr)
                ok = False
        if not ok:
            failed.append(str(game))
    if failed:
        sys.exit("Failed Atlas installations: " + ", ".join(failed))


if __name__ == "__main__":
    main()
