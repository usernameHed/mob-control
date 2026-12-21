using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// One quiet line above the box, like Unity's own status bar: where the person is in the editor, in a glance.
    /// Mode (Editor, Play, paused, compiling, importing; the frame rate and the time scale in Play), the prefab being edited,
    /// the open scenes (the active one brighter, ● on unsaved ones; 2 or more fold into one list), the selection, the
    /// console's errors and warnings, the profiler, the git branch and how many files changed, the build target and the
    /// render pipeline. Faint grey when all is normal; only what matters lights up (Play green, errors red, compiling
    /// orange). Every chip is a click away from its thing (ping and select the scene or object, open the Console or the
    /// Profiler). The same facts go to Claude with each question (EditorContext). Right-click a chip to hide it, or the
    /// whole line; Undo brings it back, Settings lists them all.
    /// </summary>
    public class EditorContextStrip : VisualElement
    {
        private const string SHOW_KEY = "UnityEssentials.Claude.ContextStrip";
        private const string HIDDEN_KEY = "UnityEssentials.Claude.ContextStrip.Hidden";
        private const double EDIT_REFRESH = 0.5, PLAY_REFRESH = 0.5;
        private const int MAX_SCENE_CHIPS = 1;

        /// <summary>The chips, in order: id and the name the menus and Settings show</summary>
        public static readonly (string Id, string Label)[] Parts =
        {
            ("mode", "Mode"), ("fps", "Frame rate and time scale"), ("prefab", "Prefab being edited"), ("scenes", "Scenes"),
            ("selection", "Selection"), ("project", "Last pick in the Project window"), ("consoleline", "Line selected in the Console"), ("console", "Console errors and warnings"), ("profiler", "Profiler"),
            ("git", "Git branch and changes"), ("target", "Build target and pipeline"),
        };

        // ---- what is hidden: an editor-only object so Undo / Redo bring it back, saved in EditorPrefs ----

        private static ContextStripState s_state;
        private static string s_saved;
        private static readonly List<EditorContextStrip> s_live = new List<EditorContextStrip>();

        private static ContextStripState State
        {
            get
            {
                if (s_state != null)
                {
                    return (s_state);
                }
                s_state = Resources.FindObjectsOfTypeAll<ContextStripState>().FirstOrDefault();
                if (s_state == null)
                {
                    s_state = ScriptableObject.CreateInstance<ContextStripState>();
                    s_state.hideFlags = HideFlags.HideAndDontSave;
                    s_state.HiddenAll = !EditorPrefs.GetBool(SHOW_KEY, true);
                    s_state.Hidden = EditorPrefs.GetString(HIDDEN_KEY, "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                }
                s_saved = SavedKey(s_state);
                return (s_state);
            }
        }

        private static string SavedKey(ContextStripState state)
        {
            return (state.HiddenAll + "|" + string.Join(",", state.Hidden));
        }

        [InitializeOnLoadMethod]
        private static void HookUndo()
        {
            Undo.undoRedoPerformed += () =>
            {
                if (s_state != null && SavedKey(s_state) != s_saved)
                {
                    Save();
                }
            };
        }

        private static void Change(string undo, Action<ContextStripState> change)
        {
            Undo.RecordObject(State, undo);
            change(State);
            Save();
        }

        private static void Save()
        {
            EditorPrefs.SetBool(SHOW_KEY, !State.HiddenAll);
            EditorPrefs.SetString(HIDDEN_KEY, string.Join(",", State.Hidden));
            s_saved = SavedKey(State);
            foreach (EditorContextStrip strip in s_live)
            {
                strip.Refresh(true);
            }
        }

        public static bool Shown
        {
            get { return (!State.HiddenAll); }
            set
            {
                if (value != Shown)
                {
                    Change(value ? "Show the editor context" : "Hide the editor context", s => s.HiddenAll = !value);
                }
            }
        }

        public static bool IsShown(string id)
        {
            return (!State.Hidden.Contains(id));
        }

        public static void SetShown(string id, bool shown)
        {
            if (shown == IsShown(id))
            {
                return;
            }
            string label = Parts.FirstOrDefault(p => p.Id == id).Label ?? id;
            Change((shown ? "Show " : "Hide ") + label + " (editor context)", s =>
            {
                s.Hidden.Remove(id);
                if (!shown)
                {
                    s.Hidden.Add(id);
                }
            });
        }

        private class Chip
        {
            public string Id;
            public VisualElement Root;
            public VisualElement Icon;
            public Label Glyph;
            public Label Text;
            public Action Click;
        }

        private readonly Chip _mode, _rate, _scale, _prefab, _selection, _project, _consoleLine, _console, _profiler, _git, _target;
        private readonly VisualElement _scenes;
        private readonly List<Chip> _sceneChips = new List<Chip>();
        private double _nextRefresh;
        private string _lastKey;
        private int _fpsFrames;
        private double _fpsSince;
        private float _fps;
        private int _fpsShown = -1;
        private float _scaleShown = 1f;
        private long _signature;
        private string _consoleShown;
        private static readonly string[] s_fpsTexts = new string[1000];

        public EditorContextStrip()
        {
            AddToClassList("ctx");
            _mode = Add("mode");
            _rate = Add("fps");
            _scale = Make("fps"); // the time scale: hidden and shown with the frame rate
            _scale.Root.name = "ctx-scale";
            Add(_scale.Root);
            _prefab = Add("prefab");
            _scenes = new VisualElement();
            _scenes.AddToClassList("ctx-scenes");
            Add(_scenes);
            _selection = Add("selection");
            _project = Add("project");
            _consoleLine = Add("consoleline");
            _console = Add("console");
            _profiler = Add("profiler");
            VisualElement spacer = new VisualElement();
            spacer.AddToClassList("ctx-spacer");
            Add(spacer);
            _git = Add("git");
            _target = Add("target");
            tooltip = "Where you are in the editor. The same facts go with each question. Right-click to hide a part.";
            RegisterCallback<ContextClickEvent>(_ => Menu(null));
            RegisterCallback<AttachToPanelEvent>(_ => Hook(true));
            RegisterCallback<DetachFromPanelEvent>(_ => Hook(false));
            Refresh(true);
        }

        // ---- the editor's events: refreshed at once; the rest (fps, console counts) on a slow clock ----

        private void Hook(bool on)
        {
            s_live.Remove(this);
            EditorApplication.update -= Tick;
            Selection.selectionChanged -= Soon;
            EditorSceneManager.sceneOpened -= OnScene;
            EditorSceneManager.sceneClosed -= OnSceneClosed;
            EditorSceneManager.sceneDirtied -= OnSceneClosed;
            EditorSceneManager.sceneSaved -= OnSceneClosed;
            EditorSceneManager.activeSceneChangedInEditMode -= OnActive;
            EditorApplication.playModeStateChanged -= OnPlay;
            PrefabStage.prefabStageOpened -= OnStage;
            PrefabStage.prefabStageClosing -= OnStage;
            EditorApplication.projectChanged -= ProjectGit.Soon;
            if (!on)
            {
                return;
            }
            s_live.Add(this);
            EditorApplication.update += Tick;
            Selection.selectionChanged += Soon;
            EditorSceneManager.sceneOpened += OnScene;
            EditorSceneManager.sceneClosed += OnSceneClosed;
            EditorSceneManager.sceneDirtied += OnSceneClosed;
            EditorSceneManager.sceneSaved += OnSceneClosed;
            EditorSceneManager.activeSceneChangedInEditMode += OnActive;
            EditorApplication.playModeStateChanged += OnPlay;
            PrefabStage.prefabStageOpened += OnStage;
            PrefabStage.prefabStageClosing += OnStage;
            EditorApplication.projectChanged += ProjectGit.Soon;
        }

        private void OnScene(Scene scene, OpenSceneMode mode) { Soon(); }
        private void OnSceneClosed(Scene scene) { Soon(); }
        private void OnActive(Scene a, Scene b) { Soon(); }
        private void OnPlay(PlayModeStateChange change) { Soon(); }
        private void OnStage(PrefabStage stage) { Soon(); }

        private void Soon()
        {
            _nextRefresh = 0;
        }

        /// <summary>
        /// Every editor frame: a frame counted, nothing else. Twice a second: the fps chip (its text from a table, set only
        /// when the number changes) and a signature of the facts made of numbers only; the full read (strings, scenes,
        /// selection) runs only when that signature or an editor event says something changed. No allocation while
        /// nothing changes.
        /// </summary>
        private void Tick()
        {
            if (EditorApplication.isPlaying && !EditorApplication.isPaused)
            {
                _fpsFrames++;
            }
            double now = EditorApplication.timeSinceStartup;
            if (now < _nextRefresh)
            {
                return;
            }
            bool soon = _nextRefresh == 0;
            _nextRefresh = now + (EditorApplication.isPlaying ? PLAY_REFRESH : EDIT_REFRESH);
            if (now - _fpsSince > 0.01)
            {
                _fps = (float)(_fpsFrames / (now - _fpsSince));
            }
            _fpsFrames = 0;
            _fpsSince = now;
            if (!Shown)
            {
                return;
            }
            Rate(false);
            long signature = Signature();
            string line = IsShown("consoleline") ? EditorContext.ConsoleLineRaw() : null;
            bool lineChanged = !ReferenceEquals(line, _consoleShown);
            if (soon || signature != _signature || lineChanged)
            {
                _signature = signature;
                Refresh(lineChanged); // the line is not in the facts' key
            }
        }

        /// <summary>The facts that change without an editor event, as numbers: console counts, compiling, profiler, git, target, pipeline, time scale</summary>
        private static long Signature()
        {
            EditorContext.ConsoleCounts(out int errors, out int warnings, out int logs);
            bool recording = UnityEditorInternal.ProfilerDriver.enabled;
            long h = 17;
            h = h * 31 + errors;
            h = h * 31 + warnings;
            h = h * 31 + (EditorApplication.isCompiling ? 1 : 0) + (EditorApplication.isUpdating ? 2 : 0) + (EditorUtility.scriptCompilationFailed ? 4 : 0)
                + (EditorApplication.isPlaying ? 8 : 0) + (EditorApplication.isPaused ? 16 : 0) + (recording ? 32 : 0);
            h = h * 31 + EditorContext.LastAssetVersion;
            h = h * 31 + ProjectGit.Changed;
            h = h * 31 + (ProjectGit.Branch?.GetHashCode() ?? 0);
            h = h * 31 + (int)EditorUserBuildSettings.activeBuildTarget;
            h = h * 31 + (GraphicsSettings.currentRenderPipeline != null ? GraphicsSettings.currentRenderPipeline.GetHashCode() : 0);
            h = h * 31 + Time.timeScale.GetHashCode();
            return (h);
        }

        /// <summary>
        /// The fps and time scale chips alone: each text set only when its number changes, the fps from strings made
        /// once (0 to 999), so a running game costs no allocation here
        /// </summary>
        private void Rate(bool force)
        {
            bool playing = EditorApplication.isPlaying && !EditorApplication.isPaused;
            int fps = playing && _fps > 0 ? Mathf.Clamp(Mathf.RoundToInt(_fps), 0, s_fpsTexts.Length - 1) : -1;
            if (force || fps != _fpsShown)
            {
                _fpsShown = fps;
                string text = fps < 0 ? "" : s_fpsTexts[fps] ?? (s_fpsTexts[fps] = fps + " fps");
                Set(_rate, "", text, fps >= 0 && fps < 30 ? "warn" : "faint", "Editor frames a second in Play", null, fps >= 0);
            }
            float scale = EditorApplication.isPlaying ? Time.timeScale : 1f;
            if (force || scale != _scaleShown)
            {
                _scaleShown = scale;
                bool scaled = Mathf.Abs(scale - 1f) > 0.001f;
                Set(_scale, "", scaled ? $"×{scale:0.##}" : "", scale == 0f ? "warn" : "on", "Time.timeScale", null, scaled);
            }
        }

        // ---- the facts, each in its chip ----

        public void Refresh(bool force)
        {
            style.display = Shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!Shown)
            {
                return;
            }
            EditorContext.Facts f = EditorContext.Read(_fps);
            string key = f.Key();
            if (!force && key == _lastKey)
            {
                return;
            }
            _lastKey = key;

            // mode: Unity's own Play / Pause button in Play, as on its toolbar; the word alone in the editor; a glyph for the rest
            bool editing = f.ModeText == "Editor";
            bool button = editing || (f.Playing && !f.Compiling && !f.Importing && !f.CompileErrors);
            string tone = f.CompileErrors ? "bad" : f.Compiling || f.Importing ? "warn" : f.Playing ? (f.Paused ? "warn" : "good") : "faint";
            string glyph = f.CompileErrors ? "⊘" : f.Compiling ? "⟳" : f.Importing ? "⇣" : button ? "" : "▶";
            Set(_mode, glyph, f.ModeText, tone, f.CompileErrors ? "Scripts do not compile: the Console has the errors" : "The editor's mode", f.CompileErrors ? OpenConsole : (Action)null, true, !button || editing ? null : f.Paused ? Icons.Pause : Icons.Play);
            Rate(true);

            // the prefab being edited
            Set(_prefab, "", f.PrefabStage, "warn", "A prefab is open in isolation: the scenes are behind it", f.PrefabAsset != null ? () => PingAndSelect(f.PrefabAsset) : (Action)null, f.PrefabStage != null, Icons.Prefab);

            // scenes: one chip, or one list when there are 2 or more
            Scenes(f.Scenes);

            // selection
            Set(_selection, "", f.Selection, "select", f.SelectionTip, f.SelectionObject != null ? () => EditorGUIUtility.PingObject(f.SelectionObject) : (Action)null, f.Selection != null,
                f.SelectionObject == null ? null : f.SelectionIsAsset ? AssetPreview.GetMiniThumbnail(f.SelectionObject) : Icons.GameObject);

            // the Project window's last pick, when the selection has moved elsewhere (else the selection chip shows it)
            string asset = EditorContext.LastAsset;
            bool other = asset != null && AssetDatabase.GetAssetPath(Selection.activeObject) != asset;
            UnityEngine.Object assetObject = other ? AssetDatabase.LoadMainAssetAtPath(asset) : null;
            Set(_project, "", other ? System.IO.Path.GetFileName(asset) : "", "faint", other ? $"Last pick in the Project window: {asset}\nClaude gets it with the question" : "",
                assetObject != null ? () => PingAndSelect(assetObject) : (Action)null, other && assetObject != null, assetObject != null ? AssetDatabase.GetCachedIcon(asset) : null);

            // the Console's selected line: more context for Claude
            _consoleShown = IsShown("consoleline") ? EditorContext.ConsoleLineRaw() : null; // the same rule as Tick, or it would refresh forever
            string firstLine = FirstLine(_consoleShown);
            Set(_consoleLine, "", firstLine, "faint", firstLine.Length == 0 ? "" : "Line selected in the Console (goes to Claude as more context):\n" + EditorContext.ConsoleSelection(),
                OpenConsole, firstLine.Length > 0, firstLine.Length > 0 ? Icons.Console : null);

            // console: only when there is something to see; the chip takes the errors' red, the warnings keep their orange
            string console = f.Errors > 0 ? $"⊗ {f.Errors}" : "";
            if (f.Warnings > 0)
            {
                console += console.Length > 0 ? $"  <color=#F0B43C>⚠ {f.Warnings}</color>" : $"⚠ {f.Warnings}";
            }
            // a line selected in the Console: one more, as an info, the one that goes to Claude
            if (firstLine.Length > 0)
            {
                console += console.Length > 0 ? "  <color=#C8C8C8>ⓘ 1</color>" : "ⓘ 1";
            }
            Set(_console, "", console, f.Errors > 0 ? "bad" : f.Warnings > 0 ? "warn" : "faint", $"Console: {f.Errors} error{(f.Errors == 1 ? "" : "s")}, {f.Warnings} warning{(f.Warnings == 1 ? "" : "s")}, {f.Logs} message{(f.Logs == 1 ? "" : "s")}" + (firstLine.Length > 0 ? "\n1 line selected (goes to Claude)" : ""), OpenConsole, console.Length > 0);

            // profiler
            string profiler = f.ProfilerRecording ? "Profiler" : "";
            Set(_profiler, "◉", profiler, "bad", "The Profiler is recording (it slows the game, window open or not)", () => EditorApplication.ExecuteMenuItem("Window/Analysis/Profiler"), profiler.Length > 0);

            // git
            string git = f.GitBranch;
            if (git != null && f.GitChanged > 0)
            {
                git += $"  +{f.GitChanged}";
            }
            Set(_git, "⎇", git, f.GitChanged > 0 ? "on" : "faint", git == null ? "" : $"Git branch {f.GitBranch}" + (f.GitChanged > 0 ? $"\n{f.GitChanged} changed file{(f.GitChanged == 1 ? "" : "s")} (not committed)" : "\nNothing to commit"), null, git != null);

            // target and pipeline
            Set(_target, "", f.Target + (f.Pipeline != null ? " · " + f.Pipeline : ""), "faint", $"Build target {f.Target}" + (f.Pipeline != null ? $", render pipeline {f.Pipeline}" : ""), () => EditorApplication.ExecuteMenuItem("File/Build Profiles"));
        }

        private void Scenes(List<EditorContext.SceneFact> scenes)
        {
            _scenes.style.display = IsShown("scenes") ? DisplayStyle.Flex : DisplayStyle.None;
            bool folded = scenes.Count > MAX_SCENE_CHIPS;
            int chips = folded ? 1 : scenes.Count;
            while (_sceneChips.Count < chips)
            {
                Chip chip = Make("scenes");
                _sceneChips.Add(chip);
                _scenes.Add(chip.Root);
            }
            for (int i = 0; i < _sceneChips.Count; i++)
            {
                _sceneChips[i].Root.style.display = i < chips ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (folded)
            {
                EditorContext.SceneFact first = scenes[0]; // the main scene, first in the Hierarchy (the active one is marked in the list)
                bool dirty = scenes.Any(s => s.Dirty);
                string list = string.Join("\n", scenes.Select(s => (s.Active ? "● " : "    ") + s.Name + (s.Dirty ? "  (unsaved)" : "")));
                Chip chip = _sceneChips[0];
                Set(chip, "", $"{first.Name}{(dirty ? " ●" : "")}  +{scenes.Count - 1} ▾", "on", $"{scenes.Count} scenes open:\n{list}\nClick for the list", () => SceneList(chip, scenes), true, Icons.Scene);
                return;
            }
            for (int i = 0; i < chips; i++)
            {
                EditorContext.SceneFact s = scenes[i];
                string path = s.Path;
                Set(_sceneChips[i], "", s.Name + (s.Dirty ? " ●" : ""), s.Active ? "on" : "faint",
                    (string.IsNullOrEmpty(path) ? "Untitled scene" : path) + (s.Active ? "\nActive scene" : "") + (s.Dirty ? "\nUnsaved changes" : ""),
                    string.IsNullOrEmpty(path) ? (Action)null : () => PingAndSelect(AssetDatabase.LoadAssetAtPath<SceneAsset>(path)), true, i == 0 ? Icons.Scene : null);
            }
        }

        /// <summary>Every open scene under the chip; a pick pings and selects its asset</summary>
        private static void SceneList(Chip chip, List<EditorContext.SceneFact> scenes)
        {
            GenericMenu menu = new GenericMenu();
            foreach (EditorContext.SceneFact s in scenes)
            {
                GUIContent item = new GUIContent(s.Name + (s.Dirty ? "  ●" : "") + (s.Active ? "  (active)" : ""));
                string path = s.Path;
                if (string.IsNullOrEmpty(path))
                {
                    menu.AddDisabledItem(item, s.Active);
                    continue;
                }
                menu.AddItem(item, s.Active, () => PingAndSelect(AssetDatabase.LoadAssetAtPath<SceneAsset>(path)));
            }
            menu.DropDown(chip.Root.worldBound);
        }

        private static void PingAndSelect(UnityEngine.Object asset)
        {
            if (asset == null)
            {
                return;
            }
            Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }

        private static string FirstLine(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return ("");
            }
            text = text.TrimStart();
            int end = text.IndexOf('\n');
            string line = end < 0 ? text : text.Substring(0, end);
            return (line.Length > 48 ? line.Substring(0, 48) + "…" : line);
        }

        private static void OpenConsole()
        {
            EditorApplication.ExecuteMenuItem("Window/General/Console");
        }

        /// <summary>The right-click menu; on a chip it offers to hide that part</summary>
        private void Menu(string id)
        {
            GenericMenu menu = new GenericMenu();
            if (id != null)
            {
                string label = Parts.FirstOrDefault(p => p.Id == id).Label;
                menu.AddItem(new GUIContent($"Hide {label} (Undo brings it back)"), false, () => SetShown(id, false));
            }
            List<string> hidden = State.Hidden.Where(h => Parts.Any(p => p.Id == h)).ToList();
            foreach (string h in hidden)
            {
                menu.AddItem(new GUIContent("Show/" + Parts.First(p => p.Id == h).Label), false, () => SetShown(h, true));
            }
            menu.AddSeparator("");
            menu.AddItem(new GUIContent("Settings..."), false, () => SettingsService.OpenProjectSettings(ClaudePreferences.PATH));
            menu.AddItem(new GUIContent("Copy as text"), false, () => EditorGUIUtility.systemCopyBuffer = EditorContext.Snapshot());
            menu.AddItem(new GUIContent("Hide the editor context (Settings brings it back)"), false, () => Shown = false);
            menu.ShowAsContext();
        }

        // ---- chips ----

        private Chip Add(string id)
        {
            Chip chip = Make(id);
            chip.Root.name = "ctx-" + id;
            Add(chip.Root);
            return (chip);
        }

        private Chip Make(string id)
        {
            Chip chip = new Chip { Id = id, Root = new VisualElement(), Icon = new VisualElement(), Glyph = new Label(), Text = new Label() };
            chip.Root.AddToClassList("ctx-chip");
            chip.Icon.AddToClassList("ctx-icon");
            chip.Glyph.AddToClassList("ctx-glyph");
            chip.Text.AddToClassList("ctx-text");
            chip.Root.Add(chip.Icon);
            chip.Root.Add(chip.Glyph);
            chip.Root.Add(chip.Text);
            chip.Root.RegisterCallback<ClickEvent>(e =>
            {
                if (e.button == 0 && chip.Click != null)
                {
                    chip.Click();
                }
            });
            chip.Root.RegisterCallback<ContextClickEvent>(e =>
            {
                e.StopPropagation();
                Menu(chip.Id);
            });
            return (chip);
        }

        private static readonly string[] Tones = { "faint", "on", "select", "good", "warn", "bad" };
        private static readonly string[] ToneClasses = Tones.Select(t => "ctx-" + t).ToArray();

        private static void Set(Chip chip, string glyph, string text, string tone, string tip, Action click, bool visible = true, Texture icon = null)
        {
            visible &= IsShown(chip.Id);
            chip.Root.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            if (!visible)
            {
                return;
            }
            chip.Icon.style.backgroundImage = icon as Texture2D;
            chip.Icon.style.display = icon != null ? DisplayStyle.Flex : DisplayStyle.None;
            chip.Glyph.text = glyph;
            chip.Glyph.style.display = string.IsNullOrEmpty(glyph) ? DisplayStyle.None : DisplayStyle.Flex;
            chip.Text.text = text ?? "";
            chip.Root.tooltip = tip ?? "";
            chip.Click = click;
            for (int i = 0; i < Tones.Length; i++)
            {
                chip.Root.EnableInClassList(ToneClasses[i], Tones[i] == tone);
            }
            chip.Root.EnableInClassList("ctx-click", click != null);
        }

        /// <summary>Unity's own icons, the dark-skin ones when the editor is dark; read once</summary>
        private static class Icons
        {
            private static Texture s_play, s_pause, s_scene, s_prefab, s_gameObject;
            public static Texture Play { get { return (s_play = s_play ? s_play : Find("PlayButton")); } }
            public static Texture Pause { get { return (s_pause = s_pause ? s_pause : Find("PauseButton")); } }
            public static Texture Scene { get { return (s_scene = s_scene ? s_scene : AssetPreview.GetMiniTypeThumbnail(typeof(SceneAsset))); } }
            public static Texture Prefab { get { return (s_prefab = s_prefab ? s_prefab : Find("Prefab Icon")); } }
            private static Texture s_console;
            public static Texture Console { get { return (s_console = s_console ? s_console : Find("UnityEditor.ConsoleWindow")); } }
            public static Texture GameObject { get { return (s_gameObject = s_gameObject ? s_gameObject : AssetPreview.GetMiniTypeThumbnail(typeof(GameObject))); } }

            private static Texture Find(string name)
            {
                Texture dark = EditorGUIUtility.isProSkin ? EditorGUIUtility.FindTexture("d_" + name) : null;
                return (dark != null ? dark : EditorGUIUtility.FindTexture(name));
            }
        }
    }

    /// <summary>
    /// The project's git state for the strip and the question's context, read without blocking the editor: the branch
    /// from .git/HEAD (a file read), the changed files from `git status --porcelain` run on a thread, at most every 20 s
    /// or soon after the project changed. No git, no repository: nothing shown.
    /// </summary>
    internal static class ProjectGit
    {
        private const double EVERY = 20.0;
        private static string s_branch;
        private static int s_changed = -1;
        private static double s_next;
        private static bool s_running;
        private static string s_root;

        public static string Branch { get { Poke(); return (s_branch); } }
        public static int Changed { get { Poke(); return (s_changed); } }

        public static void Soon()
        {
            s_next = Math.Min(s_next, EditorApplication.timeSinceStartup + 2.0); // let the import settle, then count
        }

        private static void Poke()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < s_next || s_running)
            {
                return;
            }
            s_next = now + EVERY;
            s_root = s_root ?? FindRoot(ClaudePaths.Project);
            if (s_root == null)
            {
                s_branch = null;
                return;
            }
            s_branch = ReadBranch(s_root);
            s_running = true;
            ThreadPool.QueueUserWorkItem(_ => Count(s_root));
        }

        private static string FindRoot(string from)
        {
            for (string dir = from; !string.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
            {
                if (Directory.Exists(Path.Combine(dir, ".git")) || File.Exists(Path.Combine(dir, ".git")))
                {
                    return (dir);
                }
            }
            return (null);
        }

        private static string ReadBranch(string root)
        {
            try
            {
                string git = Path.Combine(root, ".git");
                if (File.Exists(git)) // a worktree: "gitdir: path"
                {
                    string line = File.ReadAllText(git).Trim();
                    git = line.StartsWith("gitdir:") ? Path.GetFullPath(Path.Combine(root, line.Substring(7).Trim())) : git;
                }
                string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                return (head.StartsWith("ref: refs/heads/") ? head.Substring(16) : head.Length >= 7 ? head.Substring(0, 7) : head);
            }
            catch (Exception)
            {
                return (null);
            }
        }

        private static void Count(string root)
        {
            int changed = -1;
            try
            {
                using (Process p = new Process())
                {
                    p.StartInfo = new ProcessStartInfo("git", "status --porcelain --untracked-files=normal")
                    {
                        WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true,
                    };
                    p.Start();
                    string output = p.StandardOutput.ReadToEnd();
                    if (p.WaitForExit(5000) && p.ExitCode == 0)
                    {
                        changed = output.Split('\n').Count(l => l.Trim().Length > 0);
                    }
                }
            }
            catch (Exception)
            {
                changed = -1; // no git on this computer: the branch alone is shown
            }
            s_changed = changed;
            s_running = false;
        }
    }
}
