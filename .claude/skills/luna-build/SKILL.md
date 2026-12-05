---
name: luna-build
description: Build the Mob Control playable with Luna (Unity Playworks) without clicking in the editor, then put it online for the phone. Use whenever a Build Develop is needed: after a gameplay or look change that must be seen on the phone, when Ugo asks to build, before FPS tests, or at the end of a session with changes. Works while Ugo's editor is open (it builds on a clone).
---

# Luna build without the window

Luna's "Build Develop" is three steps the plugin hides behind one button: the C# side exports the scenes
(`LunaCLI.Export`, driven by `Assets/.export-assets`), then its Node pipeline (`/Users/hed/GIT/Unity/Luna/jake`)
converts assets and C# and writes `LunaTemp/stage4/develop`. `tools/luna-build.sh` does all three on the APFS clone
and copies the result back, so the open editor is never touched. Details and traps: `_Claude/LUNA.md`, "Building
without the window".

## Steps

1. Make sure the change to build is in the project (not only in the clone): assets copied back, scene regenerated.
2. From the repository root, in the background (about 3 minutes):
   `tools/luna-build.sh` (add `--no-publish` to skip the review page). It prints the stage lines, copies the build
   to `MobControl Unity Project/LunaTemp/stage4/develop`, and runs `tools/publish-review.sh` (the Play link).
3. Read the tail of `/tmp/luna-build.log` on failure: `error CS` lines come from Luna's C# to JavaScript compiler
   (its rules are in `_Claude/LUNA.md`); `[ Stage1 ]` errors come from the export (a shader or asset Luna cannot take).
4. Tell Ugo: the Play link serves the new build (`https://dashboard.belfiore.me/mobcontrol/play/iframe.html`), and
   the phone address shown in Build Settings reloads by itself.

## Never

- Never run it on the real project folder while the editor has it open: it would fight the editor over `Temp/`
  and the asset database. The script refuses a second Unity on the clone for the same reason.
- Never leave a killed run behind: a `.export-assets` with `"locked": true` makes the next export idle forever; the
  script deletes it, a manual run must too.
- On Windows the same chain exists (`Luna\jake` uses `tools\node\win64\node.exe`); the script is not ported yet.
