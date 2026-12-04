using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SearchService;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEssentials.SmartSceneView.Extensions;
using UnityEssentials.SmartSceneView.Extensions.EventEditor;
using Scene = UnityEngine.SceneManagement.Scene;

namespace UnityEssentials.SmartSceneView
{
    /// <summary>
    /// 
    /// </summary>
    [InitializeOnLoad]
    public static class SmartSceneViewCamera
    {
        private const string KEY_SCENE_LISTER = "KEY_SCENE_LISTER_SMART_SCENE_VIEW_CAMERA";
        private static List<UnityEngine.Object> _sceneReference = new List<UnityEngine.Object>(50);
        private static List<string> _sceneAdditionnalInfo = new List<string>(50);

        [Serializable]
        private struct CameraSceneViewData
        {
            public bool IsValid;
            public Vector3 Pivot;
            public Quaternion Rotation;
            public float Size;

            public CameraSceneViewData(SceneView sceneView)
            {
                IsValid = sceneView != null;
                Pivot = IsValid ? sceneView.pivot : Vector3.zero;
                Rotation = IsValid ? sceneView.rotation : Quaternion.identity;
                Size = IsValid ? SceneView.lastActiveSceneView.size : 0;
            }
        }

        private static void SetSceneViewCameraData(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return;
            }

            CameraSceneViewData data = JsonUtility.FromJson<CameraSceneViewData>(json);
            if (!data.IsValid || data.Rotation == new Quaternion(0, 0, 0, 0) || data.Size == 0)
            {
                return;
            }
            try
            {
                SceneView.lastActiveSceneView.pivot = data.Pivot;
                if (!SceneView.lastActiveSceneView.in2DMode)
                {
                    SceneView.lastActiveSceneView.rotation = data.Rotation;
                }
                SceneView.lastActiveSceneView.size = data.Size;
            }
            catch (Exception)
            {
                //Debug.LogWarning($"Failed to set pivot for SceneView: {e.Message}");
            }
                    
        }

        static SmartSceneViewCamera()
        {
            UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += SceneOpenedCallback;
            UnityEditor.SceneManagement.EditorSceneManager.sceneClosed += OnSaveSceneAndPosition;
            CallBackOnSaveAsset.OnSave += OnSave;

            //first, load from EditorPrefs
            _sceneReference = ExtSaveAssetGUID.GetAssets(KEY_SCENE_LISTER, out _sceneAdditionnalInfo);

            //if anything is found inside the editorPrefs, attempt to load datas from the asset
            if (_sceneReference.Count == 0 && LoadSettingsOnGitClone())
            {
                ExtSaveAssetGUID.SaveAllAssetReference(_sceneReference, KEY_SCENE_LISTER, _sceneAdditionnalInfo);
            }
            AddScenesToTrack(GetAllActivesScene());
        }

        

        private static void SceneOpenedCallback(Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode)
        {
            //if (mode != UnityEditor.SceneManagement.OpenSceneMode.Single)
            //{
            //    return;
            //}
            bool isJustAdded = AddSceneToTrack(scene, true);
            if (!isJustAdded)
            {
                LoadCameraSettings(scene);
            }
        }

        private static void LoadCameraSettings(Scene scene)
        {
            if (!EditorPrefs.GetBool(UnityEssentialsPreferences.SAVE_CAMERA_POSITION_IN_SCENES, UnityEssentialsPreferences.DEFAULT_SAVE_CAMERA_POSITION_IN_SCENES))
            {
                return;
            }

            UnityEngine.Object objectScene = AssetDatabase.LoadMainAssetAtPath(scene.path);
            SetSceneViewCameraData(ExtSaveAssetGUID.GetAdditionalDataOfAsset(KEY_SCENE_LISTER, objectScene));
        }

        private static void OnSave()
        {
            List<Scene> scenes = GetAllActivesScene();
            for (int i = 0; i < scenes.Count; i++)
            {
                OnSaveSceneAndPosition(scenes[i]);
            }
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

        private static void AddScenesToTrack(List<Scene> scenes)
        {
            bool hasAddedScene = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                if (AddSceneToTrack(scenes[i], false))
                {
                    hasAddedScene = true;
                }
            }
            if (hasAddedScene)
            {
                ExtSaveAssetGUID.SaveAllAssetReference(_sceneReference, KEY_SCENE_LISTER, _sceneAdditionnalInfo);
            }
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="scene"></param>
        /// <returns>true if just added to the list</returns>
        private static bool AddSceneToTrack(Scene scene, bool saveToEditorPref)
        {
            UnityEngine.Object objectScene = AssetDatabase.LoadMainAssetAtPath(scene.path);
            if (_sceneReference.Contains(objectScene))
            {
                return (false);
            }
            _sceneReference.Add(objectScene);

            string additionalData = GetSceneViewCameraData();
            _sceneAdditionnalInfo.Add(additionalData);
            if (saveToEditorPref)
            {
                ExtSaveAssetGUID.SaveAssetReference(objectScene, KEY_SCENE_LISTER, additionalData);
            }
            return (true);
        }

        private static void OnSaveSceneAndPosition(Scene scene)
        {
            if (!EditorPrefs.GetBool(UnityEssentialsPreferences.SAVE_CAMERA_POSITION_IN_SCENES, UnityEssentialsPreferences.DEFAULT_SAVE_CAMERA_POSITION_IN_SCENES))
            {
                return;
            }

            UnityEngine.Object objectScene = AssetDatabase.LoadMainAssetAtPath(scene.path);
            if (!ExtSaveAssetGUID.ContainIndex(_sceneReference, objectScene, out int index))
            {
                return;
            }
            string cameraData = GetSceneViewCameraData();
            _sceneAdditionnalInfo[index] = cameraData;
            ExtSaveAssetGUID.SaveAssetReference(objectScene, KEY_SCENE_LISTER, cameraData);
        }

        private static string GetSceneViewCameraData()
        {
            return (JsonUtility.ToJson(new CameraSceneViewData(SceneView.lastActiveSceneView)));
        }

        #region save load at very first time
        /// <summary>
        /// this allow to save the current settings to a scriptableObject, and load them when someone
        /// first clone the project
        /// </summary>
        [MenuItem("Unity Essentials/" + UnityEssentialsPreferences.SHORT_NAME_PREFERENCE + "/Save settings on git clone")]
        private static void SaveSettingsOnGitClone()
        {
            AutoCreateScriptableObject.CreateAssetIfAny("Saved Settings", "Assets/Unity Essentials - SmartSceneView/Resources/");

            SavedSettings.Instance.SceneReference = new List<UnityEngine.Object>(_sceneReference);
            SavedSettings.Instance.SceneAdditionnalInfo = new List<string>(_sceneAdditionnalInfo);
            EditorUtility.SetDirty(SavedSettings.Instance);
        }

        private static bool LoadSettingsOnGitClone()
        {
            if (SavedSettings.Instance == null)
            {
                return (false);
            }
            _sceneReference = new List<UnityEngine.Object>(SavedSettings.Instance.SceneReference);
            _sceneAdditionnalInfo = new List<string>(SavedSettings.Instance.SceneAdditionnalInfo);
            return (true);
        }
        #endregion
        
    }
}
