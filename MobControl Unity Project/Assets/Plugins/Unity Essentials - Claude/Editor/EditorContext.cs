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

        public static string Snapshot()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Unity {Application.unityVersion}, project {ClaudePaths.Project}, target {EditorUserBuildSettings.activeBuildTarget}.");
            sb.AppendLine($"Mode: {Mode()}.");
            if (EditorUtility.scriptCompilationFailed)
            {
                sb.AppendLine("Scripts: compile errors (the console has them).");
            }
            List<string> scenes = Enumerable.Range(0, EditorSceneManager.sceneCount).Select(EditorSceneManager.GetSceneAt)
                .Select(s => (string.IsNullOrEmpty(s.path) ? "untitled" : s.path) + (s.isDirty ? " (unsaved changes)" : "")).ToList();
            sb.AppendLine($"Scene{(scenes.Count > 1 ? "s" : "")} open: {string.Join(", ", scenes)}.");
            GameObject[] selected = Selection.gameObjects;
            if (selected.Length > 0)
            {
                sb.AppendLine($"Selected: {string.Join(", ", selected.Take(5).Select(PathOf))}{(selected.Length > 5 ? $" and {selected.Length - 5} more" : "")}.");
            }
            else if (Selection.activeObject != null)
            {
                sb.AppendLine($"Selected: {AssetDatabase.GetAssetPath(Selection.activeObject)}.");
            }
            sb.AppendLine($"Profiler: {(ProfilerDriver.enabled ? "recording" : "not recording")}{(ProfilerDriver.lastFrameIndex >= 0 ? $", frames {ProfilerDriver.firstFrameIndex}-{ProfilerDriver.lastFrameIndex} captured" : "")}.");
            if (ConsoleCounts(out int errors, out int warnings, out int logs))
            {
                sb.AppendLine($"Console: {errors} error{(errors == 1 ? "" : "s")}, {warnings} warning{(warnings == 1 ? "" : "s")}, {logs} message{(logs == 1 ? "" : "s")}.");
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
        private static bool ConsoleCounts(out int errors, out int warnings, out int logs)
        {
            errors = warnings = logs = 0;
            MethodInfo method = typeof(EditorWindow).Assembly.GetType("UnityEditor.LogEntries")?.GetMethod("GetCountsByType", BindingFlags.Static | BindingFlags.Public);
            if (method == null)
            {
                return (false);
            }
            object[] args = new object[] { 0, 0, 0 };
            try
            {
                method.Invoke(null, args);
            }
            catch (Exception)
            {
                return (false);
            }
            errors = (int)args[0];
            warnings = (int)args[1];
            logs = (int)args[2];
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
