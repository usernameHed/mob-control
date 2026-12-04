# STEPS: exercise 4, one at a time

Each step: explain the choices to Ugo, build, test in the editor **and in a Luna Develop build**, commit, then
wait for his OK. The Luna part of each step is written so Ugo learns the tool (see `LUNA.md`).

## Step 0: setup (done 2026-12-04, except what needs Ugo)

- Repo files, Unity 6000.0.85f2 project in `MobControl Unity Project/` (URP 17.0.4, WebGL target), folders, raw
  assets local, optimised copies imported (5 MB of sources instead of 33), `Playable.unity` laid out (camera, sun,
  lane, cannon, tower, 2 gate pillars), `LunaBridge` (guarded Luna calls).
- Editor tools: `Mob Control > Setup > Run project setup` (`ProjectSetup.cs`: URP asset for Luna, import settings,
  scene, asset report) and `Mob Control > Tools > Screenshot playable camera` (`SceneShot.cs`, PNG in `Logs/`).
- **Ugo**: create the free Playworks account, download the plugin into `/Users/hed/GIT/Unity/Luna/`.
- **Done when**: the project opens in 6000.0.85f2 with no errors, the plugin window opens and logs in.

## Step 1: Luna spike (the riskiest thing first)

Built 2026-12-04: `CrowdRenderer` (a team in one mesh, 16-bit indices, up to 570 soldiers), `Spike/CrowdSpike` (blue
up, red down, looping; counts are Playground fields), `Spike/FpsCounter`, menu `Mob Control > Setup > Add crowd test
to scene`. Dry run in a clone: 450 soldiers, 2 draw calls, no error (`Docs/Images/spike_450_soldiers_editor.png`).
To do with Ugo: Build Develop, read FPS on the Mac, on his phone, with Chrome CPU x6; raise the counts in the Playground.


- An empty-ish scene: ground, camera, one light, a cube that moves. Build Develop, open on the Mac, then on a phone.
- Then the crowd renderer alone: 300 units of the baked run mesh in one combined mesh, moving up the lane.
  Measure FPS on the phone (and Chrome CPU 6x throttle) for Plan A (CPU-combined mesh) and, if needed, Plan B
  (positions texture) and Plan C (dynamic batching).
- **Done when**: we know the unit budget on a low-end phone (target 300 drawn at 60 FPS, 30 FPS floor) and the
  build size of an empty project. Numbers in the session log.

## Step 2: assets

- Import optimised copies: cannon (diffuse only, 256-512 px, drop the 8 MB normal/AO/curvature maps), tower, gates,
  Normie (bake run frames, decimate), logo, font (Outfit, one weight), SFX (short, mono), music (cut to a short loop).
- `ASSETS.md` gets each asset's triangles, texture size and size in the Luna build.
- **Done when**: Size Breakdown shows assets under ~2 MB total.

## Step 3: crowd + cannon + gates (the core feel)

- CrowdState / CrowdGrid / CrowdStep, cannon hold-to-fire and drag, gates multiplying once, moving gate.
- Edit-mode tests: grid neighbours, gate multiplies once, pool reuse.
- **Done when**: it feels like Mob Control's first seconds in Luna on the phone.

## Step 4: enemies, combat, base, champion

- Red waves, 1:1 cancel with puff, red giant, tower HP and collapse, champion meter and giant.
- **Done when**: a full level can be won or lost, 25-40 s, balanced against footage.

## Step 5: look

- Camera, light and one shadow, blob shadows, colours, sky gradient, fog, VFX, scale punches, screen shake, UI
  (HP, counters), sounds.
- **Done when**: side by side with a screenshot of the real game, it reads as the same game.

## Step 6: the ad

- Intro hook (units already running), hand tutorial, timer/idle fallback, win/fail screens, end card + CTA,
  `GameEnded`, analytics events, pause/resume, portrait + landscape.
- Playground fields (`PlayableConfig`).
- **Done when**: the CEO agent's checklist passes.

## Step 7: ship

- Size < 5 MB in the Unity Ads HTML, device tests, video, Playground folder, project zip (see `LUNA.md` "Making the
  deliverables"). Ugo sends.
