# Administrator configuration

All settings live in one place: **Dashboard → Plugins → Shokohome**. They are global: the layout
is the same for every user. Users only get their own *data* (watch progress, continue watching,
next up), never their own layout.

Settings are stored in Jellyfin's plugin configuration folder (`plugins/configurations/`),
survive upgrades, and are validated on save and on startup. Invalid values are clamped or
replaced; a broken configuration never prevents Jellyfin from starting.

## Homepage

| Setting | Default | What it does |
|---|---|---|
| Take control of the Jellyfin homepage | On | When off, no script or stylesheet is injected and the stock Jellyfin homepage is untouched (instant kill switch). |
| Show the featured hero | On | Adds the large featured banner at the top. |
| Rotate featured anime | Off | Off: only the first hero of the pool is shown. On: up to *Hero pool size* heroes are cycled in the browser every 12 s (paused on hover/focus, disabled with reduced motion). |
| Hero source | Auto | Where hero candidates come from: **Auto** (series you are watching, then the highest rated anime), **Latest aired seasons** (seasons that premiered in the last year, newest first, mapped to their series), **Top rated anime**, **Recently added anime**, or **Random anime**. |
| Hero pool size | 3 | 1–10 candidates the hero can rotate between. Candidates without artwork or with nothing playable still fall back to their details page. |
| Libraries | All | Library-based sections only read from the selected libraries (intersected with each user's own access). Leave all unchecked to include every library. |

## Homepage sections

Each built-in section appears as an expandable row. Use the **↑ / ↓** buttons or drag the
handle (⋮⋮) to reorder — arrows are always available and are the keyboard/touch path. Turn the
checkbox on the row on or off to show/hide the section. Expand a row to change:

- **Section title** — optional override of the displayed title.
- **Items limit** — 1–50 (defaults per section, see [homepage-sections.md](homepage-sections.md)).
- **Display mode** — landscape cards (16:9) or poster cards (2:3).
- **Section options** — rendered from the provider's declared schema (boolean switches, number
  fields, text fields, selects). Defaults come from the provider.

A **Ready / Needs Shoko** pill shows whether the section can currently load data (Shoko
configured or not). Disabled sections stay in the list and keep their settings. Unknown section
ids in a configuration file are preserved (so downgrading does not lose settings) but not shown.

The default order and defaults are (Continue Watching merges in-progress items with the next
episode of followed series, so the standalone Next Up row is off by default — it stays available
if you want a separate row):

| # | Section | Default mode | Limit | Enabled by default |
|---|---|---|---|---|
| 1 | Continue Watching | landscape | 12 | yes |
| 2 | Currently Airing | landscape | 16 | yes |
| 3 | Next Episodes | landscape | 12 | yes |
| 4 | Recently Added Episodes | landscape | 16 | yes |
| 5 | Returning Series | poster | 12 | yes |
| 6 | Recently Added Anime | poster | 16 | yes |
| 7 | Next Up | landscape | 12 | no |
| 8 | Discover Anime | poster | 12 | **no** |

## Shoko integration

| Setting | Default | Notes |
|---|---|---|
| Use Shoko for airing and seasonal data | On | Turning it off disables all Shoko calls. |
| Shoko server URL | empty | Absolute `http://` or `https://` URL, e.g. `http://shoko:8111`. Invalid schemes are rejected. |
| API key | empty | Write-only. Existing keys are never sent back to the browser; the field shows "A key is stored" when set. Leave blank to keep it. Use **Remove the stored API key** to clear it. |
| Timeout (seconds) | 10 | 1–120. |
| Airing window ahead (days) | 14 | 1–60. Window used for Next Episodes and the schedule's "Upcoming" tab. |

**Test connection** checks the URL and key against Shoko's season endpoint and reports an
actionable message (missing URL/key, rejected key, missing API, timeout, etc.). Testing uses the
values currently in the form, so unsaved changes can be tested before saving.

Create keys in Shoko under **Settings → API Keys**. An admin-account key is not required for the
read-only endpoints shokohome uses. For timed countdowns an airing-schedule provider plugin must
be installed in Shoko; without one Shoko only has AniDB date-only air dates.

See [shoko-integration.md](shoko-integration.md).

## Anime identification

Used by every "Anime only" filter and by anime-specific sections in mixed libraries.

| Rule | Default | Notes |
|---|---|---|
| Provider IDs | On | An item is anime if it has a non-empty `AniDB`, `Shoko Series`, `Shoko Episode` or `Shoko Group` provider id. Episodes also consult their series. |
| Genres or tags | On | Names are compared case-insensitively to the item's genres **or** tags. Default list: `Anime` only — deliberately precise, so Western animation is not swept in. |
| Path contains one of these substrings | Off | Optional path rules, e.g. `/Anime/`. |

Matching Shoko series to Jellyfin items is always done by provider IDs (`Shoko Series`, then
`AniDB`), never by title, regardless of these rules.

## Caching

Only shared data is cached: Shoko seasons/charts, airing windows, relations and the library
provider-ID index. **User data (Continue Watching, Next Up, watch state) is never cached.**

| Setting | Default | Range |
|---|---|---|
| Seasonal charts and season list (minutes) | 360 | 5–10080 |
| Airing schedule and library index (minutes) | 15 | 1–1440 |
| Relations (minutes) | 720 | 5–43200 |
| Serve stale data for up to (minutes) | 720 | 0–43200 |

When cached data is older than its TTL but within the stale window, it is served immediately and
refreshed in the background. Failed Shoko requests are not cached; the connection enters an
exponential backoff (2–30 s) so a down Shoko is not retried on every homepage visit. **Clear
cached data now** empties these caches and resets the backoff. Saving configuration also clears
Shoko caches, the library index and connection state.

## Saving, validation, resetting

- **Save changes** validates and saves, then reloads the page state from the server. Out-of-range
  limits/timeouts/TTLs are clamped; unknown section ids are dropped; non-HTTP(S) Shoko URLs become
  empty; invalid option values fall back to provider defaults at read time.
- **Reset to defaults** restores the default section list, order, limits, titles, options and
  all other settings. API key and Shoko URL are cleared too.
- **Open homepage** saves nothing; it navigates to the web homepage.

## Preview

There is no separate static preview screen; **Save changes** then **Open homepage** shows the
live result (or simply open the homepage in another tab after saving). To preview without
affecting users, disable the homepage first, adjust sections, then enable it again.
