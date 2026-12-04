using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SearchService;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using UnityEssentials.SmartSceneView.Extensions;
using UnityEssentials.SmartSceneView.Extensions.EventEditor;
using Scene = UnityEngine.SceneManagement.Scene;

namespace UnityEssentials.SmartSceneView
{
    /// <summary>
    /// 
    /// </summary>
    [InitializeOnLoad]
    public static class SmartSceneCollapses
    {
        private const string KEY_SCENE_LISTER = "KEY_SCENE_LISTER_SMART_SCENE_COLLAPSES";
        private static List<UnityEngine.Object> _sceneReference = new List<UnityEngine.Object>(50);
        private static List<string> _sceneAdditionnalInfo = new List<string>(50);

        static SmartSceneCollapses()
        {
            //UnityEditor.SceneManagement.EditorSceneManager.activeSceneChangedInEditMode += OnEditorSceneChanged;
            //UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += SceneOpenedCallback;
            //CallBackOnSaveAsset.OnSave += SaveCallapseStateOfAllPresentScene;
            CallBackOnPlay.ExitingEditMode += SaveCallapseStateOfAllPresentScene;
            
            CallBackOnExit.OnQuit += SaveCallapseStateOfAllPresentScene;
        }

        public static void LoadAfterDelay(int delayFrames)
        {
            DelayCallBackAction.CallAfterDelay(LoadCollapseStateForAllActiveScene, delayFrames);
        }

        private static void SceneOpenedCallback(Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode)
        {
            if (Application.isPlaying)
            {
                return;
            }
            LoadCollapseStateForAllActiveScene();
        }

        [MenuItem("Unity Essentials/Smart SceneView/Save Fold")]
        public static void SaveCallapseStateOfAllPresentScene()
        {
            if (!EditorPrefs.GetBool(UnityEssentialsPreferences.SAVE_COLLAPSE_SCENE_STATES, UnityEssentialsPreferences.DEFAULT_SAVE_COLLAPSE_SCENE_STATES))
            {
                return;
            }
            List<Scene> currentActiveScene = GetAllActivesScene();
            List<Scene> currentSceneExpanded = GetExpandedStatusCurrentMultiScene();
            if (currentSceneExpanded == null)
            {
                // No Hierarchy window found (closed, or reflection failed): keep the previously saved fold state instead of overwriting it.
                return;
            }
            List<UnityEngine.Object> sceneObject = new List<UnityEngine.Object>(currentActiveScene.Count);
            List<string> sceneExpanded = new List<string>(currentActiveScene.Count);
            for (int i = 0; i < currentActiveScene.Count; i++)
            {
                UnityEngine.Object objectScene = AssetDatabase.LoadMainAssetAtPath(currentActiveScene[i].path);
                string data = currentSceneExpanded.Contains(currentActiveScene[i]).ToString();

                sceneObject.Add(objectScene);
                sceneExpanded.Add(data);
                //Debug.Log("save " + currentActiveScene[i].name + " as " + data);
            }

            ExtSaveAssetGUID.SaveAllAssetReference(sceneObject, KEY_SCENE_LISTER, sceneExpanded);
        }

        [MenuItem("Unity Essentials/Smart SceneView/Load Fold")]
        public static void LoadCollapseStateForAllActiveScene()
        {
            if (!EditorPrefs.GetBool(UnityEssentialsPreferences.SAVE_COLLAPSE_SCENE_STATES, UnityEssentialsPreferences.DEFAULT_SAVE_COLLAPSE_SCENE_STATES))
            {
                return;
            }
            List<Scene> currentActiveScene = GetAllActivesScene();
            List<string> scenesToExpand = new List<string>(currentActiveScene.Count);

            if (currentActiveScene.Count == 0)
            {
                return;
            }

            bool hasAtLeastOne = false;
            _sceneReference = ExtSaveAssetGUID.GetAssets(KEY_SCENE_LISTER, out _sceneAdditionnalInfo);
            for (int i = 0; i < _sceneReference.Count; i++)
            {
                for (int k = 0; k < currentActiveScene.Count; k++)
                {
                    if (currentActiveScene[k].path == AssetDatabase.GetAssetPath(_sceneReference[i]))
                    {
                        bool isExpanded = _sceneAdditionnalInfo[i] == "True";
                        if (isExpanded)
                        {
                            hasAtLeastOne = true;
                            scenesToExpand.Add(currentActiveScene[k].name);
                        }
                        //Debug.Log("load " + currentActiveScene[k].name + " with expand to " + isExpanded);
                    }
                }
            }
            
            if (!hasAtLeastOne)
            {
                scenesToExpand.Add(currentActiveScene[currentActiveScene.Count - 1].name);
            }
            SetOnlySceneToExpand(scenesToExpand);
        }

        private static List<Scene> GetAllActivesScene()
        {
            List<Scene> scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                scenes.Add(SceneManager.GetSceneAt(i));
            }
            return (scenes);
        }
        private static List<Scene> ConvertSceneNames(List<string> sceneNames)
        {
            List<Scene> scenes = new List<Scene>(sceneNames.Count);
            for (int i = 0; i < sceneNames.Count; i++)
            {
                Scene scene = SceneManager.GetSceneByName(sceneNames[i]);
                if (scene.IsValid())
                {
                    scenes.Add(scene);
                }
            }
            return (scenes);
        }

        private static List<Scene> GetExpandedStatusCurrentMultiScene()
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<SearchableEditorWindow>())
            {
                if (window.GetType().Name != "SceneHierarchyWindow")
                {
                    continue;                    
                }
                FieldInfo m_SceneHierarchy = window.GetType().GetField("m_SceneHierarchy", ExtReflection.GetFullBinding());
                object sceneObject = m_SceneHierarchy.GetValue(window);

                MethodInfo methodGetExpandedSceneNames = sceneObject.GetType().GetMethod("GetExpandedSceneNames",
                   System.Reflection.BindingFlags.Public |
                   System.Reflection.BindingFlags.NonPublic |
                   System.Reflection.BindingFlags.Instance);
                if (methodGetExpandedSceneNames == null)
                {
                    Debug.LogError("Could not find method 'UnityEditor.SceneHierarchyWindow.m_SceneHierarchy.GetExpandedSceneNames()'.");
                    return (null);
                }
                object paramScenes = methodGetExpandedSceneNames.Invoke(sceneObject, null);
                IEnumerable<string> scenesExpanded = (IEnumerable<string>)paramScenes;
                List<string> listScene = scenesExpanded.ToList();
                return (ConvertSceneNames(listScene));
            }
            return (null);
        }
        

        private static void SetOnlySceneToExpand(List<string> scenesNames)
        {
            foreach (var window in Resources.FindObjectsOfTypeAll<SearchableEditorWindow>())
            {
                if (window.GetType().Name != "SceneHierarchyWindow")
                {
                    continue;                    
                }

                FieldInfo m_SceneHierarchy = window.GetType().GetField("m_SceneHierarchy", ExtReflection.GetFullBinding());
                object sceneObject = m_SceneHierarchy.GetValue(window);
                
                MethodInfo methodSetScenesExpanded = sceneObject.GetType().GetMethod("SetScenesExpanded",
                    System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance, null,
                    new[] { typeof(List<string>) }, null);
                if (methodSetScenesExpanded == null)
                {
                    Debug.LogError("Could not find method 'UnityEditor.SceneHierarchyWindow.m_SceneHierarchy.SetScenesExpanded(List<string>)'.");
                    return;
                }

                methodSetScenesExpanded.Invoke(sceneObject, new[] { scenesNames });
                window.Repaint();
            }
        }
    }
}