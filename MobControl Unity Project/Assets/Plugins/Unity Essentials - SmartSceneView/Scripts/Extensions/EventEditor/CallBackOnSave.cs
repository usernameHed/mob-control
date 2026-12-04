using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEditor.Build.Reporting;
using UnityEngine.SceneManagement;

namespace UnityEssentials.SmartSceneView.Extensions.EventEditor
{
	[InitializeOnLoad]
	public class CallBackOnSaveAsset : UnityEditor.AssetModificationProcessor
	{
		/// <summary>
		/// Occurs on Scenes/Assets Save
		/// </summary>
		public static Action OnSave;
        
		/// <summary>
		/// On Editor Save
		/// </summary>
		private static string[] OnWillSaveAssets(string[] paths)
		{
			// Prefab creation enforces SaveAsset and this may cause unwanted dir cleanup
			if (paths.Length == 1 && (paths[0] == null || paths[0].EndsWith(".prefab")))
			{
				return (paths);
			}
			OnSave?.Invoke();
			return paths;
		}
	}
}