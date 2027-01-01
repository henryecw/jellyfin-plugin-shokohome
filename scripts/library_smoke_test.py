#!/usr/bin/env python3
"""Seeded-library integration test for shokohome.

Runs against a disposable Jellyfin container whose /media/anime folder contains a scanned test
series ("Test Anime", genre Anime, rating 8.5, two episodes). It verifies the library-backed
sections against real Jellyfin query semantics, which unit tests with fakes cannot cover:

  * Regression guard: internal item queries must NOT filter with IsFolder = false when they
    include Series (Series are folders in Jellyfin; the filter silently removed every series and
    left "Recently Added Anime", "Discover Anime", the hero and Shoko matching empty).
  * Recently Added Anime / Episodes, Discover Anime (top-rated) and the hero return the series.
"""
import json
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:18098").rstrip("/")
MEDIA_PATH = sys.argv[2] if len(sys.argv) > 2 else "/media/anime"
AUTH = 'MediaBrowser Client="shokohome-library-test", Device="library-test", DeviceId="shokohome-library-test", Version="1.0"'
ADMIN = "admin"
PASSWORD = "library-test-pass-123"
SERIES_TITLE = "Test Anime"

failures = []
checks = 0


def check(condition, message, detail=""):
    global checks
    checks += 1
    if condition:
        print(f"  ok   {message}")
        return True
    print(f"  FAIL {message} {detail}")
    failures.append(message)
    return False


def request(method, path, body=None, token=None, raw=False, timeout=60):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    req.add_header("Authorization", AUTH + (f', Token="{token}"' if token else ""))
    if data is not None:
        req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            payload = resp.read()
            status = resp.status
    except urllib.error.HTTPError as err:
        payload = err.read()
        status = err.code
    if raw:
        return status, payload
    text = payload.decode("utf-8", "replace") if payload else ""
    parsed = None
    if text:
        try:
            parsed = json.loads(text)
        except ValueError:
            parsed = text
    return status, parsed


def wait_ready(timeout=300):
    deadline = time.time() + timeout
    info = None
    while time.time() < deadline:
        try:
            status, info = request("GET", "/System/Info/Public")
            if status == 200 and isinstance(info, dict) and info.get("Version") and "StartupWizardCompleted" in info:
                break
        except Exception:
            pass
        info = None
        time.sleep(2)
    if not info:
        raise SystemExit("Jellyfin did not become ready in time")
    while time.time() < deadline:
        status, _ = request("GET", "/Startup/Configuration")
        if status != 503:
            return info
        time.sleep(2)
    raise SystemExit("Jellyfin startup API did not become ready in time")


def main():
    print(f"Target: {BASE} (library path {MEDIA_PATH})")
    info = wait_ready()
    print("Jellyfin version:", info.get("version") or info.get("Version"))

    if not (info.get("startupWizardCompleted") or info.get("StartupWizardCompleted")):
        request("POST", "/Startup/Configuration", {"UICulture": "en-US", "MetadataCountryCode": "US", "PreferredMetadataLanguage": "en"})
        request("GET", "/Startup/User")
        request("POST", "/Startup/User", {"Name": ADMIN, "Password": PASSWORD})
        request("POST", "/Startup/Complete")

    session = None
    for field in ("Pw", "Password"):
        status, payload = request("POST", "/Users/AuthenticateByName", {"Username": ADMIN, field: PASSWORD})
        if status == 200 and isinstance(payload, dict) and payload.get("AccessToken"):
            session = payload
            break
    if not session:
        raise SystemExit("could not authenticate the admin user")
    token = session["AccessToken"]
    user_id = session["User"]["Id"]

    # Create the TV library pointing at the seeded media folder and scan it.
    query = urllib.parse.urlencode({"name": "Anime", "collectionType": "tvshows", "paths": MEDIA_PATH, "refreshLibrary": "true"})
    status, _ = request("POST", "/Library/VirtualFolders?" + query, token=token)
    check(status in (200, 204), "test library is created", f"(got {status})")

    # Trigger an explicit scan as well (refreshLibrary on creation is asynchronous).
    request("POST", "/Library/Refresh", token=token)

    series = None
    episodes = []
    last_seen = "no items yet"
    deadline = time.time() + 300
    while time.time() < deadline:
        status, payload = request("GET", f"/Users/{user_id}/Items?Recursive=true&IncludeItemTypes=Series&Fields=Genres,CommunityRating", token=token)
        items = (payload or {}).get("Items") if isinstance(payload, dict) else None
        if items:
            last_seen = "series: " + ", ".join(f"{i.get('Name')} {i.get('Genres')}" for i in items)
            candidate = next((i for i in items if i.get("Name") == SERIES_TITLE), None)
            if candidate and "Anime" in (candidate.get("Genres") or []):
                status, ep_payload = request("GET", f"/Users/{user_id}/Items?Recursive=true&IncludeItemTypes=Episode", token=token)
                eps = (ep_payload or {}).get("Items") if isinstance(ep_payload, dict) else None
                last_seen += f"; episodes: {[(e.get('Name'), e.get('SeriesName')) for e in (eps or [])]}"
                if eps and len(eps) >= 2:
                    series = candidate
                    episodes = eps
                    break
        time.sleep(3)
    if not check(series is not None, f"library scan indexed '{SERIES_TITLE}' with genre Anime and 2 episodes", f"(last seen: {last_seen[:300]})"):
        return finish()

    # ---- regression: Series must not be filtered out by a folder filter
    status, section = request("GET", "/Shokohome/Home/Sections/recently-added-anime", token=token)
    titles = [i.get("Title") for i in (section or {}).get("Items", [])] if isinstance(section, dict) else []
    check(status == 200 and section.get("State") == "ok" and SERIES_TITLE in titles,
          "Recently Added Anime returns the scanned series", f"(state={section.get('State') if isinstance(section, dict) else '?'}, titles={titles})")
    if titles:
        first = section["Items"][0]
        check(first.get("ItemId") is not None and first.get("InLibrary") is True, "Recently Added Anime card is a library card with item id")
        check(first.get("DisplayMode", section.get("DisplayMode")) == "poster", "Recently Added Anime uses poster display mode")

    status, section = request("GET", "/Shokohome/Home/Sections/recently-added-episodes", token=token)
    check(status == 200 and section.get("State") == "ok" and len(section.get("Items", [])) >= 2,
          "Recently Added Episodes returns the scanned episodes", f"(items={len((section or {}).get('Items', []))})")

    status, home = request("GET", "/Shokohome/Home", token=token)
    hero_titles = [h.get("Title") for h in (home or {}).get("Heroes", [])] if isinstance(home, dict) else []
    check(status == 200 and SERIES_TITLE in hero_titles, "the hero picks the rated anime series from the library", f"(heroes={hero_titles})")

    # ---- Discover Anime: enable it with the top-rated mode
    status, state = request("GET", "/Shokohome/Admin/Config", token=token)
    config = state["Config"]
    for section_cfg in config["Sections"]:
        if section_cfg["Id"] == "library-discovery":
            section_cfg["Enabled"] = True
            for option in section_cfg["Options"]:
                if option["Key"] == "mode":
                    option["Value"] = "top-rated"
    status, _ = request("PUT", "/Shokohome/Admin/Config", config, token=token)
    check(status == 200, "library-discovery can be enabled through the admin API")
    status, section = request("GET", "/Shokohome/Home/Sections/library-discovery", token=token)
    titles = [i.get("Title") for i in (section or {}).get("Items", [])] if isinstance(section, dict) else []
    check(status == 200 and section.get("State") == "ok" and SERIES_TITLE in titles,
          "Discover Anime (top rated) returns the anime series", f"(state={section.get('State') if isinstance(section, dict) else '?'}, titles={titles})")

    # ---- hero sources: top-rated and recently-added must both pick the seeded series
    for source in ("top-rated", "recently-added", "latest-aired"):
        status, state = request("GET", "/Shokohome/Admin/Config", token=token)
        config = state["Config"]
        config["HeroSource"] = source
        config["HeroRotate"] = True
        config["HeroLimit"] = 4
        status, saved = request("PUT", "/Shokohome/Admin/Config", config, token=token)
        check(status == 200 and saved.get("HeroSource") == source, f"hero source '{source}' can be saved", f"(got {status}, {saved.get('HeroSource') if isinstance(saved, dict) else ''})")
        status, home = request("GET", "/Shokohome/Home", token=token)
        hero_titles = [h.get("Title") for h in (home or {}).get("Heroes", [])] if isinstance(home, dict) else []
        if source == "latest-aired":
            # The seeded media has no premiere dates, so this source falls back to an empty hero.
            check(status == 200 and isinstance(hero_titles, list), "hero source 'latest-aired' responds without errors", f"(heroes={hero_titles})")
        else:
            check(status == 200 and SERIES_TITLE in hero_titles, f"hero source '{source}' picks the seeded series", f"(heroes={hero_titles})")

    # ---- merged Continue Watching: a finished episode turns into a "Next up" entry
    # Find the episode with IndexNumber 1 of the seeded series and mark it as watched.
    status, ep_payload = request("GET", f"/Users/{user_id}/Items?Recursive=true&IncludeItemTypes=Episode", token=token)
    eps = (ep_payload or {}).get("Items", [])
    first_ep = next((e for e in eps if e.get("IndexNumber") == 1), None)
    check(first_ep is not None, "seeded series has an episode with index 1")
    if first_ep is not None:
        status, _ = request("POST", f"/Users/{user_id}/PlayedItems/{first_ep['Id']}", token=token)
        check(status in (200, 204), "an episode can be marked as played through the Jellyfin API", f"(got {status})")
        status, section = request("GET", "/Shokohome/Home/Sections/continue-watching", token=token)
        items = (section or {}).get("Items", []) if isinstance(section, dict) else []
        merged = [i for i in items if i.get("Badge") == "Next up"]
        check(status == 200 and section.get("State") == "ok" and len(merged) >= 1,
              "Continue Watching includes the next episode of a followed series (merged Next Up)",
              f"(state={section.get('State') if isinstance(section, dict) else '?'}, items={[(i.get('Title'), i.get('Subtitle'), i.get('Badge')) for i in items]})")
        if merged:
            check(merged[0].get("Title") == SERIES_TITLE and "E2" in (merged[0].get("Subtitle") or ""),
                  "merged entry is the next episode (S1 E2) of the series", f"({merged[0].get('Subtitle')})")
            check(merged[0].get("PlaybackAction") == "play", "next-episode entry offers native play")

        # With the includeNextUp option off, the next episode disappears from Continue Watching.
        status, state = request("GET", "/Shokohome/Admin/Config", token=token)
        config = state["Config"]
        for section_cfg in config["Sections"]:
            if section_cfg["Id"] == "continue-watching":
                for option in section_cfg["Options"]:
                    if option["Key"] == "includeNextUp":
                        option["Value"] = "false"
        status, _ = request("PUT", "/Shokohome/Admin/Config", config, token=token)
        status, section = request("GET", "/Shokohome/Home/Sections/continue-watching", token=token)
        items = (section or {}).get("Items", []) if isinstance(section, dict) else []
        check(status == 200 and len([i for i in items if i.get("Badge") == "Next up"]) == 0,
              "disabling 'Include next episodes' removes merged Next Up entries", f"(items={[(i.get('Title'), i.get('Badge')) for i in items]})")

    status, _ = request("GET", "/Shokohome/Home/Sections/does-not-exist", token=token)
    check(status == 404, "unknown section still returns 404")

    return finish()


def finish():
    print()
    if failures:
        print(f"FAILED: {len(failures)} of {checks} checks failed")
        for failure in failures:
            print(" -", failure)
        return 1
    print(f"PASSED: all {checks} seeded-library checks succeeded")
    return 0


if __name__ == "__main__":
    sys.exit(main())
