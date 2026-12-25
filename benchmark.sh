#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
if ! command -v dotnet >/dev/null; then export PATH="$HOME/.local/dotnet:$PATH"; fi
base=${VS_1228:-.refs/1.22.8/vintagestory}
config=Release
if [[ "${1:-}" == profile ]]; then config=Profile; fi
dotnet build benchmarks/Aura.Benchmarks.csproj -c "$config" -p:GameDir="$(realpath "$base")" -p:UseSharedCompilation=false
python3 benchmarks/run.py "$@"
