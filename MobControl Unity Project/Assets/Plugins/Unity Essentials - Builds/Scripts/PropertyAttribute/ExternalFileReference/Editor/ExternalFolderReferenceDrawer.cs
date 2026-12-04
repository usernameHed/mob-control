using System.IO;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.BuildSetup.PropertyAttribute.file
{
    /// <summary>
    /// Same look as FolderReference: the path (click: show it in the Finder / Explorer), x to clear, ◉ to pick a folder.
    /// A folder, or a .zip, can also be dropped on it from the Finder / Explorer
    /// </summary>
    [CustomPropertyDrawer(typeof(ExternalFolderReference))]
    public class ExternalFolderReferenceDrawer : PropertyDrawer
    {
        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            SerializedProperty relative = property.FindPropertyRelative(nameof(ExternalFolderReference.RelativePath));
            if (relative == null)
            {
                return;
            }
            Rect r = label == GUIContent.none || string.IsNullOrEmpty(label.text) ? position : EditorGUI.PrefixLabel(position, label);
            Rect textFieldRect = r;
            textFieldRect.width -= 40f;

            string absolute = new ExternalFolderReference(relative.stringValue).AbsolutePath;
            bool exists = !string.IsNullOrEmpty(absolute) && (Directory.Exists(absolute) || File.Exists(absolute));
            GUIContent content = new GUIContent(string.IsNullOrEmpty(relative.stringValue) ? "(none)" : relative.stringValue,
                (exists ? absolute + "\nClick: show it" : string.IsNullOrEmpty(absolute) ? "No folder" : "Missing: " + absolute)
                + "\nDrop a folder (or a .zip) here, or pick a folder with the button on the right");
            if (GUI.Button(textFieldRect, content, new GUIStyle("TextField") { clipping = TextClipping.Clip }) && exists)
            {
                EditorUtility.RevealInFinder(absolute);
            }

            if (textFieldRect.Contains(Event.current.mousePosition)
                && (Event.current.type == EventType.DragUpdated || Event.current.type == EventType.DragPerform))
            {
                string dropped = DragAndDrop.paths != null && DragAndDrop.paths.Length > 0 ? DragAndDrop.paths[0] : null;
                bool valid = !string.IsNullOrEmpty(dropped) && (Directory.Exists(dropped) || (File.Exists(dropped) && dropped.EndsWith(".zip", System.StringComparison.OrdinalIgnoreCase)));
                DragAndDrop.visualMode = valid ? DragAndDropVisualMode.Copy : DragAndDropVisualMode.Rejected;
                if (Event.current.type == EventType.DragPerform && valid)
                {
                    DragAndDrop.AcceptDrag();
                    Set(property, relative, dropped);
                }
                Event.current.Use();
            }

            Rect buttonRect = r;
            buttonRect.x = textFieldRect.xMax + 1f;
            buttonRect.width = 20f;
            if (GUI.Button(buttonRect, new GUIContent("x", "Clear"), GUI.skin.GetStyle("Button")))
            {
                relative.stringValue = string.Empty;
                property.serializedObject.ApplyModifiedProperties();
            }
            buttonRect.x += 20f;
            buttonRect.width = 17f;
            if (GUI.Button(buttonRect, GUIContent.none, GUI.skin.GetStyle("IN ObjectField")))
            {
                string start = Directory.Exists(absolute) ? absolute : File.Exists(absolute) ? Path.GetDirectoryName(absolute) : ExternalFolderReference.ProjectDirectory;
                string picked = EditorUtility.OpenFolderPanel("Select a folder", start, string.Empty);
                if (!string.IsNullOrEmpty(picked))
                {
                    Set(property, relative, picked);
                }
                GUIUtility.ExitGUI();
            }
        }

        private static void Set(SerializedProperty property, SerializedProperty relative, string absolute)
        {
            relative.stringValue = ExternalFolderReference.ToRelative(absolute);
            property.serializedObject.ApplyModifiedProperties();
        }
    }
}
