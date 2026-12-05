# CLAUDE.md: Mob Control playable (Voodoo case study)

Ugo Belfiore's case study for **Voodoo's Playable Ads Chapter**: three written exercises (playable deconstruction,
production planning at scale, competitive benchmark) and a **Mob Control playable ad** built in Unity with Luna
(Unity Playworks): hundreds of crowd units on a low-end Android browser, in one HTML file under 5 MB.

This repository is Ugo's workspace: Voodoo receives only the deliverables in `_Claude/BRIEF.md`, not the repo.
It is Ugo's **first playable and first time with Luna**: explain each Luna step so he can do it alone next time.

## START OF EVERY CONVERSATION: MANDATORY

These are imported below, so they are already loaded. Keep them short. Confirm in two lines what you loaded.

@_Claude/AGENT_CEO.md
@_Claude/AGENT_CTO.md
@_Claude/SESSION_LOG.md

## Read only when the task needs it

| File | Read it before |
|---|---|
| `_Claude/BRIEF.md` | Anything about scope, the four exercises, the deliverables, the 5 MB and low-end constraints |
| `_Claude/LUNA.md` | Anything Luna: setup, what C# and Unity features work, building, Playground fields, exporting |
| `_Claude/GAME.md` | Gameplay, balancing, look, the ad's script and end card |
| `_Claude/STEPS.md` | Starting or closing a step of the playable |
| `_Claude/ASSETS.md` | Importing or optimising an asset, the size budget |
| `Docs/EXERCISES.md` | Exercises 1 to 3 (the written part) |

Sub-agents (`.claude/agents/`): `ceo` (a Voodoo playable lead's view: feel, hook, flow, deliverables) and `cto`
(Luna compatibility, crowd simulation, draw calls, size, low-end performance). Use them before a milestone.

## END OF EVERY SESSION where something changed

- Add an entry at the **top** of `_Claude/SESSION_LOG.md`: date, asked, done, decisions, to do. Five lines at most.
- Update "Where things stand" at the top of the log, and `AGENT_CTO.md` / `LUNA.md` when the architecture, a Luna
  fact or a number changed (a `[?]` in LUNA.md that we confirmed: fix it).
- Past about 300 lines, move the oldest log entries word for word to `_Claude/SESSION_HISTORY.md` (not loaded).

## Hard rules

- **Unity 6000.0.85f2 (Unity 6.0 LTS) only**: Luna supports 2021.3, 2022.3 and 6000.0, not 6.1-6.6 (Ugo's other
  projects use 6000.6: never open this one with it, it would upgrade the project). Tried 2026-12-04 on branch
  `unity-6.6`: Luna's window throws a NullReferenceException; opening in 6.6 also rewrites Luna's shared DLLs.
- **Luna-safe C# only** (`LUNA.md` table): no Burst, Jobs, NativeArray, Unity.Mathematics, compute, instancing,
  threads, post-processing, DLLs. Plain arrays and loops. Every `Luna.*` call inside `#if UNITY_LUNA`.
- **Measure in a Luna Develop build**, on a phone when it is about performance; the editor's speed means nothing.
- **Size**: the Unity Ads HTML under 5 MB (aim 3). Raw assets from Voodoo stay in `_Claude/brief/assets_raw/`
  (ignored); only optimised copies go in `Assets/`.
- **The brief and Voodoo's files stay local and untracked** (`_Claude/brief/`, `Deliverables/`).
- **One step at a time, with Ugo's OK** (`STEPS.md`): explain the choices first, build, test, commit, wait.
- **Commit and push to `main` without asking** once it compiles with no errors and was tried in Play mode. Never
  commit `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `LunaTemp/`, `Build/`. Never force push.
- **Ask Ugo before**: sending anything to Voodoo, the first upload to Playworks under his account, changing scope.
- **Never use the em dash** (Ugo's rule): ", " for an aside, ":" before an explanation, the short dash for ranges.
- Talk to Ugo in the language he writes in (English or French). Code, comments and files are English.
- Comments explain why, not what. KISS, small types, nothing out of scope.

## Quick commands

The Unity project is in `MobControl Unity Project/`. Run these from the repository root.

```bash
# open the project in the right editor
"/Applications/Unity/Hub/Editor/6000.0.85f2/Unity.app/Contents/MacOS/Unity" -projectPath "$PWD/MobControl Unity Project"
# compile check without the editor window (fails if the editor has the project open)
"/Applications/Unity/Hub/Editor/6000.0.85f2/Unity.app/Contents/MacOS/Unity" -batchmode -quit -nographics \
  -projectPath "$PWD/MobControl Unity Project" -logFile -   # look for "error CS"
# when Ugo has the editor open: batch in an APFS clone at the same depth (the Luna plugin path is relative), copy results back
rm -rf ../.mcclone && mkdir ../.mcclone && cp -cR "MobControl Unity Project" ../.mcclone/clone && rm -rf ../.mcclone/clone/Temp
# a Luna Build Develop without the editor window (on the clone, ~3 min), copied back and published to the Play link
tools/luna-build.sh
# serve a Luna Develop build to a phone on the same Wi-Fi (Luna's own "Start server" also works)
npx -y http-server "MobControl Unity Project/LunaTemp/stage4/develop" -p 8080   # then http://<Mac IP>:8080
```
