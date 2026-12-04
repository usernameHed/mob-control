using System.IO;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Where the window keeps its files in this project: Library/UnityEssentials.Claude and its sub-folders (the local
    /// login's chats beside it, in Library/UnityEssentials.Claude.Guest). Read once on the main thread when the editor
    /// loads, so any thread can use them after.
    /// </summary>
    [InitializeOnLoad]
    internal static class ClaudePaths
    {
        public const string FOLDER_NAME = "UnityEssentials.Claude";
        public const string GUEST_FOLDER_NAME = "UnityEssentials.Claude.Guest";

        /// <summary>The project's folder (the one holding Assets)</summary>
        public static readonly string Project;
        /// <summary>The project's Library folder</summary>
        public static readonly string Library;
        /// <summary>Library/UnityEssentials.Claude</summary>
        public static readonly string Root;
        /// <summary>Library/UnityEssentials.Claude.Guest</summary>
        public static readonly string GuestRoot;

        static ClaudePaths()
        {
            Project = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Library = Path.Combine(Project, "Library");
            Root = Path.Combine(Library, FOLDER_NAME);
            GuestRoot = Path.Combine(Library, GUEST_FOLDER_NAME);
        }

        /// <summary>A sub-folder or file of Library/UnityEssentials.Claude</summary>
        public static string In(string name)
        {
            return (Path.Combine(Root, name));
        }
    }
}
