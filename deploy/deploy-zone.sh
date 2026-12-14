#!/usr/bin/env bash
# Staging deploy to the zone.ee virtual server (ZoneOS, PM2 available).
#
# What it does:
#   1. builds the SPA for the /fuel/ subfolder and the self-contained API (deploy/publish.sh);
#   2. puts the SPA into the API folder as wwwroot, so the API process serves the page and /api;
#   3. copies the API into a folder OUTSIDE the web root (the database and binary are not public);
#   4. (re)starts the API under PM2 as "fuelpricecompass" on 127.0.0.1 only.
#
# The public address is fuel.siilak.com: Apache forwards everything to the PM2 port (mod_proxy).
#
# What it does NOT do:
#   - it does not change the Apache configuration or the mod_proxy port;
#   - it never uploads App_Data/ (the database) and never deletes anything there;
#   - it does not run `pm2 save`, and it does not touch the other PM2 process (siilak.com).
#
# Usage:
#   ./deploy/deploy-zone.sh            # deploy
#   DRY_RUN=1 ./deploy/deploy-zone.sh  # build and print the remote steps, change nothing on the server
set -euo pipefail

# The .NET SDK lives in ~/.dotnet on the build machine (see AGENTS.md).
export PATH="$HOME/.dotnet:$PATH" DOTNET_ROOT="$HOME/.dotnet"

HOST="${FPC_HOST:-virt36126@siilak.com}"
APP_DIR="${FPC_APP_DIR:-/data03/virt36126/fuel}"
PORT="${FPC_PORT:-5000}"
DRY_RUN="${DRY_RUN:-0}"

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
OUT="$ROOT/artifacts/publish"

run() {
  if [[ "$DRY_RUN" == "1" ]]; then
    echo "[dry-run] $*"
  else
    "$@"
  fi
}

remote() {
  if [[ "$DRY_RUN" == "1" ]]; then
    echo "[dry-run] ssh $HOST '$*'"
  else
    ssh -o BatchMode=yes "$HOST" "$@"
  fi
}

# 1. Build. The subdomain is the site root, so the SPA is built for '/'.
echo "==> Build (FPC_BASE=/)"
FPC_BASE=/ "$ROOT/deploy/publish.sh"

# 2. SPA goes into the API folder as wwwroot; the API serves it from there.
rm -rf "$OUT/api/wwwroot"
cp -R "$OUT/web" "$OUT/api/wwwroot"

# 3. API -> folder outside the web root. App_Data (database, raw downloads) is excluded in both directions.
echo "==> API (with wwwroot) -> $HOST:$APP_DIR/api"
remote "mkdir -p '$APP_DIR/api' '$APP_DIR/App_Data/raw'"
run rsync -avz --delete --no-owner --no-group --exclude='App_Data/' -e "ssh -o BatchMode=yes" "$OUT/api/" "$HOST:$APP_DIR/api/"

# 4. PM2 process. The config is written on the server; it contains no secrets.
echo "==> PM2 fuelpricecompass on 127.0.0.1:$PORT"
ECOSYSTEM="$(cat <<EOF
module.exports = {
  apps: [{
    name: 'fuelpricecompass',
    script: '$APP_DIR/api/FuelPriceCompass.Api',
    cwd: '$APP_DIR/api',
    autorestart: true,
    max_memory_restart: '450M',
    env: {
      ASPNETCORE_URLS: 'http://127.0.0.1:$PORT',
      ASPNETCORE_ENVIRONMENT: 'Production',
      ConnectionStrings__Default: 'Data Source=$APP_DIR/App_Data/fuelpricecompass.db',
      Sources__RawDataPath: '$APP_DIR/App_Data/raw',
    },
  }],
};
EOF
)"
if [[ "$DRY_RUN" == "1" ]]; then
  echo "[dry-run] would write $APP_DIR/ecosystem.config.cjs:"
  echo "$ECOSYSTEM"
else
  printf '%s\n' "$ECOSYSTEM" | ssh -o BatchMode=yes "$HOST" "cat > '$APP_DIR/ecosystem.config.cjs'"
fi
remote "chmod +x '$APP_DIR/api/FuelPriceCompass.Api' && pm2 startOrReload '$APP_DIR/ecosystem.config.cjs' --update-env"

echo
echo "Valmis. Kontroll serveri seest:"
echo "  ssh $HOST 'curl -s http://127.0.0.1:$PORT/api/health | head -c 300; echo; pm2 list'"
