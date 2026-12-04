using System.Runtime.InteropServices;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// The game talks to the page of the WebGL template "KugleFullScreen" (installed by the build tool: Launch in Prod
    /// on WebGL > Install template). Every call does nothing out of a WebGL build, or with another template.
    ///
    /// Page -> game: once a GameObject is registered (Register), the page sends it, by SendMessage (only to this
    /// object, so no error when a game has not these methods... as long as the registered object has them):
    /// ClickOnStartFromCSS, UnityLoseFocus, UnityGainFocus, UnityLoseVisibility, UnityGainVisibility, OnResizeWindowFromCSS.
    /// Nothing is sent before Register.
    /// </summary>
    public static class KugleWebPage
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void KugleWebPage_Register(string receiver);
        [DllImport("__Internal")] private static extern void KugleWebPage_GameReady();
        [DllImport("__Internal")] private static extern void KugleWebPage_ShowStartScreen();
        [DllImport("__Internal")] private static extern void KugleWebPage_Reload();
        [DllImport("__Internal")] private static extern int KugleWebPage_IsMobile();
#endif

        /// the page sends its events (focus, visibility, Start clicked, resize) to this GameObject (a root object,
        /// found by its name by SendMessage)
        public static void Register(GameObject receiver)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            if (receiver != null)
            {
                KugleWebPage_Register(receiver.name);
            }
#endif
        }

        /// the first frame of the game is ready: the page hides its loading screen if the player already clicked Start
        public static void GameReady()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            KugleWebPage_GameReady();
#endif
        }

        /// shows the start screen of the page again (its Start button hides it)
        public static void ShowStartScreen()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            KugleWebPage_ShowStartScreen();
#endif
        }

        /// reloads the page (the whole game)
        public static void Reload()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            KugleWebPage_Reload();
#endif
        }

        /// a WebGL build running in a phone / tablet browser
        public static bool IsMobileBrowser
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return KugleWebPage_IsMobile() == 1;
#else
                return false;
#endif
            }
        }
    }
}
