// Copyright (c) Scott Doxey. All Rights Reserved. Licensed under the MIT License. See LICENSE in the project root for license information.
// The MIT License text is in "Third-Party Notices.txt" at the root of the plugin. Changed since.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject;

namespace UnityEssentials.ExcludedFolderForBuild
{
    /// <summary>
    /// Leaves the folders listed in the ExcludedFolderForBuildPath asset out of every build: before the build each
    /// folder "Assets/A/Test" becomes "Assets/A/.Test" (Unity ignores names starting with a dot), and goes back after.
    /// What was hidden is written in Library/ (survives a reload), so a failed or canceled build (no post-process) is
    /// put back too, on the next editor update.
    /// Safe: a folder is hidden only when it exists and has no hidden copy yet (both there: the build stops with an
    /// error, nothing is deleted), and is shown again only when its place is free. Nothing is ever deleted.
    /// No ExcludedFolderForBuildPath asset in the project: nothing is done (the build setups can also remove folders).
    /// </summary>
    public class BuildToolsRemoverEditorFolder : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder
        {
            get { return 0; }
        }

        //the folders hidden and not shown yet: first line "build" or "manual", then "visible|hidden" per folder
        private const string RECORD_PATH = "Library/UnityEssentials_ExcludedFolder_Hidden";

        public void OnPreprocessBuild(BuildReport report)
        {
            if (FoldersOfAsset().Count == 0)
            {
                return;
            }
            //a manual Hide not shown yet: shown first, then hidden again for this build
            if (File.Exists(RECORD_PATH) && !ShowFromRecord())
            {
                throw new BuildFailedException("Excluded folders: the folders hidden before could not be shown again (see the Console).");
            }
            string error = Hide(false);
            if (error != null)
            {
                throw new BuildFailedException(error);
            }
            EditorApplication.delayCall -= ShowIfBuildFailed;
            EditorApplication.delayCall += ShowIfBuildFailed;
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            if (File.Exists(RECORD_PATH))
            {
                ShowFromRecord();
            }
        }

        [InitializeOnLoadMethod]
        private static void ShowAfterReload()
        {
            if (File.Exists(RECORD_PATH) && !IsManualRecord())
            {
                EditorApplication.delayCall -= ShowIfBuildFailed;
                EditorApplication.delayCall += ShowIfBuildFailed;
            }
        }

        /// a build that failed or was canceled has no post-process: its folders are shown once it is over
        private static void ShowIfBuildFailed()
        {
            if (!File.Exists(RECORD_PATH) || IsManualRecord())
            {
                return;
            }
            if (BuildPipeline.isBuildingPlayer)
            {
                EditorApplication.delayCall += ShowIfBuildFailed;
                return;
            }
            ShowFromRecord();
        }

        /// <summary>
        /// Assets/_MyGame/Editor/Test/
        /// to
        /// Assets/_MyGame/Editor/.Test/
        /// </summary>
        [MenuItem("Unity Essentials/Builds/Exclude Build Folder/Hide", priority = 100)]
        private static void HideMenu()
        {
            if (FoldersOfAsset().Count == 0)
            {
                Debug.LogWarning("Exclude Build Folder: no ExcludedFolderForBuildPath asset (or an empty one) in the project, nothing to hide.");
                return;
            }
            if (File.Exists(RECORD_PATH))
            {
                Debug.LogWarning("Exclude Build Folder: the folders are already hidden. Use Show first.");
                return;
            }
            string error = Hide(true);
            if (error != null)
            {
                Debug.LogError(error);
            }
        }

        /// <summary>
        /// Assets/_MyGame/Editor/.Test/
        /// to
        /// Assets/_MyGame/Editor/Test/
        /// </summary>
        [MenuItem("Unity Essentials/Builds/Exclude Build Folder/Show", priority = 100)]
        private static void ShowMenu()
        {
            if (File.Exists(RECORD_PATH))
            {
                ShowFromRecord();
                return;
            }
            //no record (hidden by an older version): every folder of the asset whose place is free comes back
            List<string[]> pairs = new List<string[]>();
            foreach (string folder in FoldersOfAsset())
            {
                pairs.Add(new[] { folder, HiddenPathOf(folder) });
            }
            if (pairs.Count == 0)
            {
                Debug.LogWarning("Exclude Build Folder: nothing to show.");
                return;
            }
            ShowPairs(pairs);
            AssetDatabase.Refresh();
        }

        /// the folders of the asset (Assets/A/Test, no final slash), none when there is no asset
        private static List<string> FoldersOfAsset()
        {
            List<string> folders = new List<string>();
            ExcludedFolderForBuildPath asset = ExcludedFolderForBuildPath.Instance;
            if (asset == null || asset.PathToRemoveFromBuild == null)
            {
                return folders;
            }
            foreach (var folder in asset.PathToRemoveFromBuild)
            {
                string path = folder != null ? Clean(folder.RealPath) : string.Empty;
                if (path.Length > 0 && !folders.Contains(path))
                {
                    folders.Add(path);
                }
            }
            return folders;
        }

        /// hides every folder of the asset that exists; returns an error (nothing done) when a folder and its hidden
        /// copy both exist, null when fine
        private static string Hide(bool manual)
        {
            List<string> folders = FoldersOfAsset();
            foreach (string folder in folders)
            {
                if (Directory.Exists(folder) && Directory.Exists(HiddenPathOf(folder)))
                {
                    return "Excluded folders: " + folder + " and its hidden copy " + HiddenPathOf(folder) + " both exist. "
                        + "Keep the right one (rename or delete the other by hand), then build again. Nothing was changed.";
                }
            }
            List<string> record = new List<string> { manual ? "manual" : "build" };
            File.WriteAllLines(RECORD_PATH, record);
            foreach (string folder in folders)
            {
                string hidden = HiddenPathOf(folder);
                if (!Directory.Exists(folder))
                {
                    if (Directory.Exists(hidden))
                    {
                        Debug.LogWarning("Excluded folders: " + folder + " is already hidden (" + hidden + "), left as it is.");
                    }
                    continue;
                }
                try
                {
                    Directory.Move(folder, hidden);
                    MoveMeta(folder, hidden);
                    record.Add(folder + "|" + hidden);
                    File.WriteAllLines(RECORD_PATH, record);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("Excluded folders: " + folder + " could not be hidden: " + e.Message);
                }
            }
            AssetDatabase.Refresh();
            return null;
        }

        /// shows the folders of the record; the record is deleted only when every folder is back
        private static bool ShowFromRecord()
        {
            List<string[]> pairs = new List<string[]>();
            string[] lines;
            try
            {
                lines = File.ReadAllLines(RECORD_PATH);
            }
            catch (Exception e)
            {
                Debug.LogError("Excluded folders: " + RECORD_PATH + " could not be read: " + e.Message);
                return false;
            }
            for (int i = 1; i < lines.Length; i++)
            {
                string[] pair = lines[i].Split('|');
                if (pair.Length == 2)
                {
                    pairs.Add(pair);
                }
            }
            bool done = ShowPairs(pairs);
            if (done)
            {
                File.Delete(RECORD_PATH);
            }
            AssetDatabase.Refresh();
            return done;
        }

        /// pair[0] the folder, pair[1] its hidden copy; true when every folder is in its place
        private static bool ShowPairs(List<string[]> pairs)
        {
            bool done = true;
            foreach (string[] pair in pairs)
            {
                string folder = pair[0];
                string hidden = pair[1];
                bool isHidden = Directory.Exists(hidden);
                bool isVisible = Directory.Exists(folder);
                if (isHidden && isVisible)
                {
                    Debug.LogError("Excluded folders: " + folder + " and its hidden copy " + hidden + " both exist: nothing deleted. Keep the right one by hand.");
                    done = false;
                    continue;
                }
                if (!isHidden)
                {
                    continue;
                }
                try
                {
                    Directory.Move(hidden, folder);
                    MoveMeta(hidden, folder);
                }
                catch (Exception e)
                {
                    Debug.LogError("Excluded folders: " + hidden + " could not be shown again (" + e.Message + "). Rename it to " + folder + " by hand.");
                    done = false;
                }
            }
            return done;
        }

        private static bool IsManualRecord()
        {
            try
            {
                string[] lines = File.ReadAllLines(RECORD_PATH);
                return lines.Length > 0 && lines[0] == "manual";
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// the .meta goes with its folder (Unity keeps the GUID), when its new place is free
        private static void MoveMeta(string from, string to)
        {
            string fromMeta = from + ".meta";
            string toMeta = to + ".meta";
            if (File.Exists(fromMeta) && !File.Exists(toMeta))
            {
                File.Move(fromMeta, toMeta);
            }
        }

        /// Assets/A/Test -> Assets/A/.Test
        private static string HiddenPathOf(string folder)
        {
            int slash = folder.LastIndexOf('/');
            return slash < 0 ? "." + folder : folder.Substring(0, slash + 1) + "." + folder.Substring(slash + 1);
        }

        /// Assets\A\Test/ -> Assets/A/Test
        private static string Clean(string path)
        {
            return string.IsNullOrEmpty(path) ? string.Empty : ReformatPathForUnity(path).TrimEnd('/');
        }

        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        public static string ConvertAbsoluteToRelativePath(string absolutePath, bool allowOutside = true)
        {
            string gameDataFolder = Application.dataPath;
            absolutePath = ReformatPathForUnity(absolutePath);

            if (absolutePath.StartsWith(gameDataFolder))
            {
                string relativepath = "Assets" + absolutePath.Substring(Application.dataPath.Length);
                return (relativepath);
            }
            if (!allowOutside)
            {
                Debug.LogWarning("cannot calculate local path");
                return (absolutePath);
            }
            //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets -> Application.dataPath
            //C:/Users/me/Projects/MyGame/ -> ../../
            string[] wordsToAsset = Application.dataPath.Split("/");
            string[] wordsPath = absolutePath.Split("/");
            string finalLocalPath = "";
            int k;
            for (k = 0; k < wordsPath.Length && k < wordsToAsset.Length; k++)
            {
                if (wordsPath[k] != wordsToAsset[k])
                {
                    break;
                }
            }
            int amountOfFolderDataPathRemining = wordsToAsset.Length - k;
            for (int m = 0; m < amountOfFolderDataPathRemining; m++)
            {
                finalLocalPath += "../";
            }
            for (int m = k; m < wordsPath.Length; m++)
            {
                finalLocalPath += wordsPath[m] + "/";
            }
            if (finalLocalPath.Length > 0 && finalLocalPath[finalLocalPath.Length - 1] == '/' && absolutePath.Length > 0 && absolutePath[absolutePath.Length - 1] != '/')
            {
                finalLocalPath = finalLocalPath.Remove(finalLocalPath.Length - 1);
            }
            return (finalLocalPath);
        }

        public static string ReformatPathForUnity(string path, char characterReplacer = '-')
        {
            if (path == null)
            {
                return ("");
            }
            string formattedPath = path.Replace('\\', '/');
            formattedPath = formattedPath.Replace('|', characterReplacer);
            return (formattedPath);
        }
    }
}
