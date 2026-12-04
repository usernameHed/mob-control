using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Drives the Claude window for the store video's recordings ("make small recordings of everything"),
    /// in a project shown as a buyer sees it. Write one command to Library/UnityEssentials.Claude/demo.request; "ok" or the
    /// error lands in demo.result, and demo.rect holds the editor's main window on screen (points, for screencapture -R).
    /// Commands: "open" (the window docked by the Inspector), "toolbar" (the toolbar button's action), "import &lt;package&gt;"
    /// (the Import Unity Package window), "start" (Start chatting), "ask &lt;text&gt;" (typed letter by
    /// letter, then sent), "attach &lt;file&gt;", "knows" (the ✦ panel), "select &lt;object&gt;" (selected), "view" (the whole scene), "new" (a new conversation), "setup" / "apply" (the project setup and its Apply), "leave" (out of the local login),
    /// "play", "stop", "rect", "reload", "clear" (the console), "overlay &lt;words&gt; on|off" (Scene view overlays). Everything the window then shows is real: Claude Code answers for real.
    /// </summary>
    [InitializeOnLoad]
    internal static class ClaudeDemo
    {
        private static readonly string Folder = ClaudePaths.Root;
        private static readonly string Request = Path.Combine(Folder, "demo.request");
        private static double s_next;

        static ClaudeDemo()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < s_next)
            {
                return;
            }
            s_next = EditorApplication.timeSinceStartup + 0.25;
            if (!File.Exists(Request))
            {
                return;
            }
            string line = File.ReadAllText(Request).Trim();
            File.Delete(Request);
            string result;
            try
            {
                result = Run(line);
            }
            catch (Exception e)
            {
                result = "error: " + e.Message;
            }
            File.WriteAllText(Path.Combine(Folder, "demo.result"), result);
            WriteRect();
        }

        private static string Run(string line)
        {
            int space = line.IndexOf(' ');
            string verb = space < 0 ? line : line.Substring(0, space);
            string rest = space < 0 ? "" : line.Substring(space + 1);
            switch (verb)
            {
                case "open":
                    Type inspector = Type.GetType("UnityEditor.InspectorWindow,UnityEditor");
                    ClaudeChatWindow w = inspector != null ? EditorWindow.GetWindow<ClaudeChatWindow>("Claude", true, inspector) : EditorWindow.GetWindow<ClaudeChatWindow>("Claude");
                    w.titleContent = new GUIContent("Claude", ClaudeMark.Icon(32));
                    w.Focus();
                    return ("ok");
                case "toolbar":
                    // what the toolbar's Claude button does (a new window floats where it was last)
                    ClaudeChatWindow.Open();
                    return ("ok");
                case "unload":
                    // before a take's scene is put back with git (Unity stuck on "reload?" while he was away,
                    // its open scene rewritten on disk): the open scene is let go without saving, an empty one in its place;
                    // "reopen <path>" after the git restore
                    string unloaded = UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
                    UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
                    return ("ok: " + unloaded);
                case "reopen":
                    // "reopen [path]": the scene read again from disk (a take's changes reverted with git): what is in memory is dropped
                    string scenePath = rest.Length > 0 ? rest : UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path;
                    UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath, UnityEditor.SceneManagement.OpenSceneMode.Single);
                    return ("ok: " + scenePath);
                case "resolve":
                    // Packages/manifest.json changed: the Package Manager reads it again (a package added for a demo)
                    UnityEditor.PackageManager.Client.Resolve();
                    return ("ok");
                case "import":
                    // "import <file.unitypackage>": Unity's Import Unity Package window for it ("close PackageImport" closes it)
#if UNITY_6000_6_OR_NEWER
                    UnityEditor.AssetPackage.Package.Import(rest, true);
#else
                    AssetDatabase.ImportPackage(rest, true);
#endif
                    return ("ok");
                case "start":
                    Window().DemoStart();
                    return ("ok");
                case "ask":
                    Window().DemoAsk(rest);
                    return ("ok");
                case "attach":
                    Window().AddFileForShot(rest);
                    return ("ok");
                case "new":
                    Window().DemoNew();
                    return ("ok");
                case "setup":
                    Window().DemoSetup(apply: false);
                    return ("ok");
                case "apply":
                    Window().DemoSetup(apply: true);
                    return ("ok");
                case "leave":
                    GuestChat.Leave(); // back to the dashboard (its session file is never touched here)
                    return ("ok");
                case "draw":
                    // "draw <capture.png> <x> <y> <radius>": a circle drawn round that point of the screen (points)
                    string[] d = rest.Split(' ');
                    int n = d.Length;
                    Window().DemoDraw(string.Join(" ", d.Take(n - 3)), new Vector2(float.Parse(d[n - 3]), float.Parse(d[n - 2])), float.Parse(d[n - 1]));
                    return ("ok");
                case "clearbox":
                    Window().DemoClearBox();
                    return ("ok");
                case "type":
                    Window().DemoType(rest);
                    return ("ok");
                case "send":
                    Window().DemoSend();
                    return ("ok");
                case "drop":
                    // "drop <file>|<file>|...": files arriving as dropped on the chat
                    Window().DemoDrop(rest.Split('|'));
                    return ("ok");
                case "platform":
                    // "platform mac": the editor back on the macOS standalone target (a WebGL build switched it)
                    EditorUserBuildSettings.SwitchActiveBuildTargetAsync(BuildTargetGroup.Standalone, BuildTarget.StandaloneOSX);
                    return ("ok: " + EditorUserBuildSettings.activeBuildTarget);
                case "webgltemplate":
                    // "webgltemplate PROJECT:UnityEssentialsFullScreen": the WebGL template of the project's builds
                    PlayerSettings.WebGL.template = rest;
                    AssetDatabase.SaveAssets();
                    return ("ok: " + PlayerSettings.WebGL.template);
                case "knows":
                    Window().DemoKnows();
                    return ("ok");
                case "select":
                    GameObject go = GameObject.Find(rest);
                    if (go == null)
                    {
                        return ("error: no object " + rest);
                    }
                    Selection.activeGameObject = go; // not framed: the camera stays where the video shows the scene from
                    return ("ok");
                case "view":
                    // the whole demo scene from above and in front, as the store pictures show it
                    SceneView.lastActiveSceneView?.LookAt(new Vector3(0f, 0f, 0.5f), Quaternion.Euler(30f, -28f, 0f), 9f);
                    return ("ok");
                case "orbit":
                    // "orbit <object> <seconds> <size>": the Scene view turns once slowly round that object, close
                    string[] o = rest.Split(' ');
                    GameObject target = GameObject.Find(string.Join(" ", o.Take(o.Length - 2)));
                    float orbitSeconds = float.Parse(o[o.Length - 2]), size = float.Parse(o[o.Length - 1]);
                    SceneView view = SceneView.lastActiveSceneView;
                    if (target == null || view == null)
                    {
                        return ("error: nothing to orbit");
                    }
                    Bounds b = new Bounds(target.transform.position, Vector3.zero);
                    foreach (Renderer r in target.GetComponentsInChildren<Renderer>())
                    {
                        b.Encapsulate(r.bounds);
                    }
                    double orbitStart = EditorApplication.timeSinceStartup;
                    EditorApplication.CallbackFunction turn = null;
                    turn = () =>
                    {
                        float t = (float)((EditorApplication.timeSinceStartup - orbitStart) / orbitSeconds);
                        view.LookAt(b.center, Quaternion.Euler(18f, -40f + 140f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t)), 0f), size, false, true);
                        if (t >= 1f)
                        {
                            EditorApplication.update -= turn;
                        }
                    };
                    EditorApplication.update += turn;
                    return ("ok");
                case "play":
                    EditorApplication.isPlaying = true;
                    return ("ok");
                case "stop":
                    EditorApplication.isPlaying = false;
                    return ("ok");
                case "rect":
                    return ("ok");
                case "layout":
                    // "layout save <file>" / "layout load <file>": the editor's whole layout kept and put back around a recording
                    Type layout = Type.GetType("UnityEditor.WindowLayout,UnityEditor");
                    string file = rest.Substring(rest.IndexOf(' ') + 1);
                    const System.Reflection.BindingFlags ANY = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
                    if (rest.StartsWith("save"))
                    {
                        layout.GetMethods(ANY).First(m => m.Name == "SaveWindowLayout" && m.GetParameters().Length == 1).Invoke(null, new object[] { file });
                    }
                    else
                    {
                        System.Reflection.MethodInfo load = layout.GetMethods(ANY).First(m => m.Name == "LoadWindowLayout" && m.GetParameters().Length >= 2 && m.GetParameters()[0].ParameterType == typeof(string));
                        object[] args = load.GetParameters().Select(p => p.ParameterType == typeof(string) ? (object)file : p.ParameterType == typeof(bool) ? (object)false : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
                        load.Invoke(null, args);
                    }
                    return ("ok");
                case "close":
                    // "close <window type>": every window of that type (SceneHierarchyWindow, InspectorWindow, ProjectBrowser...)
                    foreach (EditorWindow win in Resources.FindObjectsOfTypeAll<EditorWindow>().Where(x => x.GetType().Name == rest).ToList())
                    {
                        win.Close();
                    }
                    return ("ok");
                case "gamebyscene":
                    // the Game view docked by the Scene view: Play shows the game beside the chat, not over it
                    Type gameType = Type.GetType("UnityEditor.GameView,UnityEditor");
                    foreach (EditorWindow win in Resources.FindObjectsOfTypeAll<EditorWindow>().Where(x => x.GetType() == gameType).ToList())
                    {
                        win.Close();
                    }
                    EditorWindow game = EditorWindow.GetWindow(gameType, false, "Game", false);
                    if (SceneView.lastActiveSceneView != null && game.docked == false)
                    {
                        game.Close();
                        System.Reflection.MethodInfo getWindow = typeof(EditorWindow).GetMethods().First(m => m.Name == "GetWindow" && m.IsGenericMethod && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Type[]));
                        getWindow.MakeGenericMethod(gameType).Invoke(null, new object[] { new[] { typeof(SceneView) } });
                    }
                    SceneView.lastActiveSceneView?.Focus();
                    return ("ok");
                case "mainwindow":
                    // "mainwindow x y w h": the editor's main window placed there (points), to frame the recording
                    float[] v = rest.Split(' ').Select(float.Parse).ToArray();
                    typeof(EditorGUIUtility).GetMethod("SetMainWindowPosition", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
                        .Invoke(null, new object[] { new Rect(v[0], v[1], v[2], v[3]) });
                    return ("ok");
                case "windows":
                    return (string.Join(", ", Resources.FindObjectsOfTypeAll<EditorWindow>().Select(x => x.GetType().FullName).Distinct()));
                case "focus":
                    // "focus scene" / "focus game": that tab in front
                    if (rest == "scene")
                    {
                        SceneView.lastActiveSceneView?.Focus();
                    }
                    else
                    {
                        EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"), false, "Game", true);
                    }
                    return ("ok");
                case "reload":
                    EditorUtility.RequestScriptReload(); // every window starts again from what is on disk (the buyer's view)
                    return ("ok");
                case "clear":
                    Type entries = Type.GetType("UnityEditor.LogEntries,UnityEditor");
                    entries?.GetMethod("Clear", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public)?.Invoke(null, null);
                    return ("ok");
                case "overlay":
                    // "overlay <words> off|on": the Scene view's overlays whose name holds those words hidden or shown
                    int last = rest.LastIndexOf(' ');
                    string words = rest.Substring(0, Math.Max(0, last));
                    bool on = rest.EndsWith(" on");
                    foreach (UnityEditor.Overlays.Overlay overlay in SceneView.lastActiveSceneView.overlayCanvas.overlays)
                    {
                        if (overlay.displayName != null && overlay.displayName.IndexOf(words, StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            overlay.displayed = on;
                        }
                    }
                    return ("ok");
            }
            return ("error: unknown command " + verb);
        }

        private static ClaudeChatWindow Window()
        {
            ClaudeChatWindow w = Resources.FindObjectsOfTypeAll<ClaudeChatWindow>().FirstOrDefault(x => !x.IsShotWindow && x.IsBuilt);
            if (w == null)
            {
                throw new Exception("no Claude window: send \"open\" first");
            }
            return (w);
        }

        private static void WriteRect()
        {
            Rect r = EditorGUIUtility.GetMainWindowPosition();
            File.WriteAllText(Path.Combine(Folder, "demo.rect"), $"{Mathf.RoundToInt(r.x)},{Mathf.RoundToInt(r.y)},{Mathf.RoundToInt(r.width)},{Mathf.RoundToInt(r.height)}");
        }
    }
}
