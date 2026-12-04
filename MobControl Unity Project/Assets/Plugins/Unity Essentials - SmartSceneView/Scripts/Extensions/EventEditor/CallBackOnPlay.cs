using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

namespace UnityEssentials.SmartSceneView.Extensions.EventEditor
{
	[InitializeOnLoad]
	public class CallBackOnPlay
	{
		/// <summary>
		/// Occurs on first frame in Playmode
		/// </summary>
		public static Action EnteredEditMode;
		public static Action EnteredPlayMode;
		public static Action ExitingEditMode;
		public static Action ExitingPlayMode;
        
		static CallBackOnPlay()
		{
			EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		}

		/// <summary>
		/// On Before Playmode
		/// </summary>
		private static void OnPlayModeStateChanged(PlayModeStateChange state)
		{
			switch (state)
            {
				case PlayModeStateChange.EnteredEditMode:
					EnteredEditMode?.Invoke();
					break;
				case PlayModeStateChange.EnteredPlayMode:
					EnteredPlayMode?.Invoke();
					break;
				case PlayModeStateChange.ExitingEditMode:
					ExitingEditMode?.Invoke();
					break;
				case PlayModeStateChange.ExitingPlayMode:
					ExitingPlayMode?.Invoke();
					break;
			}
		}
	}
}