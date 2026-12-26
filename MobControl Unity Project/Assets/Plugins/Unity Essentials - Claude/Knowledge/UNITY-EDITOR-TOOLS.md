# Making Unity editor tools: lessons learnt by trial and error

Read before writing or changing an editor tool (windows, inspectors, Scene view tools, build hooks). Add a line when you
learn something new (see README.md). Drawing and IMGUI basics are in UNITY-TESTING.md.

## Unity version differences (6000.0 to 6000.6)
- `EntityId` / `GetEntityId()` exist only from 6000.3. `GetInstanceID`, `hierarchyWindowItemOnGUI` (instance id) and `FindObjectsSortMode` give errors or warnings on 6000.6. Use `#if UNITY_6000_3_OR_NEWER` / `UNITY_6000_6_OR_NEWER` branches.
- 6000.6: `AppDomain.GetAssemblies()` raises UAC0005 (name the assemblies you need); `DEVELOPMENT_BUILD` is deprecated, UAC0009 (use `Debug.isDebugBuild`); `FindFirstObjectByType` is obsolete (use `FindAnyObjectByType`).
- Replace `Get/SetScriptingDefineSymbolsForGroup` with `NamedBuildTarget`, and `ExecuteInEditMode` with `ExecuteAlways`.
- 6.3+ adds a script's `[MainToolbarElement]` button hidden: `displayed = true` on the element is not enough. Turn it on once from the plugin (`MainToolbarWindow` found among the EditorWindows, `TryGetOverlay(path, out overlay)`, `overlay.displayed = true`, an EditorPrefs flag so the user's Hide is kept after). Check it with the overlay's `displayed`, not by looking at the screen.
- MainToolbar exists only from 6.3; 6.0-6.2 need the old toolbar code. An asmdef that needs 6.3+ should carry `defineConstraints: UNITY_6000_3_OR_NEWER`, so older versions skip it instead of failing.
- `versionDefines` only detect packages, never an asmdef in Assets. Use them for optional packages (`com.unity.inputsystem`, `com.unity.modules.physics` to a define). For an Assets plugin, use a hook the plugin sets itself.
- Prefer public APIs to reflection on internals: `BuildPlayerWindow.DefaultBuildMethods.GetBuildPlayerOptions` and `EditorWindow.windowFocusChanged` (2023.1+) replace common reflection and polling.

## Exporting a scene to another engine
- `EditorJsonUtility.ToJson` writes references as `instanceID: 0` in batch mode: walk the `SerializedObject` yourself and write your own number per object (`GlobalObjectId`), plus a table of what each number is.
- `Renderer.GetPropertyBlock` is empty while its object is switched off (scripts set the block when it is enabled): turn the object on and wait a frame before reading colors, else everything comes out in the material's default ones.
- A `Gradient` inside a component comes out null from `SerializedProperty` walkers that only know the usual types: handle `SerializedPropertyType.Gradient` (`gradientValue`).
- Compare a few exported objects with a picture taken by Unity itself before exporting all of them.

## Input and runtime pieces in demos
- With only the Input System, `OnMouse*` never runs. Support both inputs with `ENABLE_INPUT_SYSTEM` (plus a versionDefine) and `ENABLE_LEGACY_INPUT_MANAGER`.
- TMP fonts may lack symbols such as ◀ ▶: use a sprite.
- IL2CPP strips methods called only by reflection or by serialized events: generate a `link.xml`, and read prefab overrides too, since they can change the method name.
- On Android, StreamingAssets sits inside the APK: `System.IO` cannot read it, so use `UnityWebRequest`.
- Compute shaders: check every kernel with `IsSupported` (not just `supportsComputeShaders`) and `maxTexture3DSize`. Fall back with the reason logged. Watch the Metal/Vulkan/GLES warnings (uninitialised values, signed div/mod).
- A Resources asset with a generic name can clash with a buyer's: prefix it. Demo scene menus and keys must not load by build index or rewrite the buyer's build list.

## Data safety
- `EditorSceneManager.SaveOpenScenes()` opens a Save As dialog for an untitled scene, in the middle of the user's work: save only scenes that have a file.
- `FileUtil.DeleteFileOrDirectory` does not use the Trash. Delete only what your tool created (check names), never a folder the user picked. Delete a revert flag only after the revert worked.
- Opening a tool must not change the project: no folders created, no PlayerSettings or build-list changes, no rows deleted on open. Do it only when the user presses the button, ask first, and offer Undo.
- Edit-mode previews must put back what they change (before save, Play mode, script reload and quit, with an `AssetModificationProcessor`). Use `MaterialPropertyBlock` so .mat assets are never written. "Enter Play Mode Options" without a scene reload keeps property blocks.
- Don't add Undo steps the user did not make (automatic bakes). Use `Undo.DestroyObjectImmediate` for deletions the user should be able to undo.
- Write data files atomically (`File.Replace`) and read them with `FileShare.Delete`. On Windows a file held by a reader or an antivirus cannot be replaced: retry a few times.
- A file name built from a key: strip `Path.GetInvalidFileNameChars()` plus `<>:"|?*\` yourself. On macOS only `/` is invalid, so a `|` passes there, and `Path.Combine` throws on Windows; called first in `CreateGUI`, that left the whole window undrawn.
- Unity's `Microphone` lists no device at all in a project with Unity audio off (Disable Unity Audio, common with FMOD/Wwise). An editor tool that records the voice must use the OS (winmm `waveIn` on Windows, a small app on macOS).
- A serialized file name can contain `../` or an absolute path: check that it stays in your folder before reading, writing or deleting.
- Keep a backup or output folder out of `Assets` / `Packages` (Unity would import it). `UserSettings/` is per project, per person, and out of git.
- `SerializedProperty.enumValueIndex` is an index, not the enum's value.
- Batch conversions over prefabs: save each prefab before opening the next (or the "Prefab modified" dialog comes up), and run one item per frame with a progress bar.

## Settings and secrets
- EditorPrefs are per machine. Store per-project settings in `UserSettings/<name>.asset`, or key EditorPrefs by the project path.
- Never keep API keys in plain EditorPrefs: any package can read them. Use the macOS Keychain (`security -i`, the key passed on stdin, never as an argument) or Windows DPAPI.
- A `.env` or settings file copied into Resources or StreamingAssets ships secrets in every build. Keep keys editor-only, and never assume `.env` is in `.gitignore`.
- Don't put passwords on the clipboard: clipboard history and sync keep them, and a "clear after 60 s" hook dies on domain reload.
- Copying a picture: put the picture itself on the clipboard (macOS: PNG and TIFF data through `NSPasteboardItem`; Windows: a bitmap and `PNG`), not its file: a file pastes only in the Finder and a few apps. Offer the file as a second entry.
- Saving a picture: read its first bytes, never trust its name (a JPEG often arrives called .png, or without extension), and convert it to what the save panel says.

## Performance
- Nothing heavy on every repaint or Layout event: no disk reads, `AssetDatabase.FindAssets`, `Directory.GetFiles`, file parsing, `new SerializedObject`, GUIStyle or Texture2D creation.
- Cache failures too: a missing file read and warned about on every repaint is as slow as a success. Remember "not found" until something changes.
- A singleton asset that doesn't exist yet must not make every edit scan all `.asset` files: `FindAssets("t:Type")` once, remember "none" until the next import.
- A check called from many places per repaint (gizmo, Hierarchy row, inspector, panel): compute it once per change.
- Cap Scene-view repaints during long jobs (about 10/s). Set `wantsMouseMove` only where needed (never the Scene view), and repaint on mouse move only over the control.
- Poll with `EditorApplication.update` (throttled), never an async loop or `Task.Wait()` on the main thread.
- A GUI change in an inspector must not re-apply heavy project settings: apply on a real value change, or when a button is pressed.
- Don't change a shared style such as `GUIStyle.none`: copy it. Changing it globally broke other tools and the light skin.
- Release temporary resources: `targetTexture = null` before `ReleaseTemporary`; destroy snapshot textures; one reused Mesh instead of one per repaint; cap caches kept in Library.
- `Debug.DrawLine` from editor events piles up between frames: draw at Repaint with Handles.
- Rebuild only what changed in a long UI Toolkit list (new blocks only). Decode GIFs and large media off the main thread.

## Scene view and inspector behaviour
- Take clicks in `SceneView.beforeSceneGui`: otherwise Unity's tools and handles (a full-screen Rect handle) get them first.
- Use `EditorGUI.actionKey` (Cmd on macOS, Ctrl elsewhere) for "add to selection".
- For the pixel under the mouse, use `HandleUtility.GUIPointToScreenPixelCoordinate`: hand-made offsets break when the toolbar size changes in Unity 6.
- `HandleUtility.PickGameObject` does not return UI in drawing order: sort by sorting layer, order, canvas order and `Graphic.depth`.
- Never add components or change the user's objects to test something (it marks the scene dirty). Draw the graphic's own mesh alone instead; put everything back in `finally`.
- `Canvas.ForceUpdateCanvases()` from a Scene-view snapshot rebuilt the canvas at the Scene view's size: avoid it.
- Materials made by an editor tool are lost after a compile: recreate them when missing (`HideAndDontSave`). A custom "is null" check can miss Unity's own null.
- `List.Sort` is not stable: give menus a full order (name, then parameter count, then types), or items swap between runs.
- A `[CustomEditor(typeof(Object), isFallback)]` for every Object competes with other inspector packages: don't ship one you don't need.
- A popup window survives a script reload without its callbacks (dead buttons): close it on reload. Remove anonymous event handlers on reload, or they pile up.
- A window shown without taking the keyboard needs `ShowPopupWithMode` (internal). Keep a fallback to `ShowPopup` and give the focus back.
- Placing a window: use the main window's position too, not only its size, or it lands on the wrong screen.

## Running processes (macOS / Windows)
- Never paste file or folder names into bash, .bat or osascript strings: `$()`, backticks, `"` or `&` run commands. Pass arguments with `ArgumentList`, or write a `.command` / `.cmd` file and `open` it.
- osascript `do script` to Terminal triggers macOS's "Unity wants to control Terminal" prompt and returns at once. A `.command` file opened with `open` avoids both.
- Windows: `Process.Start("CMD.exe", cmd)` without `/C` opens an interactive shell, and `WaitForExit` freezes the editor. Use `/C`, a timeout, and no `pause`.
- Unity's Mono keeps the environment case-sensitive on Windows: setting `PATH` leaves Windows' `Path` beside it. Set the existing key, and expand `REG_EXPAND_SZ` (`%VAR%`) entries read from the registry.
- npm's `.cmd` shims re-parse `%` and `^` through `call`: read the shim and run `node cli.js` directly. Use `cmd /d /v:off` (no `!` expansion). Never pass `/`-style paths to `move` or `copy` (read as switches).
- A quoted PATH entry makes `Path.Combine` throw: strip the quotes. Path checks on Windows ignore case and accept both slashes.
- PowerShell: an AllSigned policy overrides `-File -ExecutionPolicy Bypass`, so use `-EncodedCommand`. `irm ... | iex` never returns an error code: check the result on disk. An installer's `exit 1` inside `iex` closes the whole window.
- Mono writes a child's stdin in the console code page (UTF-8 with BOM under Windows' "UTF-8 worldwide" setting): write UTF-8 without BOM and strip BOMs on both sides.
- Windows: `StorageFile.GetFileFromPathAsync` refuses `/`; control characters break toast XML; for screen capture, make the process per-monitor DPI aware and capture the screen under the mouse.
- Don't change process-wide settings such as `LANG` / `LC_ALL` for the whole editor: it silently affects other tools.
- Forcing WebGL 2 only (OpenGLES3, default graphics APIs off) removes WebGPU on Unity 6.
- Downloaded tools run by the editor need a checksum. Helper binaries built at runtime need a saved SHA-256 check before reuse.
- A file downloaded for several buttons (preview, Show in Finder, Copy): share one download per file. Each button starting its own sent a dozen copies of a large video at once, splitting the bandwidth so none ever finished.
- `HttpClient.Timeout` can cut a big download in the middle: use a client with no overall timeout for files, and stop only when no byte arrives for a minute.
- Opening a Claude Code conversation in VS Code (vscode://anthropic.claude-code/open?session=ID): the link goes to the VS Code window in front, and the session only opens in a window on the folder it was started in. Open that folder first (Code.exe by its full path: Unity's PATH may lack `code`) and wait several seconds before the link.
- A full-screen popup (EditorWindow.ShowPopup) on macOS is pushed below the menu bar, but `position` keeps saying the place asked for until a later frame (setting it again reads back the old value too): content aligned with `position` jumps on show. Read the real NSWindow frame (Objective-C runtime) right after ShowPopup and use it until `position` catches up.
- `HandleUtility.PickGameObject` / `PlaceObject` from `SceneView.duringSceneGui` in a Layout pass you asked for (Repaint) asserts 'm_InsideContext' (console errors): call them on a mouse event; to pick when the mouse leaves, set `wantsMouseEnterLeaveWindow` and pick on `EventType.MouseLeaveWindow`.
- To see a UI Toolkit panel without opening any window: `-batchmode` without `-nographics`, a `PanelSettings` with a `targetTexture` and an empty `ThemeStyleSheet` on a `UIDocument`, the editor look added with `EditorGUIUtility.Load("StyleSheets/Generated/DefaultCommonDark.uss.asset")`, then each update call `UIElementsRuntimeUtility.UpdatePanels` and `RenderOffscreenPanels` (internal, by reflection) for about 40 frames and read the texture. An empty label in a Foldout's Toggle still takes half the line: `.unity-toggle__input { flex-grow: 0 }` before adding your own header to it.
- A real web page inside an editor tab on macOS (Unity has no web view any more): a small native bundle adds a `WKWebView` to the `contentView` of the NSWindow the tab is in, placed with `GUIUtility.GUIToScreenRect`. It runs at full speed, takes mouse and keys, and lives through a script reload. Take it out of the window when the tab is not the `actualView` of its host, or it stays drawn over the others.
- A rebuilt native macOS `.bundle` is taken only after Unity restarts. Without a restart: give it a new file name AND a new GUID in its
  `.meta` (a new name with the old GUID gives DllNotFoundException, logged at each editor update if a window calls it there).
- `OnGUI` of an `[ExecuteAlways]` component gets clicks in the Game view out of Play mode: enough for a scene of buttons, no package needed.
- Emptying a project (assets, packages, render pipeline, ProjectSettings) while its editor is open works: files swapped at once on disk, then a refresh. The old scene stays open in memory without a file: open the new one from a script. Rehearse in a copy first (`cp -cR`, free on APFS).
- A window of yours in the menu "Add Tab" (right click on a tab): no public way. The internal event `HostView.populateDefaultMenuItems` (`Action<GenericMenu, EditorWindow>`) is called when the menu is built: add `"Add Tab/Name"` there, which calls `AddTabToHere(type)` on the `m_Parent` of the window. Not the `pane_types` of the editor mode: it matches by the end of class names, takes the wrong window or empties the list.
