using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Project Settings > UnityEssentials > Claude, next to Peek And BookMark's page: the connection, which dashboard
    /// project this Unity project talks to, the chat's defaults, and the offline copy.
    /// </summary>
    public static class ClaudePreferences
    {
        public const string NAME = "Claude";
        public const string PATH = "Project/UnityEssentials/" + NAME;

        private const string FONT_SIZE_KEY = "UnityEssentials.Claude.FontSize";
        public const int DefaultFontSize = 13;
        public static int FontSize { get { return (Mathf.Clamp(EditorPrefs.GetInt(FONT_SIZE_KEY, DefaultFontSize), 10, 20)); } }

        // Claude Code on this computer may run shell commands without asking (nobody can answer a question in the chat's
        // mode): what profiling, waiting for Unity, builds and git need. Off: it reads and edits files only.
        private const string RUN_COMMANDS_KEY = "UnityEssentials.Claude.RunCommands";
        public static bool RunCommands { get { return (EditorPrefs.GetBool(RUN_COMMANDS_KEY, true)); } }

        private static readonly HashSet<string> Keywords = new HashSet<string>(new[]
        {
#if !UNITYESSENTIALS_CLAUDE_STORE
            "UnityEssential", "UnityEssentials", "Unity Essentials", "Claude", "chat", "dashboard", "AI", "assistant",
#else
            "UnityEssential", "UnityEssentials", "Unity Essentials", "Claude", "chat", "AI", "assistant",
#endif
        });

        [SettingsProvider]
        private static SettingsProvider Create()
        {
            return (new SettingsProvider(PATH, SettingsScope.Project)
            {
                label = NAME,
                guiHandler = _ => Draw(),
                keywords = Keywords,
            });
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>Which dashboard project this chat is (the dashboard's owner only)</summary>
        private static void ProjectSection()
        {
            Section("Project");
            string current = ProjectKey.Current;
            string typed = EditorGUILayout.DelayedTextField(new GUIContent("Dashboard project", "\"gh:owner/repo\", read from this repository's GitHub remote; type another to override, empty to read it again"), current);
            if (typed != current)
            {
                ProjectKey.Current = typed.Trim().ToLowerInvariant() == ProjectKey.FromGitRemote() ? "" : typed.Trim();
            }
            EditorGUILayout.LabelField(" ", string.IsNullOrEmpty(ProjectKey.FromGitRemote()) ? "No GitHub remote found: type the project's id." : $"From git: {ProjectKey.FromGitRemote()}", EditorStyles.miniLabel);
        }
#endif

        private static void Draw()
        {
            EditorGUILayout.Space(4);
#if !UNITYESSENTIALS_CLAUDE_STORE
            bool dashboard = ClaudeConnect.ShowDashboard;
            EditorGUILayout.HelpBox(dashboard ? "Claude Preferences\nThe same Claude chat as the dashboard's project, inside Unity." : "Claude Preferences\nClaude Code's chat inside Unity, with your own Claude account.", MessageType.None);
#else
            EditorGUILayout.HelpBox("Claude Preferences\nClaude Code's chat inside Unity, with your own Claude account.", MessageType.None);
#endif
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Version", ClaudeAbout.VERSION);
                if (GUILayout.Button("About", GUILayout.Width(80)))
                {
                    ClaudeAbout.Show();
                }
            }
            EditorGUILayout.LabelField("Right-click the main toolbar to show / hide or reposition the Claude button.", EditorStyles.miniLabel);

            Section("Connection");
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (dashboard)
            {
                EditorGUILayout.LabelField("Dashboard", DashboardClient.BaseUrl);
            }
            EditorGUILayout.LabelField("State", GuestChat.Active ? (GuestClaude.ReadOnlyHere ? "Claude Code on this computer (read only here)" : "Claude Code on this computer") : DashboardClient.SignedIn ? "Signed in (30-day session, kept outside the project)" : "Signed out");
#else
            EditorGUILayout.LabelField("State", GuestChat.Active ? (GuestClaude.ReadOnlyHere ? "Claude Code on this computer (read only here)" : "Claude Code on this computer") : "Not connected");
#endif
            using (new EditorGUILayout.HorizontalScope())
            {
                if (DashboardClient.SignedIn)
                {
                    if (GUILayout.Button("Sign out", GUILayout.Width(160)))
                    {
                        DashboardClient.SignOut();
                    }
                }
                else if (GUILayout.Button("Connect...", GUILayout.Width(120)))
                {
                    ClaudeChatWindow.Open();
                }
#if !UNITYESSENTIALS_CLAUDE_STORE
                if (dashboard && GUILayout.Button("Open the dashboard", GUILayout.Width(160)))
                {
                    Application.OpenURL(DashboardClient.BaseUrl);
                }
#endif
            }

#if !UNITYESSENTIALS_CLAUDE_STORE
            if (dashboard)
            {
                ProjectSection();
            }
#endif

            Section("Chat");
            bool run = EditorGUILayout.ToggleLeft(new GUIContent("Let Claude run commands (recommended)", "Claude Code on this computer may run shell commands without asking: it needs them to profile, wait for Unity, build and use git. Off: it only reads and edits files."), RunCommands);
            if (run != RunCommands)
            {
                EditorPrefs.SetBool(RUN_COMMANDS_KEY, run);
            }
            bool strip = EditorGUILayout.ToggleLeft(new GUIContent("Editor context above the box", "One quiet line: mode, scenes, selection, console, profiler, git branch, target. The same facts go to Claude with each question either way."), EditorContextStrip.Shown);
            if (strip != EditorContextStrip.Shown)
            {
                EditorContextStrip.Shown = strip;
            }
            using (new EditorGUI.DisabledScope(!strip))
            {
                EditorGUI.indentLevel++;
                foreach ((string id, string label) in EditorContextStrip.Parts)
                {
                    bool shown = EditorContextStrip.IsShown(id);
                    if (EditorGUILayout.ToggleLeft(label, shown) != shown)
                    {
                        EditorContextStrip.SetShown(id, !shown);
                    }
                }
                EditorGUI.indentLevel--;
            }
            int font = EditorGUILayout.IntSlider("Text size", FontSize, 10, 20);
            if (font != FontSize)
            {
                EditorPrefs.SetInt(FONT_SIZE_KEY, font);
                ClaudeChatWindow.RefreshStyleOfOpenWindows();
            }
            int model = System.Array.IndexOf(ClaudeModels.Ids, ClaudeModels.Current(EditorPrefs.GetString("UnityEssentials.Claude.Model", ClaudeModels.DefaultModel)));
            int pickedModel = EditorGUILayout.Popup("Default model", Mathf.Max(0, model), ClaudeModels.Names);
            if (pickedModel != model)
            {
                EditorPrefs.SetString("UnityEssentials.Claude.Model", ClaudeModels.Ids[pickedModel]);
            }
            int effort = System.Array.IndexOf(ClaudeModels.Efforts, EditorPrefs.GetString("UnityEssentials.Claude.Effort", ClaudeModels.DefaultEffort));
            int pickedEffort = EditorGUILayout.Popup("Default effort", Mathf.Max(0, effort), ClaudeModels.Efforts);
            if (pickedEffort != effort)
            {
                EditorPrefs.SetString("UnityEssentials.Claude.Effort", ClaudeModels.Efforts[pickedEffort]);
            }

            Section("Offline copy");
            EditorGUILayout.LabelField("Waiting to send", $"{ChatCache.Waiting().Count} question(s)");
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Last copy of the conversations, kept in Library/", GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Clear", GUILayout.Width(80)) && EditorUtility.DisplayDialog("Claude", "Clear the offline copy of the conversations? Questions waiting to be sent are kept.", "Clear", "Cancel"))
                {
                    ChatCache.ClearCopies();
                }
            }
        }

        private static void Section(string title)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        [MenuItem("Unity Essentials/" + NAME + "/Settings")]
        private static void OpenSettings()
        {
            SettingsService.OpenProjectSettings(PATH);
        }
    }
}
