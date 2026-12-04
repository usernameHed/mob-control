using System;
using System.IO;
using UnityEngine;

namespace UnityEssentials.BuildSetup.PropertyAttribute.file
{
    /// <summary>
    /// Represent a folder anywhere on the disk (in the project or out of it, ex: Build/, Downloads/), unlike
    /// FolderReference which needs a folder of Assets/. Saved relative to the project (absolute when on another drive)
    /// </summary>
    [Serializable]
    public class ExternalFolderReference
    {
        public string RelativePath;

        public ExternalFolderReference(string relativePath = "")
        {
            RelativePath = relativePath;
        }

        public static string ProjectDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

        public bool IsEmpty => string.IsNullOrEmpty(RelativePath);

        /// the absolute path of the folder (empty when not set)
        public string AbsolutePath => IsEmpty ? string.Empty : Path.GetFullPath(Path.IsPathRooted(RelativePath) ? RelativePath : Path.Combine(ProjectDirectory, RelativePath));

        /// the path saved for an absolute one: relative to the project, or absolute when it has no common root with it
        public static string ToRelative(string absolutePath)
        {
            string relative = Path.GetRelativePath(ProjectDirectory, Path.GetFullPath(absolutePath));
            return relative.Replace('\\', '/');
        }
    }
}
