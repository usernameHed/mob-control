using System;
using UnityEngine;

namespace MobControl.Playable
{
    /// <summary>
    /// The only place that talks to Luna. Everything else calls these, so the game runs the same in the editor
    /// (where Luna's runtime is not there) and in the playable.
    /// </summary>
    public static class LunaBridge
    {
        /// <summary>Raised when the ad is hidden (app switch, ad container paused): stop time and sound.</summary>
        public static event Action Paused;
        /// <summary>Raised when the ad is visible again.</summary>
        public static event Action Resumed;

        private static bool _ended;

        /// <summary>Call once at start (not in Awake: Luna's analytics ignore events logged that early).</summary>
        public static void Init()
        {
#if UNITY_LUNA
            Luna.Unity.LifeCycle.OnPause += OnPause;
            Luna.Unity.LifeCycle.OnResume += OnResume;
#endif
        }

        /// <summary>The store button. Luna picks the right "install" call for each ad network. With `replay` (the
        /// editor, and phone tests) the tap reloads the scene instead, so the loop can be played again and again.</summary>
        public static void OpenStore(bool replay)
        {
#if UNITY_LUNA
            if (!replay)
            {
                Luna.Unity.Playable.InstallFullGame();
                return;
            }
#endif
            Debug.Log("[Luna] OpenStore: replaying the scene (the shipped ad opens the store here)");
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex);
        }

        /// <summary>The end card is showing. Some networks (Mintegral, Vungle) require it; call it once.</summary>
        public static void GameEnded()
        {
            if (_ended)
            {
                return;
            }
            _ended = true;
#if UNITY_LUNA
            Luna.Unity.LifeCycle.GameEnded();
#else
            Debug.Log("[Luna] GameEnded");
#endif
        }

        public static void TutorialStarted() { Log("TutorialStarted"); }
        public static void TutorialComplete() { Log("TutorialComplete"); }
        public static void LevelWon() { Log("LevelWon"); }
        public static void LevelFailed() { Log("LevelFailed"); }
        public static void EndCardShown() { Log("EndCardShown"); }

        private static void Log(string eventName)
        {
#if UNITY_LUNA
            // Luna's built-in event types, so they show in Playworks' dashboards without setup.
            switch (eventName)
            {
                case "TutorialStarted": Luna.Unity.Analytics.LogEvent(Luna.Unity.Analytics.EventType.TutorialStarted, 0); break;
                case "TutorialComplete": Luna.Unity.Analytics.LogEvent(Luna.Unity.Analytics.EventType.TutorialComplete, 0); break;
                case "LevelWon": Luna.Unity.Analytics.LogEvent(Luna.Unity.Analytics.EventType.LevelWon, 1); break;
                case "LevelFailed": Luna.Unity.Analytics.LogEvent(Luna.Unity.Analytics.EventType.LevelFailed, 1); break;
                case "EndCardShown": Luna.Unity.Analytics.LogEvent(Luna.Unity.Analytics.EventType.EndCardShown, 0); break;
            }
#else
            Debug.Log("[Luna] " + eventName);
#endif
        }

        private static void OnPause() { if (Paused != null) { Paused(); } }
        private static void OnResume() { if (Resumed != null) { Resumed(); } }
    }
}
