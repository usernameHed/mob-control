using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

namespace UnityEssentials.BuildSetup
{
	/// <summary>
	/// A BuildSetupItem in another inspector (the list of the MainBuildSetup): one line with its icon, its name and
	/// its number of scenes, which unfolds on its fields (the same as its own inspector, see BuildSetupItemGUI).
	/// </summary>
	[CustomPropertyDrawer(typeof(BuildSetupItem), true)]
	public class BuildSetupItemDrawer : PropertyDrawer
	{
		private const float HEADER_HEIGHT = 24f;
		private const float BODY_PADDING = 6f;
		private const float ACCENT_WIDTH = 3f;

		private static GUIStyle _nameStyle;
		private static GUIStyle _countStyle;

		//one SerializedObject per setup, kept from one event to the next: a list drawn inside holds on to it (a click on
		//"+" is finished at a later event), with a new one at each event the lists could not be changed
		private static readonly Dictionary<BuildSetupItem, SerializedObject> s_Serialized = new Dictionary<BuildSetupItem, SerializedObject>();

		internal static SerializedObject SerializedOf(BuildSetupItem setup)
		{
			SerializedObject serialized;
			if (!s_Serialized.TryGetValue(setup, out serialized) || serialized.targetObject == null)
			{
				serialized = new SerializedObject(setup);
				s_Serialized[setup] = serialized;
			}
			serialized.UpdateIfRequiredOrScript();
			return serialized;
		}

		private static void InitStyles()
		{
			if (_nameStyle != null)
			{
				return;
			}
			_nameStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
			_countStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, clipping = TextClipping.Clip };
		}

		public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
		{
			BuildSetupItem setup = property.objectReferenceValue as BuildSetupItem;
			if (setup == null)
			{
				return EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
			}
			if (!property.isExpanded)
			{
				return HEADER_HEIGHT + EditorGUIUtility.standardVerticalSpacing;
			}
			float body = BuildSetupItemGUI.Layout(new Rect(0f, 0f, EditorGUIUtility.currentViewWidth, 0f), SerializedOf(setup), false);
			return HEADER_HEIGHT + body + BODY_PADDING * 2f + EditorGUIUtility.standardVerticalSpacing;
		}

		public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
		{
			InitStyles();
			BuildSetupItem setup = property.objectReferenceValue as BuildSetupItem;
			if (setup == null)
			{
				//an empty slot of the list: a red field to fill
				Color previousColor = GUI.backgroundColor;
				GUI.backgroundColor = Color.red;
				EditorGUI.ObjectField(new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight), property, typeof(BuildSetupItem), GUIContent.none);
				GUI.backgroundColor = previousColor;
				return;
			}

			int indent = EditorGUI.indentLevel;
			EditorGUI.indentLevel = 0;

			float height = position.height - EditorGUIUtility.standardVerticalSpacing;
			Rect card = new Rect(position.x, position.y, position.width, height);
			Rect header = new Rect(position.x, position.y, position.width, HEADER_HEIGHT);
			EditorGUI.DrawRect(card, BuildSetupItemGUI.CardColor);
			EditorGUI.DrawRect(new Rect(card.x, card.y, ACCENT_WIDTH, card.height), BuildSetupItemGUI.ColorOf(setup));

			//on the right: the asset itself (to change it, or to find it in the project)
			float fieldWidth = Mathf.Clamp(header.width * 0.3f, 60f, 150f);
			Rect field = new Rect(header.xMax - fieldWidth - 4f, header.y + 3f, fieldWidth, EditorGUIUtility.singleLineHeight);
			EditorGUI.ObjectField(field, property, typeof(BuildSetupItem), GUIContent.none);

			//on the left: the whole name unfolds the setup
			Rect fold = new Rect(header.x + ACCENT_WIDTH + 14f, header.y, Mathf.Max(0f, field.x - header.x - ACCENT_WIDTH - 18f), HEADER_HEIGHT);
			bool expanded = EditorGUI.Foldout(fold, property.isExpanded, GUIContent.none, true);
			if (expanded != property.isExpanded)
			{
				property.isExpanded = expanded;
			}
			float iconSize = HEADER_HEIGHT - 6f;
			BuildSetupItemGUI.DrawSprite(new Rect(fold.x + 4f, header.y + 3f, iconSize, iconSize), setup.Icon);
			float countWidth = fold.width > 230f ? 64f : 0f;
			GUI.Label(new Rect(fold.x + iconSize + 10f, header.y, Mathf.Max(0f, fold.width - iconSize - 12f - countWidth), HEADER_HEIGHT), setup.SetupName, _nameStyle);
			if (countWidth > 0f)
			{
				GUI.Label(new Rect(fold.xMax - countWidth, header.y, countWidth - 4f, HEADER_HEIGHT),
					(setup.SceneToLoad != null ? setup.SceneToLoad.Count : 0) + " scenes", _countStyle);
			}

			if (property.isExpanded)
			{
				EditorGUI.DrawRect(new Rect(card.x + ACCENT_WIDTH, header.yMax - 1f, card.width - ACCENT_WIDTH, 1f), new Color(0.5f, 0.5f, 0.5f, 0.35f));
				Rect body = new Rect(card.x + ACCENT_WIDTH + 8f, header.yMax + BODY_PADDING, card.width - ACCENT_WIDTH - 14f, 0f);
				SerializedObject serialized = SerializedOf(setup);
				BuildSetupItemGUI.Layout(body, serialized, true);
				serialized.ApplyModifiedProperties();
			}

			EditorGUI.indentLevel = indent;
		}
	}
}
