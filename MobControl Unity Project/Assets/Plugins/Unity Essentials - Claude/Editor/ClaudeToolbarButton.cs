#if UNITY_6000_3_OR_NEWER
using UnityEditor;
using UnityEditor.Overlays;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Claude's mark in the main toolbar, docked left with the other Unity Essentials buttons (Peek's star): opens the
    /// chat, or brings it to the front. Its menu (the toolbar's "...") holds Settings, as Peek's does; Hide is Unity's.
    /// </summary>
    [InitializeOnLoad]
    internal static class ClaudeToolbarButton
    {
        internal const string PATH = "Unity Essentials/Claude";
        private const string SHOWN_ONCE_KEY = "UnityEssentials.Claude.ToolbarShownOnce";
        private static Texture2D s_icon;

        // Unity 6.3 adds a script's toolbar button hidden, to be turned on by hand (right-click the toolbar). The plugin
        // turns its own button on once, the first time it loads; after that Unity keeps the user's choice, Hide included.
        static ClaudeToolbarButton()
        {
            if (EditorPrefs.GetBool(SHOWN_ONCE_KEY, false))
            {
                return;
            }
            EditorApplication.delayCall -= ShowOnce;
            EditorApplication.delayCall += ShowOnce;
        }

        private static void ShowOnce()
        {
            foreach (EditorWindow window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (window.GetType().Name != "MainToolbarWindow" || !window.TryGetOverlay(PATH, out Overlay overlay))
                {
                    continue;
                }
                overlay.displayed = true;
                EditorPrefs.SetBool(SHOWN_ONCE_KEY, true);
                return;
            }
            // the toolbar not found (Unity's internal MainToolbarWindow renamed in a later Unity): said once per session
            if (!SessionState.GetBool(SHOWN_ONCE_KEY, false))
            {
                SessionState.SetBool(SHOWN_ONCE_KEY, true);
                Debug.Log("Claude: right-click the main toolbar and turn on \"Unity Essentials/Claude\" to show its button.");
            }
        }

        // What the button says while Claude works for more than thinking: the mark turns and "processing"
        // shows, with the latest step as its tooltip. Set by the chat window as it reads the conversation. The mark's rays
        // repeat every 60 degrees, so four pictures drawn once (0, 15, 30, 45 degrees) turn it: a step is the toolbar
        // rebuilt with the next picture, ten times a second and only while processing, nothing is drawn per frame.
        private static bool s_processing;
        private static string s_step = "";
        private static Texture2D[] s_frames;
        private static int s_frame;
        private static double s_nextFrame;
        // the toolbar's element showing the icon, found once: turning it swaps its texture, where MainToolbar.Refresh rebuilt
        // the whole button ten times a second (about 100 KB of garbage a second while Claude worked)
        private static VisualElement s_iconElement;
        private static Texture2D s_shown;
        // Unity's internal MainToolbarWindow not found (a later Unity): the element is looked for once a second at most and the
        // public MainToolbar.Refresh turns the mark once a second instead of ten times, so nothing is rebuilt per frame
        private const double FALLBACK_EVERY = 1.0;
        private static double s_nextSearch, s_nextRefresh;

        internal static void SetProcessing(bool processing, string step)
        {
            step = step ?? "";
            if (processing == s_processing && (!processing || step == s_step))
            {
                return;
            }
            bool started = processing && !s_processing;
            s_processing = processing;
            s_step = step;
            if (started)
            {
                s_nextFrame = EditorApplication.timeSinceStartup;
                EditorApplication.update -= Turn;
                EditorApplication.update += Turn;
            }
            if (!processing)
            {
                s_frame = 0;
            }
            MainToolbar.Refresh(PATH);
        }

        private static void Turn()
        {
            if (!s_processing)
            {
                EditorApplication.update -= Turn;
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            if (now < s_nextFrame)
            {
                return;
            }
            s_nextFrame = now + 0.1;
            s_frame = (s_frame + 1) % 4;
            if (!SwapIcon(Frame(), now) && now >= s_nextRefresh)
            {
                s_nextRefresh = now + FALLBACK_EVERY;
                MainToolbar.Refresh(PATH);
            }
        }

        private static bool SwapIcon(Texture2D next, double now)
        {
            if ((s_iconElement == null || s_iconElement.panel == null) && now >= s_nextSearch)
            {
                s_nextSearch = now + FALLBACK_EVERY;
                s_iconElement = FindIcon(s_shown);
            }
            if (s_iconElement == null)
            {
                return (false);
            }
            if (s_iconElement is Image image)
            {
                image.image = next;
            }
            else
            {
                s_iconElement.style.backgroundImage = new StyleBackground(next);
            }
            s_shown = next;
            return (true);
        }

        // the element whose picture is the texture last given to the button: an Image, or an inline background
        private static VisualElement FindIcon(Texture2D shown)
        {
            if (shown == null)
            {
                return (null);
            }
            try
            {
                foreach (Object window in Resources.FindObjectsOfTypeAll(typeof(EditorWindow)))
                {
                    if (window.GetType().Name != "MainToolbarWindow" || ((EditorWindow)window).rootVisualElement == null)
                    {
                        continue;
                    }
                    VisualElement found = ((EditorWindow)window).rootVisualElement.Query<VisualElement>()
                        .Where(e => e is Image i ? i.image == shown : e.style.backgroundImage.value.texture == shown).First();
                    if (found != null)
                    {
                        return (found);
                    }
                }
            }
            catch (System.Exception)
            {
                // the toolbar built another way: MainToolbar.Refresh turns the mark instead
            }
            return (null);
        }

        private static Texture2D Frame()
        {
            if (s_frames == null)
            {
                s_frames = new Texture2D[4];
                for (int i = 0; i < 4; i++)
                {
                    s_frames[i] = i == 0 ? s_icon : ClaudeMark.Icon(32, i * 15f);
                }
            }
            return (s_frames[s_frame]);
        }

        [MainToolbarElement(PATH, defaultDockPosition = MainToolbarDockPosition.Left, defaultDockIndex = 4)]
        private static MainToolbarElement CreateElement()
        {
            if (s_icon == null)
            {
                s_icon = ClaudeMark.Icon(32);
            }
            s_shown = s_processing ? Frame() : s_icon;
            s_iconElement = null; // a new button: its element is found again on the next turn
            s_nextSearch = 0;
            MainToolbarButton button = new MainToolbarButton(new MainToolbarContent(s_processing ? "processing" : "", s_shown,
#if !UNITYESSENTIALS_CLAUDE_STORE
                s_processing ? "Claude is working: " + (s_step.Length > 0 ? s_step : "running tools") : (GuestChat.Active ? "Open Claude: this project's chat" : "Open Claude: this project's chat from the dashboard")), ClaudeChatWindow.Open)
#else
                s_processing ? "Claude is working: " + (s_step.Length > 0 ? s_step : "running tools") : "Open Claude: this project's chat"), ClaudeChatWindow.Open)
#endif
            {
                displayed = true,
                populateContextMenu = menu =>
                {
                    menu.AppendAction("Settings", _ => SettingsService.OpenProjectSettings(ClaudePreferences.PATH));
#if !UNITYESSENTIALS_CLAUDE_STORE
                    if (!GuestChat.Active && ClaudeConnect.ShowDashboard)
                    {
                        menu.AppendAction("Open the dashboard", _ => Application.OpenURL(DashboardClient.BaseUrl));
                    }
#endif
                },
            };
            return (button);
        }
    }
}
#else
// Before Unity 6.3 there is no MainToolbar API: no toolbar button, the window opens from its menu (Cmd+Shift+K).
namespace UnityEssentials.Claude
{
    internal static class ClaudeToolbarButton
    {
        internal static void SetProcessing(bool processing, string step)
        {
        }
    }
}
#endif
