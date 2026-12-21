using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject;

namespace UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject
{
    /// <summary>
    /// Folders left out of every build (hidden during the build by BuildToolsRemoverEditorFolder). Optional: one asset
    /// per project, none needed (each build setup can also remove its own folders).
    /// </summary>
    [CreateAssetMenu(fileName = "ExcludedFolderForBuild Path", menuName = "UnityEssentials/ExcludedFolderForBuild/Paths to remove from build")]
    public class ExcludedFolderForBuildPath : SingletonScriptableObject<ExcludedFolderForBuildPath>
    {
        public const string DEFAULT_ICON_PATH = "Assets/";

        public List<FolderReference> PathToRemoveFromBuild = new List<FolderReference>(5);
    }
}