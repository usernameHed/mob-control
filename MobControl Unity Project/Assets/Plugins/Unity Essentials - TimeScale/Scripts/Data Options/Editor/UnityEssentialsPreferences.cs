using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEssentials.TimeScale.Extensions.Editor;
using static UnityEditor.EditorGUILayout;

namespace UnityEssentials.TimeScale.Options
{
    public static class UnityEssentialsPreferences
    {
        public const string SHORT_NAME_PREFERENCE = "TimeScale slider";

        public const string NAME_PREFERENCE = "Project/UnityEssentials/" + SHORT_NAME_PREFERENCE;
#if !UNITY_6000_3_OR_NEWER
        // Read by the older toolbar (before Unity 6.3's MainToolbar): where the slider sits, and whether it shows.
        public const string SHOW_SLIDER             = SHORT_NAME_PREFERENCE + " " + "ShowSlider";
        public const string POSITION_IN_TOOLBAR     = SHORT_NAME_PREFERENCE + " " + "PositionInToolBar";
        public const float DEFAULT_TIMESCALE_TOOLBAR_POSITION = 0.95f;
#endif

#if UNITY_2018_3_OR_NEWER
        private static HashSet<string> SEARCH_KEYWORDS = new HashSet<string>(new[]
        {
            "UnityEssential", "UnityEssentials", "Unity Essentials", "Unity Essential",
            "TimeScale", "Time Scale", "TimeScales",
            "Show Slider"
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
            EditorGUILayout.HelpBox("Right-click the main toolbar to show/hide or reposition this element.", MessageType.None);
        }
    }
}