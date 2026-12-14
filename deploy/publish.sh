#!/usr/bin/env bash
# Builds both projects for a linux-x64 VPS.
#
# Why self-contained: the server then needs no .NET runtime installed or patched, which removes
# the most common "works on my machine" failure on a fresh virtual server.
#
# Usage: ./deploy/publish.sh  ->  artifacts/publish/{web,api}
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$ROOT/artifacts/publish"

# Always publish from a clean folder: a stale client bundle is otherwise served after the next deploy.
rm -rf "$OUT"
mkdir -p "$OUT"

# The React frontend builds to static files; Caddy serves them, so the server needs no Node runtime.
(cd "$ROOT/src/FuelPriceCompass.Web" && npm ci && npm run build)
rm -rf "$OUT/web"
cp -R "$ROOT/src/FuelPriceCompass.Web/dist" "$OUT/web"

# The API is published for linux-x64 and bundled with the runtime.
dotnet publish "$ROOT/src/FuelPriceCompass.Api" -c Release -r linux-x64 --self-contained true -o "$OUT/api"

echo
echo "Valmis: $OUT"
# App_Data holds the server's database, including history that cannot be downloaded
# again, so --delete must never touch it.
RSYNC='rsync -avz --delete --no-owner --no-group --rsync-path="sudo rsync"'
echo "API:    $RSYNC --exclude=App_Data/ $OUT/api/ kasutaja@server:/opt/fuelpricecompass/api/"
echo "Veeb:   $RSYNC $OUT/web/ kasutaja@server:/var/www/fuelpricecompass/web/"
echo "Teenus: sudo systemctl restart fuelpricecompass"
echo "Esmakordne paigaldus: README jaotis 10."
