#!/usr/bin/env sh
# Scans local commits not yet on any remote. Called from .beads/hooks/pre-push.
# Does not read git's stdin (the beads block before it may consume it).
repo_root=$(git rev-parse --show-toplevel) || exit 1
command -v gitleaks >/dev/null 2>&1 || {
  echo >&2 "secret-scan: gitleaks is not installed; push blocked. Install it (brew install gitleaks)."
  exit 1
}
gitleaks git --redact --no-banner --config "$repo_root/.gitleaks.toml" \
  --log-opts="--branches --not --remotes" "$repo_root" || {
  echo >&2 "secret-scan: possible secret in unpushed commits; push blocked."
  exit 1
}
