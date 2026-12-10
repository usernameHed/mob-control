# LUNA: making a playable with Unity, step by step

For Ugo's first playable, and to come back to later. Luna is now called **Unity Playworks** (the web app and the
docs keep the lunalabs.io addresses; the code API is still `Luna.*`, the define still `UNITY_LUNA`).
Researched 2026-12-04 from https://docs.lunalabs.io (plugin 7.2.0, 27 Apr 2026). **[?]** = not in the docs, to
confirm the first time we do it; fix this file when we know.

## What Luna is, in one paragraph

A Unity playable is not a WebGL build. Unity's own WebGL export is 10-30 MB of WebAssembly: far over the 5 MB an
ad network accepts. Luna instead **converts your C# to JavaScript** (Bridge.NET) and runs your scenes on its own
small JS engine (~650 KB). So: only the C# and the Unity APIs Luna re-implemented work, the scene is rebuilt from
your assets, and textures and sounds are re-encoded (PNG/JPEG, MP3) and inlined into **one HTML file**.
Then the Playworks website turns that build into one file per ad network (Unity Ads, AppLovin, ...).

## The rules that shape the code (read before writing any)

| Not available in Luna | Use instead |
|---|---|
| Unity 6.1 to 6.6 | **Unity 6000.0 LTS** (supported: 2021.3, 2022.3, 6000.0). URP 17.0.x |
| Burst, Jobs, NativeArray, Unity.Mathematics, DOTS | Plain C# arrays (`float[]`, `Vector3[]`), plain loops. `Mathf`/`MathF` |
| GPU instancing, `Graphics.RenderMesh*`, compute shaders [?] | One combined `Mesh` rebuilt on the CPU, or static/dynamic batching |
| Threads, multithreaded async | Single thread. Coroutines work (use `Time.deltaTime` inside them, not `Time.time`) |
| URP post-processing (Volumes), HDR, spot lights | Lighting and colours baked into materials; one directional light |
| GPU texture compression (ASTC/ETC) | Small textures (<= 512, most 128-256), Luna's PNGQuant/JPEG settings |
| Generic methods with `T` in some cases, records, `goto`, destructors | Explicit types; avoid clever C# |
| DLLs, native plugins, ads/analytics SDKs, NavMesh, OnGUI | Source code only; `#if !UNITY_LUNA` around anything editor-only |
| Humanoid retargeting | Generic rig, or baked animation (we bake to meshes, see AGENT_CTO.md) |

What works: Built-in and URP (forward only), Shader Graph (no NormalFromTexture), custom HLSL at SM 2.0-4.0,
realtime shadows **from one directional light on WebGL2**, lightmaps, MaterialPropertyBlock, particles, line and
trail renderers, Animator (generic), physics (Luna's own JS engine: keep colliders few and unscaled), UGUI,
TextMeshPro, coroutines, LINQ (not in per-frame code).

Performance in Luna is **JavaScript speed on a low-end phone**: count draw calls, avoid allocations per frame,
prefer arrays over `List`, avoid passing big structs around (they are copied each time in JS).

## One-time setup

1. **Account (free)**: sign up for the Lite (free) plan: https://playground.lunalabs.io/ (pricing:
   https://docs.lunalabs.io/docs/playable/pricing). Lite = unlimited exports, **download for Unity Ads only**: exactly
   what Voodoo asks ("the Unity Ads build").
2. **Dependencies** (already on this Mac, checked 2026-12-04): .NET SDK (`dotnet --list-sdks`) and Mono with MSBuild
   (`/Library/Frameworks/Mono.framework/Versions/Current/bin/msbuild`). On a new Mac:
   `brew install --cask dotnet-sdk mono-mdk`.
3. **Download the plugin** (done 2026-12-04, 7.2.0): Playworks site > your name (top right) > **Downloads**:
   https://playground.lunalabs.io/downloads > "Unity Playworks Plugin" > Download (a 213 MB zip, ~590 MB unzipped:
   the converter, Node, ffmpeg, ImageMagick...). The same page has a **tutorial project**, worth a look once.
   Unzip it **outside** the project: `/Users/hed/GIT/Unity/Luna/` (one copy for every playable project, not in git).
4. **Add it to the project** (done): `Packages/manifest.json` has
   `"com.unity.playworks.upp": "file:../../../Luna/scripts"` (relative to `MobControl Unity Project/Packages/`; the
   Package Manager's "Add package from disk" writes an absolute path, which breaks on another machine). On first
   import Unity runs its API Updater on the plugin DLLs and the plugin adds `Assets/SVC_Luna.asset` (its shader
   variant list: commit it). For the zip sent to Voodoo, the path will not exist on their machine: say in the
   readme that they add their own plugin (or embed `scripts/` in `Packages/`, 1.3 MB) [decide at Step 7].
   Docs: https://docs.lunalabs.io/docs/playable/setup/install-plugin
5. **Open the window**: Unity menu **Tools > Playworks Plugin** (Cmd+E). Log in with the account.

## Settings for this project (once)

Where they live (checked 2026-12-04): **`MobControl Unity Project/luna.json`** (committed). The plugin window edits it;
we can too, with the window closed (it may write its own copy back). Set so far: scene `Playable.unity`, realtime
shadows on, `Assets/Plugins/` excluded from code and assets (Ugo's editor tools), application name "Mob Control".
Window tabs in 7.2.0: Settings (Basic, Advanced, Ad Network, Account), Assets, Code, Runtime Analysis, Build & upload,
Size breakdown, Plugin Updates; **Build Develop** at the bottom left.

In the Playworks Plugin window (https://docs.lunalabs.io/docs/playable/playable-setup/settings/set-optimal-settings):
- Basic: scenes = `Assets/_MobControl/Scenes/Playable.unity` only; it is the startup scene.
- Advanced: **WebGL 2** (required with Unity 6), realtime shadows on (one directional light), static batching on,
  dynamic batching off at first (measure), Compiler V2 off unless we need C# 8.
- Assets: the "Optimise build size" preset: textures max 512, PNGQuant, JPEG 65; sounds mono 128 kbps, MP3.
- Player Settings (Unity): product name "Mob Control", the iOS and Android store links (Playworks asks for them for
  Unity Ads: https://apps.apple.com/us/app/mob-control/id1562817072 and
  https://play.google.com/store/apps/details?id=com.vincentb.MobControl), the icon.

## Loading screen (preloader)

Luna's own, from its template (`Luna/pipeline/templates/html/resources/pug/preloader.pug`): a background, an icon, the
game's name and a progress bar. Default: black, an empty icon, no name. **Not** in Settings > Advanced (checked 2026-12-04, 7.2.0: Advanced has
Base64, anti-aliasing, realtime shadows, batching, compiler v2). The icon is Unity's Player Settings default icon, the
name the product name; colour and logo are parameters of the creative in Playworks (`parameter/preloader/color`,
`asset/preloader/icon`, `asset/preloader/logo`), so a UA team can change them per creative. The background is written
as CSS `background:`, so a gradient may work [?]. Our icon: `Assets/_MobControl/UI/Preloader_Icon.png` (the logo,
square). A fully custom loader (like Unity Essentials' WebGL template) would need an external JS library drawing its
own overlay before the engine starts: possible, not done (ad networks mostly show the playable once loaded).

## Resolution

Luna (PlayCanvas inside) caps the canvas at `maxPixelRatio` 2 by default (an iPhone is 3). `RenderQuality` sets it
from a Playground field through `Bridge.Script.Write` (default 1.5).

## Shortcuts (Build Settings > Launch in Prod)

Opening Build Settings selects `MainBuildSetup`; with the PLAYABLE setup its Launch in Prod row is: **Settings**,
**Size**, **Creatives** (website), **Build** (applies the setup: version, icon, scenes; then opens Playworks on Build &
upload, click Build Develop there; Claude builds without the window with `tools/luna-build.sh`, below), **Play in
Chrome** and **Phone**: the playable's own server on port 8100 (Luna's port + 100), started by itself once a build
exists: no cache, and its page reloads on a new Build Develop when it comes back to the screen (iOS home-screen
shortcut: http://<Mac IP>:8100/).
The FPS label shows `v<version> · <build time>` (`BuildStamp`, from the page's `document.lastModified`).

## Memory (LP1024 "Huge RAM usage")

A live reading while the playable runs (Chrome's `performance.memory`, the dev page included), limit 256 MB. 311 MB
on 2026-12-04 with the crowd test: the CPU crowd allocated ~260k Vector3 objects on load even when switched off
(now made on first use). Every C# struct is a JS object in Luna: no big Vector3 arrays per frame or per vertex.

## The loop while building

1. Work and test in the Unity editor as usual (Play mode). The Luna calls are guarded so the editor still runs.
2. Often (each new system): **Build & Upload > Build Develop**. It compiles C# to JS (errors show in the window and
   the Console: they are things Luna does not support), writes `LunaTemp/stage4/develop/`, starts a local server and
   opens the browser. **Never open the HTML as a file**: black screen; it needs the server.
3. In that browser page: play, open the **Playground** panel to change the exposed fields live, watch the FPS
   counter. Test on a phone: same Wi-Fi, open the server's address (http://<Mac IP>:<port>) in Chrome on Android.
4. Throttle: Chrome DevTools > Performance > CPU 6x slowdown to fake a low-end Android.
5. **Size**: Playworks Plugin > Size Breakdown > "Build & Estimate size". Never judge size from the Develop build.

## Code you will write for Luna

```csharp
// A value the Voodoo UA team can change in the Playground without a rebuild.
[LunaPlaygroundSection("Gameplay", 1)]
public class PlayableConfig : MonoBehaviour
{
    [LunaPlaygroundField("Units fired per second", 1, "Gameplay")]
    [SerializeField] private float _fireRate = 7f;
}

// The store button and the end of the game.
public static void OpenStore()
{
#if UNITY_LUNA
    Luna.Unity.Playable.InstallFullGame();     // every network's "install" call, Luna picks the right one
#else
    Debug.Log("[Playable] CTA (editor)");
#endif
}
// When the end card shows (Mintegral and Vungle require it, harmless elsewhere):
//     Luna.Unity.LifeCycle.GameEnded();
// Pause when the ad is hidden: Luna.Unity.LifeCycle.OnPause / OnResume.
// Analytics: Luna.Unity.Analytics.LogEvent(Luna.Unity.Analytics.EventType.LevelWon, 1); (not in Awake)
```

- Playground field types: string, int, float, bool, Color, Vector2/3/4, enum, arrays of these. A field applies to
  **every instance** of the class (so keep them on one config component). Assets too: `LunaPlaygroundAsset`
  (Texture, AudioClip, Font) for an end-card picture or music the UA team can swap.
- Orientation: read `Screen.width > Screen.height`, never `Input.deviceOrientation`. Support portrait and landscape.

## Making the deliverables

1. **Upload**: Build & Upload > upload to a new App ("Mob Control") / Concept on Playworks. [?] The upload is the
   zip in `LunaTemp/stage4/create-hub/` (the plugin uploads it for you).
2. **Unity Ads HTML**: on https://playground.lunalabs.io/ open the creative > Download (Lite: Unity Ads only) > the
   `.html`. Check its size (< 5 MB) and test it in the Unity Ads test app
   (https://docs.lunalabs.io/docs/playable/ad-networks/unity-ads).
3. **Playground build folder**: the brief wants "the build folder generated by Luna (LunaTemp/Stage4 or similar)" so
   they can launch the local playground and test our fields. Copy `LunaTemp/stage4/develop/` (after a fresh Build
   Develop) to `Deliverables/LunaPlayground/` and check it starts from a clean copy with a local server
   (`npx http-server Deliverables/LunaPlayground`) [?: Luna may ship its own start script in that folder].
4. **Video**: record the playable in the browser at phone size (Chrome device mode 1080x1920, or a phone screen
   recording). 20-40 s, one full win.
5. **Project zip** without `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `LunaTemp/`.

## Docs worth bookmarking

- Quickstart: https://docs.lunalabs.io/docs/playable/quickstart
- Limitations: https://docs.lunalabs.io/docs/playable/getting-started/limitations
- URP features: https://docs.lunalabs.io/docs/playable/getting-started/supported-features/urp
- Playable API: https://docs.lunalabs.io/docs/playable/playable-setup/playable-api
- Playground fields: https://docs.lunalabs.io/docs/playable/playable-setup/configure-game-variables
- Runtime performance: https://docs.lunalabs.io/docs/playable/optimise-your-builds/runtime-performance
- Textures: https://docs.lunalabs.io/docs/playable/optimise-your-builds/optimising-assets/optimising-textures
- Size breakdown: https://docs.lunalabs.io/docs/playable/optimise-your-builds/asset-size-breakdown
- Error codes (LPxxxx): https://docs.lunalabs.io/docs/playable/code/error-codes/LP1028
- Release notes: https://docs.lunalabs.io/docs/playable/release-notes

## Building without the window (2026-12-05)

What the Build Develop button does, found by reading the plugin's IL and its Node pipeline (`Luna/pipeline/Jakefile.js`,
obfuscated: `tools/luna-decode.sh "<text>"` decodes its strings):

1. It writes `Assets/.export-assets`: a JSON `ExportInstruction` (targetPlatform `develop`, targetPath
   `LunaTemp/stage1`, scenes, excludes, includes, exportables, shadows and batching flags, `locked: false`).
2. The C# side (`LunaCLI.Export`, static, global namespace, `EditorScripts.dll`) reads it, sets `locked: true`,
   exports the scenes to `LunaTemp/stage1` (stage 1, ~1 min with the editor start) and deletes the file. A file left
   with `locked: true` makes the next export idle forever: that was the 2026-12-04 trap.
3. The Node pipeline `Luna/jake <task>` (its own node in `Luna/tools/node`) does stage 2 (assets), 3 (C# to JS,
   `report@code:build` ~25 s) and 4 (`LunaTemp/stage4/develop`). `jake -T` lists the tasks; `project:build` runs all of
   them, and with `$UNITY` set to a Unity command line it launches stage 1 itself and waits for the file to go.

So: `UNITY="<Unity> -batchmode -projectPath <project> -executeMethod LunaCLI.Export -logFile <log>"
TARGET_PLATFORM=develop PROJECT_PATH=<project> Luna/jake project:build`. `tools/luna-build.sh` does it on the APFS
clone (the editor keeps the real project open), copies `stage4/develop` back and publishes the review page: about
3 minutes. The Claude skill `luna-build` (`.claude/skills/`) says when to use it. Auth comes from the stored
Playworks login ("Authorized using stored user info"); `LunaTemp/PROJECTID` is copied to the clone so diagnostics
land on the same project.

## Facts found 2026-12-10

- **Textures**: every texture is capped by luna.json `assets.rules.texture.default` (512, `quantSize` colour
  quantisation) and its size is rounded **down to powers of two** (928x308 became 512x128). Big or smooth pictures: store
  them at power-of-two sizes and add an override (`"name": "*GateBarrier"` matches any asset whose path contains it,
  `^` = regex), `compression: none`. The importer's own max size still applies (the hand's meta said 256).
- **UGUI Outline and Shadow are dropped** in Luna: text outlines must be baked into pictures (`UI/HoldToShoot.png`,
  `UI/GateLabel_x*.png`).
- **Upload without the window**: `TARGET_PLATFORM=playground PROJECT_PATH=<clone> Luna/jake project:deploy` builds
  `stage4/create-hub/<creativeName>_build.zip` and posts it, but `postPackage` throws unless luna.json has an
  `applicationID` (an App made on Playworks). `jake package:upload` alone puts the zip on Luna's S3 and prints its URL.
- **A texture without alpha ships as a JPEG**: an 8x1 palette came out blended (red #ed3345 became #a45769). Keep an
  alpha channel on small colour tables (Palette_Tower.png.meta), a luna.json override does not change the format.
- **Shader code Luna cannot convert is dropped silently** (soldiers drew magenta): `step(a, b) * step(c, d)` broke it,
  plain arithmetic works. Check every shader change in a Luna build.
- **Double-sided meshes get striped in Luna**: its mesh export merges vertices at the same spot (`linkCloseVertices`),
  so a leaf's front and back faces share normals and shade in stripes. Mesh override `"name": "*Leaf"` with
  `linkCloseVertices: false` fixed the palms.
- Colour space is Linear: colours picked from the game's screen must go through `Color.linear` before vertex colours
  or shader constants, or they come out pale.
- A new texture imported as Sprite defaults to **Multiple**: set `spriteImportMode = Single` or `LoadAssetAtPath<Sprite>` is null.
- **Shadow distance comes from Unity's quality levels, not the URP asset**: WebGL's level said 40 m, so no prop cast a
  shadow on the lane (45-68 m from the camera). `GameSceneBuilder` now sets every level to 76 m, 1 cascade, hard shadows.
- **Luna's C# compiler output is shared between clones** (`Luna/pipeline/templates/LunaCompiler/bin/UnityScriptsCompiler.js`):
  two builds at once can ship each other's code. Grep a symbol of yours in `stage4/develop/js` before trusting a build.
- **Scripted finger in Chrome (puppeteer)**: Luna takes the mouse only where it is first pressed (moves and re-presses while
  recording change nothing), and headless Chrome's mouse never reaches it. Touch events work (`/tmp/mcvid/rec_touch.mjs`,
  `page.touchscreen`), but the touch x is read in CSS pixels so the cannon's reach is about half the screen; for the
  pipe, press at x 0.85 first with the headed `rec.mjs`.

## Traps met on 2026-12-04

- **A scene copied into the project while the editor has it open** is reloaded the instant it is imported, before
  the new materials / assets of the same copy are imported: the loaded scene keeps "missing" references and the
  Luna build exports them as null (black screen, console: `Material not found in registry`, null `_soldier`).
  Copy the assets first and the scene ten seconds later. `touch` does not help (same content hash, no reimport).
- **`LunaCLI.Export`** alone idles: it needs the instruction file `Assets/.export-assets` first (see "Building without
  the window"). Solved 2026-12-05.
- The playable's dev server page (port 8100) may throw `Cannot read properties of undefined (reading
  'StartupScene')` once or twice while the engine scripts are still loading; it recovers by itself.
- 2026-12-09: on a freshly made clone, stage 1 (`LunaCLI.Export`) runs well over 10 minutes (full import first): give
  `tools/luna-build.sh` a 30-60 min timeout then, or a killed run looks like a hang.
