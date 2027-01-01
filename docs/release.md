# Release process

Releases are automated by GitHub Actions. This document describes the versioning, the pipeline
and how the Jellyfin plugin repository is hosted.

## Versioning

- Plugin versions have four numeric parts: `MAJOR.MINOR.PATCH.REVISION` (e.g. `0.1.0.0`).
  Semantic versioning applies to the first three parts; the fourth is always `0` for now.
- Git tags use `vMAJOR.MINOR.PATCH` (e.g. `v0.1.0`) or the full four-part form (`v0.1.0.0`).
  `scripts/release.py version-from-tag` maps a tag to the four-part version (`v0.1.0` →
  `0.1.0.0`).
- `build.yaml` and `Directory.Build.props` must carry the same version; the Release workflow
  refuses to publish when the tag and `build.yaml` disagree (`release.py check-tag`).
- Compatibility is tied to Jellyfin `targetAbi` (minimum server version). This plugin line is
  **12.0.0.0** (Jellyfin 12.x).

## Release checklist

1. Update `CHANGELOG.md` with a section for the version (`## [0.1.0.0] - YYYY-MM-DD`).
2. Bump the version in `build.yaml` and `Directory.Build.props` (`Version`, `AssemblyVersion`,
   `FileVersion`).
3. Run locally: `dotnet test -c Release`, frontend tests, `dotnet format --verify-no-changes`,
   `bash scripts/smoke-test.sh`.
4. Commit, then create and push a tag: `git tag v0.1.0 && git push origin v0.1.0`.
5. The **Release** workflow runs; verify the GitHub release and the manifest on `gh-pages`.
6. Check the catalog URL in Jellyfin shows the new version.

## Release workflow (`.github/workflows/release.yml`)

Triggered by pushing a `v*` tag. Steps:

1. Derive the four-part version from the tag and verify `build.yaml` matches.
2. `dotnet restore`, build (Release), test.
3. `dotnet publish -c Release -o artifacts/publish -p:Version=<version>`.
4. `scripts/release.py package` creates:
   - `shokohome_<version>.zip` (the `build.yaml` artifact(s) plus `*.deps.json` at the zip root),
   - `shokohome_<version>.zip.md5` (Jellyfin manifest checksum; lowercase MD5 hex),
   - `shokohome_<version>.zip.sha256`.
5. `scripts/release.py notes` extracts the matching section from `CHANGELOG.md` for the release
   notes and the manifest changelog.
6. `gh release create` publishes the GitHub release with the zip and checksum files.
7. The previous `manifest.json` is fetched from the `gh-pages` branch (ignored if absent).
8. `scripts/release.py manifest` creates or updates the plugin entry:
   - matches by plugin GUID, refreshes descriptive fields from `build.yaml`,
   - puts the new version first (replacing an entry with the same version),
   - sets `sourceUrl` to `https://github.com/<owner>/<repo>/releases/download/<tag>/shokohome_<version>.zip`,
     `checksum` to the zip MD5, `targetAbi` from `build.yaml`, `timestamp` to the current UTC time,
   - keeps entries of other plugins in the manifest untouched (if a shared manifest file is ever
     used), validates the result.
9. The generated `manifest.json` is force-pushed to the orphan `gh-pages` branch. GitHub Pages
   serves it at `https://<owner>.github.io/<repo>/manifest.json`.

### One-time GitHub setup

- Repository **Settings → Pages**: source *Deploy from a branch*, branch `gh-pages`, folder
  `/ (root)`. The branch is created by the first Release run.
- **Settings → Actions → General**: workflow permissions must allow *Read and write* (the
  release workflow requests `contents: write` explicitly, which is sufficient on public repos).
- The repository URL to add in Jellyfin:
  `https://henryecw.github.io/jellyfin-plugin-shokohome/manifest.json`.

If Pages is not enabled or the manifest URL is unavailable, users can install manually from the
release assets.

## Manifest format

The Jellyfin plugin repository manifest is a JSON array of plugin entries:

```json
[
  {
    "guid": "4f7fb522-f82a-442e-a827-842e676244dc",
    "name": "Shokohome",
    "description": "…",
    "overview": "Anime-centric homepage for Jellyfin",
    "owner": "henryecw",
    "category": "General",
    "versions": [
      {
        "version": "0.1.0.0",
        "changelog": "…",
        "targetAbi": "12.0.0.0",
        "sourceUrl": "https://github.com/henryecw/jellyfin-plugin-shokohome/releases/download/v0.1.0/shokohome_0.1.0.0.zip",
        "checksum": "<32 lowercase hex MD5 of the zip>",
        "timestamp": "2027-01-01T00:00:00Z"
      }
    ]
  }
]
```

`validate` enforces those fields, four-part versions, MD5 format, https URLs and UTC timestamps.
`targetAbi` is a minimum version for Jellyfin: a 12.0 server only sees versions with
`targetAbi <= 12.0.0.0`; because this plugin targets 12.x only, all versions carry 12.0.0.0.

## Dry run locally

```bash
dotnet publish src/Jellyfin.Plugin.Shokohome -c Release -o artifacts/publish
python3 scripts/release.py package --publish-dir artifacts/publish --dist artifacts/dist --version 0.1.0.0
python3 scripts/release.py notes --version 0.1.0.0 --changelog CHANGELOG.md --out artifacts/dist/release-notes.md
python3 scripts/release.py manifest --version 0.1.0.0 --tag v0.1.0 --repo henryecw/jellyfin-plugin-shokohome \
  --dist artifacts/dist --notes artifacts/dist/release-notes.md --out artifacts/dist/manifest.json
python3 scripts/release.py validate --manifest artifacts/dist/manifest.json
```

## CI and compatibility workflows

- **CI** (push to `main`, pull requests): restore, Release build, tests, format check, frontend
  tests, secret scan, and a release dry run (package + manifest + validation). Test results and
  the dry-run artifacts are uploaded.
- **Compatibility** (pull requests touching source/tests/scripts, weekly, manual): for each
  Jellyfin 12.x line in the matrix (`12.0`, `12.1`, `12.2`, `12.3`, `12.4`) it builds against the
  matching `Jellyfin.Controller`/`Jellyfin.Model` package version and runs the container smoke
  test on `jellyfin/jellyfin:<line>`. A broken API assumption on any 12.x line fails the job.
- **Release** as described above.

Actions are pinned to exact release tags (e.g. `actions/checkout@v4.2.2`).
