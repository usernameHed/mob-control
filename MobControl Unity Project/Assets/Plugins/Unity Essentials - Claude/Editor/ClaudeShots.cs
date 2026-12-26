using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A screenshot of the Claude window on request, so the window's look can be checked from outside Unity (Claude
    /// iterating on its own UI). Write "420x700" (the size wanted) to
    /// Library/UnityEssentials.Claude/shot.request: a test window of its own opens at that size (the user's docked window
    /// is never moved; the test window closes a minute after the last request) and shot.rect (where it is on screen)
    /// is written a moment later, for macOS' screencapture. An empty
    /// refresh.request there reimports and recompiles, so the whole loop runs with Unity in the background.
    /// </summary>
    [InitializeOnLoad]
    internal static class ClaudeShots
    {
        private static readonly string Folder = ClaudePaths.Root;
        private static readonly string Request = Path.Combine(Folder, "shot.request");
        // "refresh.request": reimport and recompile now, without Unity in front (it only does so on focus by itself)
        private static readonly string RefreshRequest = Path.Combine(Folder, "refresh.request");
        // "tests.request" holding an assembly name: its [Test] methods run here, results in tests.result (Claude checks
        // its edit-mode tests from outside, without driving the Test Runner window)
        private static readonly string TestsRequest = Path.Combine(Folder, "tests.request");
        // "profile.request" holding a number of seconds: the editor itself recorded by the Profiler that long (its state
        // put back after), then a summary in profile.result: frame times, the samples costing most, what allocates
        private static readonly string ProfileRequest = Path.Combine(Folder, "profile.request");
        // "draw.request": a drawing made without a hand, to check what DrawingReader understands of it. One stroke per line,
        // "<r>,<g>,<b> x,y x,y ..." in screen points; a first line "unity" puts the editor's main window in front of the
        // capture (taken by its window number, so Unity may sit behind other apps or on another Space; "unity <png>" uses
        // that capture of the main window instead, for when Stage Manager has shrunk it to a thumbnail). The note's path
        // and summary go to draw.result; "<size> drawing" then shows that drawing in the test window's box
        private static readonly string DrawRequest = Path.Combine(Folder, "draw.request");
        // "edit.request": scene changes made inside the editor, so Unity never asks to reload a scene edited on disk. One
        // change per line, tab-separated: "<object path>\t<component type>\t<property path>\t<value>" (an asset path for a
        // reference, e.g. "Cylinder\tMeshRenderer\tm_Materials.Array.data[0]\tPackages/.../Metal_Black.mat"; "GameObject"
        // as the component for the object itself, e.g. "Cube\tGameObject\tm_IsActive\tfalse"). The open
        // scenes are saved first (unsaved work kept), then after the changes; one line per change in edit.result
        private static readonly string EditRequest = Path.Combine(Folder, "edit.request");
        // "menu.request" holding a menu path ("Tools/..."): runs that menu item as a click would, the open scenes saved
        // before and after; "ok" or the error in menu.result
        private static readonly string MenuRequest = Path.Combine(Folder, "menu.request");
        // "profileload.request" holding "<file .raw> [filter words]": a recording made elsewhere (a development build run
        // with -profiler-log-file) loaded into the Profiler and summed up in profile.result, as profile.request does
        private static readonly string ProfileLoadRequest = Path.Combine(Folder, "profileload.request");
        // "play.request" holding "<warm-up seconds> <profiled seconds> [filter words]": enters Play mode, waits, writes a profile.request
        // for the time asked and a capture of the Game view (game.png), then leaves Play mode. The state lives in
        // SessionState: entering Play reloads the scripts
        private static readonly string PlayRequest = Path.Combine(Folder, "play.request");
        private static ScreenDrawWindow.Saved s_lastDrawing;
        private static double s_profileUntil = -1;
        private static bool s_profilerWasOn, s_profilerWasEditor;
        private static string[] s_profileFilter = new string[0];
        private static double s_nextCheck, s_shootAt = -1, s_closeAt = -1;
        private static EditorWindow s_target; // the window shot: the Claude test window, or the Scene view ("scene")
        private const double IDLE_CLOSE = 60; // the test window goes once the tests stop asking

        static ClaudeShots()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (s_shootAt >= 0)
            {
                if (now >= s_shootAt)
                {
                    Shoot();
                }
                return;
            }
            if (now < s_nextCheck)
            {
                return;
            }
            s_nextCheck = now + 0.5;
            PlayTick(now); // after the throttle: a file looked for twice a second, not on every editor frame
            if (s_closeAt >= 0 && now >= s_closeAt)
            {
                s_closeAt = -1;
                ClaudeChatWindow.ForShots().Close();
            }
            if (s_profileUntil >= 0)
            {
                if (now >= s_profileUntil)
                {
                    FinishProfile();
                }
                return;
            }
            if (File.Exists(ProfileRequest))
            {
                string[] words = File.ReadAllText(ProfileRequest).Trim().Split(' ');
                float.TryParse(words[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds);
                s_profileFilter = words.Skip(1).ToArray();
                File.Delete(ProfileRequest);
                s_profilerWasOn = UnityEditorInternal.ProfilerDriver.enabled;
                s_profilerWasEditor = UnityEditorInternal.ProfilerDriver.profileEditor;
                UnityEditorInternal.ProfilerDriver.ClearAllFrames();
                UnityEditorInternal.ProfilerDriver.profileEditor = true;
                UnityEditorInternal.ProfilerDriver.enabled = true;
                s_profileUntil = now + Mathf.Clamp(seconds, 1f, 30f);
                return;
            }
            if (File.Exists(DrawRequest))
            {
                string[] lines = File.ReadAllLines(DrawRequest);
                File.Delete(DrawRequest);
                File.WriteAllText(Path.Combine(Folder, "draw.result"), Draw(lines));
                return;
            }
            if (File.Exists(TestsRequest))
            {
                string assembly = File.ReadAllText(TestsRequest).Trim();
                File.Delete(TestsRequest);
                File.WriteAllText(Path.Combine(Folder, "tests.result"), RunTests(assembly));
                return;
            }
            if (File.Exists(ProfileLoadRequest))
            {
                string[] words = File.ReadAllText(ProfileLoadRequest).Trim().Split(' ');
                File.Delete(ProfileLoadRequest);
                s_profilerWasOn = UnityEditorInternal.ProfilerDriver.enabled;
                s_profilerWasEditor = UnityEditorInternal.ProfilerDriver.profileEditor;
                UnityEditorInternal.ProfilerDriver.LoadProfile(words[0], false);
                s_profileFilter = words.Skip(1).ToArray();
                FinishProfile();
                return;
            }
            if (File.Exists(MenuRequest))
            {
                string menu = File.ReadAllText(MenuRequest).Trim();
                File.Delete(MenuRequest);
                UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
                bool ran = EditorApplication.ExecuteMenuItem(menu);
                UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
                File.WriteAllText(Path.Combine(Folder, "menu.result"), ran ? "ok" : $"error: no menu item '{menu}'");
                return;
            }
            if (File.Exists(EditRequest))
            {
                string[] lines = File.ReadAllLines(EditRequest);
                File.Delete(EditRequest);
                File.WriteAllText(Path.Combine(Folder, "edit.result"), EditScene(lines));
                return;
            }
            if (File.Exists(RefreshRequest))
            {
                File.Delete(RefreshRequest);
                AssetDatabase.Refresh();
                return;
            }
            if (!File.Exists(Request))
            {
                return;
            }

            // "560x760", "560x760 up600" (scrolled that far above the bottom), "560x760 media" (the last picture big) or
            // "560x760 kept" (a message kept for when Claude is done) "560x760 new" (the "+" pressed) "560x760 paste" (Cmd+V) or "560x760 shiftenter"
            string[] parts = File.ReadAllText(Request).Trim().Split(' ');
            // "framedebugger [event]": Play, then the Frame Debugger on that event, its Output and Details sections open: a
            // picture of one draw without a click (Claude cannot click in Unity)
            if (parts[0] == "framedebugger")
            {
                // a frame of the game: Play first, the request kept until the scene has played a few seconds (balls landed)
                if (!EditorApplication.isPlaying)
                {
                    if (!EditorApplication.isPlayingOrWillChangePlaymode)
                    {
                        EditorApplication.isPlaying = true;
                    }
                    return;
                }
                if (Time.timeSinceLevelLoad < 8f)
                {
                    return;
                }
                // switched on first, the event chosen on a later tick: the debugger lists the frame's events a frame after
                EditorWindow debugger = FrameDebuggerOn(parts.Length > 1 && int.TryParse(parts[1], out int frameEvent) ? frameEvent : -1, out bool ready);
                if (debugger != null && !ready)
                {
                    return;
                }
                File.Delete(Request);
                s_target = debugger;
                s_shootAt = now + 1.5;
                return;
            }
            // "scene": the user's Scene view as it is (never moved or resized), to check the scene tools
            if (parts[0] == "scene")
            {
                File.Delete(Request);
                s_target = SceneView.lastActiveSceneView;
                s_target?.Repaint();
                s_shootAt = now + 1.0;
                return;
            }
            string[] size = parts[0].Split('x');
            File.Delete(Request);
            ClaudeChatWindow window = ClaudeChatWindow.ForShots();
            s_target = null;
            if (size.Length == 2 && float.TryParse(size[0], out float w) && float.TryParse(size[1], out float h))
            {
                Rect r = window.position;
                window.position = new Rect(r.x, r.y, w, h);
            }
            if (parts.Length > 1 && parts[1].StartsWith("up") && float.TryParse(parts[1].Substring(2), out float up))
            {
                window.ScrollUpForShot(up);
            }
            if (parts.Length > 1 && parts[1] == "media")
            {
                window.OpenLastMediaForShot(); // the viewer, on the last picture
            }
            if (parts.Length > 1 && parts[1] == "kept")
            {
                window.ShowKeptForShot(); // a message kept for later, drawn only
            }
            if (parts.Length > 1 && parts[1] == "working")
            {
                window.ShowWhileWorkingForShot(); // messages sent while Claude works, one read, one not yet, drawn only
            }
            if (parts.Length > 1 && parts[1] == "new")
            {
                window.NewConversationForShot(); // "+": a new, empty conversation
            }
            if (parts.Length > 1 && parts[1] == "closenew")
            {
                window.CloseNewForShot(); // the new tab's x
            }
            if (parts.Length > 1 && parts[1] == "paste")
            {
                window.PasteForShot(); // Cmd+V: the clipboard's picture in the box
            }
            if (parts.Length > 1 && parts[1] == "shiftenter")
            {
                window.ShiftEnterForShot(); // a new line in the box
            }
            if (parts.Length > 1 && parts[1] == "projects")
            {
                window.OpenProjectsForShot(); // the project list open
            }
            if (parts.Length > 1 && parts[1] == "type")
            {
                window.TypeForShot("A draft that must survive a recompile"); // words in the box
            }
            if (parts.Length > 1 && (parts[1] == "typelong" || parts[1] == "typeshort" || parts[1] == "typeclear"))
            {
                // the box past 3 lines (buttons on a row under the text), at 2 lines (one row), or empty again
                window.TypeForShot(parts[1] == "typeclear" ? "" : parts[1] == "typeshort" ? "Two lines of question:\nthe buttons stay on the same row." :
                    "Pour les scenes... Si il y en a 2 ou +, alors montre l'enum.\n\nQuand right clic pour le context menu: show a button settings that redirect to the settings.\n\nthe selected game-Object: put a rectangle outline on it.\n\nGreat job so far!");
            }
            if (parts.Length > 1 && parts[1] == "spandrag")
            {
                window.SpanDragForShot(); // a selection dragged over three texts of the last answer
            }
            if (parts.Length > 1 && parts[1] == "selectdown")
            {
                window.SelectAllDownForShot(); // Cmd+A then Down
            }
            if (parts.Length > 1 && parts[1] == "localsend")
            {
                window.LocalQuestionThenReloadForShot(); // a question kept through a reload
            }
            if (parts.Length > 1 && parts[1].StartsWith("file="))
            {
                window.AddFileForShot(parts[1].Substring(5)); // a file into the box, as dropped
            }
            if (parts.Length > 1 && parts[1] == "pinlist")
            {
                window.OpenPinListForShot(); // the pins' list open
            }
            if (parts.Length > 1 && parts[1] == "pinlast")
            {
                window.PinLastAnswerForShot(); // the newest answer pinned
            }
            // "pin=<id or last>:<q or a>:<on or off>": one message pinned or unpinned, as from its menu
            if (parts.Length > 1 && parts[1].StartsWith("pin=") && parts[1].Substring(4).Split(':') is string[] pin && pin.Length == 3)
            {
                window.PinForShot(pin[0], pin[1], pin[2] == "on");
            }
            if (parts.Length > 1 && parts[1] == "drawing" && s_lastDrawing.Picture != null)
            {
                window.AddFileForShot(s_lastDrawing.Picture); // the last test drawing in the box, as the draw button leaves it
                if (s_lastDrawing.Note != null)
                {
                    window.AddFileForShot(s_lastDrawing.Note);
                }
            }
            if (parts.Length > 1 && parts[1] == "boxpic")
            {
                window.OpenBoxPictureForShot(); // the first picture waiting in the box, big
            }
            if (parts.Length > 1 && (parts[1] == "boxdraw" || parts[1] == "boxdrawdone"))
            {
                window.DrawOnBoxPictureForShot(parts[1] == "boxdrawdone"); // a circle drawn on it, or that drawing back in the box
            }
            // "answer:<text>" (the rest of the request): a made-up finished answer, "previewopen": its last preview opened big
            if (parts.Length > 1 && parts[1].StartsWith("answer:"))
            {
                window.AnswerForShot(string.Join(" ", parts.Skip(1)).Substring(7).Replace("\\n", "\n"));
            }
            // "videopeek=<file>" (no spaces in it): that video big, the pointer over its bar at 40% (the gray point and the preview)
            if (parts.Length > 1 && parts[1].StartsWith("videopeek="))
            {
                window.VideoPeekForShot(parts[1].Substring(10));
            }
            // "viewersplit=1|0": the viewer on the top 2/3 (the question box under it) or the whole window, for the next opening
            if (parts.Length > 1 && parts[1].StartsWith("viewersplit="))
            {
                EditorPrefs.SetBool("UnityEssentials.Claude.ViewerSplit", parts[1].EndsWith("1"));
            }
            if (parts.Length > 1 && parts[1] == "previewopen")
            {
                window.OpenFirstPreviewForShot();
            }
            if (parts.Length > 1 && parts[1] == "dropzone")
            {
                window.DropZoneForShot(true); // as while files are dragged over the chat
            }
            if (parts.Length > 1 && parts[1] == "connect")
            {
                window.ConnectForShot(); // the connect page, with the steps' state of this computer
            }
            if (parts.Length > 1 && parts[1] == "setup")
            {
                window.SetupForShot(); // the setup card of an empty chat, with Unity's tools
            }
            if (parts.Length > 1 && parts[1] == "setupapply")
            {
                window.SetupApplyForShot(); // a proposal done: the Apply bar, with Unity's tools
            }
            if (parts.Length > 1 && parts[1] == "knows")
            {
                window.KnowsForShot(); // what Claude knows and can do here
            }
            if (parts.Length > 1 && parts[1] == "usage")
            {
                window.UsageForShot(); // the plan, the model, the effort, the context
            }
            if (parts.Length > 1 && parts[1] == "panes")
            {
                EditorPanes.Begin(ClaudePaths.In("panes.txt"), () => false); // the editor windows "Record an editor window" offers, once
            }
            if (parts.Length > 1 && parts[1] == "recordmenu")
            {
                window.RecordMenuForShot(); // the record button's menu: full screen, Unity window, selection
            }
            if (parts.Length > 1 && parts[1].StartsWith("switch="))
            {
                window.SwitchForShot(parts[1].Substring(7)); // another project ("switch=" the dashboard)
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (parts.Length > 1 && parts[1].StartsWith("talk"))
            {
                // click to talk: "talk-on" drawn listening (no microphone), "talk-start" / "talk-stop" with the real one
                UnityEngine.UIElements.UQueryExtensions.Q<ClaudeTalk>(window.rootVisualElement)?.ForShot(parts[1]);
            }
#endif
            if (parts.Length > 1 && parts[1] == "context")
            {
                Debug.Log("Claude chat test: the editor's state\n" + EditorContext.Snapshot(windows: true));
            }
            window.Repaint();
            s_shootAt = now + 1.5; // time to draw, and for a first load from the dashboard
            if (parts.Length > 1 && parts[1].StartsWith("videopeek="))
            {
                s_shootAt = now + 4.0; // the video prepared, then the preview's own player prepared and moved
            }
            s_closeAt = now + IDLE_CLOSE;
        }

        private const string PLAY_KEY = "ClaudeShots.play", PLAY_START = "ClaudeShots.playStart", PLAY_STAGE = "ClaudeShots.playStage";

        // play.request: enter Play, warm up, profile, capture, leave
        private static void PlayTick(double now)
        {
            if (!EditorApplication.isPlaying && File.Exists(PlayRequest))
            {
                SessionState.SetString(PLAY_KEY, File.ReadAllText(PlayRequest).Trim());
                File.Delete(PlayRequest);
                File.Delete(Path.Combine(Folder, "play.result"));
                SessionState.SetFloat(PLAY_START, -1f);
                SessionState.SetInt(PLAY_STAGE, 0);
                EditorApplication.isPlaying = true;
                return;
            }
            string play = SessionState.GetString(PLAY_KEY, "");
            if (play.Length == 0 || !EditorApplication.isPlaying)
            {
                return;
            }
            string[] words = play.Split(' ');
            float warm = float.Parse(words[0], System.Globalization.CultureInfo.InvariantCulture);
            float seconds = words.Length > 1 ? float.Parse(words[1], System.Globalization.CultureInfo.InvariantCulture) : 3f;
            float start = SessionState.GetFloat(PLAY_START, -1f);
            if (start < 0f)
            {
                SessionState.SetFloat(PLAY_START, (float)now);
                return;
            }
            float t = (float)now - start;
            int stage = SessionState.GetInt(PLAY_STAGE, 0);
            if (stage == 0 && t >= warm)
            {
                // words after the two numbers are the profile's filter, as in profile.request
                string filter = words.Length > 2 ? " " + string.Join(" ", words, 2, words.Length - 2) : "";
                File.WriteAllText(ProfileRequest, seconds.ToString(System.Globalization.CultureInfo.InvariantCulture) + filter);
                ScreenCapture.CaptureScreenshot(Path.Combine(Folder, "game.png"));
                SessionState.SetInt(PLAY_STAGE, 1);
            }
            else if (stage == 1 && t >= warm + seconds + 1.5f && s_profileUntil < 0)
            {
                SessionState.EraseString(PLAY_KEY);
                EditorApplication.isPlaying = false;
                // the end of the whole request, for whoever waits on it (profile.result and game.png are written by then)
                File.WriteAllText(Path.Combine(Folder, "play.result"), "done: profile.result, game.png");
            }
        }

        /// <summary>
        /// Each line of edit.request applied as an inspector change would be (one Undo step each), the scenes saved around them
        /// </summary>
        private static string EditScene(string[] lines)
        {
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            List<string> results = new List<string>();
            foreach (string line in lines.Where(l => l.Trim().Length > 0))
            {
                results.Add(EditLine(line.Split('\t')));
            }
            UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes();
            return (string.Join("\n", results));
        }

        // GameObject.Find skips inactive objects, and switching one back on is a common edit: the path is looked up from
        // the open scenes' roots instead ("Root/Child/Grandchild")
        private static GameObject FindInScenes(string path)
        {
            string[] names = path.Split(new[] { '/' }, 2);
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                foreach (GameObject root in UnityEngine.SceneManagement.SceneManager.GetSceneAt(i).GetRootGameObjects())
                {
                    if (root.name != names[0])
                    {
                        continue;
                    }
                    Transform found = names.Length == 1 ? root.transform : root.transform.Find(names[1]);
                    if (found != null)
                    {
                        return (found.gameObject);
                    }
                }
            }
            return (null);
        }

        private static string EditLine(string[] parts)
        {
            if (parts.Length != 4)
            {
                return ("error: expected object, component, property, value");
            }
            GameObject target = FindInScenes(parts[0]);
            if (target == null)
            {
                return ($"error: no object '{parts[0]}'");
            }
            // "GameObject" edits the object itself (m_IsActive, m_Name), any other name the component of that type
            Object owner = parts[1] == "GameObject" ? target : target.GetComponents<Component>().FirstOrDefault(c => c != null && c.GetType().Name == parts[1]);
            if (owner == null)
            {
                return ($"error: no {parts[1]} on '{parts[0]}'");
            }
            SerializedObject serialized = new SerializedObject(owner);
            SerializedProperty property = serialized.FindProperty(parts[2]);
            if (property == null)
            {
                return ($"error: no property {parts[2]} on {parts[1]}");
            }
            string value = parts[3];
            System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
            switch (property.propertyType)
            {
                case SerializedPropertyType.ObjectReference:
                    Object asset = value == "null" ? null : AssetDatabase.LoadMainAssetAtPath(value);
                    if (asset == null && value != "null")
                    {
                        return ($"error: no asset at {value}");
                    }
                    property.objectReferenceValue = asset;
                    break;
                case SerializedPropertyType.Float:
                    property.floatValue = float.Parse(value, invariant);
                    break;
                case SerializedPropertyType.Integer:
                    property.intValue = int.Parse(value, invariant);
                    break;
                case SerializedPropertyType.Boolean:
                    property.boolValue = bool.Parse(value);
                    break;
                case SerializedPropertyType.String:
                    property.stringValue = value;
                    break;
                case SerializedPropertyType.Enum:
                    property.enumValueIndex = int.Parse(value, invariant);
                    break;
                case SerializedPropertyType.Color:
                    if (!ColorUtility.TryParseHtmlString(value, out Color color))
                    {
                        return ($"error: '{value}' is not a colour (#RRGGBB)");
                    }
                    property.colorValue = color;
                    break;
                case SerializedPropertyType.Vector3:
                    float[] xyz = value.Split(',').Select(v => float.Parse(v, invariant)).ToArray();
                    property.vector3Value = new Vector3(xyz[0], xyz[1], xyz[2]);
                    break;
                default:
                    return ($"error: {property.propertyType} properties are not handled");
            }
            serialized.ApplyModifiedProperties(); // records the Undo step and marks the scene dirty
            return ($"ok: {parts[0]} {parts[1]}.{parts[2]} = {value}");
        }

        /// <summary>
        /// The recording read back frame by frame: the average and worst frame, the samples with the most time of their own
        /// (what actually costs, not what merely contains it) and the most memory allocated, summed over the frames
        /// </summary>
        private static void FinishProfile()
        {
            s_profileUntil = -1;
            UnityEditorInternal.ProfilerDriver.enabled = s_profilerWasOn;
            UnityEditorInternal.ProfilerDriver.profileEditor = s_profilerWasEditor;
            int first = UnityEditorInternal.ProfilerDriver.firstFrameIndex, last = UnityEditorInternal.ProfilerDriver.lastFrameIndex;
            System.Collections.Generic.Dictionary<string, double> self = new System.Collections.Generic.Dictionary<string, double>();
            System.Collections.Generic.Dictionary<string, double> alloc = new System.Collections.Generic.Dictionary<string, double>();
            System.Collections.Generic.Dictionary<string, int> calls = new System.Collections.Generic.Dictionary<string, int>();
            int frames = 0, worstFrame = -1;
            double frameSum = 0, frameMax = 0;
            System.Collections.Generic.List<int> children = new System.Collections.Generic.List<int>();
            for (int f = first; f >= 0 && f <= last; f++)
            {
                using (UnityEditor.Profiling.HierarchyFrameDataView view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(f, 0, UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime, false))
                {
                    if (!view.valid)
                    {
                        continue;
                    }
                    frames++;
                    frameSum += view.frameTimeMs;
                    if (view.frameTimeMs > frameMax)
                    {
                        frameMax = view.frameTimeMs;
                        worstFrame = f;
                    }
                    // each sample named with the three above it: what calls it says whose cost it is
                    System.Collections.Generic.Stack<(int id, string path)> stack = new System.Collections.Generic.Stack<(int id, string path)>();
                    stack.Push((view.GetRootItemID(), ""));
                    while (stack.Count > 0)
                    {
                        (int id, string path) = stack.Pop();
                        string name = path;
                        if (id != view.GetRootItemID())
                        {
                            self[name] = (self.TryGetValue(name, out double t) ? t : 0) + view.GetItemColumnDataAsDouble(id, UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime);
                            alloc[name] = (alloc.TryGetValue(name, out double a) ? a : 0) + view.GetItemColumnDataAsDouble(id, UnityEditor.Profiling.HierarchyFrameDataView.columnGcMemory);
                            calls[name] = (calls.TryGetValue(name, out int c) ? c : 0) + (int)view.GetItemColumnDataAsDouble(id, UnityEditor.Profiling.HierarchyFrameDataView.columnCalls);
                        }
                        view.GetItemChildren(id, children);
                        foreach (int child in children)
                        {
                            string[] parts = (path.Length == 0 ? view.GetItemName(child) : path + " > " + view.GetItemName(child)).Split(new[] { " > " }, System.StringSplitOptions.None);
                            stack.Push((child, string.Join(" > ", parts.Skip(System.Math.Max(0, parts.Length - 6)))));
                        }
                    }
                }
            }
            System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>
            {
                $"frames {frames}, average {(frames > 0 ? frameSum / frames : 0):0.00} ms, worst {frameMax:0.00} ms",
                "most time of their own (ms over all frames, calls):",
            };
            lines.AddRange(self.OrderByDescending(kv => kv.Value).Take(25).Select(kv => $"  {kv.Value,9:0.00}  {calls[kv.Key],7}  {kv.Key}"));
            // anything named in the request after the seconds ("10 EditorResources"), however small
            foreach (string word in s_profileFilter)
            {
                lines.Add($"samples with \"{word}\":");
                lines.AddRange(self.Where(kv => kv.Key.Contains(word)).OrderByDescending(kv => calls[kv.Key]).Take(8).Select(kv => $"  {kv.Value,9:0.00}  {calls[kv.Key],7}  {kv.Key}"));
                // the main thread above; jobs and physics also run on worker threads: their samples summed over every thread
                double allThreads = 0;
                for (int f = first; f >= 0 && f <= last; f++)
                {
                    for (int thread = 0; ; thread++)
                    {
                        using (UnityEditor.Profiling.RawFrameDataView raw = UnityEditorInternal.ProfilerDriver.GetRawFrameDataView(f, thread))
                        {
                            if (raw == null || !raw.valid) // null past the last thread
                            {
                                break;
                            }
                            for (int i = 0; i < raw.sampleCount; i++)
                            {
                                string name = raw.GetSampleName(i); // null for some internal samples
                                if (name != null && name.Contains(word))
                                {
                                    allThreads += raw.GetSampleTimeMs(i);
                                }
                            }
                        }
                    }
                }
                lines.Add($"  all threads: {allThreads:0.00} ms over {frames} frames, {(frames > 0 ? allThreads / frames : 0):0.000} ms a frame");
            }
            // the worst frame on its own: a single long freeze is lost in a sum over thousands of frames
            if (worstFrame >= 0)
            {
                using (UnityEditor.Profiling.HierarchyFrameDataView view = UnityEditorInternal.ProfilerDriver.GetHierarchyFrameDataView(worstFrame, 0, UnityEditor.Profiling.HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime, false))
                {
                    System.Collections.Generic.List<(double ms, string path)> items = new System.Collections.Generic.List<(double ms, string path)>();
                    System.Collections.Generic.Stack<(int id, string path)> stack = new System.Collections.Generic.Stack<(int id, string path)>();
                    stack.Push((view.GetRootItemID(), ""));
                    while (stack.Count > 0)
                    {
                        (int id, string path) = stack.Pop();
                        if (id != view.GetRootItemID())
                        {
                            items.Add((view.GetItemColumnDataAsDouble(id, UnityEditor.Profiling.HierarchyFrameDataView.columnSelfTime), path));
                        }
                        view.GetItemChildren(id, children);
                        foreach (int child in children)
                        {
                            stack.Push((child, path.Length == 0 ? view.GetItemName(child) : path + " > " + view.GetItemName(child)));
                        }
                    }
                    lines.Add($"worst frame ({frameMax:0.0} ms), most time of their own:");
                    lines.AddRange(items.OrderByDescending(i => i.ms).Take(10).Select(i => $"  {i.ms,9:0.00}  {i.path}"));
                }
            }
            lines.Add("most memory allocated (KB over all frames):");
            lines.AddRange(alloc.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).Take(12).Select(kv => $"  {kv.Value / 1024,9:0.0}  {kv.Key}"));
            File.WriteAllText(Path.Combine(Folder, "profile.result"), string.Join("\n", lines));
        }

        /// <summary>Each [Test] method of the assembly, run once: "PASS name" or "FAIL name: message" per line</summary>
        private static string Draw(string[] lines)
        {
            string capture = Path.GetFullPath(Path.Combine(Folder, "draw-test-capture.png"));
            MacCapture.Run(10000, "-x", capture);
            Texture2D screen = Pictures.LoadFile(capture);
            float ppp = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            Vector2 size = new Vector2(screen.width / ppp, screen.height / ppp);
            List<ScreenReader.Window> windows = ScreenReader.Windows();
            if (lines.Length > 0 && lines[0].StartsWith("unity"))
            {
                int pid = System.Diagnostics.Process.GetCurrentProcess().Id;
                ScreenReader.Window main = ScreenReader.Windows(all: true).Where(w => w.pid == pid && w.layer == 0 && w.title.Contains(" - Unity ")).OrderByDescending(w => w.w * w.h).FirstOrDefault();
                if (lines[0].Trim().Length > 6)
                {
                    // a capture given: Stage Manager may list the window at its thumbnail's size, so it is placed from the
                    // editor's own main window instead, its title bar above it
                    System.Type containerType = typeof(EditorWindow).Assembly.GetType("UnityEditor.ContainerWindow");
                    Object container = Resources.FindObjectsOfTypeAll(containerType).FirstOrDefault(c => containerType.GetProperty("showMode", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance)?.GetValue(c)?.ToString() == "MainWindow");
                    Rect r = container != null ? (Rect)containerType.GetProperty("position").GetValue(container) : default;
                    Texture2D png = Pictures.LoadFile(lines[0].Trim().Substring(6));
                    main = new ScreenReader.Window { owner = "Unity", title = "Unity", pid = pid, x = r.x, y = r.yMax - png.height / ppp, w = png.width / ppp, h = png.height / ppp };
                    Object.DestroyImmediate(png);
                }
                if (main != null)
                {
                    string shot = lines[0].Trim().Length > 6 ? lines[0].Trim().Substring(6) : Path.GetFullPath(Path.Combine(Folder, "draw-test-unity.png"));
                    if (lines[0].Trim().Length <= 6)
                    {
                        MacCapture.Run(10000, "-x", "-o", "-l", main.id.ToString(), shot);
                    }
                    Texture2D window = Pictures.LoadFile(shot);
                    // pasted where it is on screen, whatever part of it falls outside the screen left out
                    int x = Mathf.RoundToInt(main.x * ppp), y = screen.height - Mathf.RoundToInt(main.y * ppp) - window.height;
                    int x0 = Mathf.Max(0, x), y0 = Mathf.Max(0, y);
                    int w = Mathf.Min(x + window.width, screen.width) - x0, h = Mathf.Min(y + window.height, screen.height) - y0;
                    if (w > 0 && h > 0)
                    {
                        screen.SetPixels(x0, y0, w, h, window.GetPixels(x0 - x, y0 - y, w, h));
                    }
                    File.WriteAllBytes(capture, screen.EncodeToPNG());
                    Object.DestroyImmediate(window);
                    windows.Insert(0, main);
                }
            }
            Object.DestroyImmediate(screen);
            List<DrawingMarks.Stroke> strokes = new List<DrawingMarks.Stroke>();
            foreach (string line in lines.Where(l => l.Contains(' ') && !l.StartsWith("unity")))
            {
                string[] words = line.Trim().Split(' ');
                float[] rgb = words[0].Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                DrawingMarks.Stroke stroke = new DrawingMarks.Stroke { Color = new Color(rgb[0], rgb[1], rgb[2]) };
                foreach (string word in words.Skip(1))
                {
                    string[] xy = word.Split(',');
                    stroke.Points.Add(new Vector2(float.Parse(xy[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(xy[1], System.Globalization.CultureInfo.InvariantCulture)));
                }
                strokes.Add(stroke);
            }
            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            s_lastDrawing = ScreenDrawWindow.Save(capture, size, strokes, windows);
            return ($"{s_lastDrawing.Note}\n{s_lastDrawing.Summary}\n{s_lastDrawing.Picture}\n{clock.ElapsedMilliseconds} ms");
        }

        private static string RunTests(string assemblyName)
        {
            System.Reflection.Assembly assembly = null;
            try
            {
                assembly = System.Reflection.Assembly.Load(assemblyName); // the loaded one of that name
            }
            catch (System.Exception)
            {
                // not compiled in this project
            }
            if (assembly == null)
            {
                return ($"no assembly {assemblyName}");
            }
            System.Collections.Generic.List<string> lines = new System.Collections.Generic.List<string>();
            foreach (System.Type type in assembly.GetTypes())
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
                {
                    if (!method.GetCustomAttributes(true).Any(a => a.GetType().Name == "TestAttribute"))
                    {
                        continue;
                    }
                    try
                    {
                        method.Invoke(System.Activator.CreateInstance(type), null);
                        lines.Add($"PASS {type.Name}.{method.Name}");
                    }
                    catch (TargetInvocationException e)
                    {
                        lines.Add($"FAIL {type.Name}.{method.Name}: {e.InnerException?.Message.Replace('\n', ' ')}");
                    }
                }
            }
            return (string.Join("\n", lines));
        }

        /// <summary>
        /// The Frame Debugger window (opened and switched on if needed) with its Details section open (Output closed, so
        /// Details fits) and the given event selected (-1 keeps the one selected); <paramref name="ready"/> once that event
        /// exists. Internal types, reached by name: null when a Unity version renamed them.
        /// </summary>
        private static EditorWindow FrameDebuggerOn(int frameEvent, out bool ready)
        {
            const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            System.Type type = typeof(EditorWindow).Assembly.GetType("UnityEditor.FrameDebuggerWindow");
            if (type == null)
            {
                File.WriteAllText(Path.Combine(Folder, "shot.error"), "FrameDebuggerWindow not found");
                ready = false;
                return (null);
            }
            EditorPrefs.SetBool("FrameDebuggerFoldout0", false);
            EditorPrefs.SetBool("FrameDebuggerFoldout1", true);
            EditorWindow window = Resources.FindObjectsOfTypeAll(type).FirstOrDefault() as EditorWindow;
            if (window == null)
            {
                window = EditorWindow.GetWindow(type);
            }
            // docked behind another tab (the Game view): its tab brought to the front of its dock area, as a click on it would,
            // without taking the keyboard focus (Focus() would)
            object dock = typeof(EditorWindow).GetField("m_Parent", ANY)?.GetValue(window);
            if (dock?.GetType().GetField("m_Panes", ANY)?.GetValue(dock) is System.Collections.IList panes && panes.Contains(window))
            {
                dock.GetType().GetProperty("selected", ANY)?.SetValue(dock, panes.IndexOf(window));
            }
            // the details view reads the sections' open state once: cleared, so it reads them again
            foreach (FieldInfo field in type.GetFields(ANY))
            {
                object view = field.GetValue(window);
                view?.GetType().GetField("m_FoldoutAnimators", ANY)?.SetValue(view, null);
            }
            // a recompile switches it off: on again, as its Enable button would
            if (!FrameDebugger.enabled)
            {
                type.GetMethod("EnableFrameDebugger", ANY, null, System.Type.EmptyTypes, null)?.Invoke(window, null);
            }
            System.Type utility = typeof(EditorWindow).Assembly.GetType("UnityEditorInternal.FrameDebuggerInternal.FrameDebuggerUtility");
            int events = utility?.GetProperty("count", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) is int n ? n : 0;
            ready = FrameDebugger.enabled && events >= frameEvent && events > 0;
            if (ready && frameEvent > 0)
            {
                type.GetMethod("ChangeFrameEventLimit", ANY, null, new[] { typeof(int) }, null)?.Invoke(window, new object[] { frameEvent });
            }
            window.Repaint();
            return (window);
        }

        /// <summary>
        /// The window's own pixels, from Unity's view of it (GUIView.GrabPixels, internal): right whatever is in front
        /// of Unity or on which desktop it is, where a screen read catches whatever covers it. Also writes where the
        /// window is on screen (shot.rect), for macOS' screencapture when Unity is in front.
        /// </summary>
        private static void Shoot()
        {
            s_shootAt = -1;
            EditorWindow window = s_target != null ? s_target : ClaudeChatWindow.ForShots();
            s_target = null;
            Rect r = window.position;
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Path.Combine(Folder, "shot.rect"), $"{(int)r.x},{(int)r.y - 22},{(int)r.width},{(int)r.height + 22}");
            try
            {
                const BindingFlags ANY = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                object view = typeof(EditorWindow).GetField("m_Parent", ANY)?.GetValue(window);
                MethodInfo grab = view?.GetType().GetMethod("GrabPixels", ANY, null, new[] { typeof(RenderTexture), typeof(Rect) }, null);
                if (grab == null)
                {
                    File.WriteAllText(Path.Combine(Folder, "shot.error"), "GrabPixels not found");
                    return;
                }
                view.GetType().GetMethod("RepaintImmediately", ANY, null, System.Type.EmptyTypes, null)?.Invoke(view, null);
                float scale = EditorGUIUtility.pixelsPerPoint;
                int w = Mathf.RoundToInt(r.width * scale), h = Mathf.RoundToInt(r.height * scale);
                RenderTexture rt = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32);
                grab.Invoke(view, new object[] { rt, new Rect(0, 0, w, h) });
                RenderTexture previous = RenderTexture.active;
                RenderTexture.active = rt;
                Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                // the view's texture comes bottom row first: turned the right way up before saving
                Color32[] px = tex.GetPixels32();
                Color32[] flipped = new Color32[px.Length];
                for (int y = 0; y < h; y++)
                {
                    System.Array.Copy(px, y * w, flipped, (h - 1 - y) * w, w);
                }
                tex.SetPixels32(flipped);
                tex.Apply();
                RenderTexture.active = previous;
                File.WriteAllBytes(Path.Combine(Folder, "shot.png"), tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                rt.Release();
                Object.DestroyImmediate(rt);
            }
            catch (System.Exception e)
            {
                File.WriteAllText(Path.Combine(Folder, "shot.error"), e.ToString());
            }
        }
    }
}
