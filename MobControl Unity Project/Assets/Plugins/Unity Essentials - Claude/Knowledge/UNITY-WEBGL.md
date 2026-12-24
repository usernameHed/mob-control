# WebGL builds, small and smooth: lessons learnt by trial and error

One game went from 49.7 MB to under 19 MB, and from 1,300 draws a frame to under 300, with the same look (Unity 6000.6, URP, IL2CPP).

## Measure first
- Weigh what is packed with the BuildReport (`packedAssets`: bytes per asset and per type), and the code with a build that keeps its function
  names (`--profiling-funcs`): bytes per class and per engine part. The names add about 25% to the wasm file: never ship that build.
- Brotli hides a lot: an uncompressed white texture or a long JSON weighs little on the network. Compare compressed sizes.
- A hidden (headless) Chrome shows even an empty page at 20-30 fps: its fps mean nothing. Measure the milliseconds of script per frame,
  the draws and the triangles by wrapping `requestAnimationFrame` and the WebGL draw functions.
- Do not guess what is drawn: log the visible renderers grouped by mesh + materials, the most repeated first. One line often explains
  half of the draws. `UnityStats` is frozen in batch mode.
- A test script inside the build shows up in the profile too: take its cost out before drawing conclusions.

## Frame rate
- `Application.targetFrameRate = 60` on WebGL replaces the browser's own frame clock by a timer: uneven, lost frames. Use -1.
- With the SRP batcher each copy is still one draw. For many copies of a mesh: "Enable GPU Instancing" on the material AND a property block on
  each renderer (any value, even one no shader reads): URP then draws them together. Works for sprites too: give each kind its own
  sorting order or they are mixed by distance and nothing groups. A material changed at run time (characters) must stay out of it.
- A mesh with more materials than parts is drawn again for each one more: look for the same material twice.
- Soft body / deform components work off screen too: put them to sleep when not visible or very small.
- Lower the Maximum Allowed Timestep (0.1): one slow frame otherwise brings a burst of physics steps, so more slow frames.
- WebGL's depth is less precise than on desktop: two passes on the same surface (an outline) can flicker in black streaks. `Offset -2, -2`.

## Size: the code
- Even with stripping on High, Unity keeps every MonoBehaviour of every assembly, with all it calls. The linker option
  `--unity-root-strategy=TypesInScenes` (diagnostic switch `VMUnityLinkerAdditionalArgs`, by reflection) keeps only the ones in scenes and
  prefabs. Test the whole game after: AddComponent by name and JSON types need a `link.xml` line.
- `required="false"` in `link.xml`: kept only if something uses it. Many plugins ship a `link.xml` that keeps everything.
- `UnityEngine.TestTools.Coverage` in a full play test says which functions really ran. On a big code base it was one in six.
- Unused engine modules go in the package manifest (`com.unity.modules.*`): AI, terrain, cloth, vehicles, video, VR, web requests...

## Size: the assets
- Everything under any `Resources` folder ships. So does what a settings asset points to, even for another platform: the default render
  pipeline of GraphicsSettings and every quality level bring their shaders and textures. Point the default to the one the web uses, and put
  `#if !UNITY_WEBGL || UNITY_EDITOR` around the field that holds the desktop one.
- A texture whose sides are not multiples of 4 is not compressed at all: change its maximum size, not only its format.
- One sprite atlas with only the sprites used. `sprite.texture.name` is then the atlas's name: compare `sprite.name`.
- Meshes: simplify by the size really seen on screen during a play test. Mesh compression visibly breaks very small meshes.
- A font asset with only the characters used; a dynamic font asset ships its whole source font.

## Offline
- A Content-Security-Policy meta tag in the page's template (`connect-src 'self' blob: data:`) blocks what would still try to go out, and says it in the console.

## A hidden test browser that lies
- Without a frame limit (`--disable-frame-rate-limit`) the page fills the graphics queue: shader compiles then look like they take seconds. Same build
  with the normal frame clock: under half a second in a whole game. Judge loading time and freezes with the frame limit on.
- Two hidden browsers on the same debugging port wait for each other for ever: give each run its own port.

## Drawing less
- Things behind a big round object: put a few balls inside it, and hide every renderer whose own ball is entirely in the shadow cone of one of them. A few
  hundred tests a frame, no occlusion baking, works with moving cameras.
- `WEBGL_provoking_vertex` with the FIRST vertex convention: Safari and Metal otherwise rewrite index buffers.
- A camera that clears to the default skybox draws it even when the game has its own sky in front: clear to a colour.

## Unused code and assets, out of the project itself
- Follow the code with the compiler (Roslyn), from the scripts on assets. Names are links too: UnityEvents, animation events, `Invoke("X")`,
  `GetField("_x")`, behaviour trees in XML. Missing one of these compiles, then fails in play: play the whole game after.
- Fields kept in prefabs after their variable is gone still hold assets: save the prefabs again (`ForceReserializeAssets`), then look for unused assets.
- Nothing points to a sprite atlas, a preset or `link.xml`: a search for unused assets deletes them. Protect them.
- Keep a copy of `Library/Bee/artifacts/*/*.rsp` from before: the next compile replaces them.
