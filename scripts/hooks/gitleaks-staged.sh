#!/usr/bin/env sh
# Blocks a commit when staged changes contain secrets. Called from .beads/hooks/pre-commit.
# Emulator connection strings (SharedAccessKey=SAS_KEY_VALUE) are allowlisted in .gitleaks.toml.
repo_root=$(git rev-parse --show-toplevel) || exit 1
if ! command -v gitleaks >/dev/null 2>&1; then
  echo >&2 "secret-scan: gitleaks is not installed; commit blocked. Install it (brew install gitleaks) or see docs/secret-scanning.md."
  exit 1
fi
gitleaks git --staged --redact --no-banner --config "$repo_root/.gitleaks.toml" "$repo_root" || {
  echo >&2 "secret-scan: possible secret in staged changes. Remove it (and rotate it if it is real)."
  exit 1
}
