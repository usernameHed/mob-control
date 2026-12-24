# Testing in Unity: lessons learnt by trial and error

Read before testing or checking a change in a Unity project. Add a line when you learn something new (see README.md).

## Where to test
- Never test in the user's open editor when it can be avoided: test in a throwaway copy (a temp folder with only the
  plugin or package under test, Library kept between runs to save import time). Their layout, scenes and EditorPrefs stay
  untouched. EditorPrefs are per user, not per project: a test that changes one changes it for the user too.
- Never write a scene file that is open in the user's editor: Unity overwrites it, or asks to reload and loses their work.
  Change scenes in a copy, or at runtime from a script, or let the user save first.
- Prefer `-batchmode -nographics` runs: no window on the user's screen, no focus stolen. Use a window only when the test
  needs one (GUI, Play mode rendering), and close it when done.
- A copy made from an empty folder gets Unity's default settings, not the project's:
  - `activeInputHandler: 0` with the Input System package installed: opened with a window, it shows an "Input System
    native platform backend not enabled" popup on the user's screen. Set `activeInputHandler: 2` in
    `ProjectSettings/ProjectSettings.asset` before any windowed run.
  - No render pipeline asset: every URP material renders pink. A picture taken there says nothing about colours.
- Check which Unity versions are installed before planning a test on one (`ls` the Hub's Editor folder).
  To add one from a script: the Hub app's `-- --headless install` is refused by the newer Hub ("not supported"); use the standalone Unity CLI (`unity install <version> -c <changeset> -a arm64 --no-cm --non-interactive`, `--dry-run` first). The changeset is in the `unityhub://<version>/<changeset>` link of the release archive.
- A compile error in a windowed copy leaves Unity waiting with a dialog: always check the log for `error CS` and kill a
  run that does not exit.

## Play mode from a script
- Entering Play mode reloads the scripts: a callback set before it is gone after it. Keep the test's state in
  `SessionState` and hook it again from an `[InitializeOnLoad]` static constructor.
- A windowed editor in the background may not advance Play mode at all (Time.frameCount stays at 2). Pause and call
  `EditorApplication.Step()` each editor update, and `Camera.Render()` the cameras, to move it on by hand.
- To see the Game view without the screen: render the camera into a RenderTexture, ReadPixels, save a PNG. UI Toolkit
  overlays are not in it.
- Log a mark from inside the game (`Debug.Log("TEST> ...")`) and grep the log file: the simplest way to know what ran.
- A Play mode test in a batch editor still plays the game's sound through the user's speakers: mute at the start of the
  test (`AudioListener.volume = 0`, and the FMOD master bus `RuntimeManager.GetBus("bus:/").setVolume(0)` once the banks
  are loaded), or the user hears the game while working.
- An automated run of a game: do not steer the character to its goals (it gets stuck for hours). Teleport it onto the real
  triggers, hold it there a moment, with its velocity at zero, and let the scene's own events fire; log apart the steps
  that had to be called by code. A trigger that does not answer is often in an object switched off until the player
  arrives: look for what calls SetActive on it, and go through that first. Speed up time only in cutscenes.
- Overlay canvases are not in a camera's RenderTexture: for a screenshot with the UI, switch them to ScreenSpaceCamera on
  that camera for the render, then back.

## Crashes and hangs
- A crash leaves a report in `~/Library/Logs/DiagnosticReports/Unity-<date>.ips` on a Mac: read the triggered thread's
  frames. "Thread stack size exceeded" with only a few managed frames is still a stack overflow: look for a method calling
  itself (a find-and-replace can turn a line into a call to its own method).
- Reproduce a crash in the copy, then bisect with log marks at each step: the last mark printed is just before the crash.
  Copy the user's real data (a baked file, the scene) into the copy when the bug needs it.
- Tell the user what crashed, why, and that unsaved scene changes may be lost.

## Editor UI (IMGUI and UI Toolkit)
- IMGUI draws each event twice (Layout, then Repaint). Anything that decides how many controls are drawn (a table's rows,
  a foldout open) must be worked out on Layout only and reused on the other events, or Unity throws "Getting control N's
  position in a group with only N controls". In UI Toolkit, an IMGUIContainer's layout and repaint can be far apart:
  another window (the inspector) may change the state in between.
- A foldout or button that changes what is drawn should call `GUIUtility.ExitGUI()` after the change.
- Overlays API changes between Unity versions (`DockAt` is gone in 6.6): check by reflection, and never retry a docking
  call in a loop (it duplicated an overlay dozens of times). Do nothing while the user drags (the pointer is captured).

## Drawing in the Scene and Game views
- One mesh drawn once beats thousands of `Handles` calls: build a mesh (fills and lines in two submeshes) and rebuild it
  only when what it shows changes. Hundreds of Handles calls a repaint made the Scene view lag.
- With URP's render graph (Unity 6), drawing after the camera (`RenderPipelineManager.endCameraRendering` with
  `Graphics.DrawMeshNow` or GL) does not show in the Game view. Use a GameObject with a MeshRenderer and a material.
- Lines one pixel wide vanish when zoomed out: add faint filled faces so the shape still reads from far.
- `Handles.Label` is drawn in call order: a label drawn before other meshes ends up under them. Queue labels and draw
  them last.
- In builds, `Shader.Find` only finds shaders some material or the Always Included list uses.

## Performance
- The user notices lag of a few milliseconds a frame in the editor. Measure before guessing (Stopwatch around each step,
  logged once), then cache: work out once, keep until something changes.
- Unity's job compiler compiles in the background at first: in editor tools mark jobs to compile synchronously, or the
  first runs use slow managed code.
- Keep compiled job loops free of per-item allocations; reuse lists and arrays between frames.

## Reporting
- Say what was tested, where (the copy or the user's editor), and what was not (looked at on screen or not).

## Compile checks "as a buyer gets it"
- Check a plugin by compiling it alone in a throwaway project that has only its folder and the packages it declares. Compiling inside the big project hides missing dependencies.
- Compile on the oldest, a middle and the newest supported Unity version. API changes break one end or the other (6000.0 lacks `EntityId`; 6000.6 makes `GetInstanceID` and similar calls errors).
- Count only `error CS` / `warning CS` lines under `Assets/`, without duplicates, and aim for 0 / 0. Also count the DLLs in `Library/ScriptAssemblies`: "0 errors" can just mean that a compile never ran.
- The compiler stops at the first broken assembly. Errors on one version can hide more errors in the assemblies after it, so fix and compile again until clean.
- Package versions differ per Unity version (Test Framework 1.4.6 + uGUI 2.0.0 on 6000.0; 1.8.0 + 2.6.0 on 6000.3 and newer). A throwaway manifest must choose per version.
- On Unity 6, TextMesh Pro is inside `com.unity.ugui` 2.x: add uGUI, not a separate TMP package.
- An asmdef reference to a missing GUID is silently skipped (no error). Remove such references anyway, so a buyer's project does not point at GUIDs it does not have.
- Test every optional-dependency profile on its own: without the package, and with it plus its define. The "with" profile shows the dependency's own warnings: separate those from yours.
- Several batch Unity instances can run in parallel (3 at a time worked) to check a matrix of versions x OS. Each throwaway project takes about 1 GB: delete them, and check free disk space first.
- `/tmp` is wiped on restart. Keep the scripts and the recipe of a check in the repository, never only in /tmp.
- A throwaway script that calls a plugin's editor code (`-executeMethod` in a copy) needs its own Editor-only asmdef that references the plugin's editor assembly: scripts outside an asmdef cannot see an asmdef's code (CS0246).

## Windows checks from a Mac
- `UNITY_EDITOR_OSX` / `UNITY_EDITOR_WIN` come from the editor's OS, not the build target. To compile "as Windows" on a Mac, rename `UNITY_EDITOR_OSX` in the copied sources and add `-define:UNITY_EDITOR_WIN` in a `csc.rsp` beside every asmdef and in `Assets/`.
- Keep every PowerShell script as a C# constant. Pull the constants out, fill them with awkward values (spaces, accents, `'`, `&`, `$`, `%`, `^`, backticks), and parse them with `pwsh`. Walk the syntax tree for operators Windows PowerShell 5.1 lacks (`?:`, `&&`, `||`, `??`).
- To know how Unity's Mono behaves on Windows (environment variable case, process arguments, stdin encoding), decompile its Windows class library (`unityjit-win32/System.dll`) instead of guessing.
- Say plainly what was only compiled or parsed and what was really run on a PC. Keep a short manual checklist for a real PC: a user or folder name with a space and an accent, 125/150% scaling, two screens.

## Import tests
- Test the built package in a fresh project per version and per pipeline (Unity's URP template for URP): `-createProject`, then import.
- After the import: add TMP Essential Resources (as Unity asks a buyer to), reopen, run the shipped EditMode + PlayMode tests and the README's code. Then import the package again over itself and compare file hashes: nothing should be new or changed.
- For an update, also import the new version over the old one: no file left over or duplicated, and 0 errors.
- Open every demo scene in each version and pipeline. Check for missing scripts and render each scene to catch pink materials.

## Builds and platforms
- A build started from a script can report "Succeeded" while the log holds errors (NullReferenceExceptions from build callbacks). Read the build report's error count, or use `BuildOptions.StrictMode`.
- Make test player builds in batch mode in a throwaway project. An open editor (and a locked Mac) hung on `BuildPlayer`.
- Mobile check without a device: an Android ARM64 APK with IL2CPP; for iOS, generate the Xcode project and run `xcodebuild` unsigned to see that it compiles. Say "never run on a device".
- A WebGL IL2CPP build takes about 25 minutes per Unity version: plan for it, or test one version.
- A WebGL build switches the project's platform, and a tool's build hooks can change ProjectSettings. Switch back, and revert only the settings your own run changed.

## Test runner and tests
- GPU tests are skipped under `-nographics`. Run them once with graphics to really cover them.
- Find demo scenes in tests by name or number, never by build index: index-based references broke when a scene was added.
- Keep test projects and test files outside `Assets` (never imported) and copy them into the throwaway project.
- When code calls an internal Unity API by reflection, add a self-test that checks its signature still exists on every supported version.
- An API used only by a test may be missing on an older version: reach it by reflection, or the tests stop compiling there.
- An intermittent bug that shows only under a driver: write a test that repeats the action about 20 times and checks after each run.

## Windowed test editors and the user's open editor
- Batch mode has no window: inspector drawers compiled in batch were never really seen. Open a throwaway editor with graphics, grab the inspector (`GUIView.GrabPixels`), save the native menus' items as text, and add a kill guard (quit after N minutes).
- Start a windowed test editor hidden (`open -gna Unity.app --args -projectPath ...`). Before restarting it, remove `Temp/UnityLockfile`. Wait for a "ready" file or an `error CS` in its log.
- URP's Scene view does not render while its window is hidden or behind others. A visual URP Scene-view check needs the window in front, once the user is idle.
- Writing new .cs files one by one into the user's open project shows them passing CS0246 errors. Write and compile in /tmp, then copy in once clean.
- Another session's compile error in the user's open editor stops your changes from reloading there. Read its `Editor.log` before concluding anything.
- After an AI agent works in a project, diff `git status` for unrelated asset edits: it once "fixed" a third-party settings asset while answering something else.

## Mac permissions while testing
- With two Unity versions installed, macOS asks again from time to time for Unity's screen-recording permission, and Unity may record only silence from the microphone without asking. Route capture and microphone through a small helper app started with `open`, ad-hoc signed with a fixed identifier, so it keeps its permission across rebuilds.
- Big generated data kept out of git (a 200 MB bake) is missing from a throwaway copy: bake it there once from a batch script and keep the baked result outside `Assets`, so the next plugin sync does not wipe it.
- The editor's log path can be replaced under a running editor (another tool rewrote `Logs/Editor.log`): it then writes to a deleted file. Find the file it really writes with `lsof -p <pid> | grep Editor.log`, or check compiles in your own copy.
- Two sessions using the same scratch folder name wipe each other's checks mid-run: give your throwaway project a name of its own.
- A scene load held with `allowSceneActivation = false` makes every later scene load and unload wait, with no error: if buttons that change scenes stop working, look for a held load nobody will release (a preload started by a scene that was then left). A scene switched on only to be dropped still runs its Awake/Start and can start a new load after your cancel.
- A MonoBehaviour placed in a scene or prefab must sit in a file of its own named after the class: a second class in the same file saves as a reference with no GUID (`m_Script: {fileID: N}`), and the component is silently missing at runtime. Find them with `grep -l "m_Script: {fileID: [0-9-]*}$" *.unity`.
