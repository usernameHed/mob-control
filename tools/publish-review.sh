#!/bin/bash
# Puts the review page online at https://dashboard.belfiore.me/mobcontrol/ (the dashboard's private "mobcontrol" area):
# this page (tools/review), the game's reference clips (_Claude/brief/reference/elements, Voodoo's footage, never in
# git) and the last Luna Build Develop (LunaTemp/stage4/develop: the game page iframe.html and its engine and assets,
# not the Playground shell around it). Run it again after a Build Develop to update the Play button's game.
#   tools/publish-review.sh            (add --local to try it in the dashboard's `npm run preview`)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
BUILD="$ROOT/MobControl Unity Project/LunaTemp/stage4/develop"
STAGE="$(mktemp -d)"
trap 'rm -rf "$STAGE"' EXIT
cp "$ROOT/tools/review/index.html" "$STAGE/"
mkdir -p "$STAGE/ref" "$STAGE/play"
cp "$ROOT/_Claude/brief/reference/elements/"* "$STAGE/ref/"
mkdir -p "$STAGE/ref/audit"
cp "$ROOT/_Claude/brief/reference/audit/"* "$STAGE/ref/audit/"
mkdir -p "$STAGE/ref/audit3"
cp "$ROOT/_Claude/brief/reference/audit3/web/"* "$STAGE/ref/audit3/" 2>/dev/null || true
mkdir -p "$STAGE/ref/audit4"
cp "$ROOT/_Claude/brief/reference/audit4/web/"*.jpg "$STAGE/ref/audit4/" 2>/dev/null || true
cp "$BUILD/iframe.html" "$BUILD/luna.json" "$STAGE/play/"
# iOS shows its text-selection loupe on a long press unless the page refuses selection and callouts (Luna's page does not)
sed -i '' 's|</head>|<style>html,body,canvas{-webkit-user-select:none;user-select:none;-webkit-touch-callout:none;touch-action:none;-webkit-tap-highlight-color:transparent}</style></head>|' "$STAGE/play/iframe.html"
cp -R "$BUILD/engine" "$BUILD/js" "$BUILD/assets" "$STAGE/play/"
du -sh "$STAGE"
node /Users/hed/GIT/Unity/dashboard/tools/areas/upload.mjs mobcontrol "$STAGE" "$@"
