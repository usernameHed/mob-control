# ASSETS: Voodoo's kit and what we keep

Raw files from Voodoo's Drive (https://drive.google.com/drive/folders/1PXNmyhhnwLgQ4n24MuYa6G8y8u4E8wRf), copied
2026-12-04 to `_Claude/brief/assets_raw/` (git-ignored). Only optimised copies go in the Unity project.

| Raw file | Size | What it is | Plan |
|---|---|---|---|
| `cannon_pl/In_Ads/Cannon_Classic.fbx` | 768 KB | Blue cannon on wheels, ~7k vertices over several meshes | Import, mesh compression High; check triangles; maybe decimate |
| `cannon_pl/.../SIMPLE_DIFFUSE.png` | 330 KB | Cannon albedo | Keep, max 256-512 px |
| `cannon_pl/.../SIMPLE_NORMAL/AO/CURVATURE/METAL/ROUGH.png` | 20 MB total | PBR maps | **Drop** (or bake AO into the diffuse once, offline) |
| `cannon_pl/.../Cannon_Classic_Preview_InAds.PNG` | 47 KB | How it should look in ads | Reference only |
| `mob_pl/In_Ads/Normie_Idle.fbx` | 383 KB | The stickman unit, skinned | Bake run frames to static meshes, decimate to ~150 tris |
| `mob_pl/.../Animations/Normie_Run_01.fbx`, `_Run_02`, `_Die` | 170-200 KB each | Run cycles, death | Run_01 baked to ~8 frames; Die maybe not (puff instead) |
| `mob_pl/.../SFX_Normie/Human Character Pain.wav` | 234 KB | Hit sound | Maybe, short mono MP3 |
| `gates_pl/In_Ads/SideGates.fbx` | 19 KB | Gate frame, ~240 vertices | Keep |
| `gates_pl/.../GatePass.mp3`, `Multiply.mp3` | 26 + 14 KB | Gate sounds | Keep |
| `tower_pl/In_Game/Tower_Standard_MESH.fbx` | 177 KB | Enemy tower, ~2.7k vertices | Keep |
| `tower_pl/.../Textures/tower_diffuse.png` | 112 KB | Tower albedo | Keep, 256 px |
| `tower_pl/.../Animations/Standardtower_ANIM.fbx` | 97 KB | Tower animation (hit / collapse?) | Check what it does |
| `SFX_pl/MOC_Game_Cannon_Default_01_01.wav` | 20 KB | Cannon shot | Keep |
| `SFX_pl/MOC_Enemy_Attack_Smash_01.wav` | 308 KB | Giant smash | Keep, trimmed |
| `SFX_pl/MOC_Bubble/MOC_Bubble-001..013.wav` | 36 KB each | Pop sounds (unit cancel) | Keep 3-4 |
| `SFX_pl/MOC_Music_Bossfight_02.wav` | **10.4 MB** | Music | Cut to a 15-20 s loop, mono MP3 ~96 kbps (~200 KB) |
| `UI_pl/Font_Logo/Logo/MOC_logo_2026.png` | 378 KB | Logo | End card + top; resize ~512 px wide |
| `UI_pl/Font_Logo/Logo/photo_2026-08-04...jpeg` | 23 KB | Logo layout reference (top-left with speed lines) | Reference |
| `UI_pl/Font_Logo/Font/MOC font_Outfit-VariableFont.ttf` | 76 KB | The game's font (Outfit) | Keep (TMP SDF asset, small atlas, digits + few letters) |
| `UI_pl/Font_Logo/Font/ARIAL/*` | 6 MB | Arial + TMP SDF assets | **Drop** (2 MB SDF atlases) |

Vertex counts are a rough read of the FBX files; the real numbers go here after import (triangles, texture px,
size in Luna's Size Breakdown).

## Size budget (5 MB hard, aim 3 MB)

Luna engine ~0.7 MB, code ~0.3, music ~0.2-0.4, SFX ~0.2, textures ~0.6, meshes ~0.3, font ~0.1. Base122 inlining
adds a little on top. Re-check with Size Breakdown after each import.
