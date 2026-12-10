# AGENT CTO: how it is built

The brief is in `BRIEF.md`, the game in `GAME.md`, Luna's rules in `LUNA.md`. This is the map. The plan is a
starting point: change it when a measurement says so, and write down why.

## Stack

- **Unity 6000.0.85f2 (Unity 6.0 LTS)**, URP 17.0.x, Apple Silicon Mac. Not 6.6: Luna supports 2021.3, 2022.3 and
  6000.0 only (checked 2026-12-04, plugin 7.2.0). Decided by Claude 2026-12-04, to confirm with Ugo.
- **Luna / Unity Playworks plugin 7.2.x**, from Ugo's account, unzipped in `/Users/hed/GIT/Unity/Luna/`, referenced by a
  relative `file:` path in `Packages/manifest.json` (see `LUNA.md`).
- Packages: URP, UGUI + TextMeshPro (HUD, end card), Test Framework (edit-mode tests of the pure crowd maths).
  Nothing else: every package is JS Luna must convert or skip. No Input System (Luna's input is the old `Input`).
- Colour space: Linear needs WebGL2 (fine), but then Luna has no runtime-created textures: if Plan B (positions in
  a texture) is needed, switch to Gamma.

## What the Burst project teaches, and what it does not

Burst (`/Users/hed/GIT/Unity/Burst`) ran 10k-1M balls with Jobs + Burst + `RenderMeshPrimitives` on a
StructuredBuffer. **None of those three exists in Luna** (C# becomes single-threaded JavaScript, no instancing, no
compute). What carries over is the thinking, which matters more:

| Burst lesson | Here |
|---|---|
| Struct of arrays, allocated once, nothing per unit is an object | `CrowdState`: `float[] PosX, PosZ, VelX, VelZ`, `byte[] Team, Kind`, `int[] GateMask`, `short[] Hp`. No `Unit` MonoBehaviour, no GameObject per unit |
| Dead units parked, not freed (pool) | Free list of indices; a dead unit's slot is reused by the next shot or clone |
| Neighbour grid by counting sort, cell = 2 x radius | Same, in 2D over the lane (9 cells, not 27), a **dense** grid (the lane is bounded; dense beat the hash 7x in Burst's GPU path) |
| Jacobi contact passes, pushes capped at the largest single contact | 1-2 passes of separation only (no stacking on a flat lane), same cap so a packed crowd does not explode |
| Fixed step + catch-up cap, draw blended between steps | Step 1/30 s, at most 2 steps a frame, blend for drawing (phones at 60 Hz would stutter otherwise) |
| Drawing costs more than physics; triangles x passes is the bill | Unit mesh <= ~150 triangles; crowd = 1-2 draw calls; shadows count as a second pass |
| Measure on the device, compare back to back, governor as a fallback | Measure in Luna's Develop build on a real low-end Android; a cap on live units that drops when FPS drops |

## Plan (proposed 2026-12-04)

- **Crowd simulation (plain C#, `Scripts/Crowd/`)**: `CrowdState` (arrays above, capacity ~600 blue + ~300 red,
  a Playground field), `CrowdGrid` (dense 2D grid, counting sort), `CrowdStep` (one fixed step: steer up/down the
  lane toward the target, separation pass, gates, combat, base hits). All in one class each, no Unity types inside
  the loops beyond `Mathf`, so edit-mode tests can drive them.
- **Gates**: rectangles across the lane (`x2`, `x3`, `+10`, `-5`, moving or not). A unit crossing a gate's line inside
  its span, whose `GateMask` bit for that gate is 0, spawns its clones just past the gate; clones inherit the mask
  with that bit set (a clone is never multiplied again by its own gate, else counts explode).
- **Combat**: blue meets red in the grid: both lose 1 HP, a small unit has 1, a giant N (scaled, crushes several).
  Puff particle at the contact (pooled, one ParticleSystem, `Emit` at a point).
- **Rendering the crowd (`Scripts/Rendering/`)**: no instancing, so **one combined dynamic `Mesh` per team**:
  - The kit's Normie files have **no mesh** (Mixamo skeleton + clips only). Editor tool: our own low-poly stickman
    (~100-150 triangles, limbs placed along the Mixamo bones) sampled over the run clip into ~8 static frame meshes,
    saved as assets.
  - Each frame: for each live unit, copy its frame's vertices + its position (all face up or down the lane, so a
    translate and a scale, no rotation maths) into one `Vector3[]`; `mesh.SetVertices(array, 0, count)`; the index
    buffer is built once for the max count (UInt32 indices, WebGL2). Colour per team via the material.
  - **Measured 2026-12-04: Plan A too slow** (iPhone, 450 soldiers: 11 FPS). **Plan B now in use** (`CrowdGpuRenderer`,
    `Crowd.shader`): uniform array `_Units[128]` per batch instead of a texture, procedural limb swing.
  - Was: ~300 units x ~100 vertices = 30k vertex copies a frame in JS. If too slow: **Plan B** a static
    mesh of N units with the unit index in UV2 and positions read from a small float texture in the vertex shader
    (vertex texture fetch, WebGL2), the CPU then uploads 300 x 4 floats a frame; **Plan C** dynamic batching of
    simple MeshRenderers (Luna batches up to 1000 vertices).
- **Shadows**: the game has soft round shadows under units. A blob quad per unit in the same combined mesh (one
  extra transparent draw, no shadow pass) for the crowd; one realtime directional shadow (WebGL2, 1 cascade) for the
  cannon, tower and gates only. Measure realtime shadows on the crowd once; drop if > 2 ms on the phone.
  2026-12-10: the sun's hard shadow is on for every prop (76 m, 1 cascade, sun Euler(34, -76, 0) measured on the game);
  the gate sheets cast too (`Fence.shader` ShadowCaster pass). The `Sun shadows` Playground switch still turns it off.
- **Look**: URP unlit or simple-lit materials with baked colour ramps, fog for depth, a gradient sky (no skybox
  texture), no post-processing (not supported). Camera behind and above the cannon, 45-60 degrees.
- **Input**: `Input.GetMouseButton` / touches: hold = fire, horizontal drag = cannon x (1:1 in world units at the
  cannon's depth). Release with a full meter = champion.
- **Flow (`Scripts/Gameplay/`)**: built 2026-12-04 as `Game` (phases Playing > Finishing > Ended, the Playground fields
  are its own serialized fields: Gameplay and Look sections), `Cannon`, `Gate`, `Tower`, `Hud`, `GameAudio`. No separate
  tutorial state: the hand plays over the live game until the first touch. `_autoEndAt` (40 s) forces the win.
- **Puffs**: `PuffRenderer` + `Puff.shader`: 64 slots x 7 quads built once, one float4 per burst, animated in the shader.
- **The scene is generated** by `Editor/GameSceneBuilder.cs` (menu `Mob Control/Setup/Build playable scene`): change the
  builder, re-run it. Ugo's hand edits (moves, turns, sizes of 3D objects) survive a rebuild since 2026-12-10:
  `SceneTweaks` diffs the scene against `SceneBuilt.json` (the last build) into `SceneTweaks.json` and puts them back
  (menu `Forget my scene edits` clears them). Objects added or deleted by hand and the interface are not kept.
- **Props look like the game's, not the kit's**: `GameModels` builds the cannon and tower from simple shapes
  (`PartsMesh`: one mesh, one 8x1 palette texture, a second palette swaps colours, e.g. the gold cannon); `Toy.shader`
  on every prop (baked AO from `AoBaker` in vertex colours, contact darkening, shaded tint, soft gloss). Editor fades:
  use `TextureFactory.Smooth`, never `Mathf.SmoothStep` (it eases between its first two arguments).
- **Luna glue (`Scripts/Playable/`)**: `LunaBridge` (CTA, GameEnded, pause/resume, analytics), every `Luna.*` call
  behind `#if UNITY_LUNA`.

## Where things go

The Unity project is in `MobControl Unity Project/` (Ugo's layout: never at the repository root).

| Folder (inside `Assets/_MobControl/`) | What |
|---|---|
| `Scenes/` | `Playable.unity` (the only scene Luna builds), `Sandbox.unity` (tests, not built) |
| `Scripts/Crowd/` | CrowdState, CrowdGrid, CrowdStep, Gate data |
| `Scripts/Gameplay/` | Cannon, Gates (scene components), EnemyBase, Spawner, PlayableFlow, PlayableConfig |
| `Scripts/Rendering/` | CrowdRenderer, BlobShadows |
| `Scripts/Playable/` | LunaBridge, EndCard, Tutorial hand |
| `Scripts/Editor/` | Animation baker, build-size report, menu items (Luna skips Editor folders) |
| `Art/Models`, `Art/Materials`, `Art/Textures`, `Art/Shaders`, `Audio/`, `UI/` | Optimised copies of Voodoo's assets (raw ones stay in `_Claude/brief/assets_raw/`) |
| `Tests/Editor/` | Edit-mode tests of the crowd maths |

No assembly definitions at first (fewer things for Luna to trip on [?]); add them only if compile times hurt.
Ugo's Unity Essentials plugins (Ugo, 2026-12-04: editor tools only, nothing in the playable): Claude (window, Cmd+Shift+K,
no toolbar button before 6.3), Peek And Bookmark, SmartSceneView, TimeScale, in `Assets/Plugins/Unity Essentials - <Name>/`.
All editor-only assemblies. Made to compile in 6.0 in UnityEssentials (commit c86058d8: `UNITY_6000_3_OR_NEWER` guards,
the pre-6.3 ToolbarExtender restored); change them there, then copy. If Luna's build trips on them, add `Assets/Plugins/`
to the plugin window's Code Exclusions. Builds (+ the SceneReference part of Scene Workflow, as in Burst) added 2026-12-04 at Ugo's
request: `Settings/Builds/MainBuildSetup.asset` with one setup, PLAYABLE (Web, Playable ticked, the Playable scene, the
Mob Control icon); Build Settings selects it and Launch in Prod shows the playable row (UnityEssentials 010a4aea).
Its runtime assemblies are excluded by luna.json (`Assets/Plugins/`): checked, no UnityEssentials code in the Luna
build. Not copied: Env (runtime secrets, no use in a playable).

## Rules

1. Measure in Luna, not in the editor: the editor runs C# at native speed, Luna runs JS. Every system gets a Develop
   build on the phone before the next one.
2. 0 allocations per frame in gameplay code (`new`, LINQ, string concat, boxing, `foreach` over non-arrays).
3. Size budget (5 MB, aim for 3): engine ~0.7, music <= 0.5 (one loop, mono, short), SFX <= 0.3, textures <= 1,
   meshes <= 0.5, code. Re-check Size Breakdown after each asset import.
4. Pure crowd maths tested in edit mode (grid finds every neighbour, gate multiplies once, 1:1 cancel).
5. Comments say why. Names mean something. Small types. No em dash anywhere.

## Code style (same as Ugo's other projects)

`_camelCase` private serialized fields, Allman braces, explicit types (no `var` in gameplay code), no LINQ in per-frame
code, `[Crowd]`-style log tags, one type per file, file named like the type.
