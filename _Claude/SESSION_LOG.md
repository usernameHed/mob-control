# SESSION LOG

Newest entry at the top, five lines at most per entry. This file loads in every session: keep it short. Past
about 300 lines, move the oldest entries word for word to `SESSION_HISTORY.md` (not loaded at start: grep it).

## Where things stand

- Step 0 (setup) done on our side: docs, Unity 6000.0.85f2 (installed, Web module) project, URP 17.0.4, WebGL target,
  compiles clean, first scene laid out (`Docs/Images/setup_first_scene.png`). Ugo OK'd 6.0 LTS (2026-12-04).
- Playworks account made (Ugo), plugin 7.2.0 downloaded from it, unzipped in `/Users/hed/GIT/Unity/Luna/`, in the
  manifest, compiles. Editor plugins added (Claude, Peek, SmartSceneView, TimeScale), compile in 6.0.
- **Started 2026-12-04, due 2026-12-11.** Ugo logged in to the Playworks plugin. Soldier made (3D, baked frames).
- Step 1: iPhone 450 soldiers: CPU crowd 11 FPS, GPU crowd 42 FPS (pixel ratio 1.5 and shadow switches in RenderQuality).
- **Steps 2-4 in one go (2026-12-04, commit b41e835)**: the full loop runs in an editor dry run (`Docs/Images/
  playable_loop_v1.png`): hand tutorial over the cannon with reds already coming, hold = stream, drag = aim, gates
  x2/x3 + sliding x2, red clumps every 2.4 s, champion at 3.5 s of hold, tower 900 HP falls at ~30 s, end card.
  Scene is generated: `Mob Control/Setup/Build playable scene` (re-run it after changing `GameSceneBuilder`).
  Not yet seen in Luna: Ugo's Build Develop + iPhone FPS and feel are the next measure.
- **Scenery like the game (2026-12-04, 76f8688)**: `SceneryBuilder` + `SceneryMeshes` + `TextureFactory` + `Overlay.shader`:
  textured sand and water, wavy shore with foam, palms, rocks, pots, pebbles, soft shadows, ~15 draw calls
  (`Docs/Images/playable_look_v2.png`, iPhone 13 size). Ugo's order: look first, then gameplay and performance.
- **The game's own level (2026-12-04)**: measured on Ugo's recording of the real game (camera mapping of a frame):
  x3 and x2 stacked left of the cannon, x10 top right, two tan beams + green pipe on the right, L-shaped beams on the
  left, tower line z 18, far track line z 27, shore pinched beside the beams, rocks/pots top-left. Beams and pipe are
  `Obstacle`s the crowd slides around (`CrowdSim.SetObstacles`). Tower 3000 HP for now (x3·x2·x10 = x60).
  `Docs/Images/playable_look_v3.png`. Original recording: dashboard upload up_3i1p681a0v17013x2e563l4c626e21.
- **On the iPhone (Ugo, 18:14)**: the level renders. Then (fe0ef11): chunkier soldiers with a dark camera-facing edge
  (Crowd.shader), size 0.62, brighter team colours, soldiers slide along walls, dark plate under the FPS numbers
  (`Docs/Images/playable_look_v4.png`).
- **Cannon, meter, pads, tutorial like the game (2026-12-04)**: charged cannon swaps to a baked gold texture
  (`Cannon_Gold.png`, tyres kept dark) with a white flash and a pulsing glow; meter = white capsule + bolt, blue then
  gold; pads = navy tray, glowing panel, back posts; "Hold to Shoot" on a pale band, hand lower right of the cannon.
  `Docs/Images/playable_look_v5.png`.
- **Polish + pipe (2026-12-04)**: Ugo: "still not the same: shadows, AO, shininess, beach gradient, water shader,
  pads look like shit; make the pipe work; end card restarts in the editor". Done: pads = one textured quad
  (`GatePad.png`, navy frame, glowing panel) + posts + soft shade; soft shade under beams and pipe; beach shade
  decal (darker toward both shores) + wet sand band; lighter, scrolling water (`WaterFlow`); toy sheen (Simple Lit
  specular 0.32, crowd shader gloss); sun shadow 0.42. Pipe = `Obstacle.Tunnel`: soldiers enter at its mouth, run
  through hidden at double speed, come out the far end (`CrowdSim.SetTunnel`). End card tap reloads the scene in
  the editor, `InstallFullGame` in Luna. `Docs/Images/playable_look_v6.png`.
- **Reference clips per element (2026-12-04)**: from Ugo's 112 s recording (`_Claude/brief/reference/elements/`,
  untracked): turret move/shoot/champion, tower still + hit, pipe enter/leave, soldiers path (+ curved-pipe level),
  pads still + pass, fight/cancel, beach, plants, rocks, walls. Ugo's plan: polish feature by feature from these.
- **Review page anywhere (2026-12-04)**: https://dashboard.belfiore.me/mobcontrol/ (private dashboard area, Ugo's
  sign-in): the clips per element, our latest dry run, and a Play button that opens our Luna build (`play/iframe.html`).
  `tools/publish-review.sh` re-uploads page + clips + the last Build Develop: run it after each Build Develop.
- **Feature-by-feature polish in recorded loops (2026-12-04, 3831938..7d61868)**: clone harness `GameDryRun.Record`
  (close-up camera, scripted input, frames to strips/GIFs; `/tmp/loop.sh`) compared with the clips. Soldiers game-sized,
  single-file fire, muzzle star, recoil/lean, champion ploughs + fits the pipe, pipe bulge, tower 600 HP pop, pads
  sparkle, splashes, bevelled beams, dune sand, foliage shader, column opening, 12 s grace. Wins at ~28-29 s.
  Before/after strips: `Docs/Images/loops/`. Next: Ugo's Build Develop, then performance on the phone.
- **Audit + Ugo's list (2026-12-04, 88df2e6, d37e6f3)**: side-by-side GIFs per feature on the review page (#audit).
  `AttractionPoint` zones (gizmo spheres, blue: pipe, x10, tower); reds never enter the pipe, the pipe blocks its
  corridor; fire 2.5/s; wheels split, turned and rolling, rock-back, Tankistador smoke clouds; HUD hidden in the editor
  outside Play (`HudEditVisibility`); road at measured widths + grassy banks; tower recoloured (`Tower_Game.png`);
  balance: tower 180, damage ramp, earliest win 24 s, waves 14 / 3.2 s: all three test players win at ~24 s.

- **Night pass on the look (2026-12-05, f8c2e71..7faddda)**: the game's cannon and tower modelled from its footage
  (`GameModels` + `PartsMesh`, palette textures, gold palette on charge); sand, shadows and walls measured to the
  game's colours; orange lane edges; soldiers with a smaller cat head; tutorial hand sweeps with a lime swish.
  Then (e7a8bf0..): tan cliffs in the top corners (`SceneryMeshes.Cliff`), stone beams (world-space `Stone.png`), pipe
  and pad colours measured, flame-coloured muzzle flash. Loops are fast now: build 26 s, recording 7 s, whole audit
  (4 runs, 21 pairs) 77 s. `Docs/Images/playable_look_v7.png`. Ugo's iPhone on the old build: 60 FPS, worst 20 ms, 70 soldiers.

---

## 2026-12-10 (late night): cannon feel, coins, balance by play

- Ugo, playing in the editor: tyre tracks no longer swing with the lean; cannon on springs (nose up pulling away, dip
  braking, top dragged by the hull's turn, recoil per shot); intro drive faster mid-way than the camera; coins fly to
  one point top left; light-blue shot flash; gulp burst at the pipe lip; review page: Select in the big view.
- Balance he called "PERFECT": fire 2.0/s, champion 8 s, waves 25, front 48 (cap 64), 12 opening reds, spits 3 per
  0.48 s. Bot wins ~42 s. Open: a new Build Develop + Unity Ads HTML for the deliverables.

## 2026-12-10 (evening 2): the gaps, prefabs, 3 more agents

- Ugo: pipe, plants, cannon, dust, gates, walls, level 2 like the game's 2nd level, review page with only today vs the
  original, prefabs + groups ("do everything"). Done (df7e8e9..e35ddd2): all of it; agents (.mcw-vfx2/tower2/heads):
  muzzle glow + red fireball + drive dust, tower gun pod + HP on the sign, soldiers one cat-head mesh. Builder now
  groups the scene (8 groups) and saves prefabs (Assets/_MobControl/Prefabs, rewritten each rebuild).
- Size trap: the palm leaves at 24 segments made the Unity Ads file 4.5 MB: now 10 segments + half precision, 3.6 MB.

## 2026-12-10 (late): Ugo's list after the graphics pass

- Done (05050a9): Voodoo cannon back (agent's barrel/wheels reverted) with a `Hull` pivot turning chassis + wheels;
  `GatePass_Soft.wav`; crowd frozen at the win, popped on the drive; champion x5 + `Tower.Smash` strobe; trickle all
  game; tower turret (`Game_TowerTurret` mesh, `Tower.AimAt`, Puff kind 14 BOLT from `_BoltFrom`); tower z 20; x10 1.02.
- Unity Ads 3.6 MB re-downloaded (Playworks "MobControl v2"). Bot wins ~37 s.

## 2026-12-10 (night): graphics pass from the game's full recording, 6 agents

- Ugo: new audit on his 107 s recording, agents per element, keep only what beats the old look, then an FPS check.
- Done (64869f1): audit `_Claude/brief/reference/audit3/AUDIT.md`; agents in own clones (`.mcw-*`, harness /tmp/harness:
  ClaudeShots renders 1170x2532 frames, luna-on-clone.sh) for tower, crowd, vfx, scenery, ui, cannon; merged 3-way.
  Chrome FPS 60 steady at CPU x1/x4/x6 (worst 34 ms). Unity Ads 3.65 MB re-downloaded (Playworks "MobControl v1").
- Kept Ugo's 0.88 gate width though the game's x2/x3 measure ~13% wider. Open: phone FPS (palm leaves 38k verts + shadows).

## 2026-12-10: earlier messages and videos findable

- Ugo: Claude could not find two videos sent in earlier messages. Every message + its files now kept in
  `~/Library/Application Support/DashAsk/sent/` (`index.jsonl`, grep it), every run is told so (dashboard 0e01ed1).
- Claude plugin's local chats get the same note (UnityEssentials 610ddef6, here in 16c7253). Older temp files were mostly gone.

## 2026-12-10: Claude window, videos over 95 MB

- Ugo: let me drop videos bigger than 90 MB. Done (UE 1e3d8b9d, here fd36a1f): up to 1 GB, sent in 50 MB pieces like the
  web page (worker/uploads.ts already took them), 10 min a piece (a piece took ~145 s here: the old 120 s cap failed it).
  Tested on the live dashboard with curl: 120 MB in 3 pieces, read back identical.

## 2026-12-10: Claude window, replies

- Ugo: a click on a reply's quote should go to its message; no Reply on a video's right-click.
- Done (UnityEssentials a95a163f, here 16c7253): quote click jumps to the nearest earlier message starting with those
  words (or holding that file); pictures and videos get Reply (quoted as "Video: name"). Compiled in a clone, not clicked yet.

## 2026-12-10 (evening): the drive between levels, level 2, Playworks

- Ugo: the game's level transition (his recording, first 3 s) at the start and after the win; invent a level 2 with a
  360 pipe, end on the logo + hand to the store; a more human bot; make the Playworks App with Chrome.
- Done (5c2faee): `Game.Drive` (cannon leads, camera eases after, dust), intro then hand; after the win a drive to
  `NEXT_LEVEL_Z` 40 (corkscrew loop facing the camera, x3/x2, a tower), logo + hand, tap = store. Playworks App 44879
  (luna.json `applicationID`), `jake project:deploy` uploaded; Unity Ads HTML 3.1 MB in Deliverables (not run locally: blank without the ad container).

## 2026-12-10 (afternoon): Ugo's long list, then a close win

- Ugo: sharper barrier and shadows, game-like palms, soldiers and champion, the game's hand, tower spits + winds up its
  waves, reds not stuck, team-only walls, pipe gulp, tower further, a close win, a snappy human-like player, level 2 next.
- Done (3877f43): all of it except level 2; hand redrawn with fal.ai through Rina's Recipes' `improve` function (admin
  `endpoint` path, x-photos-token from `app_secrets`); `?bot=1` autoplay; bot round wins at ~31 s. Label HUD: only the dot blinks.
- Open: level 2 + the cannon driving forward (no transition in our recording: Ugo to record a win); Playworks upload needs
  an App id (`applicationID` in luna.json is 0; Chrome extension was off), then the Unity Ads HTML; final video after level 2.

## 2026-12-10: the final build, the video, the Playworks upload

- Ugo: a bit easier (fewer reds mid and late game), final build, video, upload to Playworks (his yes, 2026-12-09).
- Done: waves 12 (was 14), front waves 30 (36), front cap 56 (70), FPS plate off; build published; 42 s video recorded in
  headed Chrome at phone size (`/tmp/mcvid/rec.mjs`: CDP screencast + scripted finger; headless gives 26 FPS, the Mac's
  1080p screen caps the window height). Playworks upload without the window: `TARGET_PLATFORM=playground jake project:deploy`.

## 2026-12-07: copy a whole answer in the Claude window

- Ugo: cannot select the full text of an answer. Each paragraph is its own UI Toolkit label (no selection across).
- Done: right-click a message > "Copy the whole answer / question" (UnityEssentials f0071a05, copied here 87f16cb).
- Then Ugo: make the drag work anyway. `TextSpanSelection`: a drag across labels selects and highlights them all, Cmd+C
  copies it (Unity internals by reflection, checked in 6.0/6.3/6.6; tested by a simulated drag in a GUI clone). UE 8249e9ef, here c85e9a8.
- 2026-12-08 Ugo: "doesn't work". The label pressed captures the pointer: real moves go to it alone, never the root.
  Fixed (UE df84875d, here a2d7b11); tested through `EditorWindow.SendEvent` (the real input path), not panel events.

## 2026-12-07: the answer doc for exercises 1-4

- Ugo: a Google Doc with every question of the assignment, a box for his answer and my suggestion under each.
- Done: doc in his Drive (link in `Docs/EXERCISES.md`); the three Paper.io 2 ads played headless (PO2_03 suggested as
  the winner), Card Factory competitors researched (Pixel Flow!, Magic Sort, Colony Flow!). Ugo writes the answers.

## 2026-12-06: reds out of the tower, a softer jam, smaller champions

- Ugo: the red army appears from nowhere; the jam in the middle slows too much; the yellow brutes a bit big, their
  collider should be a soldier's so three can stand close.
- Done: front waves spawn at the tower and rush to their line (`CrowdSim.RedRush` 1.8x above it); grapple 0.16 s,
  speed kept at 55% (was 20%); giants collide at 1.4x a soldier (`GiantBody`, drawn 3x), champion drawn 0.6 (was
  0.72). Tests: no-pipe stuck at 190, careless lose at 29-37 s, the defender wins at 35 s. Built + published.

## 2026-12-06: a win is possible again, one red at the cannon loses

- Ugo (new iPhone recording): the tower stays stuck at 15 HP; allow the victory; defeat if ONE red touches us.
- Done: the tower's floor only holds until the turn (32 s), then it can fall; `_enemiesToLose` 1 (after the 12 s
  grace); the forced end at 62 s is a win (whoever kept the reds off did well). Tests: the three careless players lose
  at 33-37 s, a defending player through the pipe (`-guard 1` in the harness) wins at 34 s. Built + published.

## 2026-12-06: the audit's animation list, in order

- Ugo: "Go!" (the audit's list: tower hit, fight stars, shot arc, dust, FPS).
- Done: Puff.shader: tower hit = white ring on its face + 4 blue cubes thrown and falling + a red burst star, tower
  shakes; fights = a white 4-point star + droplets of both colours; wheel dust grey-beige. Shot arc: the flash now
  has 32 levels and lifts a fresh soldier up to 1.1 m (`_ShotLift`, Crowd_Blue), shadow stays down. FPS: CPU is
  0.05 ms/frame in the editor (not it); champions batch 16 not 128 (`_batchSize`): 7.2k vertices, not 57.6k.

## 2026-12-06: animation audit from two phone recordings, the champion brute, no last phase

- Ugo: our build vs the game (two iPhone recordings): good, do better on animation, new audit; remove the last phase
  (DPS changes made it useless); the game's champion is a different yellow soldier with arms moving.
- Done: audit 30-36 on the review page (`/tmp/aud2/pair2.sh`: game view = ours x1.048 offset). Champion = a brute
  (`SoldierBaker.BakeBrute`, `Champion_Rest.asset`, 450 verts, `_champions` renderer, Accent flag in vertex colour b),
  lemon (#ffe329 measured), white pop, no permanent glow (it made it beige). Last phase gone: the wall just charges
  at 32 s; defeats at 43-49 s. Fixed: batches > 65535 verts wrap 16-bit indices; Fence.shader.meta was untracked.
- Open (audit order): tower hit (cubes, white ring, red burst, shake), fight white stars, shot arc, grey dust; FPS 18 in wall+champions.

## 2026-12-05: lower fire, the red wall from 10 s, the pipe is the way

- Ugo: lower rate of fire; from 10 s more enemies in front, so to hit the tower one has to go through the pipe's x10.
- Done: fire 1.4/s; from `_frontAt` (10 s) red waves of 36 drop onto a line (`_frontLineZ` 10.5) in the corridor above
  the x2 and hold it (`CrowdSim.RedHoldZ` / `RedHoldMaxX`), fed only while under 70 reds; released at the turn.
  Player champion 6 HP (`_championHp`; x3*x2 made six 18 HP giants = a wall eater). Turn waves 18 / 2 s, lose at 120.
  Tests: no pipe = tower stuck at 152, pipe users at 26 by the turn, lose at 42-47 s. Then Ugo: giants slower, champion
  charge longer: `_giantPace` 0.5 (was 0.8, both teams), `_championCharge` 10 s (was 6); pipe users lose at 44-48 s.

## 2026-12-05: reds get their own points of interest

- Ugo: "pas mal, j'aime"; reds get a bit stuck, they block in the pipe and are not meant to go that way; give them
  their own attraction points.
- Done: the pipe's corridor is a dead end for a red from the tower (its far mouth is walled by the beams, no gap):
  two red points ("Reds past the pipe" at (0.6, 15.6) r 4.5 s 2.6, "Reds down the middle" at (-0.3, 10.5)) turn them
  into the open middle corridor; the post-turn clumps land at x -1.9 and 0.9 instead of +-2.4. Arc unchanged
  (41 / 51 / 64 s), no pile-up (70 reds alive at t 40 instead of 100+). Then Ugo: tapping fired faster than holding
  (the shot timer was reset to ready on release): it now keeps counting while up, capped at one shot. Built + published.

## 2026-12-05: the ad's arc: a near win, then the defeat, then the store

- Ugo: the game starts at the first hold; regular waves; made so the player nearly wins, then loses (about a minute)
  as if by one mistake; the end card's Play goes to the store.
- Done (Game.cs): the clock and the opening reds start on the first hold; the tower's floor goes from full to
  `_towerLeftAtTurn` (6%) at `_turnAt` (32 s) and stays there (never a win); at the turn: "INCOMING!", waves of 34
  every 1.5 s split on both sides, a red giant every 5 s; defeat at 34 through or forced at 62 s; `_replayOnEnd` off:
  the tap opens the store. Test players lose at 41 / 50 / 64 s with the tower at 15-26 HP of 240. Built + published.

## 2026-12-05: the fight's "bouchon", the hand on the cannon

- Ugo: in the game blue meeting red makes a jam, a slow-down that feels nice; the tutorial hand is very bad.
- Done: `CrowdSim.Fight` is a grapple: the two stop (VZ x0.2), push off, the weaker dies after 0.22 s of contact
  (`GRAPPLE_TIME`), a champion wears several down at once: a front holds and the crowd piles up behind. Hand: pivot at
  the fingertip, pressed on the rail at the cannon, 1.17x bigger, swing 270 px, lean 22 degrees; then (Ugo: yes) it
  lifts 46 px at each end of the swing and squashes (16% shorter) as it presses over the cannon. Built + published.

## 2026-12-05: the kit's cannon, polished

- Ugo: ours is still bad, use Voodoo's 3D cannon and polish it to shine and shade like the game's.
- Done: `BuildCannon` back to the kit's `Cannon_Classic.fbx` (wheels split, turned and rolling as before), Toy shader
  gains `_Shine` (hard white highlight, pow 110) and `_Fresnel` (pale rim), the cannon at gloss 0.6 / shine 0.7 /
  rim 0.3 with a clear blue shaded side; `GameModels.BuildCannon` kept but unused. Clouds trimmed a little. Built + published.

## 2026-12-05: hand whole and tilting, iOS loupe, wheel clouds

- Ugo: the hand is cut on the left and does not tilt like the game's; a long hold shows iOS's zoom loupe; the cannon's clouds too faint.
- Done: hand re-cut with its navy outline drawn evenly round the glove (the matte lost one side), it leans up to 16
  degrees into its swing; the published game page gets `user-select: none`, `-webkit-touch-callout: none`,
  `touch-action: none` (publish-review.sh injects them: Luna's page has none, iOS shows its text loupe on a long press);
  clouds 30% bigger, denser, longer, from a slower roll. Built + published.

## 2026-12-05: the game's own gate picture, pipe, cannon, champion, tower

- Ugo: pipe in the ground, soldiers stuck at its mouth; fewer reds further away; barriers still not the same, build them
  from a photo of the original; cannon still not like the game's; yellow soldier shinier; more life on the tower.
- Done: pipe raised (y 0.72, lips above the sand), the mouth takes the whole corridor (the narrow one pushed soldiers
  back out of the box); 6 reds at z 17.4; **gates = the game's gate cut from its footage** (`GateBarrier.png`, text
  filled in) on a quad facing the camera (same camera as the game: perspective baked right), `Fence.shader` adds the
  sliding streaks on its blue; cannon = one fat upright bullet (tilt 30); champion: hard spot x3.5, rim x2, paler gold
  top; tower breathes and bobs, exhaust puffs behind it every ~1.8 s. Built + published.

## 2026-12-05: gates as the game's barriers

- Ugo (with a sketch): not a pad, a barrier: a navy U-frame holding a blue light fence (a shader), the number with a
  thicker black outline; several passes until it is very close.
- Done in 6 passes (`Fence.shader`: gradient, sliding streaks, pale rim, corner arcs, foot fading into the sand;
  `Pad()`: plate + lip, leaning sheet 40 degrees, arms with hooks and caps, top rail; `SceneryMeshes.Sheet`): sizes
  taken from the game's frame (height 0.8), numbers 64 with a double 5 px navy outline. Then Ugo: "not offset properly":
  gate centres measured on the game's frame through our camera: x2/x3 at x -0.35, z 6.3 / 3.6, half 1.6; x10 at z 15.2,
  half 1.3 (screen centres within 1%). Built + published.

## 2026-12-05: pads in 3D, x10 after the pipe, slower pipe, gold champion

- Ugo: the pads' 3D is not the game's; blues out of the pipe miss the x10; the pipe should take longer; the big
  soldier should be yellow and go through the x2/x3.
- Done: pads = navy bevelled tray with a thick lip + the glowing panel sunk in + tall posts with pale caps; x10 pad
  2.2 half-wide at x 3.3 (spans the corridor); pipe speed 1.3x walking (was 2x); giants multiply on gates; the blue
  crowd's giants drawn in `_championColor` (Playground, gold) by size in the shader, red giants stay red. Built + published.

## 2026-12-05: Ugo's build, opening reds, building myself

- Ugo built (published to the Play link); asked again if I can build myself; too many reds at the start, already mid-screen.
- Done: opening group 10 reds (was 24) setting off just below the tower (z 16, was 10.5): they reach the pads at ~4 s.
- Ugo allowed screen control; not needed in the end: **I can build**. `LunaCLI.Export` only idled because it needs
  `Assets/.export-assets` (the window's instruction file); the rest is Luna's Node pipeline (`Luna/jake project:build`,
  `$UNITY` runs stage 1). `tools/luna-build.sh` + skill `luna-build`: build on the clone, copy back, publish. LUNA.md.

## 2026-12-05: Ugo's phone list (50 FPS on the playable)

- Ugo: 50 FPS on iPhone, "pas mal"; pipe mouth smaller; control = a slider (the finger's x is where the cannon goes,
  smoothed), not a drag; cannon mesh closer and bigger; end tap replays in the playable too (for now); sound button;
  more tower HP; slower fire on both sides; the tutorial hand = the game's own, cut from its footage.
- Done (this commit): all of it. Balance now fire 2.0/s, waves 14 / 4.6 s, tower 240, lose at 28 through: test
  players win at 24 / 33 / 30 s. `_replayOnEnd` is a Playground field (untick for the shipped ad). Hand cut with a
  venv (`/tmp/venv`: pillow, numpy, scipy) from frame 2.6 s of the recording: glove + navy outline, rail removed.
- To check in Ugo's next Build Develop: `SceneManager.LoadScene` on the end tap in Luna, the speaker tap, the slider feel.

## 2026-12-05 night: closer to the game everywhere

- Ugo (going to sleep): why so slow; get the soldiers, the turret and everything close; re-check the audit.
- Slow because each batch recording waited 300 s at `-quit` for async work (fixed: `EditorApplication.Exit(0)`), and
  session ends killed builds. Done: cannon, tower, walls, sand edges, soldier head, hand swish; audit + page republished.
- Bug found: `Mathf.SmoothStep(a, b, t)` eases between a and b, it is not the shader smoothstep: every soft fade
  (shades, blob shadows, beach shade) never reached 0. `TextureFactory.Smooth` now. Harness: BUILD=0 must skip Art/Models.
- Ugo's iPhone (old build): 60 FPS, worst 20 ms at 70 soldiers, "I think it's good". Then: cliffs, stone beams, pipe, pads, flash.
- Open: a new Build Develop (Ugo) to see tonight's look and FPS at 300+ soldiers; the game's intro is a Dr. Normie
  dialogue on another level (no zoom to copy); soldier faces; the tower's gold-cube burst on its fall.

## 2026-12-05: soldier colours measured on the game

- Ugo: big difference left on the soldiers, mainly colour, more shine. Then: "were you waiting for me?" (no: a session
  end killed a clone build; rule saved: say at the top when anything waits on him, say what of mine runs).
- Done (1b2eb09, 971c64a): Crowd.shader three-colour ramp (`_ShadeColor`, `_LightColor` from the team colour in
  `CrowdGpuRenderer.SetColor`), spot + rim; 5 loops measured by pixel against the game's footage. Pairs updated on the page.
- Open: soldier shape (rounder, limbs that read), tower and cannon meshes, tutorial hand polish, Build Develop + FPS tests.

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
