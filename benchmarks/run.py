"""Run a single release build in isolated directories under each target game API."""
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys
import tempfile

def highlight_summary(data):
    """Illustrative CPU-side frame mix from means. No GPU or game-loop measurements."""
    lookup = {(row["name"], row["size"]): row for row in data}
    lines = []
    for row in data:
        if not row["name"].startswith("highlights/frame-"):
            continue
        case = row["name"].split("frame-", 1)[1]
        size = row["size"]
        scan = lookup["highlights/scan-" + case, size]
        sort = lookup["highlights/distance-sort", size]
        def per_second(metric):
            return 4 * (sort[metric] + scan[metric]) + 56 * row[metric]
        lines.append(f"| {case} | {size} | {scan['p95']:.5g} | {row['p95']:.5g} | "
                     f"{per_second('mean'):.5g} | {per_second('allocated'):.5g} |")
    if not lines:
        return []
    return ["### Highlight selection at an assumed 60 frames per second", "",
            "Estimates use four fresh selections with distance sorting and 56 cached selections per second. "
            "The two P95 columns cover selection alone. Sight rays, world queries, culling and drawing are separate or unmeasured.",
            "", "| Case | Animals | Fresh P95 ms | Cached P95 ms | Estimated ms/s | Estimated B/s |",
            "|---|---:|---:|---:|---:|---:|", *lines, ""]


suites = sys.argv[1:]
profile = suites == ["profile"]
if "profile" in suites and not profile:
    raise SystemExit("Run profile separately from standard suites")
runner = Path("benchmarks/bin") / ("Profile" if profile else "Release") / "net10.0"
preview = "1.23.0-rc.1"
games = {"1.22.8": Path(os.getenv("VS_1228", ".refs/1.22.8/vintagestory")),
         preview: Path(os.getenv("VS_123", f".refs/vs-{preview}/game/vintagestory"))}
version = json.loads(Path("modinfo.json").read_text())["version"]
out = Path("dist/benchmarks")
out.mkdir(parents=True,exist_ok=True)
if not set(suites) <= {"highlights","filters","reactions","application","scheduler","scaling","equipment","network","area","emitter","resistance","stress","population","statcost","tagmatch","mix","single","profile"}:
    raise SystemExit("Unknown suite")
name = "aura-" + version + ("-"+"-".join(suites) if suites else "")
metadata = dict(version=version, runner_sha256=hashlib.sha256((runner/"Aura.Benchmarks.dll").read_bytes()).hexdigest(), platform=platform.platform(), dotnet=subprocess.check_output(
    ["dotnet","--version"],text=True).strip(), sha256=hashlib.sha256((runner/"Aura.dll").read_bytes()).hexdigest())
results = {}
report = [f"# Aura {version} benchmark results", "", f"{metadata['platform']} · .NET SDK {metadata['dotnet']}",
          "", "Read [measurement notes](../../docs/Performance.md) before comparing runs. Time columns use milliseconds per batch. "
          "Allocations and heap changes use bytes. GC counts cover the measured samples. Packet columns show the last batch.", ""]
for game, root in games.items():
    print(f"Running {game}",flush=True)
    with tempfile.TemporaryDirectory(dir=out) as folder:
        sandbox = Path(folder)
        for file in ("Aura.dll","Aura.Benchmarks.dll","Aura.Benchmarks.deps.json","Aura.Benchmarks.runtimeconfig.json"):
            shutil.copyfile(runner/file, sandbox/file)
        for library in ("VintagestoryAPI.dll","Lib/0Harmony.dll","Lib/Newtonsoft.Json.dll","Lib/protobuf-net.dll",
                        "Mods/VSEssentials.dll","Mods/VSSurvivalMod.dll","Lib/MonoMod*.dll","Lib/Mono.Cecil*.dll"):
            for file in root.glob(library):
                shutil.copyfile(file,sandbox/file.name)
        capture = out/f"{name}-{game}.json"
        subprocess.run(["dotnet",str(sandbox/"Aura.Benchmarks.dll"),str(capture),*suites],check=True,
                       env={**os.environ,"DOTNET_TieredCompilation":"0"})
        data = results[game] = json.loads(capture.read_text())
        for suite, expected in (("highlights", 63), ("filters", 24)):
            if not suites or suite in suites:
                cases = [(r["name"], r["size"]) for r in data if r["name"].startswith(suite + "/")]
                if len(cases) != expected or len(set(cases)) != expected:
                    raise RuntimeError(f"Incomplete or duplicate {suite} output for {game}")
    if profile and (len(data) != 9 or any("phases" not in row for row in data)):
        raise RuntimeError("Incomplete profile output")
    report += [f"## {game}", "",
               "| Workload | Size | Samples | Repeat | First | Mean | Median | P95 | P99 | Max | CPU | Alloc | Heap Δ | GC 0/1/2 | Units/s | Calls | Deliveries | Payload | Stat writes | Target |",
               "|"+"---|"*20]
    for r in data:
        net=r["net"] or {}
        metrics=[r["name"],r["size"],r["n"],r["repeat"]]
        metrics.extend(f"{r[key]:.5g}" for key in ["cold","mean","median","p95","p99","max","cpu","allocated"])
        metrics.extend([r["retained"],"/".join(map(str,r["gc"])),round(r["throughput"])])
        metrics.extend(net.get(k,"") for k in ["Calls","Deliveries","Bytes"])
        report.append("| "+" | ".join(map(str,metrics+[r["statWrites"] if r["statWrites"] is not None else "",r["status"]]))+" |")
    report.append("")
    report += highlight_summary(data)
    if profile:
        report += ["Exclusive time and allocated bytes per ten applications. Instrumentation affects timing.", "",
                   "| Workload | Phase | Calls | Mean ms | Median ms | P95 ms | Bytes |", "|"+"---|"*7]
        for row in data:
            for phase, values in row["phases"].items():
                metrics = [row["name"], phase, values["calls"]]
                metrics.extend(f"{values[k]:.6g}" for k in ("mean","median","p95","allocated"))
                report.append("| " + " | ".join(map(str,metrics)) + " |")
        report.append("")
if [(r["name"],r["size"]) for r in results["1.22.8"]] != [(r["name"],r["size"]) for r in results[preview]]:
    raise RuntimeError("Mismatched scenario lists")
(out/f"{name}.json").write_text(json.dumps(dict(metadata=metadata,results=results),indent=2)+"\n")
(out/f"{name}.md").write_text("\n".join(report)+"\n", encoding="utf-8")
print(out/f"{name}.md")
