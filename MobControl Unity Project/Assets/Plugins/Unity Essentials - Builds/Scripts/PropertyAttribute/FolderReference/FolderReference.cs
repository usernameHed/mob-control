using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder
{
    /// <summary>
    /// Represent a folder reference
    /// </summary>
    [Serializable]
    public class FolderReference
    {
        /// <summary>
        /// strong link to file
        /// </summary>
        public string Guid;
        /// <summary>
        /// Assets/path/
        /// </summary>
        public string RealPath;
        /// <summary>
        /// Asset/path
        /// </summary>
        public string RealPathWithoutFinalSlash;

        /// <summary>
        /// Path after Resources/ if any
        /// </summary>
        public string PathFromResources;

        /// <summary>
        /// Path after Resources/ if any, with / at the end
        /// </summary>
        public string PathFromResourcesWithoutFinalSlash;

        public FolderReference(string defaultPath = "Asset")
        {
            RealPath = defaultPath + "/";
            RealPathWithoutFinalSlash = defaultPath;
            string output = RealPath.Substring(RealPath.IndexOf("Resources") + 10);
            PathFromResources = output + "/";
            PathFromResourcesWithoutFinalSlash = output;
        }
    }
}