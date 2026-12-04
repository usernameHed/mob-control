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
    ///<summary>
    /// 
    ///</summary>
    [InitializeOnLoad]
    public static class EventOnBuildSettingsOpen
    {
        static EventOnBuildSettingsOpen()
        {
            CallBackOnEditorWindowOpen.OnBuildSettingsOpen -= OnBuildSettingsOpen;
            CallBackOnEditorWindowOpen.OnBuildSettingsOpen += OnBuildSettingsOpen;
        }
        
        public static void OnBuildSettingsOpen()
        {
            Selection.activeObject = MainBuildSetup.Instance;
            EditorGUIUtility.PingObject(MainBuildSetup.Instance);
        }
    }
}