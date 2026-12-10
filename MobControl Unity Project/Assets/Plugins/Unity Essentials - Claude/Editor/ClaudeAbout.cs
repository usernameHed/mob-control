using System.IO;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The chat's version and its About box: Project Settings > UnityEssentials > Claude, the window tab's menu and
    /// Unity Essentials > Claude > About. Raise VERSION with each store release and add its line to the README's Versions.
    /// </summary>
    public static class ClaudeAbout
    {
        public const string VERSION = "1.1.0";
        public const string PRODUCT = "Claude in Unity";
        public const string STORE_URL = "https://u3d.as/4o54";

        [MenuItem("Unity Essentials/" + ClaudePreferences.NAME + "/About")]
        public static void Show()
        {
            ClaudeConnect.Status s = ClaudeConnect.Last;
            string claude = s == null ? "not checked yet" : s.Installed ? s.Version.Replace(" (Claude Code)", "") : "not found on this computer";
            string message = $"Version {VERSION}\n\nClaude Code's chat inside the Unity editor.\nUnity Essentials, by UsernameHed.\n\nClaude Code: {claude}\nUnity: {Application.unityVersion}";
            int picked = EditorUtility.DisplayDialogComplex(PRODUCT, message, "Close", "Store page", "Read me");
            if (picked == 1)
            {
                Application.OpenURL(STORE_URL);
            }
            else if (picked == 2)
            {
                OpenReadme();
            }
        }

        /// <summary>The README beside the Editor folder, found from the assembly (the store layout differs from the repository's)</summary>
        private static void OpenReadme()
        {
            foreach (string guid in AssetDatabase.FindAssets("UnityEssentials.Claude.Editor t:AssemblyDefinitionAsset"))
            {
                string folder = Path.GetDirectoryName(Path.GetDirectoryName(AssetDatabase.GUIDToAssetPath(guid)));
                string readme = Path.Combine(folder ?? "", "README.md").Replace('\\', '/');
                Object asset = AssetDatabase.LoadAssetAtPath<Object>(readme);
                if (asset != null)
                {
                    AssetDatabase.OpenAsset(asset);
                    return;
                }
            }
            Application.OpenURL(STORE_URL);
        }
    }
}
