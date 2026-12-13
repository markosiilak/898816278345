#!/usr/bin/env bash
# Starts the whole application for local development: the API on http://localhost:5080 and the web app
# on http://localhost:7100. Ctrl+C stops both.
#
# Checks first, so a missing tool fails with a clear message instead of a stack trace:
#   - .NET SDK 10 (on PATH, or in ~/.dotnet where the official installer puts it)
#   - Node.js 20.19 or newer
#   - ports 5080 and 7100 are free
# Installs npm packages on the first run. Logs go to .dev-logs/ in the repository root.

set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WEB="$ROOT/src/FuelPriceCompass.Web"
API="$ROOT/src/FuelPriceCompass.Api"
LOGS="$ROOT/.dev-logs"
API_URL="http://localhost:5080"
WEB_URL="http://localhost:7100"

say() { printf '\033[1m==>\033[0m %s\n' "$*"; }
die() { printf '\033[31merror:\033[0m %s\n' "$*" >&2; exit 1; }

# --- 1. tools -----------------------------------------------------------------

if [ -x "$HOME/.dotnet/dotnet" ]; then
  export PATH="$HOME/.dotnet:$PATH"
  export DOTNET_ROOT="$HOME/.dotnet"
fi
command -v dotnet >/dev/null 2>&1 || die ".NET SDK 10 not found. Install it from https://dotnet.microsoft.com/download (or run the installer into ~/.dotnet)."
dotnet --list-sdks | grep -q '^10\.' || die ".NET SDK 10 is required; found: $(dotnet --list-sdks | tr '\n' ' ')"

command -v node >/dev/null 2>&1 || die "Node.js not found. Install Node 20.19 or newer."
NODE_MAJOR="$(node -p 'process.versions.node.split(".")[0]')"
NODE_MINOR="$(node -p 'process.versions.node.split(".")[1]')"
if [ "$NODE_MAJOR" -lt 20 ] || { [ "$NODE_MAJOR" -eq 20 ] && [ "$NODE_MINOR" -lt 19 ]; }; then
  die "Node.js 20.19 or newer is required; found $(node -v)."
fi

# --- 2. ports -----------------------------------------------------------------

for port in 5080 7100; do
  if lsof -iTCP:"$port" -sTCP:LISTEN -n -P >/dev/null 2>&1; then
    die "port $port is already in use. Stop the process using it (lsof -iTCP:$port -sTCP:LISTEN) and retry."
  fi
done

# --- 3. dependencies and build ------------------------------------------------

mkdir -p "$LOGS"

if [ ! -d "$WEB/node_modules" ]; then
  say "Installing web dependencies (first run only)"
  (cd "$WEB" && npm ci)
fi

say "Building the API"
dotnet build "$API" --nologo -v quiet

# --- 4. start both, stop both on exit -----------------------------------------

API_PID=""
WEB_PID=""
cleanup() {
  trap - EXIT INT TERM
  say "Stopping"
  [ -n "$WEB_PID" ] && kill "$WEB_PID" 2>/dev/null || true
  [ -n "$API_PID" ] && kill "$API_PID" 2>/dev/null || true
  wait 2>/dev/null || true
}
trap cleanup EXIT INT TERM

say "Starting the API (log: .dev-logs/api.log)"
# There is no launchSettings.json (the project does not depend on an IDE), so the port and the environment
# are set here. Development means readable logs and a refresh without an API key.
ASPNETCORE_ENVIRONMENT=Development dotnet run --no-build --project "$API" \
  --urls "$API_URL" > "$LOGS/api.log" 2>&1 &
API_PID=$!

say "Starting the web app (log: .dev-logs/web.log)"
(cd "$WEB" && exec npx vite --port 7100 --strictPort) > "$LOGS/web.log" 2>&1 &
WEB_PID=$!

wait_for() {
  local url="$1" name="$2" pid="$3"
  for _ in $(seq 1 90); do
    if curl -sf -o /dev/null "$url"; then return 0; fi
    if ! kill -0 "$pid" 2>/dev/null; then
      die "$name stopped during startup. See .dev-logs/$(echo "$name" | tr '[:upper:]' '[:lower:]' | sed 's/ /-/g').log"
    fi
    sleep 1
  done
  die "$name did not answer at $url within 90 seconds."
}

wait_for "$API_URL/healthz" "API" "$API_PID"
wait_for "$WEB_URL/" "web app" "$WEB_PID"

say "Ready"
printf '    web app:  %s\n    API:      %s/api/health\n    OpenAPI:  %s/openapi/v1.json\n' "$WEB_URL" "$API_URL" "$API_URL"
printf '    On a fresh clone the database is empty until the first ingest finishes (a few minutes).\n'
printf '    Press Ctrl+C to stop.\n\n'

wait "$API_PID" "$WEB_PID"
