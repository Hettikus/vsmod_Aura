# Checking an Aura release

Run the separate [Atlas integration suite](Atlas.md) against the newly built ZIPs for real server verification. Its full server installation requirements differ from the portable runner.

Use this procedure from the repository root. It builds local artifacts in `dist`. Publishing is a separate action. The checks do not run performance benchmarks or upload files.

## Source checks

Use Python 3.10 or later with the `jsonschema` package.

```sh
python3 -m pip install "jsonschema>=4.18,<5"
python3 -B tests/check_source.py
```

The [GitHub workflow](../.github/workflows/checks.yml) runs these checks on pushes, pull requests and manual runs. They verify schema generation, candidate JSON fingerprints, valid and invalid examples, operation coverage, mod versions, provider presets and local documentation links. Hosted jobs have no game binaries.

## Designer

Regenerate the [standalone browser editor](../designer/README.md) with `python3 -B designer/build.py` after updating Aura’s version, schema, examples or stat reference. Commit the regenerated page. On relevant pushes to main the [Pages workflow](../.github/workflows/designer.yml) verifies it and publishes only `index.html`. Check the version under the JSON preview on the [live Designer](https://hettikus.github.io/vsmod_Aura/) and test a JSON export. The editor stays separate from the runtime ZIP. For the GitHub prerelease, attach the same file as `aura-designer-<version>.html` for offline use and include its digest in the uploaded checksum list.

## Build and test

Install the .NET 10 SDK. Use separate game folders for **1.22.8** and **1.23.0-pre.5**. Each needs its matching `VintagestoryAPI.dll`, `Lib` and `Mods` assemblies. Do not mix files between releases.

```sh
python3 -B tests/release.py --stable "/path/to/1.22.8" --preview "/path/to/1.23.0-pre.5"
```

On Windows use `py -3` in place of `python3`. With no flags the command uses `.refs/1.22.8/vintagestory` and `.refs/pre5/vintagestory`. The two game folders must have different API binaries.

The [release script](../tests/release.py) runs the source checks and builds Aura and its tests against the stable API. It compiles both example mods against each target. It builds the portable test archive with the candidate Aura files and runs that archive with each game's libraries in a separate process. A failure stops the build. Old files may remain in `dist`. Check the exit status and the new checksum list before using any archive.

| Artifact | Audience |
| --- | --- |
| `aura_<version>.zip` | Runtime for clients and servers. This is the main mod download. |
| `aurasample_<version>.zip` | Optional [sample provider](MinimalProvider.md) for a test world. |
| `aurasample-source-<version>.zip` | Sample C# project, metadata, guide and license. |
| `aura-tests-<version>.zip` | [Portable functional tests](WindowsTests.md) using the tester's own game files. |
| `auratestprovider_<version>.zip` | Optional [multiplayer test mod](AuraTestProvider.md). |
| `aura-test-kit_<version>.zip` | Outer distribution archive with the runtime, test provider and testing instructions. Extract once. |
| `aurashowcase_<version>.zip` | Optional [recording add-on](AuraShowcase.md) built separately. |
| `aura-showcase-kit_<version>.zip` | Runtime, recording add-on and guide. Extract once. |
| `SHA256SUMS` | SHA-256 digests of the ZIPs produced in this run. The GitHub manifest also covers the offline HTML. |

On Linux run `sha256sum -c SHA256SUMS` inside `dist`. On Windows compare `Get-FileHash -Algorithm SHA256 .\\aura_1.0.0-rc.8.zip` with its entry. Never distribute a game installation, local reference assemblies, private worlds or logs.

## Release candidate

For 1.0.0-rc.8, upload only `dist/aura_1.0.0-rc.8.zip` to the Aura listing. The version in `Aura.csproj` and `modinfo.json` must match, including the `-rc.8` suffix. The sample, test provider and showcase declare that same Aura dependency.

The RC.8 runtime ZIP used for verification has SHA-256 `67c07aaa045b2e8df0b66a25561858798a24fce74e9e772627074d6eb6796a0a`. Rebuilding can change ZIP metadata. Use the checksum from your own build when distributing a new archive.

The [showcase](AuraShowcase.md) is optional. Build it separately with `python3 -B showcase/build.py` after packaging Aura. The four mod archives have independent version numbers. The release script lists six ZIPs in `SHA256SUMS`. When distributing both showcase ZIPs too, add their SHA-256 digests to the same file.

## Before publishing 1.0

1. Complete [step 10](checklist1.0.md), including two-player, Windows and clean uninstall checks. Record actual versions and results.
2. Review [compatibility](Compatibility.md), the [contract baselines](Contracts.md) and [changelog](CHANGELOG.md). Set the approved release version in Aura metadata and project files, update provider dependencies and documentation, and rerun the checks.
3. Verify the final ZIP in a clean client and dedicated server installation. Check the mod list, settings, permissions, a sample effect, expiry, reconnect and restart. Keep the test provider out of the public runtime ZIP.
4. Publish the verified mod and sample separately after approval. Record the released version and checksums. Mark the release complete only after publication.
