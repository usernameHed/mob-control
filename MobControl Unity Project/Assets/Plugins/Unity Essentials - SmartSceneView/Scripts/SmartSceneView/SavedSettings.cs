using System.Collections;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEssentials.SmartSceneView.SingletonScriptableObject;
using static UnityEssentials.SmartSceneView.Extensions.ExtSaveAssetGUID;

namespace UnityEssentials.SmartSceneView
{
    ///<summary>
    /// Default paths for icons
    ///</summary>
    [CreateAssetMenu(fileName = "Saved Settings", menuName = "UnityEssentials/SmartSceneView/Saved Settings")]
    public class SavedSettings : SingletonScriptableObject<SavedSettings>
    {
        public List<UnityEngine.Object> SceneReference = new List<UnityEngine.Object>(50);
        public List<string> SceneAdditionnalInfo = new List<string>(50);
    }
}