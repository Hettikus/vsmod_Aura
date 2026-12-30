# Aura benchmark kit

Extract **the entire ZIP** into a writable folder. Open PowerShell in that folder, which contains `modinfo.json` and `benchmarks`. Install Python 3.9+ and the .NET 10 SDK x64. Point these variables at two extracted Vintage Story server folders. Each should contain `VintagestoryAPI.dll`, `Lib` and `Mods`. You can leave both servers stopped.

```powershell
$env:VS_1228 = 'D:\VS\1.22.8'
$env:VS_PRE5 = 'D:\VS\1.23.0-pre.5'
py -3 .\benchmarks\run.py highlights filters
```

On Linux, set both variables with `export` and run `python3 benchmarks/run.py highlights filters`. No additional Python packages are needed.

The two suites produce **87 cases per game version**. Run on an idle machine. Share the combined `*-highlights-filters.json` in `dist/benchmarks` with the CPU model and RAM. Open the adjacent Markdown report for comparison tables. Save both files before repeating the run.

- `highlights` measures client CPU work for distance sorting, fresh and cached animal selection, and line-of-sight rays through a simulated world. Drawing, the graphics driver and actual FPS require a graphical client.
- `filters` measures stationary players and creatures in emitters, membership changes and per-hit filters.
- Omit both suite names for the full standard run. Run `profile` separately.

See [workload details](docs/PerfOpt.md#watched-entity-filters) and [measurement notes](docs/Performance.md#reading-the-reports). A kit marked `-dev` uses the working build after RC.8. The report records SHA-256 hashes for the runner and Aura.
