# Contributing to shokohome

Thanks for considering a contribution! This project values small, well-tested changes that keep
the plugin a single, dependency-free install.

## Before you start

- For bugs and feature ideas, open an issue first for anything non-trivial so the approach can be
  agreed before code is written.
- Security issues must **not** be reported in public issues — see [SECURITY.md](SECURITY.md).
- By participating you agree to the [Code of Conduct](CODE_OF_CONDUCT.md).
- Contributions are accepted under the project license (GPL-3.0).

## Ground rules

1. **Do not invent Jellyfin or Shoko APIs.** Cite the source or documentation you relied on in
   the pull request. Endpoints must exist in Shoko Server 6 API v3; Jellyfin types come from the
   `Jellyfin.Controller` / `Jellyfin.Model` packages.
2. **Keep the dependency count at zero at runtime.** The frontend is plain JavaScript (no build
   step, no npm runtime packages). Dev-only dependencies are fine.
3. **The injection layer stays minimal.** Do not patch jellyfin-web bundles or depend on
   minified identifiers. DOM anchors live in one place in `Frontend/shokohome.js`.
4. **Public endpoints never take a user id parameter.** User data is resolved from the
   authenticated Jellyfin claims. Admin endpoints use the `RequiresElevation` policy.
5. **Secrets never leave the server** and are never logged or returned by the admin API.
6. **jellyfin-web and Jellyfin server are GPL-3.0-compatible reference material; do not copy
   code with incompatible licensing.** Attribution belongs in the pull request description.
7. One logical change per pull request; include tests for behaviour changes.

## Development workflow

```bash
dotnet restore
dotnet build -c Release              # warnings are errors
dotnet test -c Release
dotnet format --verify-no-changes
```

Frontend (Node 22):

```bash
cd tests/frontend
npm ci
npm test
```

End-to-end against a disposable Jellyfin 12 container (Docker + Python 3):

```bash
dotnet publish src/Jellyfin.Plugin.Shokohome -c Release -o artifacts/publish
bash scripts/smoke-test.sh
```

See [docs/development.md](docs/development.md) for details, debugging tips and the repository
layout.

## Adding a homepage section

1. Create a class in `src/Jellyfin.Plugin.Shokohome/Sections/` deriving from
   `SectionProviderBase` (implement `Id`, `DefaultTitle`, `Description`, `DefaultDisplayMode`,
   `DefaultLimit`, options and `GetDataAsync`).
2. Register it in `PluginServiceRegistrator.RegisterServices` in the default order.
3. Declare every setting as a `SectionOptionDefinition` so the admin UI renders it
   automatically; do not hardcode settings in the config page.
4. If the section uses Shoko, check `IsConfigured()` and return an `Unavailable` result with a
   clear message instead of throwing.
5. Add unit tests (options, availability, edge cases) and, if it changes the homepage behaviour
   in a browser-visible way, a jsdom test.

The registry, layout, API and admin UI pick the provider up automatically.

## Adding a configuration setting

- Add a property with a sensible default to the relevant class in `Configuration/`.
- Add validation limits to `ConfigurationValidator.Normalize`.
- Map it in `AdminMapper` (`ToDto` / `FromDto`) and, if needed, add a control to header markup
  and `renderBasics` / `syncConfigFromForm` in `Configuration/config.html`.
- Settings survive upgrades because missing XML elements keep their initializer defaults; old
  files are normalised on startup. Renames require a versioned step in `MigrateAndNormalize`.

## Commit and pull request

- Clear, imperative commit messages (e.g. "Add Returning Series section").
- The PR description states what changed and why, how it was tested, and any compatibility
  impact. Screenshots help for UI changes.
- CI must be green: build, tests, format check, frontend tests, secret scan, release dry run.
  The Compatibility workflow runs the container smoke test on Jellyfin 12.x.
