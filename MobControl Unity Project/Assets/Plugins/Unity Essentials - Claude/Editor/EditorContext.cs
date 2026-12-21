using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The editor's state, sent with each question from this window, so Claude knows where the person is: play or edit mode, compiling,
    /// the scenes, the selection, the profiler, the console. Claude reads it with the question (the dashboard's
    /// editorNote), the chat does not show it. The last console errors are kept here as they come, since the console's
    /// own list is internal; the whole log is in Editor.log, which Claude on the Mac can read.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorContext
    {
        private const int KEPT_ERRORS = 5;
        private static readonly Queue<string> LastErrors = new Queue<string>();
        private static readonly object Lock = new object();

        // a named handler, taken off before the scripts reload: an anonymous one was added again by every reload, and the
        // editor kept calling the old ones (and holding their code)
        static EditorContext()
        {
            Application.logMessageReceivedThreaded -= Logged;
            Application.logMessageReceivedThreaded += Logged;
            AssemblyReloadEvents.beforeAssemblyReload -= Unhook;
            AssemblyReloadEvents.beforeAssemblyReload += Unhook;
        }

        private static void Unhook()
        {
            Application.logMessageReceivedThreaded -= Logged;
            AssemblyReloadEvents.beforeAssemblyReload -= Unhook;
        }

        private static void Logged(string message, string stack, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert)
            {
                return;
            }
            string first = (message ?? "").Split('\n')[0];
            string where = (stack ?? "").Split('\n').FirstOrDefault(l => l.Contains("(at ")) ?? "";
            lock (Lock)
            {
                LastErrors.Enqueue($"{type}: {ClaudeText.Short(first, 300)}{(where.Length > 0 ? " " + ClaudeText.Short(where.Trim(), 200) : "")}");
                while (LastErrors.Count > KEPT_ERRORS)
                {
                    LastErrors.Dequeue();
                }
            }
        }

        /// <summary>One open scene, as the strip shows it</summary>
        public struct SceneFact
        {
            public string Name, Path;
            public bool Active, Dirty;
        }

        /// <summary>The editor's state, read once for the strip and the question's context</summary>
        public class Facts
        {
            public bool Playing, Paused, Compiling, Importing, CompileErrors;
            public string ModeText;
            public float Fps, TimeScale;
            public string PrefabStage;
            public UnityEngine.Object PrefabAsset;
            public List<SceneFact> Scenes = new List<SceneFact>();
            public string Selection, SelectionTip;
            public bool SelectionIsAsset;
            public UnityEngine.Object SelectionObject;
            public int Errors, Warnings, Logs;
            public bool ProfilerRecording;
            public string GitBranch;
            public int GitChanged;
            public string Target, Pipeline;

            /// <summary>What the strip shows: equal keys, nothing to redraw</summary>
            public string Key()
            {
                return ($"{ModeText}|{TimeScale}|{PrefabStage}|{string.Join(",", Scenes.Select(s => s.Name + s.Active + s.Dirty))}|{Selection}|{Errors}|{Warnings}|{ProfilerRecording}|{GitBranch}|{GitChanged}|{Target}|{Pipeline}");
            }
        }

        public static Facts Read(float fps = 0f)
        {
            Facts f = new Facts();
            f.Playing = EditorApplication.isPlaying;
            f.Paused = EditorApplication.isPaused;
            f.Compiling = EditorApplication.isCompiling;
            f.Importing = EditorApplication.isUpdating;
            f.CompileErrors = EditorUtility.scriptCompilationFailed;
            f.ModeText = f.CompileErrors ? "Compile errors" : f.Compiling ? "Compiling" : f.Importing ? "Importing" : f.Playing ? (f.Paused ? "Paused" : "Play") : EditorApplication.isPlayingOrWillChangePlaymode ? "Entering Play" : "Editor";
            f.Fps = fps;
            f.TimeScale = Time.timeScale;
            PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
            if (stage != null)
            {
                f.PrefabStage = "Prefab " + Path.GetFileNameWithoutExtension(stage.assetPath);
                f.PrefabAsset = AssetDatabase.LoadMainAssetAtPath(stage.assetPath);
            }
            Scene active = SceneManager.GetActiveScene();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                f.Scenes.Add(new SceneFact { Name = string.IsNullOrEmpty(scene.name) ? "Untitled" : scene.name, Path = scene.path, Active = scene == active, Dirty = scene.isDirty });
            }
            GameObject[] selected = UnityEditor.Selection.gameObjects;
            if (selected.Length > 0)
            {
                f.Selection = selected[0].name + (selected.Length > 1 ? $" +{selected.Length - 1}" : "");
                f.SelectionTip = string.Join("\n", selected.Take(8).Select(g => PathOf(g) + (g.scene.IsValid() ? "  (" + g.scene.name + ")" : "")));
                f.SelectionObject = selected[0];
            }
            else if (UnityEditor.Selection.activeObject != null)
            {
                string path = AssetDatabase.GetAssetPath(UnityEditor.Selection.activeObject);
                f.Selection = string.IsNullOrEmpty(path) ? UnityEditor.Selection.activeObject.name : Path.GetFileName(path);
                f.SelectionTip = string.IsNullOrEmpty(path) ? UnityEditor.Selection.activeObject.name : path;
                f.SelectionIsAsset = true;
                f.SelectionObject = UnityEditor.Selection.activeObject;
            }
            ConsoleCounts(out f.Errors, out f.Warnings, out f.Logs);
            f.ProfilerRecording = ProfilerDriver.enabled;
            f.GitBranch = ProjectGit.Branch;
            f.GitChanged = ProjectGit.Changed;
            f.Target = TargetName();
            RenderPipelineAsset rp = GraphicsSettings.currentRenderPipeline;
            f.Pipeline = rp == null ? "Built-in" : rp.GetType().Name.Contains("Universal") ? "URP" : rp.GetType().Name.Contains("HDRender") ? "HDRP" : rp.GetType().Name;
            return (f);
        }

        private static string TargetName()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            switch (target)
            {
                case BuildTarget.StandaloneOSX: return ("macOS");
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: return (EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server ? "Windows server" : "Windows");
                case BuildTarget.StandaloneLinux64: return (EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server ? "Linux server" : "Linux");
                default: return (target.ToString());
            }
        }

        /// <summary>The editor's state for a question; <paramref name="windows"/> adds the open editor windows (a conversation's first message)</summary>
        public static string Snapshot(bool windows = false)
        {
            Facts f = Read();
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Unity {Application.unityVersion}, project {ClaudePaths.Project}, target {f.Target}, render pipeline {f.Pipeline}.");
            sb.AppendLine($"Mode: {Mode()}{(f.Playing && Mathf.Abs(f.TimeScale - 1f) > 0.001f ? $", Time.timeScale {f.TimeScale:0.##}" : "")}.");
            if (f.CompileErrors)
            {
                sb.AppendLine("Scripts: compile errors (the console has them).");
            }
            if (f.PrefabStage != null)
            {
                sb.AppendLine($"Prefab open in isolation: {PrefabStageUtility.GetCurrentPrefabStage().assetPath}.");
            }
            List<string> scenes = f.Scenes.Select(s => (string.IsNullOrEmpty(s.Path) ? "untitled" : s.Path) + (s.Active && f.Scenes.Count > 1 ? " (active)" : "") + (s.Dirty ? " (unsaved changes)" : "")).ToList();
            sb.AppendLine($"Scene{(scenes.Count > 1 ? "s" : "")} open: {string.Join(", ", scenes)}.");
            GameObject[] selected = UnityEditor.Selection.gameObjects;
            if (selected.Length > 0)
            {
                sb.AppendLine($"Selected: {string.Join(", ", selected.Take(5).Select(PathOf))}{(selected.Length > 5 ? $" and {selected.Length - 5} more" : "")}.");
            }
            else if (UnityEditor.Selection.activeObject != null)
            {
                sb.AppendLine($"Selected: {AssetDatabase.GetAssetPath(UnityEditor.Selection.activeObject)}.");
            }
            string asset = s_lastAsset;
            if (!string.IsNullOrEmpty(asset) && AssetDatabase.GetAssetPath(UnityEditor.Selection.activeObject) != asset)
            {
                sb.AppendLine($"Last asset selected in the Project window: {asset}.");
            }
            string console = ConsoleSelection();
            if (console != null)
            {
                sb.AppendLine($"Line selected in the Console (more context):\n{console}");
            }
            sb.AppendLine($"Profiler: {(f.ProfilerRecording ? "recording" : "not recording")}.");
            if (ConsoleCounts(out int errors, out int warnings, out int logs))
            {
                sb.AppendLine($"Console: {errors} error{(errors == 1 ? "" : "s")}, {warnings} warning{(warnings == 1 ? "" : "s")}, {logs} message{(logs == 1 ? "" : "s")}.");
            }
            if (f.GitBranch != null)
            {
                sb.AppendLine($"Git: branch {f.GitBranch}{(f.GitChanged >= 0 ? $", {f.GitChanged} changed file{(f.GitChanged == 1 ? "" : "s")}" : "")}.");
            }
            string[] last;
            lock (Lock)
            {
                last = LastErrors.ToArray();
            }
            if (last.Length > 0)
            {
                sb.AppendLine("Last errors since the last recompile:\n" + string.Join("\n", last.Select(e => "- " + e)));
            }
            if (windows)
            {
                sb.AppendLine(OpenWindows());
            }
            sb.Append($"The whole console log: {EditorLog()}.");
            return (sb.ToString());
        }

        private static string Mode()
        {
            if (EditorApplication.isCompiling)
            {
                return ("compiling scripts");
            }
            if (EditorApplication.isUpdating)
            {
                return ("importing assets");
            }
            if (EditorApplication.isPlaying)
            {
                return (EditorApplication.isPaused ? "Play mode, paused" : "Play mode");
            }
            return (EditorApplication.isPlayingOrWillChangePlaymode ? "entering Play mode" : "Edit mode");
        }

        /// <summary>The console's own counts (UnityEditor.LogEntries is internal); false when Unity changed it</summary>
        private delegate void CountsByType(ref int errors, ref int warnings, ref int logs);
        private static CountsByType s_counts;
        private static bool s_countsLooked;

        /// <summary>The Console's counts, through a delegate made once: no allocation per read (the strip polls it)</summary>
        // the Project window's last pick stays useful after the selection moved to the scene: kept at each selection change,
        // for the session (SessionState survives recompiles), and in a field so the strip reads it without allocating
        private const string LAST_ASSET_KEY = "UnityEssentials.Claude.LastAsset";
        private static string s_lastAsset;
        private static FieldInfo s_consoleText;
        private static System.Type s_consoleType;
        private static UnityEngine.Object s_console;
        private static double s_consoleLookedAt = -10;

        /// <summary>The last asset or folder picked in the Project window this session, or null</summary>
        internal static string LastAsset { get { return (s_lastAsset); } }

        /// <summary>Goes up each time LastAsset changes: the strip compares numbers, not strings</summary>
        internal static int LastAssetVersion { get; private set; }

        [InitializeOnLoadMethod]
        private static void WatchSelection()
        {
            s_lastAsset = SessionState.GetString(LAST_ASSET_KEY, "");
            s_lastAsset = s_lastAsset.Length == 0 ? null : s_lastAsset;
            UnityEditor.Selection.selectionChanged += () =>
            {
                UnityEngine.Object picked = UnityEditor.Selection.activeObject;
                if (picked != null && EditorUtility.IsPersistent(picked))
                {
                    string path = AssetDatabase.GetAssetPath(picked);
                    if (!string.IsNullOrEmpty(path) && path != s_lastAsset)
                    {
                        s_lastAsset = path;
                        LastAssetVersion++;
                        SessionState.SetString(LAST_ASSET_KEY, path);
                    }
                }
            };
        }

        /// <summary>
        /// The Console's selected line as Unity holds it (the text panel below the list), or null: the same string object
        /// while it stays selected, so the strip can poll it by reference. The Console window is looked for again at most
        /// every 5 s when it is closed (finding it allocates).
        /// </summary>
        internal static string ConsoleLineRaw()
        {
            try
            {
                s_consoleType = s_consoleType ?? typeof(EditorWindow).Assembly.GetType("UnityEditor.ConsoleWindow");
                s_consoleText = s_consoleText ?? s_consoleType?.GetField("m_ActiveText", BindingFlags.Instance | BindingFlags.NonPublic);
                if (s_consoleText == null)
                {
                    return (null);
                }
                if (s_console == null && EditorApplication.timeSinceStartup - s_consoleLookedAt > 5.0)
                {
                    s_consoleLookedAt = EditorApplication.timeSinceStartup;
                    UnityEngine.Object[] found = Resources.FindObjectsOfTypeAll(s_consoleType);
                    s_console = found.Length > 0 ? found[0] : null;
                }
                return (s_console == null ? null : s_consoleText.GetValue(s_console) as string);
            }
            catch (Exception)
            {
                return (null); // an internal of the Console: without it, no line
            }
        }

        /// <summary>The Console's selected line, trimmed and cut at 600 characters, for a question; null if none</summary>
        internal static string ConsoleSelection()
        {
            string text = ConsoleLineRaw()?.Trim();
            return (string.IsNullOrEmpty(text) ? null : text.Length > 600 ? text.Substring(0, 600) + "…" : text);
        }

        /// <summary>
        /// Every open editor window by its title, docked ones first, floating ones marked; the same window open twice is
        /// counted ("Inspector x2"). Sent with a conversation's first message only: it changes little.
        /// </summary>
        internal static string OpenWindows()
        {
            List<string> names = new List<string>();
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                string title = window.titleContent != null ? window.titleContent.text : null;
                if (string.IsNullOrEmpty(title) || title.StartsWith("UnityEditor.", System.StringComparison.Ordinal))
                {
                    continue; // popups, tooltips, the main toolbar and other helpers without a real title
                }
                names.Add(window.docked ? title : title + " (floating)");
            }
            List<string> grouped = names.GroupBy(n => n).OrderBy(g => g.Key.EndsWith(" (floating)")).ThenBy(g => g.Key)
                .Select(g => g.Count() > 1 ? $"{g.Key} x{g.Count()}" : g.Key).ToList();
            return ($"Editor windows open ({names.Count}): {string.Join(", ", grouped)}.");
        }

        internal static bool ConsoleCounts(out int errors, out int warnings, out int logs)
        {
            errors = warnings = logs = 0;
            if (!s_countsLooked)
            {
                s_countsLooked = true;
                MethodInfo method = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntries")?.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public);
                try
                {
                    s_counts = method == null ? null : (CountsByType)Delegate.CreateDelegate(typeof(CountsByType), method);
                }
                catch (Exception)
                {
                    s_counts = null;
                }
            }
            if (s_counts == null)
            {
                return (false);
            }
            s_counts(ref errors, ref warnings, ref logs);
            return (true);
        }

        private static string EditorLog()
        {
            return (Application.platform == RuntimePlatform.OSXEditor
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library/Logs/Unity/Editor.log")
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity/Editor/Editor.log"));
        }

        private static string PathOf(GameObject go)
        {
            string path = go.name;
            for (Transform t = go.transform.parent; t != null; t = t.parent)
            {
                path = t.name + "/" + path;
            }
            return (path);
        }
    }
}
