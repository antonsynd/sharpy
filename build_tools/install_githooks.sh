#!/usr/bin/env bash
# Point this clone's git hooks at build_tools/githooks: commit-msg (commit subject and closing
# keywords) and pre-push (the same over the pushed commits, and check_skill_refs.py). They run the
# quick checks CI runs on every PR, before the push instead of after it.
#
# Usage: build_tools/install_githooks.sh [--force]
#
# Sets `core.hooksPath` to the relative `build_tools/githooks`: git resolves it from the top of each
# working tree, so every worktree runs its own checkout's hooks. Run it once per clone; running it
# again changes nothing. build_tools/setup_env.sh calls it. If the current hooks directory holds a
# hook of its own (not a `.sample`), it stops and names it, because that hook would stop running;
# --force installs anyway. Undo: `git config --unset core.hooksPath`.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WANT="build_tools/githooks"
FORCE=0
case "${1:-}" in
  "") ;;
  --force) FORCE=1 ;;
  *) echo "usage: $0 [--force]" >&2; exit 2 ;;
esac

for hook in commit-msg pre-push; do
  if [ ! -x "$ROOT/$WANT/$hook" ]; then
    echo "install_githooks: $ROOT/$WANT/$hook is missing or not executable" >&2
    exit 1
  fi
done

current="$(git -C "$ROOT" config --get core.hooksPath || true)"
if [ "$current" = "$WANT" ]; then
  echo "install_githooks: already installed (core.hooksPath=$WANT)"
  exit 0
fi

if [ -n "$current" ]; then
  old="$current"
  case "$old" in /*) ;; *) old="$ROOT/$old" ;; esac
else
  old="$(cd "$ROOT" && cd "$(git rev-parse --git-path hooks)" 2>/dev/null && pwd || true)"
fi
own=()
if [ -n "$old" ] && [ -d "$old" ]; then
  for f in "$old"/*; do
    [ -f "$f" ] && [ -x "$f" ] && [[ "$f" != *.sample ]] && own+=("$(basename "$f")")
  done
fi
if [ "${#own[@]}" -gt 0 ] && [ "$FORCE" -eq 0 ]; then
  echo "install_githooks: $old holds hooks of its own (${own[*]}); they would stop running." >&2
  echo "install_githooks: move them aside or re-run with --force" >&2
  exit 1
fi

git -C "$ROOT" config core.hooksPath "$WANT"
echo "install_githooks: core.hooksPath=$WANT (was ${current:-unset}); hooks: commit-msg, pre-push"
