# Changelog

All notable changes to shokohome are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses four-part plugin
versions (semantic versioning plus the Jellyfin build revision): `MAJOR.MINOR.PATCH.REVISION`.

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
