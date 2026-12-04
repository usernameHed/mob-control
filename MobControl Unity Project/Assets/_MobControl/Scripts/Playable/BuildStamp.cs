using UnityEngine;

namespace MobControl.Playable
{
    /// <summary>
    /// "v1.0.0 · 13:58": the game's version (Player Settings, set by the PLAYABLE build setup) and when the playable
    /// was built, so a phone shows at a glance whether it runs the latest Build Develop.
    /// </summary>
    public static class BuildStamp
    {
        private static string s_text;

        public static string Text
        {
            get
            {
                if (s_text == null)
                {
                    s_text = "v" + Application.version + " · " + BuildTime();
                }
                return (s_text);
            }
        }

        /// the time the served page was written (Build Develop writes it), from the browser; "editor" in Unity
        private static string BuildTime()
        {
#if UNITY_LUNA
            string modified = "";
            Bridge.Script.Write("try { var d = new Date(document.lastModified); modified = ('0' + d.getHours()).slice(-2) + ':' + ('0' + d.getMinutes()).slice(-2) + ' ' + d.getDate() + '/' + (d.getMonth() + 1); } catch (e) { }");
            return (modified);
#else
            return ("editor");
#endif
        }
    }
}
