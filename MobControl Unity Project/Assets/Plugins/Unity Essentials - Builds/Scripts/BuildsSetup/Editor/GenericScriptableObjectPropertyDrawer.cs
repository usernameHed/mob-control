using UnityEditor;
using UnityEngine;
using static UnityEditor.EditorGUILayout;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    ///     Custom property drawer for the planets.
    ///     
    ///     Rely on this code : https://gist.github.com/tomkail/ba4136e6aa990f4dc94e0d39ec6a058c from tomkail on github.
    /// </summary>
    /// <typeparam name="T">for which class the drawer is for</typeparam>
    public abstract class GenericScriptableObjectPropertyDrawer<T> : PropertyDrawer
    {
        private const string SCRIPT_VARIABLE_IN_SCRIPTABLES = "m_Script";
        public delegate void AdditionalDisplay(SerializedProperty property);


        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            float totalHeight = EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            if (!property.isExpanded)
            {
                return totalHeight;
            }
            ScriptableObject data = property.objectReferenceValue as ScriptableObject;
            if (data == null)
            {
                return totalHeight;
            }

            totalHeight += CalculateScriptableObjectInspectorHeight(data);
            return totalHeight;
        }

        private float CalculateScriptableObjectInspectorHeight(ScriptableObject data)
        {
            float totalHeight = EditorGUIUtility.singleLineHeight;
            using (SerializedObject serializedObject = new SerializedObject(data))
            {
                SerializedProperty objectProperty = serializedObject.GetIterator();
                if (objectProperty.NextVisible(true))
                {
                    totalHeight += CalculateSubPropertiesHeight(serializedObject, objectProperty);
                }
                totalHeight += EditorGUIUtility.standardVerticalSpacing;
            }

            return totalHeight;
        }

        private float CalculateSubPropertiesHeight(SerializedObject serializedObject, SerializedProperty objectProperty)
        {
            float subPropertiesHeight = 0;
            do
            {
                if (!objectProperty.name.Equals(SCRIPT_VARIABLE_IN_SCRIPTABLES))
                {
                    SerializedProperty subProp = serializedObject.FindProperty(objectProperty.name);
                    float height = EditorGUI.GetPropertyHeight(subProp, null, true) + EditorGUIUtility.standardVerticalSpacing;
                    subPropertiesHeight += height;
                }
            }
            while (objectProperty.NextVisible(false));

            return subPropertiesHeight;
        }

        /// <summary>
        ///     Draw all scriptable object content
        ///     and return the next Y position if you want
        ///     to draw under this
        /// </summary>
        /// <param name="position">The rect where we can draw</param>
        /// <param name="property">The property to draw</param>
        /// <param name="label">The label associated to the property</param>
        /// <returns>The next Y position if you want to draw under</returns>
        public float DrawGUI(Rect position, SerializedProperty property, GUIContent label, AdditionalDisplay additionnalDisplay = null)
        {
            EditorGUI.BeginProperty(position, label, property);
            if (property.objectReferenceValue == null)
            {
                Color previousColor = GUI.backgroundColor;
                GUI.backgroundColor = Color.red;
                EditorGUI.ObjectField(new Rect(position.x, position.y, position.width - 60, EditorGUIUtility.singleLineHeight), property, typeof(T));
                GUI.backgroundColor = previousColor;
                EditorGUI.EndProperty();
                return position.y + EditorGUIUtility.singleLineHeight;
            }

            DrawFoldoutPropertyField(position, property);
            float lastYPosition = DrawScriptableObject(position, property, additionnalDisplay);





            property.serializedObject.ApplyModifiedProperties();
            EditorGUI.EndProperty();
            return lastYPosition;
        }

        private void DrawFoldoutPropertyField(Rect position, SerializedProperty property)
        {
            bool isExpanded = EditorGUI.Foldout(new Rect(position.x, position.y, EditorGUIUtility.labelWidth, EditorGUIUtility.singleLineHeight), property.isExpanded, property.displayName, true);
            if (isExpanded != property.isExpanded)
            {
                property.isExpanded = isExpanded;
            }
            EditorGUI.PropertyField(new Rect(EditorGUIUtility.labelWidth + 14, position.y, position.width - EditorGUIUtility.labelWidth, EditorGUIUtility.singleLineHeight), property, GUIContent.none, true);
        }

        private float DrawScriptableObject(Rect position, SerializedProperty property, AdditionalDisplay additionnalDisplay = null)
        {
            if (GUI.changed)
            {
                property.serializedObject.ApplyModifiedProperties();
            }
            if (property.objectReferenceValue == null)
            {
                EditorGUIUtility.ExitGUI();
            }

            if (!property.isExpanded)
            {
                return position.y + EditorGUIUtility.singleLineHeight;
            }

            if (property.isExpanded)
            {
                using (HorizontalScope(new Color(0.2f, 0.2f, 0.2f, 1)))
                {
                    GUILayout.Label("", GUILayout.Width(20));

                    additionnalDisplay?.Invoke(property);

                    GUILayout.Label("", GUILayout.Width(20));
                }
                if (additionnalDisplay != null)
                {
                    GUILayout.Label("");
                }
            }

            using (BoxAroundScriptableObjectInspector boxAround = new BoxAroundScriptableObjectInspector(position))
            {
                return DrawScriptableObjectInspector(position, property);
            }
        }

        public static VerticalScope VerticalScope(Color color, params GUILayoutOption[] options)
        {
            GUIStyle BackGroundWhite = new GUIStyle();
            BackGroundWhite.normal.background = MakeTex(1, 1, color);
            return (new VerticalScope(BackGroundWhite, options));
        }
        public static HorizontalScope HorizontalScope(Color color, params GUILayoutOption[] options)
        {
            GUIStyle BackGroundWhite = new GUIStyle();
            BackGroundWhite.normal.background = MakeTex(1, 1, color);
            return (new HorizontalScope(BackGroundWhite, options));
        }

        /// <summary>
        /// Use in editor:
        /// GUIStyle backGround = new GUIStyle();
        /// backGround.normal.background = MakeTex(600, 1, Color.red);
        /// </summary>
        /// <param name="width"></param>
        /// <param name="height"></param>
        /// <param name="col"></param>
        /// <returns></returns>
        public static Texture2D MakeTex(int width, int height, Color col)
        {
            Color[] pix = new Color[width * height];

            for (int i = 0; i < pix.Length; i++)
            {
                pix[i] = col;
            }

            Texture2D result = new Texture2D(width, height);
            result.SetPixels(pix);
            result.Apply();
            return result;
        }

        private float DrawScriptableObjectInspector(Rect position, SerializedProperty property)
        {
            ScriptableObject data = (ScriptableObject)property.objectReferenceValue;
            float lastY = 0;
            using (SerializedObject serializedObject = new SerializedObject(data))
            {
                lastY = DrawAllPropertiesOfSerializedObject(position, serializedObject);
            }
            return lastY;
        }

        private float DrawAllPropertiesOfSerializedObject(Rect position, SerializedObject serializedObject)
        {
            SerializedProperty prop = serializedObject.GetIterator();
            if (!prop.NextVisible(true))
            {
                return 0;
            }

            float y = position.y + EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
            do
            {
                y += DrawProperty(position, prop, y);
            }
            while (prop.NextVisible(false));
            if (GUI.changed)
            {
                serializedObject.ApplyModifiedProperties();
            }

            return y;
        }

        private float DrawProperty(Rect position, SerializedProperty property, float y)
        {
            if (property.name.Equals(SCRIPT_VARIABLE_IN_SCRIPTABLES))
            {
                return 0f;
            }
            //EditorGUI.BeginDisabledGroup(property.name.Equals("m_Script"));

            float height = EditorGUI.GetPropertyHeight(property, new GUIContent(property.displayName), true);
            EditorGUI.PropertyField(new Rect(position.x, y, position.width, height), property, true);
            EditorGUI.EndDisabledGroup();
            return height + EditorGUIUtility.standardVerticalSpacing;
        }
    }
}