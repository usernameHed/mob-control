using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using UnityEssentials.Extensions.GenericEditor;
using static UnityEditor.EditorGUILayout;
using UnityEngine.SceneManagement;
using UnityEssentials.SceneWorkflow.PropertyAttribute.SceneReference;
using System.Linq;
using System.IO;
using System;
using UnityEngine.Events;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Calls OnBuildSettingsOpen when the Build Profiles window (or the older Build Settings window) gets the focus.
    /// </summary>
    [InitializeOnLoad]
    public static class CallBackOnEditorWindowOpen
    {
        public static UnityAction OnBuildSettingsOpen;
        //public static string BuildSettingsName = "UnityEditor.BuildPlayerWindow,UnityEditor";

        // Ctrl+Shift+B opens the Build Profiles window (UnityEditor.Build.Profile.BuildProfileWindow, a private type, so matched by name)
        // since Unity 6; the legacy BuildPlayerWindow (Build Settings) is kept too.
        private static readonly string[] _editorWindowTypeNames = { nameof(BuildPlayerWindow), "BuildProfileWindow" };
        private static EditorWindow _currentOpenned;

        static CallBackOnEditorWindowOpen()
        {
            EditorApplication.update -= AttemptToOpenBuildSettings;
            EditorApplication.update += AttemptToOpenBuildSettings;
        }
        
        private static void AttemptToOpenBuildSettings()
        {
            if (_currentOpenned != null)
            {
                return;
            }

            EditorWindow editorWindow = EditorWindow.focusedWindow;
            if (editorWindow != null && Array.IndexOf(_editorWindowTypeNames, editorWindow.GetType().Name) >= 0)
            {
                _currentOpenned = editorWindow;
                OnBuildSettingsOpen?.Invoke();
            }
        }
        
        public static bool IsEditorWindowOpen(Type editorWindowType)
        {
            //EditorWindow window = EditorWindow.GetWindow(buildSettingsType);
            //Debug.Log(window);
            EditorWindow[] window = Resources.FindObjectsOfTypeAll<EditorWindow>();
            for (int i = 0; i < window.Length; i++)
            {
                if (window[i].GetType() == editorWindowType)
                {
                    return (true);
                }
            }
            return (false);
        }
    }
}