#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
dotnet restore Shrine.csproj
dotnet build Shrine.csproj -c Release --no-restore
cp bin/Release/net472/ShrineNomad.dll ../ShrineBeta/ShrineNomad.dll
# Refresh SHA256SUMS.json for the whole mod folder (informational; the game does not read it).
if command -v python3 >/dev/null 2>&1; then
python3 - <<'PY' || echo "warning: SHA256SUMS.json not refreshed"
import hashlib, json, os
root = os.path.abspath('../ShrineBeta')
sums = {}
for d, _, files in os.walk(root):
    for f in files:
        if f == 'SHA256SUMS.json':
            continue
        p = os.path.join(d, f)
        rel = os.path.relpath(p, root).replace(os.sep, '/')
        sums[rel] = hashlib.sha256(open(p, 'rb').read()).hexdigest()
with open(os.path.join(root, 'SHA256SUMS.json'), 'w') as out:
    json.dump(dict(sorted(sums.items())), out, indent=2)
    out.write('\n')
PY
fi
echo "Built ShrineNomad.dll into ../ShrineBeta"
