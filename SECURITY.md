# Security policy

## Supported versions

| Version | Supported |
|---|---|
| 0.1.x | ✅ |

## Reporting a vulnerability

Please **do not open a public issue** for security problems.

Report them privately through GitHub's **Security → Report a vulnerability** form on this
repository (private vulnerability reporting). Include:

- the affected version and Jellyfin server version,
- steps to reproduce or a proof of concept,
- the impact you believe it has (e.g. privilege escalation, data exposure, SSRF),
- any suggested fix.

You can expect an acknowledgement within a few days. Please allow time for a fix and release
before public disclosure.

## Security model (what to keep in mind when auditing)

- **Authentication/authorization:** every user-facing endpoint requires `[Authorize]` and derives
  the user from Jellyfin's `Jellyfin-UserId` claim. Admin endpoints require Jellyfin's
  `RequiresElevation` policy. There is no user id parameter on user endpoints.
- **Shoko credentials:** the API key is stored in the plugin configuration XML and is write-only
  through the API (`GET /Shokohome/Admin/Config` only reports `HasApiKey`). It is never included
  in user-facing responses. Outbound Shoko requests go only to the configured base URL, which
  must be an `http`/`https` absolute URL.
- **Image proxy:** `GET /Shokohome/Images/shoko/{guid}` accepts only a GUID and fetches
  `/api/v3/Image/{guid}` from the configured Shoko server; it is authenticated and rate-limited
  only by Jellyfin itself.
- **Web injection:** the middleware only transforms `GET`/`HEAD` 200 `text/html` responses for
  the web root under the configured base URL while the homepage is enabled; failures pass the
  original response through. The injected markup contains only the base URL and the plugin
  version (both server-derived). Frontend rendering uses DOM APIs and `textContent`; no user or
  Shoko strings are inserted as HTML.
- **Input validation:** configuration is normalised and clamped on save and on startup; the
  schedule window is limited to 62 days and requires explicit UTC offsets; season names and
  section ids are validated.
- **Caching:** only shared, non-user data (Shoko metadata, library classification index) is
  cached. Watch progress and Continue Watching are computed per request for the authenticated
  user.

Known limitations are documented in the README; they are not treated as vulnerabilities unless
they violate the model above.
