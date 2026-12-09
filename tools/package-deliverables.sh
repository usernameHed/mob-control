#!/bin/bash
# package-deliverables.sh: puts Voodoo's deliverables in Deliverables/ (git-ignored), from the project and the last
# Luna Build Develop. The Unity Ads HTML and the gameplay video are added by hand (Playworks download, phone recording).
#
# The project zip leaves out Library, Temp and the other generated folders, and Ugo's Unity Essentials editor plugins
# (tools for the editor, not part of the playable) with the one script and settings folder that depend on them.
#
# Usage: tools/package-deliverables.sh
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT_NAME="MobControl Unity Project"
OUT="$ROOT/Deliverables"
STAGE="$(mktemp -d)"
mkdir -p "$OUT"

rsync -a \
  --exclude Library --exclude Temp --exclude Logs --exclude UserSettings --exclude LunaTemp --exclude Build \
  --exclude obj --exclude .vs --exclude .idea --exclude "*.csproj" --exclude "*.sln" --exclude .DS_Store \
  --exclude ".export-assets" \
  --exclude "Assets/Plugins" --exclude "Assets/Plugins.meta" \
  --exclude "Assets/_MobControl/Settings/Builds" --exclude "Assets/_MobControl/Settings/Builds.meta" \
  --exclude "Assets/_MobControl/Scripts/Editor/PlayableBuildSetup.cs" \
  --exclude "Assets/_MobControl/Scripts/Editor/PlayableBuildSetup.cs.meta" \
  "$ROOT/$PROJECT_NAME/" "$STAGE/$PROJECT_NAME/"
cp "$OUT/README.md" "$STAGE/README.md"
rm -f "$OUT/MobControl_UnityProject.zip"
(cd "$STAGE" && zip -qr "$OUT/MobControl_UnityProject.zip" "$PROJECT_NAME" README.md)

DEVELOP="$ROOT/$PROJECT_NAME/LunaTemp/stage4/develop"
if [ ! -f "$DEVELOP/index.html" ]; then echo "No Build Develop in $DEVELOP"; exit 1; fi
rm -rf "$STAGE/MobControl_LunaPlayground" && cp -R "$DEVELOP" "$STAGE/MobControl_LunaPlayground"
rm -f "$OUT/MobControl_LunaPlayground.zip"
(cd "$STAGE" && zip -qr "$OUT/MobControl_LunaPlayground.zip" MobControl_LunaPlayground)

rm -rf "$STAGE"
ls -lh "$OUT"
