#!/usr/bin/env python3
"""Release tooling for shokohome (standard library only).

Subcommands:
  version-from-tag --tag v0.1.0            -> prints the four-part plugin version (0.1.0.0)
  check-tag --tag v0.1.0                   -> verifies build.yaml version matches the tag
  package --publish-dir DIR --dist DIR --version X
                                           -> zip + md5 checksum for the plugin package
  notes --version X --changelog FILE --out FILE
                                           -> extract the release notes for a version
  manifest --version X --tag TAG --repo OWNER/REPO --dist DIR [--existing FILE] [--notes FILE] --out FILE
                                           -> create or update the Jellyfin plugin repository manifest
  validate --manifest FILE                 -> validate a plugin manifest
  meta                                     -> print build.yaml metadata as JSON
"""
import argparse
import hashlib
import json
import re
import sys
import zipfile
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
BUILD_YAML = ROOT / "build.yaml"

VERSION_RE = re.compile(r"^\d+\.\d+\.\d+\.\d+$")
MD5_RE = re.compile(r"^[0-9a-f]{32}$")


# --------------------------------------------------------------------------- build.yaml


def parse_build_yaml(path=BUILD_YAML):
    """Minimal parser for the scalar/block/list fields used in build.yaml."""
    data = {}
    lines = Path(path).read_text(encoding="utf-8").splitlines()
    i = 0
    while i < len(lines):
        line = lines[i]
        match = re.match(r"^([A-Za-z][A-Za-z0-9_]*):\s*(.*)$", line)
        if not match:
            i += 1
            continue
        key, value = match.group(1), match.group(2).strip()
        if value in (">", "|", ">-", "|-"):
            block = []
            i += 1
            while i < len(lines) and (lines[i].startswith("  ") or not lines[i].strip()):
                if lines[i].strip():
                    block.append(lines[i].strip())
                i += 1
            data[key] = " ".join(block) if value.startswith(">") else "\n".join(block)
            continue
        if value.startswith("[") and value.endswith("]"):
            data[key] = [v.strip().strip("\"'") for v in value[1:-1].split(",") if v.strip()]
            i += 1
            continue
        if value == "":
            items = []
            i += 1
            while i < len(lines) and (lines[i].startswith("  ") or not lines[i].strip()):
                stripped = lines[i].strip()
                if stripped.startswith("- "):
                    items.append(stripped[2:].strip().strip("\"'"))
                i += 1
            data[key] = items
            continue
        data[key] = value.strip("\"'")
        i += 1
    return data


def version_from_tag(tag):
    value = tag[1:] if tag.startswith("v") else tag
    if VERSION_RE.match(value):
        return value
    if re.match(r"^\d+\.\d+\.\d+$", value):
        return value + ".0"
    raise SystemExit(f"Tag '{tag}' is not a semantic version. Use e.g. v0.1.0 or v0.1.0.0.")


def cmd_version_from_tag(args):
    print(version_from_tag(args.tag))


def cmd_check_tag(args):
    meta = parse_build_yaml()
    expected = version_from_tag(args.tag)
    if meta.get("version") != expected:
        raise SystemExit(
            f"build.yaml version is {meta.get('version')} but tag {args.tag} maps to {expected}. "
            "Update build.yaml and Directory.Build.props before tagging."
        )
    print(f"Tag {args.tag} matches build.yaml version {expected}.")


def cmd_meta(_args):
    print(json.dumps(parse_build_yaml(), indent=2))


# --------------------------------------------------------------------------- packaging


def cmd_package(args):
    publish_dir = Path(args.publish_dir)
    dist = Path(args.dist)
    dist.mkdir(parents=True, exist_ok=True)
    meta = parse_build_yaml()
    version = args.version
    if not VERSION_RE.match(version):
        raise SystemExit(f"Invalid version '{version}' (expected four numeric parts).")
    artifacts = meta.get("artifacts") or []
    if not artifacts:
        raise SystemExit("build.yaml lists no artifacts.")
    missing = [a for a in artifacts if not (publish_dir / a).is_file()]
    if missing:
        raise SystemExit(f"Missing build artifacts: {', '.join(missing)}")

    zip_name = f"shokohome_{version}.zip"
    zip_path = dist / zip_name
    with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED) as archive:
        for artifact in artifacts:
            archive.write(publish_dir / artifact, arcname=artifact)
        # Ship runtime metadata for the plugin DLLs when present.
        for deps in sorted(publish_dir.glob("*.deps.json")):
            archive.write(deps, arcname=deps.name)

    md5 = hashlib.md5(zip_path.read_bytes()).hexdigest()
    (dist / (zip_name + ".md5")).write_text(md5 + "\n", encoding="utf-8")
    sha256 = hashlib.sha256(zip_path.read_bytes()).hexdigest()
    (dist / (zip_name + ".sha256")).write_text(f"{sha256}  {zip_name}\n", encoding="utf-8")
    print(json.dumps({"zip": str(zip_path), "md5": md5, "sha256": sha256, "version": version}))


def cmd_notes(args):
    changelog = Path(args.changelog)
    version = args.version
    short = version.rsplit(".", 1)[0]
    notes = None
    if changelog.is_file():
        text = changelog.read_text(encoding="utf-8")
        for heading in (f"## [{version}]", f"## [{short}]", f"## {version}", f"## {short}"):
            start = text.find(heading)
            if start != -1:
                body_start = text.find("\n", start) + 1
                next_heading = text.find("\n## ", body_start)
                notes = text[body_start: next_heading if next_heading != -1 else len(text)].strip()
                break
    if not notes:
        notes = f"Shokohome {version}."
    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(notes + "\n", encoding="utf-8")
    print(f"Wrote release notes to {out} ({len(notes)} characters).")


# --------------------------------------------------------------------------- manifest


def validate_manifest(manifest):
    errors = []
    if not isinstance(manifest, list):
        return ["Manifest must be a JSON array of plugin entries."]
    guids = set()
    for index, plugin in enumerate(manifest):
        where = f"entry {index} ({plugin.get('name', '?') if isinstance(plugin, dict) else '?'})"
        if not isinstance(plugin, dict):
            errors.append(f"{where}: must be an object")
            continue
        for field in ("guid", "name", "description", "overview", "owner", "category", "versions"):
            if not plugin.get(field):
                errors.append(f"{where}: missing '{field}'")
        guid = plugin.get("guid", "")
        if guid in guids:
            errors.append(f"{where}: duplicate guid {guid}")
        guids.add(guid)
        versions = plugin.get("versions") or []
        if not versions:
            errors.append(f"{where}: no versions")
        for entry in versions:
            vwhere = f"{where} version {entry.get('version', '?')}"
            for field in ("version", "changelog", "targetAbi", "sourceUrl", "checksum", "timestamp"):
                if not entry.get(field):
                    errors.append(f"{vwhere}: missing '{field}'")
            if not VERSION_RE.match(str(entry.get("version", ""))):
                errors.append(f"{vwhere}: version must have four numeric parts")
            if not VERSION_RE.match(str(entry.get("targetAbi", ""))):
                errors.append(f"{vwhere}: targetAbi must have four numeric parts")
            if not MD5_RE.match(str(entry.get("checksum", ""))):
                errors.append(f"{vwhere}: checksum must be a lowercase MD5 hex digest")
            url = str(entry.get("sourceUrl", ""))
            if not url.startswith("https://"):
                errors.append(f"{vwhere}: sourceUrl must be an https URL")
            ts = str(entry.get("timestamp", ""))
            if not re.match(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(\.\d+)?Z$", ts):
                errors.append(f"{vwhere}: timestamp must be UTC ISO 8601 ending in Z")
    return errors


def cmd_validate(args):
    path = Path(args.manifest)
    try:
        manifest = json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError) as exc:
        raise SystemExit(f"Cannot read manifest {path}: {exc}")
    errors = validate_manifest(manifest)
    if errors:
        for error in errors:
            print("ERROR:", error, file=sys.stderr)
        raise SystemExit(f"Manifest validation failed ({len(errors)} error(s)).")
    count = sum(len(p.get("versions", [])) for p in manifest)
    print(f"Manifest OK: {len(manifest)} plugin(s), {count} version(s).")


def cmd_manifest(args):
    meta = parse_build_yaml()
    version = args.version
    tag = args.tag
    zip_path = Path(args.dist) / f"shokohome_{version}.zip"
    if not zip_path.is_file():
        raise SystemExit(f"Package not found: {zip_path}")
    checksum = hashlib.md5(zip_path.read_bytes()).hexdigest()
    changelog = ""
    if args.notes:
        notes = Path(args.notes)
        if notes.is_file():
            changelog = notes.read_text(encoding="utf-8").strip()
    if not changelog:
        changelog = meta.get("changelog") or f"Shokohome {version}"

    source_url = f"https://github.com/{args.repo}/releases/download/{tag}/shokohome_{version}.zip"
    entry = {
        "version": version,
        "changelog": changelog,
        "targetAbi": meta.get("targetAbi") or "12.0.0.0",
        "sourceUrl": source_url,
        "checksum": checksum,
        "timestamp": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }

    manifest = []
    if args.existing:
        existing = Path(args.existing)
        if existing.is_file():
            try:
                loaded = json.loads(existing.read_text(encoding="utf-8"))
                if isinstance(loaded, list):
                    manifest = loaded
            except ValueError:
                print(f"Warning: ignoring unreadable existing manifest {existing}", file=sys.stderr)

    plugin = next((p for p in manifest if isinstance(p, dict) and p.get("guid") == meta["guid"]), None)
    if plugin is None:
        plugin = {
            "guid": meta["guid"],
            "name": meta["name"],
            "description": meta["description"],
            "overview": meta["overview"],
            "owner": meta["owner"],
            "category": meta["category"],
            "versions": [],
        }
        manifest.append(plugin)
    else:
        # Refresh descriptive fields from build.yaml while keeping other plugins untouched.
        plugin["name"] = meta["name"]
        plugin["description"] = meta["description"]
        plugin["overview"] = meta["overview"]
        plugin["owner"] = meta["owner"]
        plugin["category"] = meta["category"]

    versions = [v for v in plugin.get("versions", []) if v.get("version") != version]
    versions.insert(0, entry)
    plugin["versions"] = versions

    errors = validate_manifest(manifest)
    if errors:
        for error in errors:
            print("ERROR:", error, file=sys.stderr)
        raise SystemExit("Generated manifest is invalid.")

    out = Path(args.out)
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"Wrote {out} with {meta['name']} {version} ({len(versions)} version(s) for this plugin).")


# --------------------------------------------------------------------------- CLI


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="command", required=True)

    p = sub.add_parser("version-from-tag")
    p.add_argument("--tag", required=True)
    p.set_defaults(func=cmd_version_from_tag)

    p = sub.add_parser("check-tag")
    p.add_argument("--tag", required=True)
    p.set_defaults(func=cmd_check_tag)

    p = sub.add_parser("meta")
    p.set_defaults(func=cmd_meta)

    p = sub.add_parser("package")
    p.add_argument("--publish-dir", required=True)
    p.add_argument("--dist", required=True)
    p.add_argument("--version", required=True)
    p.set_defaults(func=cmd_package)

    p = sub.add_parser("notes")
    p.add_argument("--version", required=True)
    p.add_argument("--changelog", required=True)
    p.add_argument("--out", required=True)
    p.set_defaults(func=cmd_notes)

    p = sub.add_parser("manifest")
    p.add_argument("--version", required=True)
    p.add_argument("--tag", required=True)
    p.add_argument("--repo", required=True)
    p.add_argument("--dist", required=True)
    p.add_argument("--existing")
    p.add_argument("--notes")
    p.add_argument("--out", required=True)
    p.set_defaults(func=cmd_manifest)

    p = sub.add_parser("validate")
    p.add_argument("--manifest", required=True)
    p.set_defaults(func=cmd_validate)

    args = parser.parse_args(argv)
    args.func(args)
    return 0


if __name__ == "__main__":
    sys.exit(main())
