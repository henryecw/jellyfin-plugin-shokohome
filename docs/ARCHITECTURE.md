# Architecture

This document describes how **shokohome** takes control of the Jellyfin homepage
and how its parts fit together. It reflects the state of Jellyfin and Shoko as
researched at the start of the project (Jellyfin **12.x**, .NET 10, Shoko Server
**6.x** / API v3).

## 1. Constraints discovered during research

1. **Jellyfin has no official plugin API for replacing the homepage.** The web
   client still renders home sections client-side from per-user display
   preferences (`homesection0`–`homesection9`). Server-side homepage proposals
   (jellyfin/jellyfin#13820) are not merged. Registering REST endpoints alone
   cannot change the homepage.
2. **The only practical mechanism is in-memory transformation of web content
   served by Jellyfin.** This pattern originates from jellyfin/jellyfin#9095 and
   is used by File Transformation, Plugin Pages and Home Screen Sections. It is
   non-destructive: no file on disk is modified, and it is lost cleanly when the
   plugin is uninstalled.
3. **Shoko Server 6's API v3 already exposes everything the airing features
   need** — a season chart, a windowed airing endpoint, per-series relations,
   and an image endpoint — including a first-class distinction between provider
   *broadcast times* and AniDB *date-only* entries. A parallel airing solution
   is unnecessary.
4. **Shokofin writes stable provider IDs onto Jellyfin items** (`Shoko Series`,
   `AniDB`, `Shoko Episode`, `Shoko Group`), so library items can be matched to
   Shoko/AniDB data without title matching.
5. **A single binary cannot serve both Jellyfin 10.11 (net9.0) and 12.x
   (net10.0).** shokohome targets **Jellyfin 12.x only** (net10.0, `targetAbi`
   12.0.0.0). This keeps the compatibility matrix small and testable.

## 2. High-level architecture

```
                         ┌──────────────────────────── Jellyfin Server (12.x) ───────────────────────────┐
 Browser                 │                                                                              │
 ┌──────────────────┐    │  ShokohomeInjectionMiddleware        Shokohome API controllers                │
 │ jellyfin-web     │    │  (IStartupFilter, GET /web/* only)   /Shokohome/Home/*     [Authorize]        │
 │  index.html      │◄───┤   injects <script>/<link> tags       /Shokohome/Catalog/*  [Authorize]        │
 │  + shokohome.js  │    │   into the served HTML in memory     /Shokohome/Admin/*    RequiresElevation │
 │  + shokohome.css │    │                                       /Shokohome/web/*      static assets       │
 │                  │────►  HomeService ── SectionRegistry ── ISectionProviders (10 built-in sections)      │
 │  #homeTab        │    │       │                 │                                                        │
 │   .sections      │    │       │                 ├── JellyfinLibraryService (ILibraryManager, IDtoService)│
 │   (hidden)       │    │       │                 ├── AnimeClassifier (provider IDs, genres, path rules)  │
 │  #shokohome-root │    │       │                 ├── ShokoMetadataService ── ShokoClient ───────────┐   │
 └──────────────────┘    │       │                 └── AppCache (TTL + stale-while-revalidate)         │   │
                         │       └── HomeLayoutService (effective layout from admin config)              │   │
                         └───────────────────────────────────────────────────────────────────────────────┼───┘
                                                                                                         │
                                                        Shoko Server 6.x (API v3)  ◄─────────────────────┘
                                                        /api/v3/AiringSchedule/*, /Series/*, /Image/*
```

### Layers

| Layer | Location | Responsibility |
|---|---|---|
| Plugin bootstrap | `Plugin.cs`, `PluginServiceRegistrator.cs` | Registration, DI, configuration page |
| Configuration | `Configuration/` | Persisted admin config, defaults, validation, migration |
| Web injection | `WebInjection/` | **Isolated**: injects loader tags into served `index.html` when enabled |
| API | `Api/` | Authenticated DTO endpoints, admin endpoints, static assets, image proxy |
| Home framework | `HomeScreen/` | `ISectionProvider` contract, registry, layout resolution |
| Section providers | `Sections/` | One class per homepage section |
| Anime identification | `Anime/` | Decides whether a Jellyfin item is anime |
| Jellyfin integration | `Services/` | Library queries, DTO → card mapping, user progress |
| Shoko integration | `Shoko/` | API v3 client, connection state, cached metadata service |
| Caching | `Caching/` | In-memory TTL cache with stale-while-revalidate and request coalescing |
| Frontend | `Frontend/` | Plain-JS/CSS assets embedded in the DLL |

## 3. Request flow: homepage

1. The browser requests `index.html` (or `/web/`). When **Homepage replacement**
   is enabled, the injection middleware buffers the HTML, inserts a versioned
   stylesheet link and `defer` script tag before `</body>`, and serves it.
2. `shokohome.js` starts. It does nothing unless a user is signed in.
3. A `MutationObserver` watches for the home page's section container
   (`#homeTab > .sections`, identical in the Modern and Legacy UIs of
   jellyfin-web 12.x). When it appears, the script hides it and mounts its own
   root next to it inside the same tab.
4. The script requests `GET /Shokohome/Home` → layout descriptor list, hero,
   catalog status (Shoko availability, current season). Sections are then
   fetched **in parallel** from `GET /Shokohome/Home/Sections/{id}`, each
   rendering independently with its own skeleton → content / empty / error state.
5. Playback and navigation use Jellyfin's own public web contracts:
   `window.Emby.Page.showItem(id)` for details, and jellyfin-web's
   `itemAction` data attributes inside an `itemsContainer` element so clicks
   are routed by Jellyfin's own `itemShortcuts` → `playbackManager`. No custom
   player exists.

## 4. Request flow: administration

- The dashboard embeds the plugin's configuration page
  (`IHasWebPages` → `Configuration/config.html`) at
  `/web/configurationpage?name=shokohome`.
- The page is a self-contained HTML/CSS/JS client (no external resources) that
  reads `GET /Shokohome/Admin/Config` and saves `PUT /Shokohome/Admin/Config`.
- Section option controls are generated from the **schema published by each
  section provider** (`Options`), so adding a provider automatically makes its
  settings configurable.
- Reordering is done with move up/down buttons; drag-and-drop is layered on
  progressively and is never the only way to reorder.

## 5. Section provider contract

```csharp
public interface ISectionProvider
{
    string Id { get; }                     // stable identifier used in config and URLs
    string DefaultTitle { get; }
    string Description { get; }
    string DefaultDisplayMode { get; }     // "landscape" | "poster"
    int DefaultLimit { get; }
    bool EnabledByDefault { get; }
    IReadOnlyList<SectionOptionDefinition> Options { get; }
    Task<SectionAvailability> GetAvailabilityAsync(CancellationToken ct);
    Task<SectionResult> GetDataAsync(SectionRequest request, CancellationToken ct);
}
```

- `SectionRegistry` discovers all registered `ISectionProvider`s.
- `HomeLayoutService` merges persisted admin config with provider defaults:
  unknown section ids are kept in config (survives downgrade) but not rendered;
  new provider ids are appended automatically when the plugin is upgraded.
- `SectionResult.State` is one of `Ok`, `Empty`, `Unavailable` (e.g. Shoko is not
  configured/reachable) or `Error`. The frontend renders a distinct UI for each;
  a failing section never blocks the others.

## 6. Shoko integration

- `ShokoClient` is a typed HTTP client for Shoko Server 6 API v3 using a single
  pooled `HttpClient`. It authenticates with the `apikey` header.
- Endpoints used (verified against the Shoko Server source):
  - `GET /api/v3/AiringSchedule/Season` — seasons with counts and `IsCurrent`
  - `GET /api/v3/AiringSchedule/Season/{year}/{season}` — season chart
  - `GET /api/v3/AiringSchedule/Airing?from=&to=` — windowed airings
  - `GET /api/v3/Series/{shokoId}/Relations` — relation graph
  - `GET /api/v3/Image/{uid}` — image bytes for the image proxy
  - `GET /api/v3/Series/Seasons` — current season fallback when no Shoko
- `ShokoMetadataService` sits on top and provides cached, coalesced operations:
  current/next season, season chart, airings in a window, relations of a series.
- `ShokoConnectionState` tracks availability, last success/error and version; it
  is surfaced to the admin dashboard and used to degrade sections gracefully.
- **No Shoko → no failure.** Library sections (Continue Watching, Recently
  Added, Next Up, Random/Top rated) never touch Shoko. Shoko sections report
  `Unavailable` with a message. An "airing" section also works partially without
  a schedule provider: only date-only entries are shown, without countdowns.

## 7. Anime identification

Order of evaluation for an item (`AnimeClassifier`):

1. **Provider IDs** — `AniDB`, `Shoko Series`, `Shoko Episode`, `Shoko Group`
   (configurable). Episodes are also resolved through their parent series.
2. **Genres/tags** — configurable list, default `Anime`.
3. **Path patterns** — optional substrings matched against the item path.

Matching Shoko series to Jellyfin items uses provider IDs only:
Jellyfin item `ProviderIds["Shoko Series"]` → Shoko series id; or
`ProviderIds["AniDB"]` → AniDB anime id. Title matching is never used.

## 8. Caching and performance

- `AppCache` — a keyed in-memory TTL cache with:
  - per-entry TTL, optional stale window (stale-while-revalidate),
  - request coalescing (one in-flight load per key),
  - negative caching for failed Shoko calls with backoff to avoid hammering a
    down server,
  - statistics for the admin cache panel.
- **Shared, non-user data only**: seasonal charts, airings, relations are cached
  server-wide. **User data is never cached**: Continue Watching, Next Up and all
  watch state are computed per request from Jellyfin for the authenticated user.
- A background hosted service pre-warms seasonal data at startup and refreshes
  it before expiry when `BackgroundRefresh` is enabled.
- All provider methods take a `CancellationToken`; the HTTP client has a
  configurable timeout.

## 9. Security model

- Every user-facing endpoint requires `[Authorize]`; the user id is always
  taken from the `Jellyfin-UserId` claim. A request can never specify another
  user's id; there is no such parameter.
- Admin endpoints require the `RequiresElevation` policy.
- The Shoko API key is write-only through the API: `GET /Admin/Config` returns
  only `hasApiKey`. It is never included in user-facing responses.
- The image proxy accepts only GUID image ids.
- Web injection is limited to GET requests for the web root, only when enabled,
  and has no configuration input in the injected markup other than the base URL
  and the plugin version (both server-derived).
- Input validation: section ids are matched against the registry; `from`/`to`
  are parsed as `DateTimeOffset` with limits on the window size; configuration
  updates are validated and clamped.

## 10. Packaging

- A single plugin DLL. Frontend assets (`shokohome.js`, `shokohome.css`) and the
  configuration page are embedded resources. No runtime dependencies beyond the
  Jellyfin server itself.
- Repository metadata: `build.yaml` for conventional tooling, and
  `manifest.json` (plugin catalog format) generated at release time with MD5
  checksums and `targetAbi` 12.0.0.0.
