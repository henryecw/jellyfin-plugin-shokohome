# Shokohome

**An anime-centric homepage for Jellyfin** — a single plugin that takes control of the Jellyfin
web homepage and turns it into a configurable anime dashboard with airing schedules, seasonal
charts, watch progress and optional [Shoko](https://shokoanime.com/) integration.

Shokohome is server-administered: the administrator defines the layout once and every user gets
it. There is nothing to configure per user.

> **Status:** v0.2.0 — hero customisation, merged Continue Watching, UI polish. See [Known limitations](#known-limitations) and the
> [compatibility matrix](#compatibility).

---

## Features

- **Homepage takeover** for the Jellyfin web client (Modern and Legacy UI of Jellyfin 12.x),
  with an instant administrator kill switch that restores the stock homepage.
- **Customisable featured hero** with backdrop artwork, synopsis, metadata, Watch/Resume and
  More information buttons. The administrator picks the source (auto: continue watching then top
  rated; latest aired seasons; top rated; recently added; random) and a pool of 1–10, and can
  rotate through the pool.
- **Eight built-in homepage sections**, each enable/disable-able, reorderable, renameable,
  with per-section limits, display modes and options:
  - **Continue Watching** — one merged list: the authenticated user's in-progress anime (progress
    bars, native resume) and the next episode of series they follow, deduplicated per series and
    interleaved by recency (last watched for in-progress items, date added for next episodes).
  - **Currently Airing** — the current season from Shoko, with next episode and countdowns when
    a reliable time exists; library-only by default, optional external discovery entries.
  - **Next Episodes** — upcoming episodes of anime in the user's library.
  - **Next Episodes** — upcoming episodes of anime in the user's library.
  - **Returning Series** — sequels and continuing series airing now or next season, using
    Shoko/AniDB start seasons and relations.
  - **Recently Added Episodes** and **Recently Added Anime** (series/movies toggles).
  - **Next Up** — Jellyfin's own next-episode calculation, optionally anime-only. Off by default
    now that next episodes are merged into Continue Watching; still available as its own row.
  - **Discover Anime** (optional, off by default) — random, unwatched, top-rated or recently
    watched anime, optionally filtered by genre or studio. No external recommendation service.
- **Seasonal Anime view** — year and season selectors, poster grid with synopsis, studios, tags,
  episode count, airing status, next airing and library availability.
- **Anime Schedule view** — day, week and upcoming agenda views in an aligned toolbar, local time
  zone, date-only vs timed entries, titles/posters for external entries, delayed/estimated
  badges, library availability.
- **Administrator configuration page** in the Jellyfin dashboard: drag-and-drop *or* arrow
  reordering (never drag-only), section schema-driven options, Shoko connection test, library
  selection, anime identification rules, cache controls, reset to defaults.
- **Shoko Server 6 integration** (optional): airing schedule, seasonal charts, relations and a
  server-side image proxy. Degrades gracefully section by section when Shoko is absent or down.
- **Native playback and navigation** — no separate player. Cards use Jellyfin's own click
  routing (`playbackManager`) and the native details page.
- **Dark, cinematic, responsive UI** — keyboard accessible, reduced-motion aware, loading
  skeletons, empty/unavailable/error states, mobile/tablet/desktop layouts.

## Requirements

| Component | Requirement |
|---|---|
| Jellyfin Server | **12.x** (built against 12.0.0; see the compatibility matrix) |
| Web client | Jellyfin Web 12.x (bundled with the server) |
| Shoko (optional) | Shoko Server **6.x** with API v3, an API key, and — for timed countdowns — an airing-schedule provider plugin |
| Runtime | Nothing beyond Jellyfin. No external services, no npm packages at runtime. |

Anime identification works best with [Shokofin](https://github.com/ShokoAnime/Shokofin) or any
metadata plugin that writes `AniDB` provider IDs. Without those, the built-in genre/tag
(`Anime`) and optional path rules are used.

## Compatibility

Tested for v0.1.0.0 (each line: plugin built against that line's `Jellyfin.Controller` /
`Jellyfin.Model` packages, installed into a fresh `jellyfin/jellyfin` <line> container, then the
66-check smoke test run):

| Jellyfin | Verification |
|---|---|
| 12.0.0 | ✅ container smoke test, 66/66 |
| 12.1.0 | ✅ container smoke test, 66/66 |
| 12.2.0 | ✅ container smoke test, 66/66 |
| 12.3.0 | ✅ container smoke test, 66/66 |
| 12.4.0 | ✅ container smoke test, 66/66 for the 12.4 build **and** for the published `shokohome_0.1.0.0.zip` release asset |

For **0.2.0.0** the container smoke test and the seeded-library integration test are re-run on
Jellyfin 12.0.0 and 12.4.0 (and the published release asset on 12.4.0); see the changelog for the
0.1.1/0.2.0 changes (config page wrapper, series no longer excluded from library queries, Shoko
airing filters, virtual-item filtering, merged Continue Watching, custom hero).

The release binary is the `net10.0` build against 12.0.0 packages with `targetAbi` 12.0.0.0.
The Compatibility workflow repeats the per-line build and container smoke test for every pull
request that touches source or scripts and weekly. Jellyfin **10.11 and older are not supported**
(they run on .NET 9 and cannot load this plugin).

## Installation

### From the plugin repository (recommended)

1. In Jellyfin: **Dashboard → Plugins → Manage Repositories → New Repository**.
2. Add the repository URL:

   ```
   https://henryecw.github.io/jellyfin-plugin-shokohome/manifest.json
   ```

3. Go to **Catalog**, find **Shokohome**, install it, and restart Jellyfin.
4. Hard-refresh the web client (Ctrl+Shift+R).
5. Open **Dashboard → Plugins → Shokohome** to configure it.

> **Repository owner, one-time setup:** enable GitHub Pages for this repository under
> **Settings → Pages → Deploy from a branch → `gh-pages` → `/ (root)`**. The Release workflow
> keeps `manifest.json` on the `gh-pages` branch, but the URL above only resolves after Pages is
> enabled. Until then, install manually from the release assets below.

### Manual installation

1. Download `shokohome_<version>.zip` from the [Releases](../../releases) page and verify its
   checksum (`shokohome_<version>.zip.md5`).
2. Stop Jellyfin.
3. Extract the zip into `<jellyfin-config>/plugins/Shokohome/` so that
   `Jellyfin.Plugin.Shokohome.dll` sits in that folder.
4. Start Jellyfin and hard-refresh the web client.

### Updating and removing

- **Updating:** install the newer version from the catalog, or replace the DLL in the plugin
  folder while Jellyfin is stopped. Settings survive upgrades (missing settings take their
  defaults; unknown section ids are preserved).
- **Removing:** uninstall the plugin and restart. No web files are modified on disk, so the stock
  homepage returns immediately.

## Configuration in one minute

After restart, open **Dashboard → Plugins → Shokohome**:

1. **Homepage** — keep *Take control of the Jellyfin homepage* on. Toggle the hero if you want a
   calmer top. Optionally restrict sections to specific libraries.
2. **Homepage sections** — enable, disable, rename, reorder and tune the eight sections.
3. **Shoko integration** — enter the Shoko URL (e.g. `http://shoko:8111`), create an API key in
   Shoko under **Settings → API Keys**, paste it, and press **Test connection**.
4. **Anime identification** — provider IDs are used first; add genre/tag names or path
   substrings if your library needs them.
5. Press **Save changes**, then **Open homepage**.

Full reference: [docs/admin-configuration.md](docs/admin-configuration.md).

## Shoko integration

Shoko is **optional**. Without it the library sections (Continue Watching, Next Up, Recently
Added, Discover) work normally, while airing sections show a clear "unavailable" message with a
link to the Seasonal Anime view (which also explains that it needs Shoko).

With Shoko configured, shokohome uses only Shoko Server 6 API v3 endpoints:

- `GET /api/v3/AiringSchedule/Season` and `GET /api/v3/AiringSchedule/Season/{year}/{season}`
- `GET /api/v3/AiringSchedule/Airing?from=&to=`
- `GET /api/v3/Series/{shokoId}/Relations`
- `GET /api/v3/Image/{uid}` (proxied through Jellyfin so the API key stays on the server)

Matching between Shoko data and Jellyfin items uses provider IDs only (`Shoko Series` and
`AniDB`, written by Shokofin), never titles. **Countdowns are only shown when Shoko reports a
reliable broadcast or streaming time from an airing-schedule provider**; pure AniDB dates are
shown as dates without a timer.

Details: [docs/shoko-integration.md](docs/shoko-integration.md).

## Known limitations

- **Web client only.** The takeover works where the Jellyfin web client runs (browsers, Jellyfin
  Media Player, web-based TV UI). Native mobile and TV apps do not load the web client and are
  unaffected.
- **Single plugin-architecture dependency:** Jellyfin has no official homepage plugin API, so
  shokohome injects one script tag and one stylesheet into the served `index.html` in memory
  and mounts its own root in the home tab. This is isolated in `WebInjection/` and covered by
  container smoke tests per Jellyfin version, but a future Jellyfin change to the home tab
  structure may require a plugin update. See [docs/TECHNICAL_DECISIONS.md](docs/TECHNICAL_DECISIONS.md).
- **Layout is always server-controlled.** Per-user layout/visibility preferences are not
  implemented in v0.1; the layout is therefore locked for users by design.
- **External seasonal entries are discovery-only** (poster, synopsis, metadata; no playback
  because they are not in the library). Titles are not linked to external websites.
- **Shoko airing data depends on Shoko's providers.** Without an airing-schedule provider in
  Shoko, only AniDB date-only entries exist: no times, no countdowns.
- **Shoko integration** has been exercised against a live Shoko Server 6.1 instance (seasons,
  season charts, airing windows, relations and the image proxy) in addition to unit tests and
  mocked HTTP. Timed countdowns still depend on an airing-schedule provider plugin inside Shoko;
  without one only date-only AniDB entries exist. Seasonal data reflects whatever Shoko has
  imported so far.
- **Web-client-patching plugins can conflict.** Skins and other plugins that rewrite the Jellyfin
  web client (e.g. SkinManager) may clash with the homepage takeover or the dashboard. Disable or
  uninstall them if you see dashboard errors or a broken layout, then hard-refresh the browser.
- **No recommendation algorithm** beyond Jellyfin metadata (genre, community rating, watch
  state). No external anime APIs are called.
- **Libraries without Shokofin** need a genre/tag or path rule to recognise anime in mixed
  libraries.

## Development

```bash
# .NET 10 SDK required
dotnet restore
dotnet build -c Release
dotnet test -c Release
dotnet format --verify-no-changes

# Frontend behaviour tests (jsdom, Node 22)
cd tests/frontend && npm ci && npm test

# End-to-end against a real Jellyfin 12 container (Docker required)
dotnet publish src/Jellyfin.Plugin.Shokohome -c Release -o artifacts/publish
bash scripts/smoke-test.sh
```

See [docs/development.md](docs/development.md), [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md),
[docs/TECHNICAL_DECISIONS.md](docs/TECHNICAL_DECISIONS.md) and
[docs/IMPLEMENTATION_PLAN.md](docs/IMPLEMENTATION_PLAN.md).

## Project layout

```
src/Jellyfin.Plugin.Shokohome/   plugin source (C#, net10.0)
  Configuration/                 persisted config, validator, admin page
  WebInjection/                  isolated index.html injection layer
  Api/                           authenticated user/admin endpoints, asset + image proxy
  HomeScreen/                    ISectionProvider contract, registry, layout service
  Sections/                      eight built-in section providers + returning-series rules
  Anime/                         anime classifier
  Services/                      Jellyfin library queries, card mapping, home/catalog/admin services
  Shoko/                         API v3 client, DTOs, connection state, cached metadata service
  Caching/                       TTL cache with stale-while-revalidate and coalescing
  Frontend/                      embedded shokohome.js / shokohome.css (plain JS, no build step)
tests/Jellyfin.Plugin.Shokohome.Tests/   xUnit unit tests
tests/frontend/                  jsdom behaviour tests for the injected frontend
scripts/                         smoke test, release tooling, secret scan
docs/                            architecture, decisions, admin, Shoko, sections, API, dev, release
```

## Documentation

- [Administrator configuration](docs/admin-configuration.md)
- [Shoko integration](docs/shoko-integration.md)
- [Homepage sections](docs/homepage-sections.md)
- [API endpoints](docs/api.md)
- [Development and testing](docs/development.md)
- [Release process](docs/release.md)
- [Architecture](docs/ARCHITECTURE.md) · [Technical decisions](docs/TECHNICAL_DECISIONS.md) · [Implementation plan](docs/IMPLEMENTATION_PLAN.md)

## Contributing

Issues and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) and the
[Code of Conduct](CODE_OF_CONDUCT.md) first. Security issues: see [SECURITY.md](SECURITY.md).

## License

[GPL-3.0](LICENSE). Jellyfin plugins link against GPL-3.0 Jellyfin packages, so the plugin
ecosystem is GPL-3.0; see [docs/TECHNICAL_DECISIONS.md](docs/TECHNICAL_DECISIONS.md) (ADR-003).
