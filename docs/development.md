# Development and testing

## Prerequisites

- .NET SDK **10.0** (the plugin targets `net10.0`; Jellyfin 12.x runs on .NET 10)
- Node.js **22** (only for the jsdom frontend tests; the frontend itself has no build step)
- Docker (container smoke tests, optional for day-to-day work)
- Python 3 (release tooling and the smoke test client)
- `gh` CLI only for publishing releases manually (CI uses the workflow token)

The development environment used for this release installed the SDK user-locally with
`dotnet-install.sh --channel 10.0 --install-dir ~/.dotnet`.

## Build and unit tests

```bash
dotnet restore
dotnet build -c Release            # TreatWarningsAsErrors is on; analyzers enabled
dotnet test -c Release
dotnet format --verify-no-changes  # CI enforces formatting
```

Test project: `tests/Jellyfin.Plugin.Shokohome.Tests` (xUnit). Coverage:

| Area | Test class |
|---|---|
| Anime identification (provider IDs, genres/tags, path, episodes) | `AnimeClassifierTests` |
| Configuration normalisation/migration/defaults | `ConfigurationTests` |
| Section layout (order, overrides, defaults, unknown/duplicate ids) | `HomeLayoutServiceTests` |
| Section option parsing and fallbacks | `SectionOptionsTests` |
| Shoko HTTP client (routes, encoding, auth header, errors, timeout, images) + response parsing | `ShokoClientTests` |
| Shoko metadata service (configured checks, caching, backoff, fallback season, horizon) | `ShokoMetadataServiceTests` |
| Cache (TTL, stale-while-revalidate, coalescing, failures, removal) | `AppCacheTests` |
| Airing time rules (date-only vs reliable, countdowns) | `AiringTimeTests` |
| Season calendar (current/next/previous, aliases, ordering) | `SeasonCalendarTests` |
| Returning-series classification rules | `ReturningRulesTests` |
| HTML injection (marker, base URL, idempotence, escaping, web-root matching) | `HtmlInjectorTests` |
| Admin mapping (key write-only, preservation/clear, validation, round-trip) | `AdminMapperTests` |
| Authorization attributes, no user-id parameters, embedded assets | `AuthorizationTests` |

Shoko responses in tests are **recorded API shapes** (PascalCase JSON with the same fields as
Shoko Server 6 API v3). No live Shoko is required.

## Frontend tests (jsdom)

```bash
cd tests/frontend
npm ci
npm test
```

`config-page.test.mjs` runs the real `Configuration/config.html` through jellyfin-web's verbatim
`normalizeNewView` / `parseHtml` loader logic in jsdom (the contract that requires
`div[data-role="page"]`), then executes its script the way jQuery does after inserting the view:
loading, rendering sections, toggling, saving, testing the Shoko connection, arrow reordering and
the jQuery-sniffing heuristic.

`takeover.test.mjs` runs the real `Frontend/shokohome.js` inside jsdom against a simulated
Jellyfin page (`#homeTab > .sections`) and a fake `ApiClient`:

- mounting, hiding stock sections, hero and section rendering, skeletons replaced by content
- native action attributes (`data-action`, `data-id`, `data-positionticks`, `itemsContainer`)
- click → `window.Emby.Page.showItem`
- error + **Try again**, empty state, 404 section removal
- remount after the home tab is re-rendered / route return
- Seasonal Anime view (chips, library vs external, date-only vs countdown, info modal, back)
- Anime Schedule view (week/day/upcoming, local offset windows, badges, modal)
- Shoko-unavailable (503) degradation in catalog views
- `HomepageEnabled: false` unmounting and restoring the stock sections

The CSS/HTML of the config page has no automated browser test; its script is syntax-checked with
`node --check` (extracted inline script) and its API usage is covered by the admin endpoints in
the smoke test.

## Container smoke test (real Jellyfin)

```bash
dotnet publish src/Jellyfin.Plugin.Shokohome -c Release -o artifacts/publish
bash scripts/smoke-test.sh                              # jellyfin/jellyfin:12.0, port 18096
JF_IMAGE=jellyfin/jellyfin:12.4 PORT=18097 bash scripts/smoke-test.sh
KEEP_SMOKE_DIR=1 bash scripts/smoke-test.sh             # keep the config volume for inspection
```

`scripts/smoke-test.sh` starts a disposable Jellyfin container as the host user, copies the
published plugin into a writable config volume (Jellyfin writes `meta.json` next to the DLL and
the configuration XML into `config/plugins/configurations/`), and runs `scripts/smoke_test.py`
over HTTP:

1. complete the startup wizard, create admin and regular users
2. plugin appears in `/Plugins` as **Active**
3. unauthenticated calls → 401; regular user on admin endpoints → 403
4. `/web/index.html` contains the marker/script/stylesheet exactly once; assets served/whitelisted
5. `Shokohome/Home` layout, enabled/disabled section endpoints, empty/unavailable states
6. catalog endpoints → 503 without Shoko; invalid season/range → 400
7. admin save: reorder, rename, toggle, hero off; reflected for regular users
8. clamping, unknown-section dropping, non-http URL rejection, timeout clamp
9. Shoko test with an unreachable server → `ok: false` with a message
10. API key stored write-only (never appears in any response), then cleared
11. kill switch: homepage disabled → `index.html` untouched; re-enabled → injected once
12. reset to defaults and reflected on the homepage

On failure the script prints the Jellyfin log lines mentioning plugins/errors.

### Manual debugging in a container

```bash
mkdir -p /tmp/jfdev/config/plugins/Shokohome /tmp/jfdev/cache
cp -R artifacts/publish/. /tmp/jfdev/config/plugins/Shokohome/
docker run --rm --user "$(id -u):$(id -g)" -p 127.0.0.1:18097:8096 \
  -v /tmp/jfdev/config:/config -v /tmp/jfdev/cache:/cache jellyfin/jellyfin:12.0
docker logs -f <container>   # look for "Loaded plugin: Shokohome"
```

The web client loads from `http://127.0.0.1:18097/web/index.html#/home` after completing the
wizard. Useful browser console checks: `window.ApiClient`, `#homeTab > .sections`,
`#shokohome-root`.

## Seeded-library integration test

```bash
JF_IMAGE=jellyfin/jellyfin:12.4 bash scripts/library-smoke-test.sh   # port 18098
```

This starts a disposable Jellyfin, seeds a tiny anime series (embedded 1.6 KB MP4 fixture,
`tvshow.nfo` with genre "Anime" and rating 8.5, two episodes), creates a TV library through the
API and verifies the library-backed sections against real Jellyfin query semantics:

- `recently-added-anime` returns the series (regression guard: a stray `IsFolder = false` in
  internal queries silently excludes Series, which are folders in Jellyfin),
- `recently-added-episodes` returns both episodes,
- the hero features the rated series, and Discover Anime (top-rated) returns it after enabling it
  through the admin API.

The seeded series is matched by the default genre rule rather than a provider ID, so the test
needs no metadata plugins.

## Testing against a real Shoko

Shoko was not running in the environment where v0.1 was developed. To verify integration:

1. Run Shoko Server 6 with an API key and (for timed countdowns) an airing-schedule provider.
2. Configure URL + key in the admin page, press **Test connection**.
3. Compare `Currently Airing`, `Next Episodes`, `Returning Series`, the Seasonal and Schedule
   views with Shoko's own Web UI (Schedule → Season/Month/Week).
4. If a response shape differs, the expected shapes are documented in
   [shoko-integration.md](shoko-integration.md) and the DTOs live in `Shoko/ShokoDtos.cs` (unknown
   fields are ignored; missing fields become defaults).

## Code map

| Path | Contents |
|---|---|
| `src/Jellyfin.Plugin.Shokohome/Plugin.cs` | Plugin entry point, GUID `4f7fb522-f82a-442e-a827-842e676244dc`, config page registration |
| `PluginServiceRegistrator.cs` | DI registrations and section provider order |
| `Configuration/` | `PluginConfiguration`, `ConfigurationValidator`, `config.html` admin page |
| `WebInjection/` | `ShokohomeStartupFilter`, `ShokohomeInjectionMiddleware`, `HtmlInjector` |
| `Api/` | Controllers (`ShokohomeHomeController`, `ShokohomeCatalogController`, `ShokohomeAdminController`, `ShokohomeImagesController`, `ShokohomeWebController`) and DTOs |
| `HomeScreen/` | `ISectionProvider`, `SectionRegistry`, `HomeLayoutService`, `HomeCard`, `SectionResult`, options |
| `Sections/` | Eight providers, `ReturningRules`, Shoko helpers |
| `Services/` | `JellyfinLibraryService`, `HomeService`, `CatalogService`, `AdminService`, `AdminMapper`, `ShokoLibraryIndexService`, `EmbeddedAssets` |
| `Anime/` | `AnimeClassifier` |
| `Shoko/` | `ShokoClient`, `ShokoDtos`, `ShokoMetadataService`, `ShokoConnectionState`, `ShokoLibraryIndex`, `SeasonCalendar`, `AiringTime` |
| `Caching/` | `AppCache` |
| `Frontend/` | `shokohome.js`, `shokohome.css` (embedded, no build step) |

## Notes for maintainers

- **Jellyfin 12 JSON is PascalCase** and null properties are omitted. Frontend code and the
  config page read PascalCase fields; the smoke test client camelizes keys for readability.
- **Plugin configuration pages must be wrapped in `div[data-role="page"]`** (jellyfin-web's
  `viewContainer.js` returns `undefined` otherwise and throws on `view.classList`). Avoid `$(`
  and `$.` in the page HTML/script — jellyfin-web's loader treats them as a legacy jQuery page.
- **Never set `IsFolder = false` on `InternalItemsQuery` when Series may be returned** — Series are
  folders and are filtered out. Use `IncludeItemTypes` alone. `scripts/library-smoke-test.sh`
  guards this.
- **Legacy auth is off by default on Jellyfin 12**: use the `Authorization: MediaBrowser … Token`
  header for API calls and the `ApiKey` query parameter for image URLs. `api_key`/`X-Emby-Token`
  are not used.
- **`classList.add` rejects tokens with spaces** — split multi-class strings (`makeItemsContainer`).
- `dotnet format` is the formatting source of truth; run it before committing.
- The `JellyfinVersion` MSBuild property overrides the package version (default `12.0.0`) for
  compatibility builds.
