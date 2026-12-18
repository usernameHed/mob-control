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
            public int ProfilerFrames;
            public string GitBranch;
            public int GitChanged;
            public string Target, Pipeline;

            /// <summary>What the strip shows: equal keys, nothing to redraw</summary>
            public string Key()
            {
                return ($"{ModeText}|{TimeScale}|{PrefabStage}|{string.Join(",", Scenes.Select(s => s.Name + s.Active + s.Dirty))}|{Selection}|{Errors}|{Warnings}|{ProfilerRecording}|{ProfilerFrames}|{GitBranch}|{GitChanged}|{Target}|{Pipeline}");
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
            f.ProfilerFrames = ProfilerDriver.lastFrameIndex >= 0 ? ProfilerDriver.lastFrameIndex - ProfilerDriver.firstFrameIndex + 1 : 0;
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

        public static string Snapshot()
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
            sb.AppendLine($"Profiler: {(f.ProfilerRecording ? "recording" : "not recording")}{(f.ProfilerFrames > 0 ? $", {f.ProfilerFrames} frames captured" : "")}.");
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
