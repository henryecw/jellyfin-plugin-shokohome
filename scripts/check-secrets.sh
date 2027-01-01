#!/usr/bin/env bash
# Fails when tracked or untracked (non-ignored) files contain obvious secret material.
# This is a safety net, not a replacement for GitHub secret scanning / push protection.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

# Patterns are assembled so this script does not match itself.
PATTERNS="$(cat <<'EOF'
-----BEGIN (RSA|OPENSSH|EC|DSA|PGP) PRIVATE KEY-----
ghp_[A-Za-z0-9]{36}
github_pat_[A-Za-z0-9_]{22,}
gho_[A-Za-z0-9]{36}
AKIA[0-9A-Z]{16}
xox[baprs]-[A-Za-z0-9-]{10,}
sk-[A-Za-z0-9]{32,}
EOF
)"

status=0
while IFS= read -r -d '' file; do
  case "$file" in
    scripts/check-secrets.sh|tests/frontend/package-lock.json) continue ;;
  esac
  if grep -nI -E -f <(printf '%s\n' "$PATTERNS") -- "$file" 2>/dev/null; then
    echo "::error file=$file::Potential secret material detected" >&2
    status=1
  fi
done < <(git ls-files --cached --others --exclude-standard -z 2>/dev/null || find . -type f -not -path './.git/*' -print0)

if [ "$status" -ne 0 ]; then
  echo "Secret scan failed." >&2
  exit 1
fi
echo "Secret scan: no obvious credentials or private keys found."
