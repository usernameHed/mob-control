using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEssentials.BuildSetup.Extensions;
using UnityEssentials.BuildSetup.PropertyAttribute.file;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using UnityEssentials.ExcludedFolderForBuild.SingletonScriptableObject;
using UnityEssentials.SceneWorkflow.PropertyAttribute.SceneReference;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// One kind of build of the project (the game, its dev version, a server, a tool...): its scenes, icon, versions,
    /// and what the build does around it (files copied, commands run, folders removed or moved). Listed in the
    /// MainBuildSetup; the current one is applied to the Player Settings and the Build Profiles.
    /// A new setup starts from the project as it is (Player Settings and the scenes of the Build Profiles).
    /// </summary>
    [CreateAssetMenu(fileName = "BuildSetupItem", menuName = "UnityEssentials/Build Setup/BuildSetupItem")]
    public class BuildSetupItem : ScriptableObject
    {
        [Serializable]
        public struct FileToCopyToRuntime
        {
            public ExternalFileReference FilePath;
            public FolderReference RuntimeFolder;
        }

        [Serializable]
        public struct CommandToExecuteOnFile
        {
            public ExternalFileReference FilePath;
            public string ProcessName; //"python3"
            public string ProcessArguments;
        }
        
        [Serializable]
        public struct FolderToRemove
        {
            public FolderReference Folder1;
            public FolderReference Folder2;
            public FolderReference Folder3;
            public FolderReference Folder4;
            public FolderReference Folder5;
            public FolderReference Folder6;
            public FolderReference Folder7;
            public FolderReference Folder8;
            public FolderReference Folder9;
            public FolderReference Folder10;
            public FolderReference Folder11;
            public FolderReference Folder12;
            public FolderReference Folder13;
            public FolderReference Folder14;
            public FolderReference Folder15;
            public FolderReference Folder16;
            public FolderReference Folder17;
            public FolderReference Folder18;
            public FolderReference Folder19;
            public FolderReference Folder20;
            public FolderReference Folder21;
            public FolderReference Folder22;
            public FolderReference Folder23;
            public FolderReference Folder24;
            public FolderReference Folder25;
            public FolderReference Folder26;
            public FolderReference Folder27;
            public FolderReference Folder28;
            public FolderReference Folder29;
            public FolderReference Folder30;
        }

        [Serializable]
        public struct FolderToMove
        {
            [Serializable]
            public struct FolderBinome
            {
                public FolderReference From;
                public FolderReference To;
            }
            public FolderBinome Folder1;
            public FolderBinome Folder2;
            public FolderBinome Folder3;
            public FolderBinome Folder4;
            public FolderBinome Folder5;
            public FolderBinome Folder6;
            public FolderBinome Folder7;
            public FolderBinome Folder8;
            public FolderBinome Folder9;
            public FolderBinome Folder10;
        }

        public enum ManagedStrippingLevel
        {
            Disabled = 0,
            Low = 1,
            Medium = 2,
            High = 3,
            Minimal = 4,
        }
        
#if UNITY_EDITOR
        [Serializable]
        public class PlatformSpecifics
        {
            [Serializable]
            public class PlatformSpecificOption
            {
                public BuildTargetGroup Platform;
                public ManagedStrippingLevel StrippingLevel;
                public bool StripEngineCode;
                [Tooltip("Folders removed from the build of this platform only (hidden like the folders removed from the build)")]
                public List<FolderReference> FoldersToRemove = new List<FolderReference>();
            }
            
            public List<PlatformSpecificOption> Platforms = new List<PlatformSpecificOption>();
            public PlatformSpecificOption Current(BuildTargetGroup target)
            {
                return (Platforms.Find(p => p.Platform == target));
            }
        }
 #endif

       

        public string SetupName = "BASIC";
        public Sprite Icon;
        public int DefaultScreenWidth = 1920;
        public int DefaultScreenHeight = 1080;
        public string BundleVersion = "1.0.0";
        public int BundleVersionCode = 1;
        
        public List<SceneReference> SceneToLoad = new List<SceneReference>();

        public bool ForceSingleInstance = true;
        public bool ResizableWindow = true;
        public bool AllowFullScreenSwitch = true;
        public List<FileToCopyToRuntime> FileToMoveToRuntime = new List<FileToCopyToRuntime>();
        public List<CommandToExecuteOnFile> FileToExecuteBeforeBuild = new List<CommandToExecuteOnFile>();
        public List<string> CommandToExecuteBeforeBuild = new List<string>();
        public FolderToRemove PathToRemoveFromBuild;
        public FolderToMove pathToMove;
        public List<ScriptableObject> ScriptableObjectsToCleanUp = new List<ScriptableObject>();
        
#if UNITY_EDITOR
        public PlatformSpecifics PlatformSpecific;

        /// <summary>
        /// A platform a setup is made for: the inspector of the MainBuildSetup warns, and offers to switch the project,
        /// when the platform of the editor is not one of them.
        /// </summary>
        [Serializable]
        public class BuildPlatform
        {
            public BuildTarget Target = BuildTarget.StandaloneWindows64;
            //a "Dedicated Server" build of this platform (a game server), not a player
            public bool DedicatedServer;
        }

        //the platforms this setup is made for, ticked in its inspector (empty: not tied to a platform, any one is fine)
        public List<BuildPlatform> Platforms = new List<BuildPlatform>();

        [Tooltip("A playable ad (Unity Playworks / Luna), on WebGL: Launch in Prod shows the playable steps (the Playworks window, Play in Chrome, the phone's address) instead of Unity's web build and deploy")]
        public bool Playable;
#endif

        public List<CommandToExecuteOnFile> FileToExecuteAfterBuild = new List<CommandToExecuteOnFile>();
        public List<string> CommandToExecuteAfterBuild = new List<string>();
        public List<string> CommandToExecuteAfterBuildOnIOS = new List<string>();

#if UNITY_EDITOR
        /// <summary>
        /// "Code Optimization" of the Web build profile (Unity 6), applied before each WebGL build of this setup.
        /// Auto: Shorter Build Time for a setup whose name has "DEV", Runtime Speed for the others.
        /// </summary>
        public enum WebCodeOptimization
        {
            Auto = 0,
            ShorterBuildTime = 1,
            RuntimeSpeed = 2,
            RuntimeSpeedLTO = 3,
            DiskSize = 4,
            DiskSizeLTO = 5,
        }

        [Tooltip("Code Optimization of the WebGL build of this setup (Unity 6 Web build profile). Auto: Shorter Build Time for a DEV setup, Runtime Speed for the others")]
        public WebCodeOptimization WebOptimization = WebCodeOptimization.Auto;
#endif

#if UNITY_EDITOR
        /// created from the Create menu (or Reset in its menu): it starts from the project as it is
        private void Reset()
        {
            FillFromProject();
        }

        /// <summary>
        /// Takes the values of the project: version, Android version code, screen size and window options of the
        /// Player Settings, and the scenes ticked in the Build Profiles. So a new setup changes nothing when it is applied.
        /// </summary>
        public void FillFromProject()
        {
            BundleVersion = PlayerSettings.bundleVersion;
            BundleVersionCode = PlayerSettings.Android.bundleVersionCode;
            DefaultScreenWidth = PlayerSettings.defaultScreenWidth;
            DefaultScreenHeight = PlayerSettings.defaultScreenHeight;
            ForceSingleInstance = PlayerSettings.forceSingleInstance;
            ResizableWindow = PlayerSettings.resizableWindow;
            AllowFullScreenSwitch = PlayerSettings.allowFullscreenSwitch;
            SceneToLoad = new List<SceneReference>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled && !string.IsNullOrEmpty(scene.path))
                {
                    SceneToLoad.Add(new SceneReference() { ScenePath = scene.path });
                }
            }
        }
#endif

        public bool ContainScene(Scene scene)
        {
            for (int i = 0; i < SceneToLoad.Count; i++)
            {
                if (SceneToLoad[i].ScenePath == scene.path)
                {
                    return (true);
                }
            }
            return (false);
        }

        public string[] GetScenesPaths()
        {
            string[] scenes = new string[SceneToLoad.Count];
            for (int i = 0; i < SceneToLoad.Count; i++)
            {
                scenes[i] = SceneToLoad[i].ScenePath;
            }
            return (scenes);
        }
    }
}
