#!/usr/bin/env bash
# Seeded-library integration test: starts a disposable Jellyfin, installs the plugin, seeds a
# tiny anime series (NFO genre "Anime", rating 8.5, two episodes) and runs library_smoke_test.py.
# Regression guard for Series being filtered out of library queries (IsFolder = false bug).
#
# Usage: scripts/library-smoke-test.sh   (needs Docker, python3, base64; optionally build artifacts)
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
JF_IMAGE="${JF_IMAGE:-jellyfin/jellyfin:12.4}"
PORT="${PORT:-18098}"
PLUGIN_DIR="${PLUGIN_DIR:-$ROOT/artifacts/publish}"
CONTAINER="shokohome-library-$$"
WORK="$(mktemp -d "${TMPDIR:-/tmp}/shokohome-library.XXXXXX")"

cleanup() {
  docker rm -f "$CONTAINER" >/dev/null 2>&1 || true
  rm -rf "$WORK" 2>/dev/null || true
}
trap cleanup EXIT

if [[ ! -f "$PLUGIN_DIR/Jellyfin.Plugin.Shokohome.dll" ]]; then
  echo "Plugin build not found at $PLUGIN_DIR. Run: dotnet publish src/Jellyfin.Plugin.Shokohome -c Release -o artifacts/publish" >&2
  exit 1
fi
if [[ ! -f "$ROOT/scripts/fixtures/tiny-episode.mp4.b64" ]]; then
  echo "Missing fixture scripts/fixtures/tiny-episode.mp4.b64" >&2
  exit 1
fi

ANIME_DIR="$WORK/media/anime/Test Anime/Season 1"
mkdir -p "$WORK/config/plugins/Shokohome" "$WORK/cache" "$ANIME_DIR"
cp -R "$PLUGIN_DIR/." "$WORK/config/plugins/Shokohome/"

# Two identical tiny MP4s stand in for episodes; Jellyfin parses the SxxExx names from the files.
base64 -d "$ROOT/scripts/fixtures/tiny-episode.mp4.b64" > "$ANIME_DIR/Test Anime S01E01.mp4"
base64 -d "$ROOT/scripts/fixtures/tiny-episode.mp4.b64" > "$ANIME_DIR/Test Anime S01E02.mp4"
cat > "$WORK/media/anime/Test Anime/tvshow.nfo" <<'NFO'
<?xml version="1.0" encoding="utf-8"?>
<tvshow>
  <title>Test Anime</title>
  <plot>Seeded series for the shokohome library integration test.</plot>
  <genre>Anime</genre>
  <genre>Action</genre>
  <year>2026</year>
  <rating>8.5</rating>
</tvshow>
NFO

echo "Starting $JF_IMAGE on port $PORT (container $CONTAINER)..."
docker run -d --name "$CONTAINER" \
  --user "$(id -u):$(id -g)" \
  -p "127.0.0.1:${PORT}:8096" \
  -v "$WORK/config:/config" \
  -v "$WORK/cache:/cache" \
  -v "$WORK/media:/media" \
  -e "JELLYFIN_PublishedServerUrl=http://127.0.0.1:${PORT}" \
  "$JF_IMAGE" >/dev/null

set +e
python3 "$ROOT/scripts/library_smoke_test.py" "http://127.0.0.1:${PORT}" "/media/anime"
STATUS=$?
set -e
if [[ $STATUS -ne 0 ]]; then
  echo
  echo "---- Jellyfin log (shokohome / errors) ----"
  docker logs "$CONTAINER" 2>&1 | grep -i -E "shokohome|\[ERR\]|exception" | tail -40 || true
  echo "---- end of log ----"
fi
exit $STATUS
