using UnityEngine;

namespace UnityEssentials.Peek.Extensions
{
    /// <summary>
    /// extension of paths
    /// </summary>
    public static class ExtPaths
    {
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
            absolutePath = ExtPaths.ReformatPathForUnity(absolutePath);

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

        /// <summary>
        /// change a path from
        /// Assets\path\of\file
        /// to
        /// Assets/path/of/file
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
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
