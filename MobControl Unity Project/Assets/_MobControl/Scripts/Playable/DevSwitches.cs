using UnityEngine;

namespace MobControl.Playable
{
    /// <summary>
    /// Development only: switches read from the page's address, so one Build Develop can be tried many ways on the
    /// phone without rebuilding (iframe.html?pr=1&amp;shadows=0&amp;crowd=0 ...). Each is a letter-word key with a number;
    /// absent means "as built". Outside Luna (the editor) nothing is set.
    /// </summary>
    public static class DevSwitches
    {
        private static string s_query;

        /// <summary>The number after `key=` in the page's address, or the fallback.</summary>
        public static float Get(string key, float fallback)
        {
            string query = Query();
            int at = query.IndexOf(key + "=", System.StringComparison.Ordinal);
            if (at < 0 || (at > 0 && query[at - 1] != '&' && query[at - 1] != '?'))
            {
                return (fallback);
            }
            int start = at + key.Length + 1;
            int end = query.IndexOf('&', start);
            string value = end < 0 ? query.Substring(start) : query.Substring(start, end - start);
            float parsed;
            return (float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed) ? parsed : fallback);
        }

        /// <summary>The switches in force, for the FPS plate; empty when none.</summary>
        public static string Summary()
        {
            string query = Query();
            return (query.Length > 1 ? query.Substring(1) : "");
        }

        private static string Query()
        {
            if (s_query == null)
            {
                s_query = "";
#if UNITY_LUNA
                string q = "";
                Bridge.Script.Write("try { q = String(window.location.search || ''); } catch (e) { q = ''; }");
                s_query = q ?? "";
#endif
            }
            return (s_query);
        }
    }
}
