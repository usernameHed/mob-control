#if UNITY_6000_3_OR_NEWER
using UnityEssentials.TimeScale.time;
using UnityEditor;
using UnityEditor.Toolbars;
using UnityEngine;
using UnityEssentials.TimeScale.Options;

namespace UnityEssentials.TimeScale.toolbarExtent
{
    public static class TimeScaleSlider
    {
        private const string TIME_SCALE_ICON = "d_UnityEditor.ProfilerWindow";

        [MainToolbarElement("Unity Essentials/TimeScale", defaultDockPosition = MainToolbarDockPosition.Right)]
        static MainToolbarElement CreateElement()
        {
            TimeEditor.timeScale = 1;

            Texture2D icon = EditorGUIUtility.IconContent(TIME_SCALE_ICON).image as Texture2D;
            MainToolbarSlider slider = new MainToolbarSlider(
                new MainToolbarContent("TimeScale", icon, "Edit the editor/game time scale"),
                TimeEditor.timeScale, 0f, 1f,
                value => TimeEditor.timeScale = value);

            slider.displayed = true;
            slider.populateContextMenu = menu =>
            {
                menu.AppendAction("Settings", _ => SettingsService.OpenProjectSettings(UnityEssentialsPreferences.NAME_PREFERENCE));
            };
            return slider;
        }

        [MenuItem("Unity Essentials/" + UnityEssentialsPreferences.SHORT_NAME_PREFERENCE + "/Settings")]
        private static void OpenSettingsViaMainContextMenu()
        {
            SettingsService.OpenProjectSettings(UnityEssentialsPreferences.NAME_PREFERENCE);
        }
    }
}
#else
using UnityEssentials.TimeScale.time;
using UnityEditor;
using UnityEngine;
using static UnityEditor.EditorGUILayout;
using UnityEssentials.TimeScale.Extensions.Editor;
using UnityEssentials.TimeScale.Options;
using UnityEngine.UI;
using UnityEssentials.TimeScale.Extensions;
using System.Reflection;

namespace UnityEssentials.TimeScale.toolbarExtent
{
    public class TimeScaleSlider
    {
        private const int HEIGHT_TEXT = 4;
        private const int HEIGHT_BUTTON = 15;
        private const int SIZE_SLIDER = 120;
        private const string TIME_SCALE_ICON = "d_SpeedScale";
        public static readonly GUIStyle _miniText;

        static TimeScaleSlider()
        {
            _miniText = new GUIStyle()
            {
                fontSize = 9,
            };
            _miniText.normal.textColor = Color.white;
        }

        public void Init()
        {
            if (EditorPrefs.GetBool(UnityEssentialsPreferences.SHOW_SLIDER, true))
            {
                TimeEditor.timeScale = 1;
            }
        }

        public void DisplaySliderLeft()
        {
            if (!EditorPrefs.GetBool(UnityEssentialsPreferences.SHOW_SLIDER, true))
            {
                return;
            }
            float percent = EditorPrefs.GetFloat(UnityEssentialsPreferences.POSITION_IN_TOOLBAR, UnityEssentialsPreferences.DEFAULT_TIMESCALE_TOOLBAR_POSITION);
            if (percent > 0.5f)
            {
                return;
            }

#if UNITY_2021_1_OR_NEWER

#if UNITY_2021_1_OR_NEWER
            percent /= 2f;
#endif

            Rect rect = new Rect(0, 0, ToolbarExtender.GetLeftRect().width, 22);
            percent = ExtMathf.Remap(percent, 0f, 0.5f, 0f, 1f);

            float width = (rect.width - SIZE_SLIDER) / 1f * percent;
            GUILayout.Label("", GUILayout.MinWidth(0), GUILayout.Width(width * 0.94f));
#if UNITY_2018_3_OR_NEWER
            Rect finalRect = SetupLocalRect(width);
            AddRightClickBehavior(finalRect);
#endif
            GUI.Label(new Rect(width + 50, -3, 50, 18), EditorGUIUtility.IconContent(TIME_SCALE_ICON));
            DisplaySlider(width);

#else
             Rect left = ToolbarExtender.GetLeftRect();
            percent = ExtMathf.Remap(percent, 0f, 0.5f, 0f, 1f);
            float width = (left.width - SIZE_SLIDER) / 1f * percent;

            GUILayout.Label("", GUILayout.MinWidth(0), GUILayout.Width(width));
#if UNITY_2018_3_OR_NEWER
            Rect finalRect = SetupLocalRect(width);
            AddRightClickBehavior(finalRect);
#endif
            DisplaySlider(width);
#endif
        }


        void DrawQuad(Rect position, Color color)
        {
            Texture2D texture = new Texture2D(1, 1);
            texture.SetPixel(0, 0, color);
            texture.Apply();
            GUI.skin.box.normal.background = texture;
            GUI.Box(position, GUIContent.none);
        }

        public void DisplaySliderRight()
        {
            if (!EditorPrefs.GetBool(UnityEssentialsPreferences.SHOW_SLIDER, true))
            {
                return;
            }
            float percent = EditorPrefs.GetFloat(UnityEssentialsPreferences.POSITION_IN_TOOLBAR, UnityEssentialsPreferences.DEFAULT_TIMESCALE_TOOLBAR_POSITION);
            if (percent <= 0.5f)
            {
                return;
            }

#if UNITY_2021_1_OR_NEWER
            percent += 0.01f;
            if (percent < 0.75f)
            {
                Rect rect = new Rect(0, 0, ToolbarExtender.GetRightRect().width, 22);
                percent = ExtMathf.MirrorFromInterval(percent, 0.5f, 0.75f);
                percent = ExtMathf.Remap(percent, 0.5f, 1f, 0f, 1f);
                float width = ((rect.width - SIZE_SLIDER) / 1f * percent);
                DisplaySlider(width);

#if UNITY_2018_3_OR_NEWER
                Rect finalRect = SetupLocalRect(width);
                finalRect.x -= width;
                AddRightClickBehavior(finalRect);
#endif
                GUILayout.Label("", GUILayout.MinWidth(0), GUILayout.Width(width));
            }
            else
            {
                Rect rect = new Rect(0, 0, ToolbarExtender.GetRightRect().width, 22);
                percent = ExtMathf.Remap(percent, 0.5f, 1f, 0f, 1f);
                float width = ((rect.width - SIZE_SLIDER) / 1f * percent);
                GUILayout.Label("", GUILayout.MinWidth(0), GUILayout.Width(((width / 2) - SIZE_SLIDER * 1.2f) * 1.15f));
                DisplaySlider(width);

            }
#else
            Rect right = ToolbarExtender.GetRightRect();
            percent = ExtMathf.Remap(percent, 0.5f, 1f, 0f, 1f);
            float width = (right.width - SIZE_SLIDER) / 1f * percent;

            GUILayout.Label("", GUILayout.MinWidth(0), GUILayout.Width(width));
#if UNITY_2018_3_OR_NEWER
            Rect finalRect = SetupLocalRect(width);
            AddRightClickBehavior(finalRect);
#endif
            DisplaySlider(width);
#endif




        }

        private void DisplaySlider(float width)
        {
            
            using (VerticalScope vertical = new VerticalScope())
            {
                GUILayout.Label("TimeScale", _miniText, GUILayout.Height(HEIGHT_TEXT));
                using (HorizontalScope horiz = new HorizontalScope())
                {
                    float timeScale = EditorGUILayout.Slider("", TimeEditor.timeScale, 0, 1, GUILayout.Width(SIZE_SLIDER), GUILayout.Height(HEIGHT_BUTTON));
                    if (Event.current.button == 0 && timeScale != TimeEditor.timeScale)
                    {
                        TimeEditor.timeScale = timeScale;
                    }
#if UNITY_2018_3_OR_NEWER
                    if (IsRightClickContext())
                    {
                        CreateGenericMenu();
                        return;
                    }
#endif
                }
            }

        }


#if UNITY_2018_3_OR_NEWER
        private bool IsRightClickContext()
        {
            return Event.current.type == EventType.Repaint &&
                                    GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)
                                    && Event.current.button == 1;
        }

        private static Rect SetupLocalRect(float width)
        {
            Rect finalRect = GUILayoutUtility.GetLastRect();
            finalRect.x += width;
            finalRect.width = SIZE_SLIDER;
            finalRect.height = 27;
            return finalRect;
        }

        private void AddRightClickBehavior(Rect rect)
        {
            if (rect.Contains(Event.current.mousePosition) && Event.current.type == EventType.ContextClick)
            {
                CreateGenericMenu();
            }
        }

        private void CreateGenericMenu()
        {
            GenericMenu menu = new GenericMenu();
            menu.AddItem(new GUIContent("Settings"), false, OpenPreferenceSettings);
            menu.ShowAsContext();
            if (Event.current.type == EventType.ContextClick)
            {
                Event.current.Use();
            }
        }

        private void OpenPreferenceSettings()
        {
            SettingsService.OpenProjectSettings(UnityEssentialsPreferences.NAME_PREFERENCE);
        }

        [MenuItem("Unity Essentials/" + UnityEssentialsPreferences.SHORT_NAME_PREFERENCE + "/Settings")]
        private static void OpenSettingsViaMainContextMenu()
        {
            SettingsService.OpenProjectSettings(UnityEssentialsPreferences.NAME_PREFERENCE);
        }
#endif
    }
}
#endif
