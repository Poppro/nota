#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
#
# Brings Nota's latest changes into this fork: fast-forwards `develop` (an untouched copy of
# Nota's) and merges it into `live-look` (Nota plus the Live-style workspace).
# See docs/LIVE-WORKSPACE.md, "Getting Nota's updates".
#
# Usage: scripts/update-from-upstream.sh
# Pushes nothing. Stops on a conflict and lists the files.

set -euo pipefail
cd "$(dirname "$0")/.."

URL="https://github.com/nota-daw/nota.git"
BASE="develop"
OURS="live-look"

fail() { echo "error: $*" >&2; exit 1; }

[ "$(git branch --show-current)" = "${OURS}" ] || fail "switch to ${OURS} first: git switch ${OURS}"
[ -z "$(git status --porcelain)" ] || fail "commit or stash your changes first (git status lists them)"

git remote get-url upstream >/dev/null 2>&1 || git remote add upstream "${URL}"
git config rerere.enabled true   # a conflict fixed once is fixed the same way next time

echo "==> Fetching Nota's ${BASE}…"
git fetch upstream "${BASE}"
NEW="$(git rev-parse FETCH_HEAD)"

if git show-ref --verify --quiet "refs/heads/${BASE}"; then
  git merge-base --is-ancestor "${BASE}" "${NEW}" \
    || fail "${BASE} has commits of its own; it must stay a copy of Nota's. Move them to ${OURS} first"
fi
git update-ref "refs/heads/${BASE}" "${NEW}"

COUNT="$(git rev-list --count "HEAD..${NEW}")"
if [ "${COUNT}" = 0 ]; then echo "==> Already up to date."; exit 0; fi

echo "==> Merging ${COUNT} new commits into ${OURS}…"
if ! git merge --no-ff --no-edit "${BASE}"; then
  echo
  echo "Conflicts to fix:"
  git diff --name-only --diff-filter=U | sed 's/^/  /'
  echo "Then: git add <files> && git commit      To go back: git merge --abort"
  exit 1
fi

echo "==> Merged. Next: scripts/build.sh to check it, scripts/bundle-mac.sh to build the app."
