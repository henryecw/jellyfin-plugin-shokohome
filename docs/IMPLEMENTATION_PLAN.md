# Implementation plan and status

Status legend: `[x]` done, `[~]` partial, `[ ]` not done / future.

Last updated at the end of the v0.1.0.0 initial implementation.

## Phase 0 — Environment

- [x] Inspect working directory, tools, git config, Jellyfin/Shoko availability
- [x] Install .NET 10 SDK (user-local, `~/.dotnet`, version 10.0.405)
- [x] Initialise git repository, add `origin` remote
      (`git@github.com:henryecw/jellyfin-plugin-shokohome.git`; remote was empty)
- [~] `gh` CLI is not installed in the development environment; GitHub release publishing is
      handled by the Release workflow (or run `gh` on a machine that has it)

## Phase 1 — Discovery and design documents

- [x] Research Jellyfin plugin framework (12.0 packages, `IPluginServiceRegistrator`,
      `IHasWebPages`, auth claims, `RequiresElevation`)
- [x] Research jellyfin-web 12.0 home page structure (Modern + Legacy UI, `#homeTab > .sections`)
- [x] Research File Transformation / Plugin Pages / Home Screen Sections (including their 12.x
      approach of patching minified bundle identifiers — rejected for shokohome)
- [x] Research Shoko Server 6 API v3 (season, airing, relations, images, authentication) against
      the ShokoServer source
- [x] Research Shokofin provider IDs (`Shoko Series`, `AniDB`, `Shoko Episode`, …)
- [x] `docs/ARCHITECTURE.md`
- [x] `docs/TECHNICAL_DECISIONS.md`
- [x] `docs/IMPLEMENTATION_PLAN.md`

## Phase 2 — Plugin foundation

- [x] Solution + project files (`net10.0`, Jellyfin.Controller/Model 12.0.0, version overrideable)
- [x] `Plugin` entry point, GUID `4f7fb522-f82a-442e-a827-842e676244dc`, config page registration
- [x] `PluginConfiguration` + defaults + validation/normalisation + migration entry point
- [x] Dependency injection (`IPluginServiceRegistrator`)
- [x] Structured logging via `ILogger<T>`
- [x] Admin configuration page (`Configuration/config.html`, embedded)
- [x] `build.yaml`, `Directory.Build.props`, `.editorconfig` (warnings are errors; analyzers on)
- [x] Prove load in a real Jellyfin 12.0.0 container: **plugin listed as Active in `/Plugins`**

## Phase 3 — Homepage framework

- [x] Web injection layer (`ShokohomeStartupFilter`, `ShokohomeInjectionMiddleware`, `HtmlInjector`)
- [x] Static asset controller (`/Shokohome/web/{file}`, whitelisted embedded assets)
- [x] `ISectionProvider` contract, options schema, registry, layout service
- [x] `/Shokohome/Home`, `/Shokohome/Home/Sections/{id}`, `/Shokohome/Home/Status`
- [x] Frontend takeover: observer, mount root, hide stock sections, route return/remount, fatal
      error/disabled handling
- [x] Section rendering: skeletons, error + Try again, empty, unavailable, carousels, countdowns
- [x] Native navigation (`window.Emby.Page.showItem`) + native playback (`itemAction` /
      `itemsContainer`), with details-page fallback
- [x] Hero section (configurable, rotatable, play/resume + details)
- [x] Verified in a real Jellyfin 12.0.0 container: injection present exactly once, kill switch
      restores `index.html`, re-enable injects again (66-check smoke test)
- [x] Verified frontend behaviour in jsdom (74 checks) — found and fixed a real `classList.add`
      multi-token bug before release

## Phase 4 — Jellyfin sections

- [x] Continue Watching (resume position, progress, hide completed, movies toggle, anime toggle)
- [x] Recently Added Episodes
- [x] Recently Added Anime (series/movies toggles)
- [x] Next Up (Jellyfin's `ITVSeriesManager.GetNextUp`)
- [x] Discover Anime (random / unwatched / top rated / recently watched; genre/studio filters)
- [x] Global library selection intersected with the user's own library access
- [x] Anime identification rules (provider IDs, genre/tags, path patterns)
- [x] Card mapping via `IDtoService` + `IUserDataManager` user data

## Phase 5 — Shoko integration

- [x] Typed Shoko API v3 client (`apikey` header, timeout, actionable errors)
- [x] Connection state with failure backoff + admin connection test
- [x] Cached metadata service (season list, season chart, airing windows, relations)
- [x] Provider-ID matching Shoko ↔ Jellyfin (`Shoko Series`, `AniDB`)
- [x] Currently Airing (library-only / external, next episode, countdown reliability)
- [x] Next Episodes (library items only, date-only toggle)
- [x] Returning Series (start-season continuation + AniDB relation evidence)
- [x] Image proxy for Shoko posters (authenticated, GUID-only, size-limited)
- [x] Graceful degradation when Shoko is unavailable (unavailable sections, 503 catalog)
- [ ] **Live test against a real Shoko Server 6 installation with airing providers** — not
      available in the development environment. Covered by unit tests over recorded API shapes
      and mocked HTTP. This is the main open verification item before recommending Shoko use.

## Phase 6 — Advanced frontend and pages

- [x] Anime Schedule view (day / week / upcoming; local-time windows; date-only vs timed;
      delayed/estimated badges; library availability; external info modal)
- [x] Seasonal Anime view (season/year selectors, season chips, poster grid, details, next airing,
      library availability)
- [x] Responsive layout (desktop / tablet / mobile; touch-friendly; no drag-only controls)
- [x] Loading skeletons, empty/error/unavailable states, reduced-motion support, focus styles
- [x] Configuration preview via **Save → Open homepage**; instant kill switch for safe testing
- [ ] Visual QA in a real browser with an anime library (no media library or browser was
      available in the development environment; DOM/behaviour is covered by jsdom tests)

## Phase 7 — Production readiness

- [x] Unit tests (201): identification, seasons/calendar, returning-series rules, section
      layout/options, config validation/migration-ish normalisation, Shoko parsing/HTTP/caching,
      missing metadata, unavailable Shoko, authorization, cache, HTML injection, admin mapping
- [x] Frontend jsdom tests (74)
- [x] Container smoke test executed locally against `jellyfin/jellyfin:12.0` (66 checks)
- [x] CI workflow: restore, build, tests, format check, frontend tests, secret scan, release dry
      run + manifest validation
- [x] Compatibility workflow: build against Jellyfin.Controller/Model 12.0–12.4 + container smoke
      test per line — written for CI; the same procedure was executed locally for all five lines
      (see the verification summary)
- [x] Release workflow: tag → version check → build/test → zip + checksums → GitHub release →
      manifest merge → gh-pages push
- [x] `scripts/release.py`: package, notes, manifest, validate, meta (dry run verified locally)
- [x] README + docs: admin configuration, Shoko integration, homepage sections, API, development,
      release (plus architecture, technical decisions, this plan), CHANGELOG, CONTRIBUTING,
      SECURITY, CODE_OF_CONDUCT, LICENSE (GPL-3.0)
- [x] CI run on GitHub: success (run 53136286209, `main` @ db970cd)
- [x] Release run on GitHub: success (run 53136447368, tag `v0.1.0`); GitHub release `v0.1.0`
      with zip + md5 + sha256 assets; `manifest.json` pushed to `gh-pages` and its checksum
      verified against the downloaded release asset
- [ ] GitHub Pages enabled for the repository (Settings → Pages → `gh-pages` branch / root) —
      owner-only setting; the catalog URL does not resolve until this is done
- [ ] Compatibility workflow run on GitHub Actions (procedure verified locally for 12.0–12.4)
- [ ] Live Shoko verification (see Phase 5)

## Post-release fixes in 0.1.1.0 (from live-server testing)

Found while testing against the maintainer's Jellyfin 12.4.0 + Shoko 6.1.1 + 219-series library:

- [x] **Blank plugin settings page** — jellyfin-web's `viewContainer.js` requires
      `div[data-role="page"]`; without it `loadView()` threw on `view.classList`. The page is now
      wrapped like official plugin pages, the `$()` helper was renamed to `byId()` (no jQuery
      sniffing), and the script retries until its root exists. Regression tests: jsdom
      `config-page.test.mjs` (28 checks, runs jellyfin-web's `normalizeNewView`/`parseHtml` logic),
      embedded-asset assertions in `AuthorizationTests`, and a live
      `/web/configurationpage?name=shokohome` check in the smoke test (69 checks).
- [x] **Series missing from library sections** — internal queries used `IsFolder = false`, which
      excludes Series (they are folders in Jellyfin): Recently Added Anime, Discover Anime, the
      hero's top-rated candidates and the Shoko provider-ID index were empty. Removed the folder
      filter from queries that include Series. Regression test:
      `scripts/library-smoke-test.sh` (seeds a disposable Jellyfin with an NFO-driven test series
      and checks Recently Added Anime/Episodes, the hero and Discover Anime; 10 checks; before the
      fix the old 0.1.0.0 DLL returned empty on the same data).
- [x] **Schedule/Next Episodes airing requests** now send `include=Series,Poster,EpisodeTitle`
      and `type=Episode` to Shoko, so entries outside the library get a title, poster and episode
      name, and OP/ED "Credits" airings are excluded.
- [x] **First live Shoko integration run** against Shoko Server 6.1.1 (read-only): seasons list,
      2026 Fall chart with in-library matching by provider ID, airing window titles/posters/episode
      titles, external poster through the image proxy, and the section endpoints. Timed countdowns
      could not be exercised because no airing-schedule provider is installed in that Shoko.
- [x] Investigated the reported dashboard error `j.find is not a function`: not reproducible on a
      clean Jellyfin 12.4 dashboard across all dashboard routes with a temporary admin session;
      the only errors found were the config page crash (fixed) and a Jellyfin locale error for
      API-created users without a locale (not plugin related). SkinManager is still listed as
      Active on that server and remains the most likely source of per-user web-client conflicts;
      verified the homepage/config page load without any dashboard errors when it is not applied.

### Verification for 0.1.1.0

| Check | Result |
|---|---|
| `dotnet build -c Release` / `dotnet format --verify-no-changes` | ✅ |
| Unit tests (`dotnet test -c Release`) | ✅ 201 passed |
| Frontend jsdom tests | ✅ 74 takeover + 28 config-page checks |
| Container smoke test (`jellyfin/jellyfin:12.0`, `12.4`) | ✅ 69 checks each |
| Seeded-library integration test (`jellyfin/jellyfin:12.0`, `12.4`) | ✅ 10 checks each |
| Real-browser check (Playwright) of dashboard settings page and homepage on local Jellyfin 12.4 | ✅ settings page renders, homepage shows hero/sections, no console errors |
| Live Shoko 6.1.1 via a local Jellyfin + plugin (read-only API calls) | ✅ seasons, chart, schedule, images, section endpoints |
| Released `shokohome_0.1.1.0.zip` asset (downloaded from GitHub) on Jellyfin 12.4.0 | ✅ 69 smoke checks + 10 seeded-library checks; MD5 matches manifest |

## Changes in 0.2.0.0 (from live feedback)

- [x] **Seasonal Anime**: removed the chip list (Shoko knew 155 seasons); the Year/Season
      selectors are the only switcher.
- [x] **Anime Schedule**: rebuilt the controls into a toolbar (tabs left; `< Today >` + "Browse
      seasons" right, aligned, wrapping on mobile) and improved row/day spacing and alignment.
      Verified with a Playwright geometry pass (no overlaps, gaps >= 8/12 px, no horizontal
      overflow at 1600 px and 390 px) and screenshots.
- [x] **Hero Watch button**: it no longer reuses the round `.shokohome-play` overlay class, which
      had forced `border-radius: 50%` and clipped the label. Browser check: 114x44 px pill,
      radius 999px, label fully inside.
- [x] **Episode click bug**: Recently Added Episodes included Shokofin *virtual* placeholder
      episodes (`LocationType: Virtual`, no file) that open a "Missing" details page. Library
      queries now filter `IsVirtualItem = false` (episodes, shows, discovery, Shoko index, latest
      seasons) and Next Up results are filtered too. Root cause confirmed against the live
      library (real episodes are `FileSystem`, placeholders `Virtual`).
- [x] **Customisable hero**: `HeroSource` (auto / latest-aired / top-rated / recently-added /
      random) and `HeroLimit` (1-10) in config, validator, admin DTO/mapper, admin page and
      `HomeService` hero builder; `latest-aired` uses Seasons with a premiere date in the last
      year mapped to their series. Unit tests + seeded-library checks (top-rated and
      recently-added pick the seeded series; latest-aired responds cleanly with no premiere
      dates).
- [x] **Merged Continue Watching**: one list of in-progress items and Jellyfin next-up entries,
      deduplicated per series, interleaved by recency (last watched vs date added). Option
      `includeNextUp` (default on). The standalone Next Up provider is kept but off by default.
      Seeded-library test: marking S1E1 played makes S1E2 appear as a "Next up" entry in Continue
      Watching; disabling the option removes it.

### Verification for 0.2.0.0

| Check | Result |
|---|---|
| `dotnet build -c Release` / `dotnet format --verify-no-changes` | ✅ |
| Unit tests (`dotnet test -c Release`) | ✅ 215 passed |
| Frontend jsdom tests | ✅ 84 takeover + 32 config-page checks |
| Container smoke test (`jellyfin/jellyfin:12.0`, `12.4`) | ✅ 72 checks each |
| Seeded-library integration test (`jellyfin/jellyfin:12.0`, `12.4`) | ✅ 22 checks each |
| Playwright UI pass on local Jellyfin 12.4 + live Shoko 6.1 (read-only) | ✅ 27 checks: hero pill button, schedule toolbar geometry at 1600px and 390px, no season chips, Fall 2026 chart through the selectors, no console errors |
| Released `shokohome_0.2.0.0.zip` asset (downloaded from GitHub) on Jellyfin 12.4.0 | ✅ 72 smoke + 22 seeded-library checks; MD5 matches manifest |

## Verification summary at v0.1.0.0

| Check | Result |
|---|---|
| `dotnet build -c Release` (warnings as errors, analyzers) | ✅ succeeded |
| `dotnet test -c Release` | ✅ 201 passed, 0 failed |
| `dotnet format --verify-no-changes` | ✅ clean |
| Frontend jsdom tests (`tests/frontend`) | ✅ 74 passed |
| Secret scan (`scripts/check-secrets.sh`) | ✅ clean |
| Release dry run (package/manifest/validate) | ✅ manifest valid |
| Container smoke test (`jellyfin/jellyfin:12.0`) | ✅ 66 checks passed (plugin Active) |
| Compatibility: Jellyfin 12.1, 12.2, 12.3, 12.4 (per-line builds) | ✅ container smoke test, 66/66 each |
| Published release asset on Jellyfin 12.4.0 | ✅ container smoke test, 66/66 (md5 matches manifest) |
| GitHub Actions CI on `main` | ✅ success |
| GitHub Actions Release on `v0.1.0` | ✅ success (release + `gh-pages` manifest) |
| GitHub Pages catalog URL | ⏳ 404 until Pages is enabled in repository settings |
| Live Shoko Server | not available; unit-tested only |
