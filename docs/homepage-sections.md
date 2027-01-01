# Homepage sections

Sections are provided by `ISectionProvider` implementations (see
[ARCHITECTURE.md](ARCHITECTURE.md)) and composed by the administrator-defined layout. Every
section loads independently: the homepage descriptor (`GET /Shokohome/Home`) is fast and each
section's data is fetched in parallel from `GET /Shokohome/Home/Sections/{id}`. Each section
renders its own skeleton first and then content, *empty*, *unavailable* (with a reason) or
*error* (with **Try again**). One failing section never blocks others.

Common behaviour:

- **Cards** show Jellyfin artwork (episode/primary/backdrop, series poster fallback), a gradient
  fallback with initials when no image exists, title, subtitle/meta, optional badge, note,
  watch-progress bar and a Play/Resume overlay.
- **External cards** (not in the library) are marked with a distinct style and open a short info
  modal on click (poster, metadata, synopsis, next airing, "not in your library yet"). They are
  discovery-only; in-library cards open the native details page.
- **Playback:** overlay buttons use Jellyfin's click routing (`itemAction` inside an
  `itemsContainer`) so Play/Resume runs through Jellyfin's `playbackManager` with the resume
  position. If native routing is not available the click falls back to opening the native details
  page. No custom player or stream URL construction exists.
- **Limits:** each section over-fetches candidates and then filters (anime, availability,
  options) before applying the configured limit, so a "16 items" section still yields 16 after
  filtering when the library has them.
- **User data:** Continue Watching, Next Up and watch state are always computed for the
  authenticated user per request; nothing user-specific is cached.

## Continue Watching

*Source:* Jellyfin library: in-progress items (`IsResumable`), merged with Jellyfin's next-up
result for followed series.

| Option | Default | Effect |
|---|---|---|
| Include next episodes | on | Add the next episode of followed series (Jellyfin Next Up) to this list. When a series has an in-progress episode, that episode is shown instead of the next one. |
| Hide completed items | on | Skip items marked played. |
| Include movies | on | Include partially watched movies as well as episodes. |
| Anime only | on | Hide non-anime media (classification rules apply). |

One entry per series. Entries are interleaved by recency: in-progress items sort by when the user
last watched them, next-episode entries by when the episode was added to the library — so a newly
added episode of a followed series rises above older watch activity. Next-episode entries carry a
**Next up** badge and a Play overlay; in-progress cards show the episode label, episode title,
progress bar and a **Resume** overlay with the saved position. Virtual placeholder items (no file)
are never included. Never needs Shoko.

## Currently Airing

*Source:* Shoko season chart for the season flagged `IsCurrent`.

| Option | Default | Effect |
|---|---|---|
| Library only | on | Only anime running in Shoko's collection. Turn off to include external seasonal anime as discovery cards. A card is "in library" only when a Jellyfin item matches by provider ID. |
| Show next episode | on | Show next episode number, air date/time and countdown from `NextAiring`. |
| Show countdown | on | With a reliable time: localized date/time + live countdown. Off: date only. Date-only AniDB entries never get a countdown regardless. |

Section subtitle is the current season (e.g. "Spring 2026"); the header action opens the Seasonal
Anime view for that season. Restricted entries are hidden. Ordering: library entries first,
then by next airing time (entries without one last). Unavailable without Shoko.

## Next Episodes

*Source:* Shoko airing window (today 00:00 UTC + configured horizon), matched to library items.

| Option | Default | Effect |
|---|---|---|
| Show countdown | on | Countdown for reliable times. |
| Include date-only entries | on | Include AniDB air dates with no time (shown as a date, never a countdown). |

One card per series with its next airing (including episodes currently on air and small clock
skew allowance), ordered by start time. Header action opens the Anime Schedule. Unavailable
without Shoko.

## Returning Series

*Source:* season charts for the current and next season + Shoko/AniDB relations; classification
described in [shoko-integration.md](shoko-integration.md#returning-series-classification-avoiding-false-positives).

| Option | Default | Effect |
|---|---|---|
| Library only | on | Only series with a matching Jellyfin item. |
| Show next episode | on | Next episode number/air date/countdown. |
| Show countdown | on | Countdown only when a reliable time exists. |
| Show previous season | on | When a prior relation points to a series in the library, show "Continues after …". |

Poster cards with a **Returning** badge (it stays visible even when a next episode is known).
Unavailable without Shoko.

## Recently Added Episodes

*Source:* Jellyfin library (episodes, newest first by date added).

| Option | Default | Effect |
|---|---|---|
| Anime only | on | Skip episodes of non-anime series. |

Landscape cards with episode thumbnail, series name, `S1 E5`, episode title, play overlay.
Works without Shoko.

## Recently Added Anime

*Source:* Jellyfin library (series and movies, newest first).

| Option | Default | Effect |
|---|---|---|
| Include series | on | Recently added series. |
| Include movies | on | Recently added movies/OVAs. |
| Anime only | on | Hide non-anime items. |

Poster cards. Works without Shoko.

## Next Up (optional, off by default)

*Source:* Jellyfin's own next-up computation (`ITVSeriesManager.GetNextUp`), scoped to the
included libraries.

| Option | Default | Effect |
|---|---|---|
| Anime only | on | Hide non-anime series. |

Next episodes are part of **Continue Watching** by default. This standalone provider remains
available for administrators who want a separate "Next Up" row; enable it in the section list.
Virtual placeholder items are excluded. Works without Shoko.

## Hero

The featured banner at the top. Sources are chosen in the admin settings (see
[admin-configuration.md](admin-configuration.md)): Auto, Latest aired seasons, Top rated,
Recently added or Random, with a pool size of 1–10 and an optional rotation. Artwork comes from the
item's backdrop, falling back to its primary image. The Watch/Resume button targets the user's
resumable episode for that series, else its next episode, else it is hidden and only the details
button remains.

## Discover Anime (disabled by default)

*Source:* Jellyfin library metadata only — no external recommendation service.

| Option | Default | Values / notes |
|---|---|---|
| Mode | Random anime | Random, Unwatched anime, Highly rated anime (community rating ≥ 7, descending), Recently watched anime. |
| Genre filter | empty | Matches a Jellyfin genre name. |
| Studio filter | empty | Matches a Jellyfin studio name. |
| Anime only | on | Classification rules apply. |

Random/unwatched pick a random sample from up to a few hundred candidates per request; the
others keep their natural order. Poster cards.

## Error and empty states

| State | Rendering |
|---|---|
| `ok` with items | card row (horizontal scroll with optional desktop arrows; swipe/touch scroll on mobile) |
| `empty` | "Nothing to show here yet." |
| `unavailable` | explanation box, optionally with the section's view-more action (e.g. Seasonal Anime) |
| `error` | error box with **Try again**, which re-requests only that section |

A section that returns HTTP 404 (disabled or unknown between layout load and data load) is
removed from the page.
