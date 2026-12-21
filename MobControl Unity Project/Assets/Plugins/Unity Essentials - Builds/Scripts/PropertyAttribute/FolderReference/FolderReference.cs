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
            //the part after "Resources/", empty when the path has no Resources folder
            int start = RealPath.IndexOf("Resources", StringComparison.Ordinal);
            string output = start < 0 || start + 10 >= RealPath.Length ? string.Empty : RealPath.Substring(start + 10).TrimEnd('/');
            PathFromResources = output.Length > 0 ? output + "/" : string.Empty;
            PathFromResourcesWithoutFinalSlash = output;
        }
    }
}