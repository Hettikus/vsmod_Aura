# Running Aura 1.0.0-rc.10 tests on Windows

The optional [Atlas integration suite](Atlas.md) runs from a source checkout with packaged mods and complete server installations.

Install the **.NET 10 SDK x64** and **Python 3.9 or later** with the Windows Python launcher. Open a new PowerShell window and check both tools.

```powershell
dotnet --list-sdks
py -3 --version
```

Look for a 10.0 SDK. If Python is on PATH without the launcher, replace `py -3` below with `python`. No Python packages are needed for either prebuilt runner.

Extract the Vintage Story dedicated server ZIP for each version into its own folder. The folder you select must contain `VintagestoryAPI.dll`, `Lib` and `Mods`. There is no need to run the server, create a world or install the mod. Use a separate writable folder for each Aura test ZIP. Extract the entire archive before running it.

## Functional and cleanup tests

Open the folder containing `run-tests.py` from `aura-tests-1.0.0-rc.10.zip` in File Explorer. Type `powershell` in the address bar and press Enter. Substitute your server path below.

```powershell
py -3 .\run-tests.py 'D:\VS\1.23.0-rc.1' 2>&1 | Tee-Object -FilePath .\rc1-tests.log
$LASTEXITCODE
```

Expect `2212 checks passed` and exit code `0`. Keep the log if anything fails. Run multiple versions in sequence by providing more folders.

```powershell
py -3 .\run-tests.py 'D:\VS\1.22.8' 'D:\VS\1.23.0-rc.1'
```

The runner stops at the first failing version. Expected totals are 2,204 and 2,212 respectively. These are compiled functional tests with simulated game services. The runner includes the provider API baseline and the serialized 0.5.75 save fixture. No earlier Aura installation is needed. The source packaging process separately validates the JSON schema. Live gameplay and client rendering require separate testing.

### Stratum

Extract the [Stratum 1.22.8-stratum.1 Windows x64 launcher](https://github.com/StratumServer/Stratum/releases/tag/v1.22.8-stratum.1) to a separate directory. From the Aura functional test folder, prepare that server and pass its installation directory to the same runner. The first command needs internet access to obtain the official Vintage Story server.

```powershell
$Stratum = 'D:\VS\stratum-1.22.8'
Push-Location $Stratum
try {
    .\StratumServer.exe --stratum-prepare-only
    if ($LASTEXITCODE -ne 0) { throw 'Stratum preparation failed' }
} finally {
    Pop-Location
}
py -3 .\run-tests.py $Stratum 2>&1 | Tee-Object -FilePath .\stratum-tests.log
$LASTEXITCODE
```

The 1.22.8 reference run passes 2,204 checks. Compare the Stratum result with that baseline. The installation root should contain the patched `VintagestoryAPI.dll`, `Mods` and `Lib`. Avoid the launcher's vanilla cache and world data directory. This exercises the assemblies in a test process. For a live check, put the Aura ZIP in the test server's data directory under `Mods`, start Stratum, inspect `/aura patches`, save and restart on the same world.

### Vanilla 1.22.8 with Tungsten

Use a separate stock 1.22.8 server and a disposable data folder. Place the Aura 1.0.0-rc.10 ZIP and [Tungsten 1.3.9](https://mods.vintagestory.at/show/mod/35001) together in that data folder's `Mods` subfolder. The functional runner loads game assemblies and cannot activate Tungsten. Start the server itself for this check.

```powershell
$Server = 'D:\VS\1.22.8'
$Data = 'D:\VS\tests\aura-tungsten'
Push-Location $Server
try {
    .\VintagestoryServer.exe --dataPath $Data --ip 127.0.0.1 --port 44677
} finally {
    Pop-Location
}
```

At the server console, run the following after the game starts.

```text
/tungsten
/aura patches
/aura types
/save
/stop
```

Repeat on the same world. Look for 24 installed Aura patch groups, zero failed and 43 registered Aura operations. Check `Logs/server-main.log` for the actual Harmony owner names on any conflicting method. On 1.22.8, `aura.deflection` and `aura.durability` both intercept `CollectibleObject.DamageItem`. Keep separate logs from each boot. Use a connected player to check charged deflection, armor wear, equipped items, HUD updates and moving items through chests.

## Performance benchmarks

Open PowerShell in the extracted `aura-benchmarks-<version>.zip` folder containing the `benchmarks` subfolder. Use a kit that supports `VS_123` and substitute its Aura version for `<version>`. The included historical report retains its original game versions.

```powershell
$env:VS_1228 = 'D:\VS\1.22.8'
$env:VS_123 = 'D:\VS\1.23.0-rc.1'
py -3 .\benchmarks\run.py highlights filters
```

This runs [63 animal highlight and 24 server filter cases](PerfOpt.md#watched-entity-filters) per version. Share `dist\benchmarks\aura-<version>-highlights-filters.json`. The Markdown report adds an estimated selection cost for 60 frames using four fresh scans. A server installation is enough for the CPU tests. Measuring actual FPS requires a client. Use either suite name alone to isolate it.

To repeat the older combat controls, run `py -3 .\benchmarks\run.py reactions`. This runs [26 event reaction cases](PerfOpt.md#event-reactions) on each game version. Share `dist\benchmarks\aura-<version>-reactions.json`. The adjacent Markdown file contains the same timings as a table. Run `py -3 .\benchmarks\run.py` without a suite name for all standard cases.

To test [removing one emitter](PerfOpt.md#mass-area-effect-removal) from 10–500 creatures with one or five grants each, set the game paths above and run

```powershell
py -3 .\benchmarks\run.py emitter
```

Collect `dist\benchmarks\aura-<version>-emitter.json` for all ten cases on both versions. Compare with the existing 0.5.73 emitter report. The emitter workloads are unchanged.

For the [deferred allocation comparison](PerfOpt.md#single-root-deferred-updates), extract 0.5.72 and 0.5.73 into separate directories. Run the following in each directory with the same game paths.

```powershell
py -3 .\benchmarks\run.py scaling
```

Collect `dist\benchmarks\aura-0.5.72-scaling.json` and `dist\benchmarks\aura-0.5.73-scaling.json`.

To time [one application or removal](PerfOpt.md#single-effect-application-and-removal) at a time, use the same environment variables and run

```powershell
py -3 .\benchmarks\run.py single
```

Collect `dist\benchmarks\aura-<version>-single.json` for the 58 cases per game version.

To measure [stacking, defense graph construction and response handling](PerfOpt.md#phase-profile), use the same environment variables and run this command separately. The default suite skips the instrumented build.

```powershell
py -3 .\benchmarks\run.py profile
```

Collect `dist\benchmarks\aura-<version>-profile.json` for the nine cases per game version.

To run only the six [equal population cases](PerfOpt.md#equal-population-comparison), use the same environment variables and run

```powershell
py -3 .\benchmarks\run.py mix
```

Collect `dist\benchmarks\aura-<version>-mix.json` for this subset.

To run only the 21 [single-player tag matching cases](PerfOpt.md#single-player-tag-matching), use the same environment variables and run

```powershell
py -3 .\benchmarks\run.py tagmatch
```

Collect `dist\benchmarks\aura-<version>-tagmatch.json` for this subset.

To run only the 14 [resistance and stat controls](PerfOpt.md), use the same environment variables and run

```powershell
py -3 .\benchmarks\run.py population statcost
```

Collect `dist\benchmarks\aura-<version>-population-statcost.json` for this subset.

Append `application` for a short smoke test. The standard command includes the new highlight and server filter cases. To measure only scaling, run `py -3 .\benchmarks\run.py scaling` with the same environment variables. Compare the immediate and deferred rows for `scale/hunger-single`, `scale/hunger-six` and `scale/stability-30` in `dist\benchmarks\aura-<version>-scaling.json`. It excludes the optional extreme `stress` suite. Keep other CPU-intensive programs closed and use a consistent power mode. Timing warnings indicate missed targets. A failing assertion stops the runner.

Collect `dist\benchmarks\aura-<version>.json` and `dist\benchmarks\aura-1.0.0-rc.8.md` before rerunning. Include the CPU, RAM and Windows version when sharing results. See the included Performance.md for measurement details.
