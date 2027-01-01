# Changelog

All notable changes to shokohome are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses four-part plugin
versions (semantic versioning plus the Jellyfin build revision): `MAJOR.MINOR.PATCH.REVISION`.

## [0.2.0.0] - 2027-01-01

Polish release from live-server feedback.

### Added

- **Customisable hero.** New administrator settings **Hero source** (`Auto` — continue watching
  then top rated, `Latest aired seasons`, `Top rated`, `Recently added`, `Random`) and **Hero pool
  size** (1–10). `Latest aired seasons` picks seasons that premiered in the last year, newest
  first, mapped to their series. The pool is what the hero rotates between when rotation is on.
- Continue Watching option **Include next episodes** (on by default): the next episode of followed
  series is merged into Continue Watching (entries carry a "Next up" badge).
- The standalone **Next Up** section remains available but is now off by default, since next
  episodes are part of Continue Watching.

### Changed

- **Continue Watching and Next Up are merged into one list**, one entry per series (an in-progress
  episode wins over that series' next episode). Entries are interleaved by recency: in-progress
  items by when they were last watched, next-episode entries by when the episode was added to the
  library, so a newly added episode of a followed series rises to the top.
- **Seasonal Anime**: the long list of season chips is gone; the Year and Season selectors are the
  only season switcher (Shoko can know 150+ seasons).
- **Anime Schedule**: rebuilt controls layout (Day/Week/Upcoming tabs on the left; `< Today >` and
  "Browse seasons" on the right, aligned and spaced, wrapping cleanly on mobile) and improved row
  alignment/spacing (time column, poster, title/episode block, badges, day separators).

### Fixed

- **Hero Watch button** no longer reuses the round card-overlay class, which had been overriding
  its pill style and clipping the label; it keeps its label on one line at every viewport size.
- **Recently Added Episodes** (and other library queries) no longer include virtual placeholder
  items — e.g. Shokofin episodes that are not actually present in the library yet — which opened a
  "Missing" details page when clicked. Library queries now exclude virtual items and Next Up
  results are filtered defensively.

## [0.1.1.0] - 2027-01-01

Bug-fix release from testing against a live Jellyfin 12.4 server and Shoko Server 6.1.

### Fixed

- **Blank plugin settings page.** The configuration page was a bare `<div>`; jellyfin-web's
  dashboard loader (`viewContainer.js`) only accepts plugin pages wrapped in
  `div[data-role="page"]` and threw `TypeError: Cannot read properties of undefined (reading
  'classList')` (minified: `v is undefined`) when inserting it. The page is now wrapped like
  official Jellyfin plugin pages, its DOM helper no longer trips jellyfin-web's jQuery sniffing,
  and its script waits for the element before initialising.
- **Series were missing from library-backed sections.** Internal Jellyfin item queries used
  `IsFolder = false`, but Series are folders in Jellyfin's model, so every series was silently
  excluded. This left *Recently Added Anime* empty, broke *Discover Anime* and the hero's top-rated
  candidates, and made the Shoko provider-ID library index empty (so no Shoko entry could ever be
  marked "in library"). The folder filter is no longer applied to queries that include Series.
- **Schedule/Next Episodes airing requests** now ask Shoko for series info, poster and episode
  title (`include=Series,Poster,EpisodeTitle`) so entries outside the library have a title,
  artwork and episode name, and filter to regular episodes (`type=Episode`) so OP/ED credit
  entries no longer appear as episodes.

### Added

- `tests/frontend/config-page.test.mjs`: runs the real configuration page through jellyfin-web's
  `normalizeNewView`/`parseHtml` logic in jsdom, then exercises loading, saving, reordering and
  the Shoko connection test.
- `scripts/library-smoke-test.sh` + `scripts/library_smoke_test.py`: seeds a disposable Jellyfin
  with a tiny anime series and verifies Recently Added Anime/Episodes, the hero and Discover Anime
  against real Jellyfin query semantics (regression guard for the Series/IsFolder bug).
- Smoke test now fetches `/web/configurationpage?name=shokohome` and asserts the
  `data-role="page"` wrapper.
- Verified against a live Shoko Server 6.1 instance (seasons, season charts, airing windows,
  relations endpoint and the image proxy).

## [0.1.0.0] - 2027-01-01

First release.

### Added

- Homepage takeover for the Jellyfin 12.x web client (Modern and Legacy UI): an isolated
  in-memory injection layer adds `shokohome.js` / `shokohome.css` to the served `index.html` and
  mounts a shokohome root inside the home tab. Instant administrator kill switch restores the
  stock homepage.
- Eight built-in homepage sections driven by a provider registry: Continue Watching, Currently
  Airing, Next Episodes, Recently Added Episodes, Returning Series, Recently Added Anime, Next
  Up and Discover Anime.
- Optional featured hero (with rotation) built from the user's continue-watching and top-rated
  library anime.
- Seasonal Anime view (season/year selectors, season chips, poster grid with metadata, next
  airing, library availability) and Anime Schedule view (day/week/upcoming, local time zone,
  date-only vs timed entries, delayed/estimated badges).
- Administrator configuration page: homepage switch, hero options, library selection,
  drag-and-drop **and** arrow reordering, section titles/limits/display modes, schema-driven
  section options, Shoko connection settings and test, anime identification rules, cache
  settings and refresh, reset to defaults.
- Optional Shoko Server 6 integration (API v3): season lists/charts, airing windows, relations
  and an authenticated image proxy; per-section graceful degradation when Shoko is unavailable.
- Provider-ID matching (`Shoko Series`, `AniDB`) between Shoko and Jellyfin items.
- Shared in-memory cache with TTL, stale-while-revalidate, request coalescing and failure
  backoff; user-specific data is never cached.
- Native Jellyfin playback and navigation through `window.Emby.Page.showItem` and Jellyfin's
  `itemAction` / `itemsContainer` click routing.
- Tests: xUnit unit tests (201), jsdom frontend behaviour tests (74), and a 66-check container
  smoke test against real Jellyfin 12.0.0.
- CI, Compatibility and Release GitHub Actions workflows, release packaging and manifest
  generation scripts, and documentation.

### Known limitations

- Jellyfin 12.x only (net10.0).
- Web client only; native mobile/TV apps are unaffected.
- Layout is server-controlled; no per-user layout settings.
- Shoko integration is verified with recorded API shapes and mocked HTTP, not yet against a
  live Shoko instance in the development environment.
