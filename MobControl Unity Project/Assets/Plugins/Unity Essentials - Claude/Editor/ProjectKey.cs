using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Which dashboard project this Unity project's chat belongs to: "gh:owner/repo", the id the dashboard gives a project
    /// from its GitHub repository. Read from the repository holding this Unity project, so the same plugin opens the
    /// right chat in any project; set by hand (Claude window menu) when the remote cannot be read.
    /// </summary>
    public static class ProjectKey
    {
        private const string PREF_KEY = "UnityEssentials.Claude.Project";

        public static string Current
        {
            get
            {
                string set = EditorPrefs.GetString(PREF_KEY + "." + Application.dataPath, "");
                return (string.IsNullOrEmpty(set) ? FromGitRemote() : set);
            }
            set
            {
                EditorPrefs.SetString(PREF_KEY + "." + Application.dataPath, value ?? "");
            }
        }

        public static string FromGitRemote()
        {
            // the Unity project sits in a subfolder of its repository (a common layout): look up from Assets for .git
            DirectoryInfo dir = new DirectoryInfo(Application.dataPath);
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".git")))
            {
                dir = dir.Parent;
            }
            if (dir == null)
            {
                return ("");
            }
            string config = Path.Combine(dir.FullName, ".git", "config");
            if (!File.Exists(config))
            {
                return ("");
            }
            Match m = Regex.Match(File.ReadAllText(config), @"url\s*=\s*\S*github\.com[:/]([\w.-]+)/([\w.-]+?)(\.git)?\s*$", RegexOptions.Multiline);
            return (m.Success ? $"gh:{m.Groups[1].Value}/{m.Groups[2].Value}".ToLowerInvariant() : "");
        }
    }
}
