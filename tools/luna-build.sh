#!/bin/bash
# luna-build.sh: a Luna "Build Develop" without the editor window, so Claude (or a script) can build the playable.
#
# How Luna builds (plugin 7.2.0, found 2026-12-05): the window writes Assets/.export-assets (a JSON instruction),
# the C# side exports the scenes into LunaTemp/stage1 (that is `LunaCLI.Export`: it reads the instruction, sets
# "locked": true while it runs, and deletes the file when done), then a Node pipeline in the Luna folder (`jake`)
# does stages 2-4 (assets, C# to JavaScript, the HTML). `jake project:build` drives all of it: with $UNITY set it
# launches Unity in batch mode for stage 1 itself and waits for the instruction file to disappear.
#
# It runs on an APFS clone of the project at the same depth (Ugo's editor keeps the real one open and Luna's
# package path is relative), then copies the build back to the project's LunaTemp/stage4/develop, where "Play in
# Chrome", the phone address and tools/publish-review.sh read it.
#
# Usage: tools/luna-build.sh [--no-publish]      (about 3 minutes)
set -e
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PROJECT="$ROOT/MobControl Unity Project"
CLONE_DIR="${CLONE_DIR:-$(dirname "$ROOT")/.mcclone}"
CLONE="$CLONE_DIR/clone"
LUNA="$(dirname "$ROOT")/Luna"
UNITY_APP="/Applications/Unity/Hub/Editor/6000.0.85f2/Unity.app/Contents/MacOS/Unity"
LOG=/tmp/luna-build.log

if [ ! -x "$UNITY_APP" ]; then echo "Unity 6000.0.85f2 not found at $UNITY_APP"; exit 1; fi
if [ ! -x "$LUNA/jake" ]; then echo "Luna plugin not found at $LUNA"; exit 1; fi

# the clone: made once (APFS, instant), then only Assets, Packages and ProjectSettings are synced
if [ ! -d "$CLONE" ]; then
  mkdir -p "$CLONE_DIR" && cp -cR "$PROJECT" "$CLONE" && rm -rf "$CLONE/Temp"
fi
rsync -a --delete --exclude _Probe --exclude _Probe.meta --exclude ".export-assets" --exclude ".failure" --exclude ".cancellation" "$PROJECT/Assets/" "$CLONE/Assets/"
rsync -a --delete "$PROJECT/Packages/" "$CLONE/Packages/"
rsync -a --delete "$PROJECT/ProjectSettings/" "$CLONE/ProjectSettings/"
cp "$PROJECT/luna.json" "$CLONE/luna.json"
mkdir -p "$CLONE/LunaTemp" && cp "$PROJECT/LunaTemp/PROJECTID" "$CLONE/LunaTemp/PROJECTID" 2>/dev/null || true

# a stale lock or instruction from a killed run would make stage 1 idle forever
if pgrep -f "Unity -batchmode -projectPath $CLONE" > /dev/null; then echo "A Unity is already running on the clone"; exit 1; fi
rm -f "$CLONE/Temp/UnityLockfile" "$CLONE/Assets/.export-assets" "$CLONE/Assets/.failure" "$CLONE/Assets/.cancellation"
rm -rf "$CLONE/LunaTemp/stage1"

echo "Luna build (develop) on the clone, log: $LOG"
cd "$LUNA"
UNITY="$UNITY_APP -batchmode -projectPath $CLONE -executeMethod LunaCLI.Export -logFile /tmp/luna-build-stage1.log" \
TARGET_PLATFORM=develop PROJECT_PATH="$CLONE" ./jake project:build > "$LOG" 2>&1 || { echo "BUILD FAILED"; grep -E "error|Error|\[ Stage" "$LOG" | tail -20; exit 1; }
grep -E "\[ Stage|report@code:build|Source code compiled" "$LOG" | tail -8

if [ ! -f "$CLONE/LunaTemp/stage4/develop/iframe.html" ]; then echo "No develop build produced"; exit 1; fi
mkdir -p "$PROJECT/LunaTemp/stage4"
rsync -a --delete "$CLONE/LunaTemp/stage4/develop/" "$PROJECT/LunaTemp/stage4/develop/"
echo "Build copied to LunaTemp/stage4/develop ($(du -sh "$PROJECT/LunaTemp/stage4/develop" | cut -f1))"

if [ "$1" != "--no-publish" ] && [ -x "$ROOT/tools/publish-review.sh" ]; then
  bash "$ROOT/tools/publish-review.sh" | tail -1
fi
