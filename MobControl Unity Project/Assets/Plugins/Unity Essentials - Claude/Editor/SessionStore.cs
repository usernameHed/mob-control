using System;
using System.IO;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The dashboard session cookie, kept for every Unity project on this computer. A 30-day full session is a secret:
    /// it lives outside any project (never in git, never in EditorPrefs' shared plist), in a file only this user reads.
    /// </summary>
    public static class SessionStore
    {
        private static readonly string Folder = UnityEngine.Application.platform == UnityEngine.RuntimePlatform.WindowsEditor
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity Essentials", "Claude")
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Library", "Application Support", "Unity Essentials", "Claude");
        private static readonly string FilePath = Path.Combine(Folder, "dashboard-session");
        private static string s_cookie;

        /// <summary>The cookie as sent back: "__Host-dash=..."; empty when signed out</summary>
        public static string Cookie
        {
            get
            {
                if (s_cookie == null)
                {
                    // a project seen as a buyer sees it (the demo of the store video): no dashboard session there
                    s_cookie = !ClaudeConnect.AsBuyer && File.Exists(FilePath) ? File.ReadAllText(FilePath).Trim() : "";
                }
                return (s_cookie);
            }
        }

        public static void Save(string cookie)
        {
            if (string.IsNullOrEmpty(cookie) || cookie == s_cookie)
            {
                return;
            }
            s_cookie = cookie;
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, cookie);
            // owner read and write only: another account on this Mac cannot borrow the session
            // (Windows: the user's own LocalAppData is already closed to other accounts)
            try
            {
                if (UnityEngine.Application.platform != UnityEngine.RuntimePlatform.WindowsEditor)
                {
                    System.Diagnostics.Process.Start("chmod", $"600 \"{FilePath}\"")?.WaitForExit(2000);
                }
            }
            catch (Exception) { }
        }

        public static void Clear()
        {
            s_cookie = "";
            if (File.Exists(FilePath) && !ClaudeConnect.AsBuyer)
            {
                File.Delete(FilePath);
            }
        }
    }
}
