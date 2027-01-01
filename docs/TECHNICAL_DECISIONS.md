# Technical decisions

Architecture Decision Records for shokohome. Each record states the context,
the decision, and the consequences accepted.

---

## ADR-001 — Homepage integration: own, minimal web-injection layer

**Context.** Jellyfin 12.x has no plugin extension point for replacing the home
page. The only working mechanism in the ecosystem is in-memory transformation
of web content served by Jellyfin (origin: jellyfin/jellyfin#9095; implemented
as a plugin by File Transformation). The alternatives were:

| Option | Verdict |
|---|---|
| Depend on File Transformation + Plugin Pages + Home Screen Sections | Rejected — see below |
| Patch the minified jellyfin-web bundle the way HSS does for 12.x (replacing `,loadSections:` and referencing minified identifiers such as `p.Ay`, `r(46782)`) | Rejected as a primary mechanism: breaks on every web-client rebuild, impossible to test meaningfully |
| Modify installed web-client files on disk | Rejected: destructive, lost on updates, explicitly out of scope |
| No web integration (API + separate web app) | Rejected: does not take control of the Jellyfin homepage |
| **Own `IStartupFilter` middleware that injects one stylesheet + one deferred script into `index.html`** | **Chosen** |

**Why not the Paradox trio (File Transformation, Plugin Pages, Home Screen
Sections)?**
1. HSS's section contract is `QueryResult<BaseItemDto>` with a per-user chosen
   layout. It cannot express anime cards (next-episode countdowns, air dates,
   "in library" badges, date-only vs broadcast-time entries) or an
   administrator-defined layout, which is shokohome's central requirement. A
   custom frontend is required regardless.
2. It would make three GPL-3.0 plugins, each pinned to specific Jellyfin
   versions and maintained independently, hard dependencies of a single-purpose
   project. The brief asks for a single installable plugin with as few
   dependencies as possible.
3. Their integration on 12.x relies on patching minified bundle internals, which
   is precisely the brittle approach the brief prohibits.

**Decision.** shokohome owns a small injection layer (~200 lines):

- `ShokohomeStartupFilter` (registered through `IPluginServiceRegistrator`)
  installs the middleware before static-file serving.
- The middleware only touches GET/HEAD requests for the web root
  (`/web`, `/web/`, `/web/index.html`), only when *Homepage replacement* is
  enabled. It strips `Accept-Encoding`, buffers the HTML, inserts a marker
  meta tag plus a stylesheet link and a `defer` script tag, and serves the
  result uncompressed with a corrected `Content-Length`. Any error or
  unexpected status results in the original response being passed through.
- The injected `shokohome.js` mounts into its own root element inside the home
  tab. It does **not** modify Jellyfin's JavaScript bundles, does not read
  minified internals, and does not depend on Jellyfin's CSS class names beyond
  the single stable anchor `#homeTab > .sections` (the same structure in the
  Modern and Legacy UIs of 12.x, rendered from `homesections` / `home.tsx`).

**Risks and mitigations.**

| Risk | Mitigation |
|---|---|
| Jellyfin changes the `#homeTab > .sections` structure in a future 12.x | All DOM anchors live in one place at the top of `shokohome.js`; a per-release CI job boots the real Jellyfin 12 container and asserts that the takeover mounts |
| Middleware interferes with web serving | Only the web-root HTML is transformed; non-200 and non-HTML responses pass through unchanged; the admin switch removes the middleware's effect instantly |
| Another plugin also injects into `index.html` | A meta marker prevents double injection by shokohome; additive tags coexist with other plugins |
| Users on 10.11 | Not supported by design (ADR-003); documented in README |

**Scope note.** The takeover is limited to the **web client** (browsers,
Jellyfin Media Player, web-based TV UI). Native mobile/TV clients do not load
the web client and are unaffected. This limitation is documented.

---

## ADR-002 — Target Jellyfin 12.x only

**Context.** Jellyfin 12.0 (September 2026) moved the server to .NET 10 and
changed plugin interfaces. 10.11.x uses net9.0. A plugin binary cannot load on
both lines; dual-line support means multiple builds, shims, CI matrices and a
larger test burden.

**Decision.** Compile against `Jellyfin.Controller` / `Jellyfin.Model` **12.0.0**
(the lowest version of the line) targeting `net10.0`; declare
`targetAbi: "12.0.0.0"`. Test against the current 12.x releases.

**Consequences.** 10.11 users can install shokohome only after upgrading
Jellyfin. The compatibility matrix in the README is explicit about which
versions have actually been tested.

---

## ADR-003 — GPL-3.0 license

**Context.** The brief preferred MIT unless there is a compelling reason
otherwise. The official Jellyfin plugin template notes that plugin binaries link
against GPL-3.0 Jellyfin NuGet packages and consequently fall under the GPL when
distributed; the broader plugin ecosystem (template, Shokofin, File
Transformation, HSS) is GPL-3.0.

**Decision.** GPL-3.0. It removes ambiguity, matches ecosystem expectations, and
allows reuse of the general injection approach (which originates from
jellyfin/jellyfin#9095) with compatible licensing. No third-party source code
was copied; the implementation was written for this project.

---

## ADR-004 — Shoko Server 6 API v3 as the airing data source

**Context.** The brief required investigating Shoko's airing schedule and API
before building a parallel solution, and forbade inventing endpoints.

**Findings (verified in the ShokoServer repository, `master`):**

- `GET /api/v3/AiringSchedule/Season` returns seasons with `Year`,
  `AnimeSeason`, `Count`, `IsCurrent`. `Season/{year}/{season}` returns a
  season chart of `SeasonAnime` entries with `NextAiring`, `StartSeason`,
  `AiringStatus`, `Poster`, `Studios`, `Tags`, `ShokoID` and more, filtered by
  `inCollection=only|true|false`.
- `GET /api/v3/AiringSchedule/Airing?from=&to=` returns `EpisodeAiring` entries.
  Broadcast/streaming times appear as `AiredAt`/`OriginalAiredAt` (UTC) only
  when an airing-schedule provider plugin is installed and has data; otherwise
  AniDB dates appear as date-only entries with `IsDateOnly = true` and
  `AirDate` set, no time. The API refuses `from`/`to` without an offset.
- `GET /api/v3/Series/{shokoId}/Relations` returns `SeriesRelation` entries
  with `RelatedIDs` (Shoko/AniDB) and a `Type` (`Prequel`, `Sequel`, ...).
- `GET /api/v3/Image/{uid}` returns image bytes for the poster `UID` values
  present in season/airing responses.
- Authentication: `apikey` header (or an API key/`Auth/SignIn` token).

**Decision.** Use only these endpoints through a typed client. Airing data is
only fetched through Shoko (no bundled external anime API). Countdowns are
rendered only for entries with a real timestamp; date-only entries show a date
without a timer.

**Consequences.** Without Shoko (or without Shoko airing providers) airing
sections report `Unavailable` or show date-only information; the rest of the
homepage is unaffected.

---

## ADR-005 — Matching Shoko data to Jellyfin items by provider IDs

**Context.** Titles differ across AniDB, Shoko, TMDB and user libraries.

**Findings (Shokofin source, `Shokofin/ExternalIds/ProviderNames.cs`).**
Shokofin always writes `Shoko Series` / `Shoko Episode` IDs, and writes `AniDB`,
`TheMovieDb` and `TheTVDB` IDs on items too.

**Decision.** A Jellyfin item matches a Shoko/AniDB entry only through provider
IDs: `ProviderIds["Shoko Series"] == ShokoID` or
`ProviderIds["AniDB"] == AniDB anime ID`. Episodes inherit the series lookup.
No title matching. Items from other metadata plugins that set `AniDB` IDs
benefit automatically.

---

## ADR-006 — Anime identification for mixed libraries

**Context.** There may be no separate anime library, and Shoko may be absent.

**Decision.** `AnimeClassifier` evaluates, in order: configured provider IDs;
configured genres/tags (default `["Anime"]` only — deliberately precise rather
than classifying all animation as anime); optional path substrings. Episodes
and seasons are evaluated through their own metadata first, then the series.
All rules are configurable.

**Consequences.** Libraries without Shokofin and without a distinguishing genre
or path rule will not have anime-specific filtering until the admin configures
it. This is visible in the admin diagnostics (anime count vs library count).

---

## ADR-007 — Server-driven layout, no per-user layout

**Context.** The brief requires administrator authority and notes optional
per-user visibility preferences only if they do not undermine the global layout.

**Decision.** The layout (section list, order, titles, limits, display modes,
options) is global and stored in plugin configuration. Users have no layout
settings in v1; therefore the layout is inherently locked. User-specific *data*
(continue watching, progress, next up) is always computed per authenticated
user. Per-user visibility preferences are not implemented and are left as a
documented future extension.

---

## ADR-008 — Frontend: plain JavaScript, no build step

**Context.** A modern framework could speed up complex UI work, at the cost of
a toolchain, bundle, and dependency lifecycle.

**Decision.** Hand-written ES2020 JavaScript and CSS shipped as embedded
resources. No bundler, no npm dependencies, no external fonts or scripts. The
UI uses Jellyfin CSS custom properties (`--jf-*` etc.) where they exist with
sensible dark-theme fallbacks so it blends with the host theme. The admin
configuration page follows the same rule.

---

## ADR-009 — Native playback and navigation

**Context.** The brief requires Jellyfin-native playback, not a separate player,
and warns against selectors tied to undocumented markup.

**Decision.**
- Navigation: `window.Emby.Page.showItem(itemId)` — a public global on
  jellyfin-web.
- Playback: cards use Jellyfin's own click-routing contract: action elements
  carry `class="itemAction"` with `data-action="play"|"resume"|"link"`,
  `data-id`, `data-positionticks`, etc., inside an `itemsContainer` element
  (created via `document.createElement('div', 'is="emby-itemscontainer"')`).
  Clicks are handled by Jellyfin's `itemShortcuts` → `playbackManager.play(...)`,
  including resume position. If the native container is unavailable (or for
  link actions), clicks fall back to `showItem`, which opens the native details
  page where Play works.
- No media URLs, tokens, or playback sessions are constructed by shokohome.

**Consequence.** If a future Jellyfin version changes the `itemAction` contract,
playback still works one click away via the details page (the fallback path),
and the takeover test covers the click targets.

---

## ADR-010 — Caching

**Decision.** In-memory `AppCache`: keyed entries, per-entry TTL, optional stale
window, single-flight loading, failure backoff. Only shared non-user data is
cached. Configurable TTLs (season, airing, relations, library classification).
A hosted service warms the cache at startup and refreshes it in the background.
Cache is process-local: a restart cold-starts it (acceptable, Shoko is local).

---

## ADR-011 — Configuration persistence

**Decision.** `PluginConfiguration : BasePluginConfiguration` serialised by
Jellyfin's XML serializer into the plugin configuration folder. Rules:
- Section options are stored as a list of key/value pairs (XML-serializer safe).
- Every property has a default in its initializer, so new settings pick up
  defaults when missing from an older file.
- `ConfigVersion` + `ConfigurationMigrator` apply ordered migrations and
  normalise (clamp limits, dedupe ids) before the configuration is used.
- Unknown section ids in the saved file are preserved (forward/backward safe).
- The admin API validates input again and never accepts credentials into logs.
