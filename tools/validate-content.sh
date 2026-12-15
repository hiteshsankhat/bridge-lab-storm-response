#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

fixtures=tools/MissionPackValidator/Fixtures
packs=game/Content/bridge-lab-core

dotnet build tools/MissionPackValidator
validator=(dotnet run --project tools/MissionPackValidator --no-build -- game)

"${validator[@]}" "$packs/1.json" "$fixtures/clinic-footbridge.json" "$fixtures/clinic-cart.json"
"${validator[@]}" "$packs/2.json" "$fixtures/clinic-footbridge-practice.json" "$fixtures/clinic-cart-retry.json"
campaign=("$fixtures/keep-the-lights-on-success.json" "$fixtures/island-supply-run-success.json" "$fixtures/island-supply-run-foot.json")
"${validator[@]}" "$packs/3.json" "$fixtures/clinic-footbridge-practice.json" "$fixtures/clinic-cart-retry.json" "${campaign[@]}"
"${validator[@]}" "$packs/4.json" "$fixtures/clinic-footbridge.json" "$fixtures/clinic-cart.json" "${campaign[@]}"

rejection=0
failure=$("${validator[@]}" "$fixtures/clinic-unreachable.pack.json" "$fixtures/clinic-footbridge.json" 2>&1) || rejection=$?
[[ "$rejection" == 1 && "$failure" == *"not enough timber"* ]] || { printf '%s\n' "$failure"; exit 1; }
printf 'PASS unreachable fixture rejected: %s\n' "$failure"
