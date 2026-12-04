// Copyright (c) Scott Doxey. All Rights Reserved. Licensed under the MIT License. See LICENSE in the project root for license information.

using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject;

namespace UnityEssentials.ExcludedFolderForBuild
{
    public class BuildToolsRemoverEditorFolder : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder
        {
            get { return 0; }
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            Debug.Log("<color='magenta'>BUILD STARTED</color>");
            Application.logMessageReceived += OnBuildError;
            Hide();
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            Debug.Log("<color='magenta'>BUILD FINISHED (or canceled or failed)</color>");
            Application.logMessageReceived -= OnBuildError;
            Show();
        }

        // CALLED DURING BUILD TO CHECK FOR ERRORS
        private void OnBuildError(string condition, string stacktrace, LogType type)
        {
            if (type == LogType.Error)
            {
                // FAILED TO BUILD, STOP LISTENING FOR ERRORS
                Application.logMessageReceived -= OnBuildError;
                Debug.LogWarning("here build failed!!! show the folder again");
                Show();
            }
        }


        /// <summary>
        /// Assets/_Kugle Project/Editor/Test/
        /// to
        /// //Assets/_Kugle Project/Editor/.Test/
        /// </summary>
        [MenuItem("Unity Essentials/Builds/Exclude Build Folder/Hide", priority = 100)]
        private static void Hide()
        {
            for (int i = 0; i < ExcludedFolderForBuildPath.Instance.PathToRemoveFromBuild.Count; i++)
            {

                string path = ExcludedFolderForBuildPath.Instance.PathToRemoveFromBuild[i].RealPath;
                string newPath = GetHiddenPath(i);

                Debug.Log("move " + path + " to " + newPath);

                if (Directory.Exists(newPath))
                {
                    Debug.Log("DELETE " + newPath);
                    FileUtil.DeleteFileOrDirectory(newPath);
                }
                //hide
                FileUtil.MoveFileOrDirectory(path, newPath);
            }
            AssetDatabase.Refresh();
        }

        /// <summary>
        /// //Assets/_Kugle Project/Editor/.Test/
        /// to
        /// Assets/_Kugle Project/Editor/Test/
        /// </summary>
        [MenuItem("Unity Essentials/Builds/Exclude Build Folder/Show", priority = 100)]
        private static void Show()
        {
            //AssetDatabase.Refresh();

            for (int i = 0; i < ExcludedFolderForBuildPath.Instance.PathToRemoveFromBuild.Count; i++)
            {
                //Assets/_Kugle Project/Editor/Test/
                string newPath = ExcludedFolderForBuildPath.Instance.PathToRemoveFromBuild[i].RealPath;
                string path = GetHiddenPath(i);

                Debug.Log(path + " to " + newPath);

                if (Directory.Exists(newPath))
                {
                    Debug.Log("DELETE " + newPath);
                    FileUtil.DeleteFileOrDirectory(newPath);
                }

                //show
                FileUtil.MoveFileOrDirectory(path, newPath);
            }
            //AssetDatabase.Refresh();
        }

        private static string GetHiddenPath(int i)
        {
            DirectoryInfo currentDirectory = Directory.GetParent(ExcludedFolderForBuildPath.Instance.PathToRemoveFromBuild[i].RealPath);
            DirectoryInfo parentDirectory = currentDirectory.Parent;

            string parentPath = parentDirectory.FullName;   //Assets/_Kugle Project/Editor/
            string oldName = currentDirectory.Name;         //Test
            string newName = "." + oldName;                 //.Test
            string newPath = ConvertAbsoluteToRelativePath(parentPath) + "/" + newName;
            return newPath;
        }

        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        /// <param name="absolutePath"></param>
        /// <returns></returns>
        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        /// <param name="absolutePath"></param>
        /// <returns></returns>
        public static string ConvertAbsoluteToRelativePath(string absolutePath, bool allowOutside = true)
        {
            string gameDataFolder = Application.dataPath;
            absolutePath = ReformatPathForUnity(absolutePath);

            if (absolutePath.StartsWith(gameDataFolder))
            {
                string relativepath = "Assets" + absolutePath.Substring(Application.dataPath.Length);
                return (relativepath);
            }
            else
            {
                if (!allowOutside)
                {
                    Debug.LogWarning("cannot calculate local path");
                    return (absolutePath);
                }

                //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Assets
                //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Temp/AutoSave
                //C:/Users/ugo/WORK/GIT/Unity/Kugle/
                //C:/Users/ugo/other/is/my/mind/

                string[] wordsToAsset = Application.dataPath.Split("/");
                string[] wordsPath = absolutePath.Split("/");
                string finalLocalPath = "";

                int k;
                for (k = 0; k < wordsPath.Length; k++)
                {
                    //C:/Users/[...] -> Application.dataPath
                    //C:/Users/[...] -> absolutePath

                    //C:/Users/ugo/WORK[...] -> Application.dataPath
                    //C:/Users/ugo/WORK[...] -> absolutePath

                    //C:/Users/ugo/WORK/GIT/Unity/[...] -> Application.dataPath
                    //C:/Users/ugo/WORK/GIT/Unity/[...] -> absolutePath
                    if (wordsPath[k] == wordsToAsset[k])
                    {
                        continue;
                    }

                    //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Assets -> Application.dataPath
                    //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Temp/[...] -> absolutePath

                    //C:/Users/ugo/WORK/[...] -> Application.dataPath
                    //C:/Users/ugo/other/-> absolutePath
                    break;
                }

                //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Assets -> Application.dataPath
                //C:/Users/ugo/WORK/GIT/Unity/Kugle/ -> absolutePath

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
                //Debug.Log("outside asset folder ??");
                //Debug.Log(Application.dataPath);
                //Debug.Log(absolutePath);
                //Debug.Log(finalLocalPath);
                return (finalLocalPath);
            }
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
