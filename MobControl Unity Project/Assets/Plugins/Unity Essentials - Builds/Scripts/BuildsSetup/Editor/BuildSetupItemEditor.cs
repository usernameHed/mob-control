using UnityEditor;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Inspector of one BuildSetupItem: a card (icon, name, versions), then its fields in parts (BuildSetupItemGUI).
    /// </summary>
    [CustomEditor(typeof(BuildSetupItem))]
    public class BuildSetupItemEditor : Editor
    {
        private const float CARD_HEIGHT = 64f;

        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _badgeStyle;

        private void OnEnable()
        {
            if (target != null)
            {
                BuildSetupItemGUI.UnfoldFilled(serializedObject);
            }
        }

        private void InitStyles()
        {
            if (_titleStyle != null)
            {
                return;
            }
            _titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 16, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            _subtitleStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            _badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
            _badgeStyle.normal.textColor = Color.black;
        }

        public override void OnInspectorGUI()
        {
            InitStyles();
            serializedObject.Update();
            BuildSetupItem setup = (BuildSetupItem)target;

            GUILayout.Space(4f);
            DrawCard(GUILayoutUtility.GetRect(120f, CARD_HEIGHT, GUILayout.ExpandWidth(true)), setup);
            GUILayout.Space(3f);
            if (GUILayout.Button(new GUIContent("Open the Main Build Setup", "Selects the asset with the list of every setup"), GUILayout.Height(20f)))
            {
                Selection.activeObject = MainBuildSetup.Instance;
                EditorGUIUtility.PingObject(MainBuildSetup.Instance);
                GUIUtility.ExitGUI();
            }
            //WebGL: Build / Play / Publish of this setup
            LaunchInProd.DrawWebSetupRow(setup);

            float height = BuildSetupItemGUI.Layout(new Rect(0f, 0f, EditorGUIUtility.currentViewWidth, 0f), serializedObject, false);
            Rect rect = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            BuildSetupItemGUI.Layout(rect, serializedObject, true);
            GUILayout.Space(6f);

            serializedObject.ApplyModifiedProperties();
        }

        private void DrawCard(Rect card, BuildSetupItem setup)
        {
            Color accent = BuildSetupItemGUI.ColorOf(setup);
            EditorGUI.DrawRect(card, BuildSetupItemGUI.CardColor);
            EditorGUI.DrawRect(new Rect(card.x, card.y, 4f, card.height), accent);

            float iconSize = card.height - 16f;
            BuildSetupItemGUI.DrawSprite(new Rect(card.x + 14f, card.y + 8f, iconSize, iconSize), setup.Icon);

            float textX = card.x + 14f + iconSize + 12f;
            float textWidth = Mathf.Max(0f, card.xMax - textX - 8f);
            GUI.Label(new Rect(textX, card.y + 6f, textWidth, 22f), setup.SetupName, _titleStyle);
            GUI.Label(new Rect(textX, card.y + 29f, textWidth, 15f),
                "Bundle version " + setup.BundleVersion + "   ·   code " + setup.BundleVersionCode, _subtitleStyle);

            string state = (setup.SceneToLoad != null ? setup.SceneToLoad.Count : 0) + " scenes";
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main != null && main.BuildsSetups != null && main.CurrentIndex >= 0 && main.CurrentIndex < main.BuildsSetups.Count
                && main.BuildsSetups[main.CurrentIndex] == setup)
            {
                state += "   ·   current setup";
            }
            GUI.Label(new Rect(textX, card.y + 43f, textWidth, 15f), state, _subtitleStyle);

            if (BuildSetupItemGUI.IsDev(setup) && card.width > 260f)
            {
                Rect badge = new Rect(card.xMax - 44f, card.y + 8f, 36f, 16f);
                EditorGUI.DrawRect(badge, accent);
                GUI.Label(badge, "DEV", _badgeStyle);
            }
        }
    }
}
