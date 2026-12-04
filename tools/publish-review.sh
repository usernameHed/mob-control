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
cp "$BUILD/iframe.html" "$BUILD/luna.json" "$STAGE/play/"
cp -R "$BUILD/engine" "$BUILD/js" "$BUILD/assets" "$STAGE/play/"
du -sh "$STAGE"
node /Users/hed/GIT/Unity/dashboard/tools/areas/upload.mjs mobcontrol "$STAGE" "$@"
