using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

namespace UnityEssentials.SmartSceneView.Extensions.EventEditor
{
	[InitializeOnLoad]
	public class CallBackOnExit
    {
		/// <summary>
		/// Occurs on first frame in Playmode
		/// </summary>
		public static Action OnWantToQuit;
		public static Action OnQuit;
        
		static CallBackOnExit()
		{
            EditorApplication.quitting += OnQuitting;
            EditorApplication.wantsToQuit += OnWantsToQuit;
        }

        private static void OnQuitting()
        {
            OnQuit?.Invoke();
        }
        
        private static bool OnWantsToQuit()
		{
            OnWantToQuit?.Invoke();
            return (true);
		}
	}
}