"""Optional Atlas profiles. Only explicitly selected packages enter the test world."""
import json
import shutil
import xml.etree.ElementTree as ET
import zipfile

ARL = {"attributerenderinglibrary"}
PML = {"playermodellib", "overhaullib", "jsonpatcheslib"}
MODS = {"control": set(), "arl": ARL, "pml": PML, "both": ARL | PML}


def stage_mods(profile, directory, dest):
    needed = MODS[profile]
    if not needed:
        return
    selected = {}
    for path in sorted(directory.glob("*.zip")):
        try:
            with zipfile.ZipFile(path) as archive:
                info = json.loads(archive.read("modinfo.json").decode("utf-8-sig"))
                mod = info["modid"]
        except (KeyError, ValueError, zipfile.BadZipFile):
            continue  # Unrelated packages in a user's Mods directory.
        if mod not in needed:
            continue
        if mod in selected:
            raise ValueError(f"Multiple packages for {mod} in {directory}. Keep one version per mod.")
        selected[mod] = (path, info["version"])
    missing = needed - selected.keys()
    if missing:
        raise ValueError(f"Missing mod ZIPs in {directory}: {', '.join(sorted(missing))}")
    for mod, (path, version) in selected.items():
        with zipfile.ZipFile(path) as archive:
            if archive.testzip():
                raise ValueError(f"Damaged mod ZIP: {path}")
            if mod in ARL:
                name = "AttributeRenderingLibrary.dll"
                (dest / name).write_bytes(archive.read(name))
        shutil.copyfile(path, dest / f"{mod}.zip")
        print(f"Staged {mod} {version} from {path.name}", flush=True)


def check_report(report, profile, strict):
    root = ET.parse(report)
    passed = {test.get("testName").split(".")[-1] for test in root.findall(".//{*}UnitTestResult")
              if test.get("outcome") == "Passed"}
    expected = {"HeldCommands"}
    if MODS[profile] & ARL:
        expected.add("VariantsAndItemModifiers")
    if MODS[profile] & PML:
        expected.add("ModelVisibility")
    errors, known = [], []
    if passed != expected:
        errors.append(f"Expected {sorted(expected)}, passed {sorted(passed)}")
    output = root.findtext(".//{*}ResultSummary/{*}Output/{*}StdOut") or ""
    lines = output.splitlines()
    for mod in sorted(MODS[profile] | {"aura"}):
        if not any(f"[Atlas] staged mod '{mod}'" in line and ": verified" in line for line in lines):
            errors.append(f"Missing Atlas verification for {mod}")
    preview = "[Atlas] game 1.23.0-pre.5 " in output
    held_json = False
    for i, line in enumerate(lines):
        if "[AuraCompat] Begin held JSON replies" in line:
            held_json = True
        elif "[AuraCompat] End held JSON replies" in line:
            held_json = False
        elif line.endswith("[Server Warning] [Stratum] metrics pipe accept failed: Permission denied"):
            known.append("Stratum metrics pipe denied. Check local socket permissions in the test environment")
        elif (MODS[profile] & ARL and "[Server Warning] [attributerenderinglibrary]" in line and
              "stack simulation failure for Aura.AuraSystem.HeldCommand," in line and "Stack empty." in line):
            known.append("ARL stack simulation failed for AuraSystem.HeldCommand")
        elif held_json and "[Server Error]" in line and "Input string was not in a correct format" in line and any(
                "TranslationService.TryFormat" in row for row in lines[i+1:i+5]):
            known.append("Vintage Story tried to format a held JSON reply")
        elif (preview and
              line.endswith("[Server Error] Cannot resolve stack randomizer item with code claytile-fired-plainaged-grey, wrong code?")):
            known.append("Vanilla pre.5 stack randomizer references claytile-fired-plainaged-grey")
        elif ("[Server Error]" in line or "[Server Fatal]" in line or "[Atlas] game thread did not exit" in line or
              "stack simulation failure for Aura." in line or "stack simulation failure for PlayerModelLib." in line):
            errors.append(line)
    if held_json or "[AuraCompat] Begin held JSON replies" not in output:
        errors.append("Missing complete held-command log")
    print(f"Compatibility {profile}: {len(passed)} scenarios passed, {len(known)} known log findings, "
          f"{len(errors)} unexpected issues. {report}", flush=True)
    for reason in dict.fromkeys(known):
        print(f"  KNOWN ({known.count(reason)}) {reason}", flush=True)
    for reason in errors:
        print(f"  ERROR {reason}", flush=True)
    return not errors and not (known and strict)
