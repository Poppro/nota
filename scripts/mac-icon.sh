#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
#
# Gives a Mac app bundle its flat icon: scripts/mac-icon.sh <Nota.app>/Contents
# macOS 26 lays a glass effect with a gradient over an .icns; an Icon Composer icon can decline it.
# Run it after Info.plist is written and before signing. Older systems use the .icns, and so does
# a build without Xcode 26 or later.
set -euo pipefail
CONTENTS="$1"
ICON="$(cd "$(dirname "$0")/.." && pwd)/assets/icons/macos/DockLive.icon"
OUT="$(mktemp -d)"
trap 'rm -rf "${OUT}"' EXIT
if xcrun actool "${ICON}" --compile "${OUT}" --app-icon DockLive --platform macosx \
     --minimum-deployment-target 12.0 --output-partial-info-plist "${OUT}/partial.plist" \
     >"${OUT}/log" 2>&1 && [[ -f "${OUT}/Assets.car" ]]; then
  cp "${OUT}/Assets.car" "${CONTENTS}/Resources/"
  plutil -replace CFBundleIconName -string DockLive "${CONTENTS}/Info.plist"
else
  echo "   (no Xcode 26 icon tools: macOS 26 will shade the icon)"
fi
