using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.BuildSetup.PropertyAttribute.file
{
    /// <summary>
    /// 
    /// </summary>
    [CustomPropertyDrawer(typeof(ExternalFileReference))]
    public class ExternalFileReferenceDrawer : PropertyDrawer
    {
        private bool _initialized;
        private SerializedProperty _relativePath;

        private void Init(SerializedProperty property)
        {
            _initialized = true;
            _relativePath = property.FindPropertyRelative(nameof(ExternalFileReference.RelativePath));
            Undo.undoRedoPerformed -= UndoPerformed;
            Undo.undoRedoPerformed += UndoPerformed;
        }

        private void UndoPerformed()
        {
            _initialized = false;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (!_initialized)
            {
                Init(property);
            }
            Rect r = EditorGUI.PrefixLabel(position, label);
            Rect textFieldRect = r;
            textFieldRect.width -= 40f;
            GUIStyle textFieldStyle = new GUIStyle("TextField")
            {
                imagePosition = ImagePosition.ImageLeft
            };

            if(_relativePath != null && _relativePath.serializedObject != null)
            {
                GUI.TextField(textFieldRect, _relativePath.stringValue, textFieldStyle);
            }
            else
            {
                return;
            }
            Rect objectFieldRect = r;
            objectFieldRect.x = textFieldRect.xMax + 1f;
            objectFieldRect.width = 20f;

            if (GUI.Button(objectFieldRect, "x", GUI.skin.GetStyle("Button")))
            {
                _relativePath.stringValue = "";
                property.serializedObject.ApplyModifiedProperties();
                _initialized = false;
            }
            objectFieldRect.x += 20f;
            objectFieldRect.width = 17f;

            if (GUI.Button(objectFieldRect, "", GUI.skin.GetStyle("IN ObjectField")))
            {
                SelectItem(property);
            }
        }

        private void SelectItem(SerializedProperty property)
        {
            string toOpen = string.IsNullOrEmpty(_relativePath.stringValue) ? EditorApplication.applicationPath : _relativePath.stringValue;
            string path = EditorUtility.OpenFilePanel("Select a file to move in build", toOpen, "");
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            path = ConvertAbsoluteToRelativePath(path);
            _relativePath.stringValue = path;
            property.serializedObject.ApplyModifiedProperties();
            _initialized = false;
        }

        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        /// <param name="absolutePath"></param>
        /// <returns></returns>
        public static string ConvertRelativeToAbsolutePath(string relative, bool removeBackwards = false)
        {
            string gameDataFolder = Application.dataPath;
            gameDataFolder = ReformatPathForUnity(gameDataFolder);
            gameDataFolder = ((gameDataFolder + "/" + relative).Replace("Assets/Assets/", "Assets/"));

            //Debug.Log(gameDataFolder);

            if (removeBackwards)
            {
                string[] wordsPath = gameDataFolder.Split("/");
                List<string> wordsPathFinal = new List<string>();
                for (int i = 0; i < wordsPath.Length; i++)
                {
                    wordsPathFinal.Add(wordsPath[i]);
                }
                gameDataFolder = "";
                for (int k = wordsPath.Length - 1; k >= 0; k--)
                {
                    int countToRemove = 0;
                    for (int j = k; j >= 0; j--)
                    {
                        if (wordsPath[j] == "..")
                        {
                            countToRemove += 2;
                            continue;
                        }
                        else
                        {
                            break;
                        }
                    }
                    if (countToRemove > 0)
                    {
                        //Debug.Log("to remove: " + countToRemove);
                        int startIndexRemove = k;
                        //Debug.Log("start word to remove: " + startIndexRemove + ", " + wordsPathFinal[startIndexRemove]);
                        for (int i = 0; i < countToRemove; i++)
                        {
                            //Debug.Log("remove: " + startIndexRemove + ", " + wordsPathFinal[startIndexRemove]);
                            wordsPathFinal.RemoveAt(startIndexRemove);
                            startIndexRemove--;
                            k--;
                        }
                    }

                    //if (wordsPath[k] == "..")
                    //{
                    //    Debug.Log("remove: " + wordsPathFinal[k]);
                    //    Debug.Log("remove: " + wordsPathFinal[k - 1]);
                    //    wordsPathFinal.RemoveAt(k);
                    //    wordsPathFinal.RemoveAt(k - 1);
                    //}
                }
                for (int i = 0; i < wordsPathFinal.Count; i++)
                {
                    gameDataFolder += wordsPathFinal[i] + "/";
                    //Debug.Log("add: " + wordsPathFinal[i] + "/");
                }

                if (gameDataFolder.Length > 0 && gameDataFolder[gameDataFolder.Length - 1] == '/' && relative.Length > 0 && relative[relative.Length - 1] != '/')
                {
                    gameDataFolder = gameDataFolder.Remove(gameDataFolder.Length - 1);
                }
            }
            return (gameDataFolder);
        }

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
