#!/usr/bin/env sh
# Claude Code PreToolUse hook for Bash. Blocks hook bypasses and runs the secret scan
# before an agent commits or pushes. Exit 2 = block and show stderr to the agent.
# Heredoc bodies and quoted strings (commit messages) are ignored when looking for flags.
verdict=$(python3 -c '
import json, re, shlex, sys
cmd = json.load(sys.stdin).get("tool_input", {}).get("command", "")
# Drop heredoc bodies: <<EOF ... EOF, <<'"'"'EOF'"'"' ... EOF, <<-EOF ... EOF
cmd = re.sub(r"<<-?\s*([\"\x27]?)(\w+)\1.*?^\s*\2\s*$", " ", cmd, flags=re.S | re.M)
try:
    tokens = shlex.split(cmd, posix=True)
except ValueError:
    tokens = cmd.split()
segments, cur = [], []
for t in tokens:
    if t in ("&&", "||", ";", "|"):
        segments.append(cur); cur = []
    else:
        cur.append(t)
segments.append(cur)
result = "pass"
for seg in segments:
    if "git" not in seg:
        continue
    rest = seg[seg.index("git") + 1:]
    if any(t.startswith("core.hooksPath") or t.startswith("--config-env=core.hooksPath") for t in rest):
        print("bypass"); sys.exit()
    sub = next((t for t in rest if not t.startswith("-") and "=" not in t), None)
    if sub not in ("commit", "push"):
        continue
    if "--no-verify" in rest or (sub == "commit" and any(re.fullmatch(r"-[a-zA-Z]*n[a-zA-Z]*", t) for t in rest)):
        print("bypass"); sys.exit()
    result = "scan"
print(result)
' 2>/dev/null)

case "$verdict" in
  bypass)
    echo >&2 "Blocked: bypassing git hooks skips the secret scan. Commit without --no-verify."
    exit 2 ;;
  scan) ;;
  *) exit 0 ;;
esac

repo_root=$(git rev-parse --show-toplevel 2>/dev/null) || exit 0
if ! sh "$repo_root/scripts/hooks/gitleaks-staged.sh" >&2; then
  exit 2
fi
exit 0
