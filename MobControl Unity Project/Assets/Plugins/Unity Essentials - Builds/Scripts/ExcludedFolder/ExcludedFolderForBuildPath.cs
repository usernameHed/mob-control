using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject;

namespace UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject
{
    ///<summary>
    /// Default paths for icons
    ///</summary>
    [CreateAssetMenu(fileName = "ExcludedFolderForBuild Path", menuName = "UnityEssentials/ExcludedFolderForBuild/Paths to remove from build")]
    public class ExcludedFolderForBuildPath : SingletonScriptableObject<ExcludedFolderForBuildPath>
    {
        public const string DEFAULT_ICON_PATH = "Assets/";

        public List<FolderReference> PathToRemoveFromBuild = new List<FolderReference>(5);
    }
}