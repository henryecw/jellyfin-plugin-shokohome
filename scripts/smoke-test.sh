#!/usr/bin/env bash
# Runs the shokohome end-to-end smoke test against a disposable Jellyfin container.
#
# Usage:
#   scripts/smoke-test.sh                     # uses artifacts/publish and jellyfin/jellyfin:12.0
#   JF_IMAGE=jellyfin/jellyfin:12.2 PORT=18097 scripts/smoke-test.sh
#   PLUGIN_DIR=/path/to/published/plugin scripts/smoke-test.sh
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
JF_IMAGE="${JF_IMAGE:-jellyfin/jellyfin:12.0}"
PORT="${PORT:-18096}"
PLUGIN_DIR="${PLUGIN_DIR:-$ROOT/artifacts/publish}"
CONTAINER="shokohome-smoke-$$"
WORK="$(mktemp -d "${TMPDIR:-/tmp}/shokohome-smoke.XXXXXX")"

cleanup() {
  docker rm -f "$CONTAINER" >/dev/null 2>&1 || true
  if [[ "${KEEP_SMOKE_DIR:-0}" != "1" ]]; then
    rm -rf "$WORK"
  else
    echo "Smoke test data kept in $WORK"
  fi
}
trap cleanup EXIT

if [[ ! -f "$PLUGIN_DIR/Jellyfin.Plugin.Shokohome.dll" ]]; then
  echo "Plugin build not found at $PLUGIN_DIR. Run: dotnet publish src/Jellyfin.Plugin.Shokohome -c Release -o artifacts/publish" >&2
  exit 1
fi

mkdir -p "$WORK/config/plugins/Shokohome" "$WORK/cache"
cp -R "$PLUGIN_DIR/." "$WORK/config/plugins/Shokohome/"
echo "Starting $JF_IMAGE on port $PORT (container $CONTAINER)..."
# Jellyfin writes meta.json next to the plugin and the configuration XML into the config volume,
# so the plugin is copied into the writable config volume and the server runs as the host user.
docker run -d --name "$CONTAINER" \
  --user "$(id -u):$(id -g)" \
  -p "127.0.0.1:${PORT}:8096" \
  -v "$WORK/config:/config" \
  -v "$WORK/cache:/cache" \
  -e "JELLYFIN_PublishedServerUrl=http://127.0.0.1:${PORT}" \
  "$JF_IMAGE" >/dev/null

if [[ "${DUMP_LOGS_ON_FAIL:-1}" == "1" ]]; then
  set +e
  python3 "$ROOT/scripts/smoke_test.py" "http://127.0.0.1:${PORT}"
  STATUS=$?
  set -e
  if [[ $STATUS -ne 0 ]]; then
    echo
    echo "---- Jellyfin log (shokohome / plugin relevant lines) ----"
    docker logs "$CONTAINER" 2>&1 | grep -i -E "shokohome|plugin|error|exception" | tail -60 || true
    echo "---- end of log ----"
  fi
  exit $STATUS
else
  exec python3 "$ROOT/scripts/smoke_test.py" "http://127.0.0.1:${PORT}"
fi
