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
