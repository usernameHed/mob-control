using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEssentials.SmartSceneView.Extensions;

namespace UnityEssentials.SmartSceneView
{
    public static class UnityEssentialsPreferences
    {
        public const string SHORT_NAME_PREFERENCE = "Smart SceneView";
        public const string NAME_PREFERENCE = "Project/UnityEssentials/" + SHORT_NAME_PREFERENCE;

        public const string SAVE_CAMERA_POSITION_IN_SCENES = "SAVE_CAMERA_POSITION_IN_SCENES";
        public const bool DEFAULT_SAVE_CAMERA_POSITION_IN_SCENES = true;

        public const string ADJUST_UPSIDE_DOWN_DELTA = SHORT_NAME_PREFERENCE + "ADJUST_UPSIDE_DOWN_DELTA";
        public const bool DEFAULT_ADJUST_UPSIDE_DOWN_DELTA = true;

        public const string APPLY_SCENEVIEW_TURBO = SHORT_NAME_PREFERENCE + "APPLY_SCENEVIEW_TURBO";
        public const bool DEFAULT_APPLY_SCENEVIEW_TURBO = false;
        
        public const string SAVE_COLLAPSE_SCENE_STATES = SHORT_NAME_PREFERENCE + "SAVE_COLLAPSE_SCENE_STATES";
        public const bool DEFAULT_SAVE_COLLAPSE_SCENE_STATES = true;

        public const string ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE = SHORT_NAME_PREFERENCE + "ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE";
        public const bool DEFAULT_ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE = true;

        private const int PADDING_BOTTOM_SECTION = 5;
        private const int SPACING_SECTION = 25;

#if UNITY_2018_3_OR_NEWER
        private static HashSet<string> SEARCH_KEYWORDS = new HashSet<string>(new[]
        {
            "UnityEssential", "UnityEssentials", "Unity Essentials", "Unity Essential",
            "SmartSceneViewCamera","Smart Scene View Camera", "Delta", "Scene View", "SceneView",
            "Camera", "CameraDelta", "Upside down", "Down"
        });
        /// <summary>
        /// Settings Provider logic
        /// </summary>
        /// <returns></returns>
        [SettingsProvider]
        public static SettingsProvider CreateSettingsProvider()
        {
            return new SettingsProvider(NAME_PREFERENCE, SettingsScope.Project)
            {
                guiHandler = (searchContext) =>
                {
                    OnProviderCustomGUI();
                },
                keywords = UnityEssentialsPreferences.SEARCH_KEYWORDS
            };
        }

        [MenuItem("Unity Essentials/" + UnityEssentialsPreferences.SHORT_NAME_PREFERENCE + "/Settings")]
        private static void OpenSettingsViaMainContextMenu()
        {
            SettingsService.OpenProjectSettings(UnityEssentialsPreferences.NAME_PREFERENCE);
        }
#else
        [PreferenceItem(SHORT_NAME_PREFERENCE)]
        public static void CreateSettingsPreferenceItem()
        {
            OnProviderCustomGUI();
        }
#endif

        private static void OnProviderCustomGUI()
        {
            PreferenceGUI();
        }

        /// <summary>
        /// display inside preferences
        /// </summary>
        /// <param name="serialized"></param>
        private static void PreferenceGUI()
        {
            EditorGUILayout.HelpBox(SHORT_NAME_PREFERENCE + " Preferences", MessageType.Info);

            if (!ExtGUILayout.Section(SHORT_NAME_PREFERENCE, "SceneViewCamera", true, SHORT_NAME_PREFERENCE + " fold options", PADDING_BOTTOM_SECTION))
            {
                ManageBool(SAVE_CAMERA_POSITION_IN_SCENES, "Save SceneView Position in scene", "When loading a scene, move the SceneView Camera to the last position & rotation previously known in this scene", DEFAULT_SAVE_CAMERA_POSITION_IN_SCENES);
                ManageBool(ADJUST_UPSIDE_DOWN_DELTA, "Adjust Upside Down Delta", "When the scene view camera is upside down, invert the default behavior of unity to have a better experiance", DEFAULT_ADJUST_UPSIDE_DOWN_DELTA);
                ManageBool(APPLY_SCENEVIEW_TURBO, "Update SceneView every frame", "By default the scene view is updating atevery repaint event. Activate this to update every time (/!\\ more cost efficient)", DEFAULT_APPLY_SCENEVIEW_TURBO);
                ManageBool(SAVE_COLLAPSE_SCENE_STATES, "Save collapse states of scenes", "When a scene load, setup the correct collapse states from previously", DEFAULT_SAVE_COLLAPSE_SCENE_STATES);
                ManageBool(ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE, "Add new gameObjects to bottom", "When copy pasting / create new gameObject: the default location is the first scene, now it's the last scene!", DEFAULT_ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE);
                GUILayout.Space(SPACING_SECTION);
            }
        }

        private static void ManageBool(string key, string description, string tooltip, bool defaultValue)
        {
            EditorGUI.BeginChangeCheck();
            bool show = GUILayout.Toggle(EditorPrefs.GetBool(key, defaultValue), new GUIContent(description, tooltip));
            if (EditorGUI.EndChangeCheck())
            {
                EditorPrefs.SetBool(key, show);
            }
        }

        public static bool GetBool(string key, bool defaultValue)
        {
            if (!EditorPrefs.HasKey(key))
            {
                EditorPrefs.SetBool(key, defaultValue);
                return (defaultValue);
            }
            return (EditorPrefs.GetBool(key));
        }

    }
}