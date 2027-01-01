#!/usr/bin/env python3
"""End-to-end smoke test for shokohome against a real Jellyfin server.

Assumes a fresh Jellyfin instance with the plugin installed. Completes the startup wizard,
creates an admin and a regular user, then verifies:
  - the plugin is loaded and active
  - the web client entry document is transformed when homepage replacement is enabled
  - unauthenticated access is rejected and admin endpoints reject regular users
  - the homepage layout, section endpoints and Shoko-unavailable degradation work
  - administrator configuration (order, titles, toggles, kill switch, reset) is enforced
Only the Python standard library is used.
"""
import json
import sys
import time
import urllib.error
import urllib.request

BASE = (sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:18096").rstrip("/")
AUTH_HEADER = 'MediaBrowser Client="shokohome-smoke", Device="smoke", DeviceId="shokohome-smoke", Version="1.0"'
ADMIN_USER = "admin"
ADMIN_PASS = "shokohome-smoke-pass-123"
VIEWER_USER = "viewer"
VIEWER_PASS = "shokohome-viewer-pass-123"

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


def request(method, path, body=None, token=None, raw=False, timeout=45):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    req = urllib.request.Request(BASE + path, data=data, method=method)
    # Jellyfin 12 disables legacy authorization (X-Emby-Token / api_key) by default, so the
    # token is sent in the standard MediaBrowser Authorization header.
    req.add_header("Authorization", AUTH_HEADER + (f', Token="{token}"' if token else ""))
    if data is not None:
        req.add_header("Content-Type", "application/json")
    try:
        with urllib.request.urlopen(req, timeout=timeout) as resp:
            payload = resp.read()
            status = resp.status
            headers = dict(resp.headers.items())
    except urllib.error.HTTPError as err:
        payload = err.read()
        status = err.code
        headers = dict(err.headers.items())
    if raw:
        return status, payload, headers
    text = payload.decode("utf-8", "replace") if payload else ""
    parsed = None
    if text:
        try:
            # Jellyfin serialises API payloads in PascalCase; normalise keys for readable checks.
            parsed = camelize(json.loads(text))
        except ValueError:
            parsed = text
    return status, parsed, headers


def camelize(value):
    if isinstance(value, dict):
        return {(k[:1].lower() + k[1:] if k else k): camelize(v) for k, v in value.items()}
    if isinstance(value, list):
        return [camelize(v) for v in value]
    return value


def wait_for_server(timeout=300):
    deadline = time.time() + timeout
    last = None
    while time.time() < deadline:
        try:
            status, info, _ = request("GET", "/System/Info/Public")
            last = (status, info if isinstance(info, dict) else str(info)[:120])
            if status == 200 and isinstance(info, dict) and info.get("version") and "startupWizardCompleted" in info:
                return info
        except Exception as exc:  # connection refused while the server boots
            last = repr(exc)
        time.sleep(3)
    raise SystemExit(f"Jellyfin did not become ready in time; last={last}")


def wait_until_api_ready(timeout=240):
    """Jellyfin 12 answers public info before its startup pipeline is ready; other calls get a
    503 progress page until then."""
    deadline = time.time() + timeout
    while time.time() < deadline:
        status, _, _ = request("GET", "/Startup/Configuration")
        if status != 503:
            return
        time.sleep(2)
    raise SystemExit("Jellyfin API did not become ready in time")


def complete_startup(info):
    if info.get("startupWizardCompleted"):
        return
    status, _, _ = request("POST", "/Startup/Configuration", {
        "UICulture": "en-US",
        "MetadataCountryCode": "US",
        "PreferredMetadataLanguage": "en"
    })
    print("startup configuration:", status)
    status, user, _ = request("GET", "/Startup/User")
    print("startup user (before):", status, user if isinstance(user, dict) else user)
    status, user, _ = request("POST", "/Startup/User", {"Name": ADMIN_USER, "Password": ADMIN_PASS})
    print("startup user (set):", status)
    status, _, _ = request("POST", "/Startup/Complete")
    print("startup complete:", status)


def authenticate(username, password):
    for field in ("Pw", "Password"):
        status, payload, _ = request("POST", "/Users/AuthenticateByName", {"Username": username, field: password})
        if status == 200 and isinstance(payload, dict) and payload.get("accessToken"):
            return payload["accessToken"], payload["user"]["id"]
    raise SystemExit(f"Could not authenticate {username}: {status} {payload}")


def main():
    print(f"Target: {BASE}")
    info = wait_for_server()
    version = info.get("version", "?")
    print(f"Jellyfin version: {version}")
    check(info.get("serverName") is not None, "public system info is reachable")
    wait_until_api_ready()
    complete_startup(info)

    admin_token, admin_id = authenticate(ADMIN_USER, ADMIN_PASS)
    check(bool(admin_token), "admin can authenticate")

    # ---- plugin loaded
    plugin = None
    for _ in range(15):
        status, plugins, _ = request("GET", "/Plugins", token=admin_token)
        if status == 200 and isinstance(plugins, list):
            plugin = next((p for p in plugins if p.get("name") == "Shokohome"), None)
            if plugin:
                break
        time.sleep(2)
    check(plugin is not None, "Shokohome plugin is listed in /Plugins")
    if plugin:
        print("  plugin:", json.dumps({k: plugin.get(k) for k in ("name", "id", "version", "status", "canUninstall") if k in plugin}))

    # ---- unauthenticated access
    status, _, _ = request("GET", "/Shokohome/Home")
    check(status == 401, "unauthenticated /Shokohome/Home is rejected", f"(got {status})")
    status, _, _ = request("GET", "/Shokohome/Admin/Config")
    check(status == 401, "unauthenticated /Shokohome/Admin/Config is rejected", f"(got {status})")
    status, _, _ = request("GET", "/Shokohome/web/shokohome.js")
    check(status == 200, "frontend script is served")
    status, _, headers = request("GET", "/Shokohome/web/shokohome.js", raw=True)
    check("javascript" in headers.get("Content-Type", ""), "frontend script content type is javascript")
    status, payload, _ = request("GET", "/Shokohome/web/unknown-file")
    check(status == 404, "unknown web asset is not served", f"(got {status})")

    # ---- plugin configuration page contract (jellyfin-web viewContainer.js requires data-role="page")
    status, cfg_html, _ = request("GET", "/web/configurationpage?name=shokohome", token=admin_token, raw=True)
    cfg_text = cfg_html.decode("utf-8", "replace") if isinstance(cfg_html, (bytes, bytearray)) else str(cfg_html)
    check(status == 200 and 'data-role="page"' in cfg_text and 'shokohome-admin' in cfg_text,
          "plugin settings page is served inside a div[data-role=page] (dashboard loader contract)", f"(got {status})")
    check(cfg_text.count('data-role="page"') == 1 and "pluginConfigurationPage" in cfg_text,
          "settings page has exactly one page root with plugin page classes")
    check("$(" not in cfg_text and "$." not in cfg_text,
          "settings page does not match jellyfin-web's jQuery sniffing heuristic")
    # ---- web injection (default enabled)
    status, html, _ = request("GET", "/web/index.html", raw=True)
    text = html.decode("utf-8", "replace")
    check(status == 200, "web client index is served")
    check("name=\"shokohome-plugin\"" in text, "index.html contains the shokohome marker")
    check("/Shokohome/web/shokohome.js?v=" in text, "index.html loads the shokohome script")
    check("/Shokohome/web/shokohome.css?v=" in text, "index.html loads the shokohome stylesheet")
    check(text.count("shokohome.js") == 1, "script is injected exactly once")

    # ---- admin state
    status, state, _ = request("GET", "/Shokohome/Admin/Config", token=admin_token)
    check(status == 200 and isinstance(state, dict), "admin can read the configuration", f"(got {status})")
    config = state["config"]
    definitions = state["definitions"]
    section_ids = [s["id"] for s in config["sections"]]
    print("  sections:", section_ids)
    check(len(definitions) == 8, "all built-in section definitions are exposed", f"(got {len(definitions)})")
    check(section_ids[0] == "continue-watching", "default layout starts with Continue Watching")
    check("library-discovery" in section_ids and not next(s for s in config["sections"] if s["id"] == "library-discovery")["enabled"],
          "library-discovery is disabled by default")
    check(config["homepageEnabled"] is True, "homepage replacement is enabled by default")
    check(config.get("heroSource") == "auto" and config.get("heroLimit") == 3, "hero has a default source and pool size")
    cw = next(s for s in config["sections"] if s["id"] == "continue-watching")
    check(any(o["key"] == "includeNextUp" and o["value"] == "true" for o in cw["options"]), "Continue Watching includes next episodes by default")
    check(config["shoko"].get("apiKey") is None and config["shoko"]["hasApiKey"] is False,
          "admin DTO never includes the API key")

    # ---- homepage endpoints
    status, home, _ = request("GET", "/Shokohome/Home", token=admin_token)
    check(status == 200 and home.get("homepageEnabled") is True, "authenticated /Shokohome/Home returns the layout")
    enabled_ids = [s["id"] for s in home["sections"]]
    check(enabled_ids == [i for i in section_ids if next(s for s in config["sections"] if s["id"] == i)["enabled"]],
          "home layout equals the enabled configured sections in order")
    check(isinstance(home.get("currentSeason"), str) and len(home["currentSeason"]) > 0, "current season is reported", home.get("currentSeason"))

    status, section, _ = request("GET", "/Shokohome/Home/Sections/continue-watching", token=admin_token)
    check(status == 200 and section.get("state") == "empty", "Continue Watching is empty on a new server", str(section)[:160])
    check(section.get("displayMode") == "landscape", "Continue Watching uses landscape cards")

    status, section, _ = request("GET", "/Shokohome/Home/Sections/currently-airing", token=admin_token)
    check(status == 200 and section.get("state") == "unavailable" and "Shoko" in (section.get("message") or ""),
          "Shoko section degrades to 'unavailable' without Shoko", str(section)[:160])

    status, section, _ = request("GET", "/Shokohome/Home/Sections/recently-added-episodes", token=admin_token)
    check(status == 200 and section.get("state") == "empty", "Recently Added Episodes returns an empty state")

    status, home, _ = request("GET", "/Shokohome/Home", token=admin_token)

    status, _, _ = request("GET", "/Shokohome/Home/Sections/library-discovery", token=admin_token)
    check(status == 404, "disabled section data is not served", f"(got {status})")
    status, _, _ = request("GET", "/Shokohome/Home/Sections/does-not-exist", token=admin_token)
    check(status == 404, "unknown section is 404", f"(got {status})")

    # ---- catalog endpoints without Shoko
    status, payload, _ = request("GET", "/Shokohome/Catalog/Seasons", token=admin_token)
    check(status == 503 and isinstance(payload, dict) and payload.get("error") == "shoko_unavailable",
          "seasonal catalog reports Shoko unavailable (503)")
    status, payload, _ = request("GET", "/Shokohome/Catalog/Seasons/2026/Spring", token=admin_token)
    check(status == 503, "season detail reports Shoko unavailable (503)")
    status, payload, _ = request("GET", "/Shokohome/Catalog/Seasons/2026/Monsoon", token=admin_token)
    check(status == 400, "invalid season name is rejected (400)", f"(got {status})")
    status, payload, _ = request("GET", "/Shokohome/Catalog/Schedule?from=2026-04-10T00:00:00Z&to=2026-04-17T00:00:00Z", token=admin_token)
    check(status == 503, "schedule reports Shoko unavailable (503)")
    status, payload, _ = request("GET", "/Shokohome/Catalog/Schedule?from=2026-04-10&to=2026-04-17", token=admin_token)
    check(status == 400, "schedule without an offset is rejected (400)", f"(got {status})")
    status, payload, _ = request("GET", "/Shokohome/Catalog/Schedule?from=2026-04-10T00:00:00Z&to=2026-08-10T00:00:00Z", token=admin_token)
    check(status == 400, "oversized schedule window is rejected (400)", f"(got {status})")

    # ---- regular user: authenticated but not elevated
    status, created, _ = request("POST", "/Users/New", {"Name": VIEWER_USER, "Password": VIEWER_PASS}, token=admin_token)
    check(status == 200, "admin can create a regular user", f"(got {status} {created})")
    viewer_token, viewer_id = authenticate(VIEWER_USER, VIEWER_PASS)
    status, payload, _ = request("GET", "/Shokohome/Admin/Config", token=viewer_token)
    check(status == 403, "regular user cannot read admin configuration (403)", f"(got {status})")
    status, payload, _ = request("PUT", "/Shokohome/Admin/Config", config, token=viewer_token)
    check(status == 403, "regular user cannot save admin configuration (403)", f"(got {status})")
    status, payload, _ = request("POST", "/Shokohome/Admin/Config/Reset", token=viewer_token)
    check(status == 403, "regular user cannot reset configuration (403)", f"(got {status})")
    status, viewer_home, _ = request("GET", "/Shokohome/Home", token=viewer_token)
    check(status == 200 and viewer_home.get("homepageEnabled") is True, "regular user gets the homepage")
    status, payload, _ = request("GET", "/Shokohome/Admin/Cache", token=viewer_token)
    check(status == 403, "regular user cannot read cache diagnostics (403)", f"(got {status})")

    # ---- configuration: reorder, rename, disable, hero toggle
    definitions_by_id = {d["id"]: d for d in definitions}
    for sec in config["sections"]:
        if sec["id"] == "recently-added-anime":
            sec["title"] = "Fresh Anime"
        if sec["id"] == "continue-watching":
            sec["title"] = "Keep Watching"
        if sec["id"] == "next-up":
            sec["enabled"] = False
    config["sections"] = [next(s for s in config["sections"] if s["id"] == "recently-added-anime")] + [s for s in config["sections"] if s["id"] != "recently-added-anime"]
    config["heroEnabled"] = False
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", config, token=admin_token)
    check(status == 200 and saved["sections"][0]["id"] == "recently-added-anime", "admin can reorder sections", f"(got {status})")
    check(next(s for s in saved["sections"] if s["id"] == "continue-watching")["title"] == "Keep Watching", "section title override is saved")
    status, home, _ = request("GET", "/Shokohome/Home", token=viewer_token)
    ids = [s["id"] for s in home["sections"]]
    check(ids[0] == "recently-added-anime" and next(s for s in home["sections"] if s["id"] == "recently-added-anime")["title"] == "Fresh Anime",
          "homepage reflects the new order and title for every user")
    check("next-up" not in ids, "disabled section disappears from the homepage")
    check(home["heroEnabled"] is False and home["heroes"] == [], "hero can be disabled")
    status, _, _ = request("GET", "/Shokohome/Home/Sections/next-up", token=viewer_token)
    check(status == 404, "disabled section endpoint returns 404", f"(got {status})")

    # ---- validation on save
    invalid = json.loads(json.dumps(config))
    invalid["sections"][0]["limit"] = 999
    invalid["shoko"]["baseUrl"] = "ftp://not-allowed"
    invalid["shoko"]["timeoutSeconds"] = 0
    invalid["sections"].append({"id": "injected-unknown-section", "enabled": True, "title": "", "limit": 0, "displayMode": "", "options": []})
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", invalid, token=admin_token)
    check(status == 200, "configuration with out-of-range values is accepted and normalised", f"(got {status})")
    check(saved["sections"][0]["limit"] == 50, "limits are clamped on save", str(saved["sections"][0]["limit"]))
    check(saved["shoko"]["baseUrl"] == "", "non-http(s) Shoko URL is rejected")
    check(saved["shoko"]["timeoutSeconds"] == 1, "timeout is clamped on save")
    check(all(s["id"] != "injected-unknown-section" for s in saved["sections"]), "unknown section ids are dropped")

    # ---- Shoko test with an unreachable server (fast connection refused)
    status, result, _ = request("POST", "/Shokohome/Admin/Shoko/Test", {"baseUrl": "http://127.0.0.1:9", "apiKey": "dummy"}, token=admin_token)
    check(status == 200 and result.get("ok") is False and len(result.get("message", "")) > 0,
          "Shoko connection test reports failures actionably", str(result)[:160])

    # ---- credentials are write-only
    secret = "super-secret-shoko-key-12345"
    with_key = json.loads(json.dumps(saved))
    with_key["sections"] = config["sections"]
    with_key["heroEnabled"] = config["heroEnabled"]
    with_key["shoko"]["baseUrl"] = "http://127.0.0.1:9"
    with_key["shoko"]["apiKey"] = secret
    with_key["shoko"]["clearApiKey"] = False
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", with_key, token=admin_token)
    check(status == 200 and saved["shoko"]["hasApiKey"] is True and saved["shoko"].get("apiKey") is None, "API key can be stored write-only")
    status, payload, raw_headers = request("GET", "/Shokohome/Admin/Config", token=admin_token, raw=True)
    body_text = payload.decode("utf-8", "replace")
    check(secret not in body_text, "admin configuration response never contains the stored API key")
    status, home_raw, _ = request("GET", "/Shokohome/Home", token=viewer_token, raw=True)
    check(secret not in home_raw.decode("utf-8", "replace"), "user homepage response never contains the API key")
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", with_key, token=admin_token)
    cleared = json.loads(json.dumps(saved))
    cleared["sections"] = config["sections"]
    cleared["heroEnabled"] = config["heroEnabled"]
    cleared["shoko"]["apiKey"] = None
    cleared["shoko"]["clearApiKey"] = True
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", cleared, token=admin_token)
    check(status == 200 and saved["shoko"]["hasApiKey"] is False, "stored API key can be cleared")

    # ---- cache refresh
    status, cache, _ = request("POST", "/Shokohome/Admin/Cache/Refresh", token=admin_token)
    check(status == 200 and isinstance(cache, dict) and "entries" in cache, "cache refresh endpoint works")

    # ---- kill switch: disabling homepage removes the injection
    off = json.loads(json.dumps(saved))
    off["sections"] = config["sections"]
    off["heroEnabled"] = config["heroEnabled"]
    off["homepageEnabled"] = False
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", off, token=admin_token)
    check(status == 200 and saved["homepageEnabled"] is False, "homepage replacement can be disabled")
    status, html, _ = request("GET", "/web/index.html", raw=True)
    text = html.decode("utf-8", "replace")
    check("shokohome-plugin" not in text and "shokohome.js" not in text, "disabled homepage leaves index.html untouched")
    status, home, _ = request("GET", "/Shokohome/Home", token=viewer_token)
    check(status == 200 and home.get("homepageEnabled") is False, "home endpoint reports the disabled state")

    # ---- re-enable and reset
    on = json.loads(json.dumps(saved))
    on["sections"] = config["sections"]
    on["heroEnabled"] = config["heroEnabled"]
    on["homepageEnabled"] = True
    status, saved, _ = request("PUT", "/Shokohome/Admin/Config", on, token=admin_token)
    status, html, _ = request("GET", "/web/index.html", raw=True)
    check("shokohome-plugin" in html.decode("utf-8", "replace"), "re-enabled homepage injects again")
    check(html.decode("utf-8", "replace").count("shokohome.js") == 1, "re-enabled injection is still single")

    status, reset, _ = request("POST", "/Shokohome/Admin/Config/Reset", token=admin_token)
    check(status == 200 and reset["homepageEnabled"] is True, "reset to defaults works")
    check(reset["sections"][0]["id"] == "continue-watching", "reset restores the default order")
    check(next(s for s in reset["sections"] if s["id"] == "next-up")["enabled"] is False,
          "reset keeps Next Up off by default (next episodes are merged into Continue Watching)")
    check(next(s for s in reset["sections"] if s["id"] == "continue-watching")["enabled"] is True, "reset re-enables default sections")
    status, home, _ = request("GET", "/Shokohome/Home", token=viewer_token)
    check(home["sections"][0]["id"] == "continue-watching", "homepage reflects the reset for regular users")

    print()
    if failures:
        print(f"FAILED: {len(failures)} of {checks} checks failed:")
        for failure in failures:
            print(" -", failure)
        return 1
    print(f"PASSED: all {checks} checks succeeded against Jellyfin {version}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
