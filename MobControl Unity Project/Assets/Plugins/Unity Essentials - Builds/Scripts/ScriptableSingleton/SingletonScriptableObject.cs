using System.Collections.Generic;
using System.IO;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor;
#endif
using UnityEngine;

namespace UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject
{
    /// <summary>
    /// A ScriptableObject with one asset per project, reached by T.Instance (null when the project has none).
    /// In the editor the asset is found with the AssetDatabase (AssetDatabase.FindAssets "t:T") and kept: also "none",
    /// so a project without the asset does not search again at each call. The search is done again only after an
    /// .asset is imported, deleted or moved (SingletonScriptableObjectCache). A warning is shown once when the project
    /// has more than one asset of the type (the first one, by path, is used).
    /// In a build: the asset must be loaded (referenced, or in Resources).
    /// </summary>
    /// <typeparam name="T">Singleton type</typeparam>
    public abstract class SingletonScriptableObject<T> : ScriptableObject where T : ScriptableObject
    {
        private static T s_instance = null;
#if UNITY_EDITOR
        //the version of the AssetDatabase searched last (SingletonScriptableObjectCache.Version), -1: never searched
        private static int s_searchedVersion = -1;
        private static bool s_warnedSeveral;
#endif

        public static T Instance
        {
            get
            {
                if (s_instance)
                {
                    return s_instance;
                }
#if UNITY_EDITOR
                if (s_searchedVersion == SingletonScriptableObjectCache.Version)
                {
                    return null;
                }
                s_searchedVersion = SingletonScriptableObjectCache.Version;
                s_instance = FindInProject();
#else
                s_instance = Resources.FindObjectsOfTypeAll<T>().FirstOrDefault();
#endif
                return s_instance;
            }
        }

#if UNITY_EDITOR
        private static T FindInProject()
        {
            string[] guids = AssetDatabase.FindAssets("t:" + typeof(T).Name);
            List<string> paths = new List<string>();
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                //t:Name also matches other types with the same name in another namespace
                if (!string.IsNullOrEmpty(path) && AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(T))
                {
                    paths.Add(path);
                }
            }
            if (paths.Count == 0)
            {
                return null;
            }
            //a demo's asset (a folder named Demo, ex: the one shipped with the plugin) comes after the project's own,
            //so importing a demo never replaces the setup a project already has
            paths.Sort((a, b) =>
            {
                int demo = SingletonScriptableObjectCache.IsDemo(a).CompareTo(SingletonScriptableObjectCache.IsDemo(b));
                return demo != 0 ? demo : string.CompareOrdinal(a, b);
            });
            if (paths.Count > 1 && !s_warnedSeveral)
            {
                s_warnedSeveral = true;
                Debug.LogWarning("The project has " + paths.Count + " " + typeof(T).Name + " assets, " + paths[0] + " is used. Keep only one:\n" + string.Join("\n", paths));
            }
            return AssetDatabase.LoadAssetAtPath<T>(paths[0]);
        }
#endif

#if UNITY_EDITOR
        #region FindEditor
        /// <summary>
        /// find the first asset of type T
        /// </summary>
        /// <typeparam name="U">Type to find</typeparam>
        /// <param name="directory">directory where to search the asset</param>
        /// <returns>first asset found with type T</returns>
        public static U GetAssetByGenericType<U>(string directory = "Assets/", string searchExtension = "*.asset") where U : Object
        {
            List<U> assets = GetAssetsByGenericType<U>(directory, searchExtension);
            if (assets.Count == 0)
            {
                return (null);
            }
            return (assets[0]);
        }


        /// <summary>
        /// find all asset of type T
        /// </summary>
        /// <typeparam name="U">Type to find</typeparam>
        /// <returns>all asset found with type T, return an list<Object>, you have to cast them to use them, see GetAssetsByRaceScriptableObjects for an exemple</returns>
        public static List<U> GetAssetsByGenericType<U>(string directory = "Assets/", string searchExtension = "*.asset") where U : Object
        {
            List<U> AllAssetFound = new List<U>();

            DirectoryInfo dir = new DirectoryInfo(directory);
            FileInfo[] infoAssets = dir.GetFiles(searchExtension, SearchOption.AllDirectories);

            for (int i = 0; i < infoAssets.Length; i++)
            {
                string relativePath = ConvertAbsoluteToRelativePath(infoAssets[i].FullName);

                System.Type assetType = AssetDatabase.GetMainAssetTypeAtPath(relativePath);
                if (assetType == null)
                {
                    continue;
                }
                U asset = (U)AssetDatabase.LoadAssetAtPath(relativePath, typeof(U));
                if (asset)
                {
                    AllAssetFound.Add(asset);
                }
            }
            return (AllAssetFound);
        }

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

                //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets
                //C:/Users/me/Projects/MyGame/MyGame Unity Project/Temp/AutoSave
                //C:/Users/me/Projects/MyGame/
                //C:/Users/me/other/is/my/mind/

                string[] wordsToAsset = Application.dataPath.Split("/");
                string[] wordsPath = absolutePath.Split("/");
                string finalLocalPath = "";

                int k;
                for (k = 0; k < wordsPath.Length; k++)
                {
                    //C:/Users/[...] -> Application.dataPath
                    //C:/Users/[...] -> absolutePath

                    //C:/Users/me/Projects[...] -> Application.dataPath
                    //C:/Users/me/Projects[...] -> absolutePath

                    //C:/Users/me/Projects/GIT/Unity/[...] -> Application.dataPath
                    //C:/Users/me/Projects/GIT/Unity/[...] -> absolutePath
                    if (wordsPath[k] == wordsToAsset[k])
                    {
                        continue;
                    }

                    //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets -> Application.dataPath
                    //C:/Users/me/Projects/MyGame/MyGame Unity Project/Temp/[...] -> absolutePath

                    //C:/Users/me/Projects/[...] -> Application.dataPath
                    //C:/Users/me/other/-> absolutePath
                    break;
                }

                //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets -> Application.dataPath
                //C:/Users/me/Projects/MyGame/ -> absolutePath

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
            string formattedPath = path.Replace('\\', '/');
            formattedPath = formattedPath.Replace('|', characterReplacer);
            return (formattedPath);
        }
        #endregion
#endif
    }

#if UNITY_EDITOR
    /// <summary>
    /// Tells the SingletonScriptableObject types to search their asset again: an .asset was imported, deleted or moved.
    /// </summary>
    public class SingletonScriptableObjectCache : AssetPostprocessor
    {
        public static int Version { get; private set; }

        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (HasAsset(imported) || HasAsset(deleted) || HasAsset(moved))
            {
                Version++;
            }
        }

        internal static bool IsDemo(string path)
        {
            return path.Replace('\\', '/').Contains("/Demo/");
        }

        private static bool HasAsset(string[] paths)
        {
            foreach (string path in paths)
            {
                if (path.EndsWith(".asset", System.StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }
    }
#endif
}