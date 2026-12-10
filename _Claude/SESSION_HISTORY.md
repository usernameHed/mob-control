# SESSION HISTORY

Oldest entries of `SESSION_LOG.md`, moved word for word (not loaded at start: grep it).

## 2026-12-04: baked light, soldier pairs, a scene error

- Ugo: more fake baked shadow and AO on every mesh (the soldier had none); soldier pairs in the audit; can I build myself.
- Done (376e5f9): `AoBaker` + `Toy.shader` on every prop, soldier AO in `SoldierMeshData.Ao` + Crowd.shader; Game skips
  deleted points (his scene lost "Through the x10": NRE every frame); builder drops that point too. Soldier pairs on the page.
- Not possible: Luna's `LunaCLI.Export` idles in batch and in a GUI editor (and quits the editor when done): Build Develop stays his.
- Open: soldiers still flat vs the game (bright cyan-white top, pink shade on red, arms/legs); new tower and cannon meshes.

## 2026-12-04: audit vs the game, Ugo's list

- Ugo: per-feature comparison GIFs from his editor video vs the reference (+ tutorial hand); cannon/tower/soldier/
  walls 3D; reds out of the pipe; slower fire; attraction points with gizmos; stuck soldiers; walls offset; wheels,
  smoke, squish; hide UI outside Play; clickable links.
- Done (88df2e6, d37e6f3): all of it (see "Where things stand"); audit on the review page (`_Claude/brief/reference/audit/`).
- Open: Dr. Normie bubble, game's tower model and cannon skin (not in the kit), FPS tests need a new Build Develop.

## 2026-12-04: iterate every feature in play loops

- Ugo: iterate one by one on every feature, look and game feel, test a lot in play mode, then a build for performance.
- Done: record rig in the clone (`_Probe`, not in git); ~40 loops; four commits (see "Where things stand").
- Trap: `loop.sh` with BUILD=0 must not copy the project's scene over the clone's (fixed): serialized values lag.
- Open: performance pass on the phone (FPS plate), RAM warning, size check.

## 2026-12-04: Claude window video viewer

- Ugo: the viewer's open-in-browser did nothing on a video, no download. Done (UnityEssentials 42c387f1, copied here):
  ↗ opens the downloaded copy in its app, new ↓ saves a copy. Not yet copied to Burst / Tankistador.
- Then: pressing Play stopped a recording (domain reload). Mac recordings now carry on across it (SessionState).

## 2026-12-04: a broken build, then the beach

- Ugo's Build Develop was black: the open scene had reloaded before the new materials were imported (missing refs
  exported as null). Fixed by regenerating the scene, copied after the assets. Then: "make the background as close
  as possible to the real one first, test at an iPhone resolution".
- Done: scenery generated and combined per material; dry run at 1170x2532; HUD placed via the canvas rect.
- Open: the first frame still places the HUD labels off in the batch harness (transient); to check in the Luna build.

## 2026-12-04: the full game loop

- Ugo: FPS not 60, and the test looked nothing like the game: tiny version of the game, hand tutorial as in the video,
  30 s loop, reds already running at the start, polished, as close to the original as the budget allows.
- Done: `Scripts/Crowd` (CrowdState arrays, CrowdGrid, CrowdSim: separation, 1:1 fights, gates with masks, tower and
  cannon lines, red homing below z 7), `Scripts/Gameplay` (Game, Cannon, Gate, Tower, Hud, GameAudio), GPU puffs,
  generated scene + UI sprites, dry-run harness in the clone (`_Probe/Editor/GameDryRun.cs`, not in the repo).
- Decisions: tower 900 HP, fire 18/s three abreast, radius 0.24, soldier 0.55, red clumps of 22 toward the cannon's side.

## 2026-12-04: back to Unity 6.0

- Ugo tried 6.6: Luna's window throws NullReferenceException in `LunaExportWindow.Update` (6.6 unsupported). Back to
  `main` (6000.0.85f2): scripts of the 6.6 branch brought over, Library rebuilt, Luna's DLLs re-unzipped (6.6's API
  updater had rewritten them), crowd test + reference layout re-run in 6.0. Branch `unity-6.6` kept, not used.

## 2026-12-04: Unity 6.6 branch, layout of the real game

- Ugo: try Unity 6.6 (branch `unity-6.6`, upgraded, compiles; Luna officially up to 6000.0: his Build Develop will
  tell); garbage-free FPS counter; match his iPhone recording (`_Claude/brief/reference/`): camera, sizes, amounts.
- Done: `ReferenceLayout` (camera solved: FOV 30, pitch 53, at (0, 41.5, -22.5); lane 10 m sand, tower z 20 x1.6,
  shadow distance 85), crowd test in sunflower clumps of 120, soldier size 0.45. `Docs/Images/layout_vs_reference.png`.

## 2026-12-04: Builds plugin with a Playable mode, version on screen, RAM warning

- Ugo: add the Builds plugin, a Playable option (Build Settings opens it; buttons for Luna settings, build, Chrome),
  in every copy, nothing in the playable; show the version; LP1024 RAM 311 MB; iPhone 38 FPS (build without RenderQuality).
- Done: UnityEssentials 010a4aea (Playable tick, LaunchInProd.Playable.cs), ported to Burst/Kugle/Tankistador; here:
  Builds + SceneReference, PLAYABLE setup, BuildStamp in the FPS label, CPU crowd arrays made on first use.

## 2026-12-04: GPU crowd 42 FPS on iPhone, loading screen

- Ugo: GPU crowd **42 FPS (worst 36 ms) at 450** on iPhone, not 60; asked for a nicer loading screen (like UE's).
- Done: `RenderQuality` (Playground: max pixel ratio, default 1.5 instead of Luna's 2; sun shadows on/off) to find
  the GPU cost; `UI/Preloader_Icon.png`; LUNA.md: the preloader is Luna's template, icon + colour in Advanced settings.

## 2026-12-04: first Luna build, CPU crowd too slow, GPU crowd

- Ugo's first Build Develop works (all diagnostics green); iPhone: **11 FPS (worst 98 ms) at 450 soldiers** with the
  CPU crowd (every vertex rewritten per frame = ~100k Vector3 objects a frame in JS). Size estimate 0.77 MB total.
- Done: GPU crowd (`Crowd.shader` + `CrowdGpuRenderer`): rest pose built once (128 per batch), CPU sends one float4
  per soldier (`_Units`), limbs swing around tagged joints in the vertex shader. Playground switch GPU/CPU. Clone OK.

## 2026-12-04: Step 1 crowd test

- Ugo logged in to Playworks, asked to set up the playable. Done: luna.json (shadows, Plugins excluded, name),
  CrowdRenderer (one mesh per team), CrowdSpike + FpsCounter (Playground counts), menu to add them. Clone dry run:
  450 soldiers, 2 draw calls. Luna build not run yet (needs Ugo's editor).

## 2026-12-04: our own soldier

- Ugo: make the missing soldier ourselves (3D, 2D or both). Done 3D: SoldierBaker (tubes on the Normie run bones,
  8 frames, 114 verts / 204 tris), baked in an APFS clone (Ugo's editor open). 2D sprites = fallback only.

## 2026-12-04: editor plugins

- Ugo: start is today (due 12-11); "already open" was Claude's own editor (closed); add Burst's editor tools.
- Done: Claude, Peek And Bookmark, SmartSceneView, TimeScale copied from UnityEssentials, made to compile in 6.0 there
  (c86058d8: guards, old ToolbarExtender below 6.3), 0 errors here. Skipped Builds, Env, Scene Workflow (runtime code).

## 2026-12-04: Luna plugin installed

- Ugo made the Playworks account; Claude (Chrome) downloaded plugin 7.2.0 (account > Downloads), unzipped, added by
  relative path (`com.unity.playworks.upp`), compiles; opened the project in Unity for Ugo to log in.

## 2026-12-04: Unity project created

- Ugo: why 6.0 and not 6.6? Answered (Luna supports up to 6000.0 only); Ugo: continue.
- Done: 6000.0.85f2 + Web installed, project created, ProjectSetup/SceneShot editor tools, assets imported and measured.
- Found: Normie FBX = skeleton + clips, **no mesh**; SideGates = one pillar; cannon has a shadow quad without texture.

## 2026-12-04: project set up

- Ugo: prepare the repo and a Unity project for the Mob Control playable, help with Luna, reuse Burst's lessons.
- Done: read the brief (4 exercises), researched Luna (plugin 7.2.0) and Mob Control, distilled Burst; wrote
  CLAUDE.md, BRIEF, LUNA (step by step), GAME, ASSETS, CTO plan, STEPS, Docs/EXERCISES; downloaded Voodoo's assets.
- Decision: **Unity 6000.0 LTS, not 6.6**: Luna supports up to 6000.0 only. No Burst/Jobs/instancing in Luna: crowd in
  plain arrays + dense grid, drawn as one CPU-combined mesh per team (Plans B/C in AGENT_CTO.md).
