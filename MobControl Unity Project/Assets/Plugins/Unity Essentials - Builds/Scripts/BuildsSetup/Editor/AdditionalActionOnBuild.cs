// Copyright (c) Scott Doxey. All Rights Reserved. Licensed under the MIT License. See LICENSE in the project root for license information.
// The MIT License text is in "Third-Party Notices.txt" at the root of the plugin. Changed since.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEssentials.BuildSetup.Extensions;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// What a build does with the current setup (MainBuildSetup.Current), before and after Unity builds the player:
    /// before: applies the setup (Player Settings, scenes, icon), cleans its ScriptableObjects, copies its files into
    /// Assets, runs its "before build" files and commands, hides its removed folders (Assets/A/Test -> Assets/A/.Test,
    /// ignored by Unity) and moves its folders. After: puts all of it back, then runs its "after build" files and commands.
    /// Everything done to the project is written in a record (Library/, survives a reload): the project is put back from
    /// it, even after a failed or canceled build (no post-process then) or a change of the current setup. The record is
    /// deleted only once everything is back. Nothing of the user is ever deleted: a folder that is in the way stops
    /// the build with an error instead. No MainBuildSetup, or no setup in it: nothing is done.
    /// </summary>
    public class AdditionalActionOnBuild : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder => 0;

        /// <summary>
        /// The record of what the pre-build did (a RevertRecord in JSON). Written before the project is touched, and
        /// deleted once the project is back as before: by the post-process, else (failed or canceled build) on the next
        /// editor update. A manual "Exec pre-build" writes one too, put back by "Exec post-build" or the next build.
        /// </summary>
        private const string PENDING_REVERT_FLAG_PATH = "Library/UnityEssentials_BuildSetup_PendingRevert";

        //the time a "before / after build" command may take (an iOS pod install can be slow)
        private const int COMMAND_TIMEOUT_SECONDS = 600;
        private const int IOS_COMMAND_TIMEOUT_SECONDS = 1800;

        [Serializable]
        private class PathPair
        {
            public string From;
            public string To;
        }

        [Serializable]
        private class RevertRecord
        {
            //the setup built (its asset), for the after-build steps
            public string SetupGuid;
            //made by "Exec pre-build": waits for "Exec post-build" (not put back by itself)
            public bool Manual;
            public string Started;
            //folder -> its hidden copy
            public List<PathPair> Hidden = new List<PathPair>();
            //folder -> where it was moved (with its name)
            public List<PathPair> Moved = new List<PathPair>();
            //files written into Assets
            public List<string> Copied = new List<string>();
            //folders made for those files
            public List<string> CreatedFolders = new List<string>();
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            BuildSetupItem setup = CurrentSetup();
            if (setup == null)
            {
                return;
            }
            //a manual pre-build (or a revert that failed) still there: put back first, then done again for this build
            if (File.Exists(PENDING_REVERT_FLAG_PATH) && !RevertFromRecord())
            {
                throw new BuildFailedException("Build setup: the changes of a previous pre-build could not be put back (see the Console). Fix it, then build again.");
            }
            EditorApplication.delayCall -= RevertIfBuildFailed;
            EditorApplication.delayCall += RevertIfBuildFailed;
            CustomOnPreprocessBuild(setup, report, false);
            #if UNITY_SERVER
            DeletePreviousServerDataFolder(report);
            #endif
        }

        #if UNITY_SERVER
        /// <summary>
        /// Unity never empties the folder it builds into: the files of the previous builds that the new one
        /// doesn't write anymore stay in "[name]_Data", and are zipped and sent to the server with the rest.
        /// Only this folder is deleted (Unity rewrites it entirely), nothing else next to the build is touched.
        /// </summary>
        private static void DeletePreviousServerDataFolder(BuildReport report)
        {
            if (report == null || string.IsNullOrEmpty(report.summary.outputPath))
            {
                return;
            }
            string outputPath = report.summary.outputPath;
            string buildFolder = Path.GetDirectoryName(outputPath);
            string buildName = Path.GetFileNameWithoutExtension(outputPath);
            if (string.IsNullOrEmpty(buildFolder) || string.IsNullOrEmpty(buildName))
            {
                return;
            }
            string dataFolder = Path.Combine(buildFolder, buildName + "_Data");
            //only a folder that really is the data of a previous Unity build is deleted
            if (!Directory.Exists(dataFolder) || !File.Exists(Path.Combine(dataFolder, "boot.config")))
            {
                return;
            }
            try
            {
                Directory.Delete(dataFolder, true);
                Debug.Log("Previous server build data deleted: " + dataFolder);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Previous server build data could not be deleted (" + dataFolder + "): " + e.Message);
            }
        }
        #endif

        /// the setup in use, null when there is no MainBuildSetup or no setup in it
        private static BuildSetupItem CurrentSetup()
        {
            MainBuildSetup build = MainBuildSetup.Instance;
            return build != null ? build.Current : null;
        }

        [InitializeOnLoadMethod]
        private static void RevertIfBuildFailedAfterReload()
        {
            if (File.Exists(PENDING_REVERT_FLAG_PATH))
            {
                EditorApplication.delayCall -= RevertIfBuildFailed;
                EditorApplication.delayCall += RevertIfBuildFailed;
            }
        }

        /// Unity never calls OnPostprocessBuild when a build fails or is canceled: the record still there once the
        /// build is over means it did, and the project is put back from it
        private static void RevertIfBuildFailed()
        {
            if (!File.Exists(PENDING_REVERT_FLAG_PATH))
            {
                return; //post-process ran: build succeeded
            }
            if (BuildPipeline.isBuildingPlayer)
            {
                EditorApplication.delayCall += RevertIfBuildFailed;
                return;
            }
            RevertRecord record = ReadRecord();
            if (record != null && record.Manual)
            {
                return; //"Exec pre-build": waits for "Exec post-build"
            }
            Debug.LogWarning("Build failed or was canceled (or an earlier put back did not finish): the project is put back as before the build");
            //only the project: after-build commands are not executed on a failed build
            RevertFromRecord();
        }

        /// "Exec pre-build" of the tool: does what a build does before, and writes the record ("Exec post-build" puts back)
        public static void ManualOnPreprocessBuild()
        {
            BuildSetupItem setup = CurrentSetup();
            if (setup == null)
            {
                Debug.LogWarning("No build setup: nothing to do.");
                return;
            }
            if (File.Exists(PENDING_REVERT_FLAG_PATH) && !RevertFromRecord())
            {
                Debug.LogError("The changes of the previous pre-build could not be put back (see above): pre-build not done.");
                return;
            }
            if (CustomOnPreprocessBuild(setup, null, true))
            {
                Debug.Log("Pre-build of " + setup.SetupName + " done. \"Exec post-build\" (or the next build) puts the project back.");
            }
        }

        /// returns false when it stopped before changing anything (a manual pre-build with a folder in the way)
        private static bool CustomOnPreprocessBuild(BuildSetupItem setup, BuildReport report, bool manual)
        {
            string conflicts = FindConflicts(setup, report);
            if (conflicts != null)
            {
                string message = "Build setup " + setup.SetupName + ": nothing was changed, because:\n" + conflicts;
                if (!manual)
                {
                    throw new BuildFailedException(message);
                }
                Debug.LogError(message);
                return false;
            }
            RevertRecord record = new RevertRecord
            {
                SetupGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(setup)),
                Manual = manual,
                Started = DateTime.Now.ToString("O"),
            };
            SaveRecord(record);

            ApplyBuildSettings(setup, report);
            CleanUpScriptable(setup);
            CopyFilesToRuntime(setup, record);
            ManageFileToExecute(setup.FileToExecuteBeforeBuild);
            ManageProcessToExecute(setup.CommandToExecuteBeforeBuild, COMMAND_TIMEOUT_SECONDS);
            Hide(setup, report, record);
            MoveFolders(setup, record);
            return true;
        }

        public static void ApplyBuildSettings(BuildSetupItem setup, BuildReport report)
        {
            if (setup == null)
            {
                return;
            }
            BuildTargetGroup buildTargetGroup =  BuildPipeline.GetBuildTargetGroup(report != null ? report.summary.platform : EditorUserBuildSettings.activeBuildTarget);
            
            #if UNITY_SERVER
            buildTargetGroup = BuildTargetGroup.LinuxHeadlessSimulation;
            #endif
            if (buildTargetGroup == BuildTargetGroup.iOS || buildTargetGroup == BuildTargetGroup.Android)
            {
                //the build goes to the prod or the dev folder (Launch in Prod > Settings)
                LaunchInProd.UseFolderOfSetup(buildTargetGroup == BuildTargetGroup.iOS ? BuildTarget.iOS : BuildTarget.Android, setup.SetupName);
            }
            else if (buildTargetGroup == BuildTargetGroup.Standalone && LaunchInProd.IsDesktop(EditorUserBuildSettings.activeBuildTarget))
            {
                LaunchInProd.UseFolderOfSetup(EditorUserBuildSettings.activeBuildTarget, setup.SetupName);
            }
            else if (buildTargetGroup == BuildTargetGroup.WebGL)
            {
                LaunchInProd.UseFolderOfSetup(BuildTarget.WebGL, setup.SetupName);
                LaunchInProd.ApplyWebOptimization(setup);
            }

            //a setup with no scene keeps the scenes of the Build Settings (the inspector warns)
            ExtBuildSettings.SetOnlyThoseSceneActive(setup.GetScenesPaths());
            //the icon of a setup can be empty, or a sprite deleted since
            if (setup.Icon != null)
            {
                ExtBuildSettings.SetIconCurrentPlatform(setup.Icon.texture);
            }
            //each value is written only when it changes (a write marks ProjectSettings as changed)
            if (PlayerSettings.defaultScreenWidth != setup.DefaultScreenWidth)
            {
                PlayerSettings.defaultScreenWidth = setup.DefaultScreenWidth;
            }
            if (PlayerSettings.defaultScreenHeight != setup.DefaultScreenHeight)
            {
                PlayerSettings.defaultScreenHeight = setup.DefaultScreenHeight;
            }
            if (!string.IsNullOrEmpty(setup.BundleVersion))
            {
                if (PlayerSettings.bundleVersion != setup.BundleVersion)
                {
                    PlayerSettings.bundleVersion = setup.BundleVersion;
                }
                if (PlayerSettings.iOS.buildNumber != setup.BundleVersion)
                {
                    PlayerSettings.iOS.buildNumber = setup.BundleVersion;
                }
            }
            if (setup.BundleVersionCode > 0 && PlayerSettings.Android.bundleVersionCode != setup.BundleVersionCode)
            {
                PlayerSettings.Android.bundleVersionCode = setup.BundleVersionCode;
            }
            if (PlayerSettings.forceSingleInstance != setup.ForceSingleInstance)
            {
                PlayerSettings.forceSingleInstance = setup.ForceSingleInstance;
            }
            if (PlayerSettings.resizableWindow != setup.ResizableWindow)
            {
                PlayerSettings.resizableWindow = setup.ResizableWindow;
            }
            if (PlayerSettings.allowFullscreenSwitch != setup.AllowFullScreenSwitch)
            {
                PlayerSettings.allowFullscreenSwitch = setup.AllowFullScreenSwitch;
            }

            BuildSetupItem.PlatformSpecifics.PlatformSpecificOption current = setup.PlatformSpecific != null ? setup.PlatformSpecific.Current(buildTargetGroup) : null;
            bool stripEngineCode = current != null && current.StripEngineCode;
            ManagedStrippingLevel stripping = current != null ? (ManagedStrippingLevel)(int)current.StrippingLevel : ManagedStrippingLevel.Disabled;
            NamedBuildTarget target = NamedBuildTarget.FromBuildTargetGroup(buildTargetGroup);
            if (PlayerSettings.stripEngineCode != stripEngineCode)
            {
                PlayerSettings.stripEngineCode = stripEngineCode;
            }
            if (PlayerSettings.GetManagedStrippingLevel(target) != stripping)
            {
                PlayerSettings.SetManagedStrippingLevel(target, stripping);
            }
        }
        
        private static void CleanUpScriptable(BuildSetupItem settings)
        {
            for (int i = 0; i < settings.ScriptableObjectsToCleanUp.Count; i++)
            {
                if (settings.ScriptableObjectsToCleanUp[i] is IPreBuildCleanUp cleaner)
                {
                    cleaner.PreBuildCleanUp();
                }
            }
        }
        
        private const string SKIP_FILES_AFTER_BUILD_KEY = "UnityEssentials.BuildSetup.SkipFileToExecuteAfterBuild";

        /// <summary>
        /// The next build does not run the FileToExecuteAfterBuild of the setup (ex: the script that sends a game server
        /// to the server): set by a tool that builds and lets the user send later (the build agent of Claude). Cleared
        /// by the post-process of that build; the tool clears it too when the build fails (no post-process then).
        /// </summary>
        public static bool SkipFileToExecuteAfterBuildOnce
        {
            get => SessionState.GetBool(SKIP_FILES_AFTER_BUILD_KEY, false);
            set => SessionState.SetBool(SKIP_FILES_AFTER_BUILD_KEY, value);
        }

        /// "Exec post-build" of the tool: puts back what the pre-build did, then runs the after-build steps
        public static void ManualOnPostprocessBuild()
        {
            if (!File.Exists(PENDING_REVERT_FLAG_PATH))
            {
                Debug.Log("No pre-build to put back.");
            }
            CustomPostProcessBuild(null);
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            //step Build of Launch in Prod done (the post-process only runs when the build succeeds)
            LaunchInProd.MarkBuilt(report.summary.platform, report.summary.outputPath);
            //WebGL: build-info.json next to index.html (setup, dev or prod, version, date, commit)
            if (report.summary.platform == BuildTarget.WebGL)
            {
                LaunchInProd.WriteWebBuildInfo(report.summary.outputPath);
            }
            CustomPostProcessBuild(report);
        }

        private static void CustomPostProcessBuild(BuildReport report)
        {
            //the setup that was built (the current one may have changed since: a tool that builds another setup)
            BuildSetupItem buildSettings = null;
            if (File.Exists(PENDING_REVERT_FLAG_PATH))
            {
                RevertRecord record = ReadRecord();
                if (record != null && !string.IsNullOrEmpty(record.SetupGuid))
                {
                    buildSettings = AssetDatabase.LoadAssetAtPath<BuildSetupItem>(AssetDatabase.GUIDToAssetPath(record.SetupGuid));
                }
                RevertFromRecord();
            }
            if (buildSettings == null)
            {
                buildSettings = CurrentSetup();
            }
            if (buildSettings == null)
            {
                return;
            }
            if (SkipFileToExecuteAfterBuildOnce)
            {
                SkipFileToExecuteAfterBuildOnce = false;
                Debug.Log("FileToExecuteAfterBuild skipped for this build (" + buildSettings.FileToExecuteAfterBuild.Count + " file(s))");
            }
            else
            {
                ManageFileToExecute(buildSettings.FileToExecuteAfterBuild);
            }
            ManageProcessToExecute(buildSettings.CommandToExecuteAfterBuild, COMMAND_TIMEOUT_SECONDS);

            bool isOnIOS = report != null && report.summary.platform == BuildTarget.iOS;
#if PLATFORM_IOS
            isOnIOS = true;
#endif
            if (isOnIOS)
            {
                QueueIOSCommandsAfterBuild(buildSettings.CommandToExecuteAfterBuildOnIOS);
            }
        }

        /// <summary>
        /// The iOS commands (pod install...) must run once the Xcode project is complete: our post-process runs at
        /// callbackOrder 0, before the other post-processors (the Google iOS Resolver writes the Podfile at ~40) and
        /// before Unity ends the build. So they are saved in Library/ (survives a domain reload) and run on the first
        /// editor update where no build, compile or import is running.
        /// </summary>
        private const string PENDING_IOS_COMMANDS_PATH = "Library/UnityEssentials_BuildSetup_PendingIOSCommands";

        private static void QueueIOSCommandsAfterBuild(List<string> toExecute)
        {
            if (toExecute.Count == 0)
            {
                return;
            }
            File.WriteAllLines(PENDING_IOS_COMMANDS_PATH, toExecute);
            Debug.Log("iOS commands after build: waiting for the end of the build");
            EditorApplication.update -= RunPendingIOSCommandsWhenIdle;
            EditorApplication.update += RunPendingIOSCommandsWhenIdle;
        }

        /// drops the iOS commands of the setup waiting for the end of the build: LaunchInProd runs its own steps instead
        /// (pod install, then Archive & Distribute) when its Build button made the build
        public static void CancelPendingIOSCommands()
        {
            EditorApplication.update -= RunPendingIOSCommandsWhenIdle;
            if (File.Exists(PENDING_IOS_COMMANDS_PATH))
            {
                File.Delete(PENDING_IOS_COMMANDS_PATH);
            }
        }

        [InitializeOnLoadMethod]
        private static void ResumePendingIOSCommands()
        {
            if (File.Exists(PENDING_IOS_COMMANDS_PATH))
            {
                EditorApplication.update -= RunPendingIOSCommandsWhenIdle;
                EditorApplication.update += RunPendingIOSCommandsWhenIdle;
            }
        }

        private static void RunPendingIOSCommandsWhenIdle()
        {
            if (BuildPipeline.isBuildingPlayer || EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }
            EditorApplication.update -= RunPendingIOSCommandsWhenIdle;
            if (!File.Exists(PENDING_IOS_COMMANDS_PATH))
            {
                return;
            }
            List<string> commands = new List<string>(File.ReadAllLines(PENDING_IOS_COMMANDS_PATH));
            File.Delete(PENDING_IOS_COMMANDS_PATH);
            Debug.Log("iOS build done: running the iOS commands after build");
            ManageProcessToExecute(commands, IOS_COMMAND_TIMEOUT_SECONDS);
        }

        /// runs each file with its program (ex: python3 ./main.py https://example.com/upload), from the folder of the
        /// file, and waits for its end
        private static void ManageFileToExecute(List<BuildSetupItem.CommandToExecuteOnFile> toExecute)
        {
            for (int i = 0; i < toExecute.Count; i++)
            {
                if (toExecute[i].FilePath == null || string.IsNullOrEmpty(toExecute[i].FilePath.RelativePath))
                {
                    continue;
                }
                string editorPathFile = ConvertRelativeToAbsolutePath(toExecute[i].FilePath.RelativePath, true);
                if (!File.Exists(editorPathFile))
                {
                    Debug.LogWarning("File to execute not found, skipped: " + editorPathFile);
                    continue;
                }
                string fileName = Path.GetFileName(editorPathFile);
                string directory = Path.GetDirectoryName(editorPathFile);
                string processName = toExecute[i].ProcessName ?? string.Empty;
#if UNITY_EDITOR_WIN
                //the setups are written on macOS (venv/bin/python): a Windows venv has its python in venv\Scripts\python.exe
                if (processName.StartsWith("venv/bin/"))
                {
                    processName = "venv\\Scripts\\" + processName.Substring("venv/bin/".Length) + ".exe";
                }
                string file = ExtWindowComands.QuoteForShell(fileName);
#else
                string file = ExtWindowComands.QuoteForShell("./" + fileName);
#endif
                //a program given by its path (venv/bin/python) is quoted; a command (python3, arch -x86_64 python3) is kept as typed
                if (processName.Length > 0 && (File.Exists(Path.Combine(directory, processName)) || File.Exists(processName)))
                {
                    processName = ExtWindowComands.QuoteForShell(processName);
                }
                string arguments = !string.IsNullOrEmpty(toExecute[i].ProcessArguments) ? " " + toExecute[i].ProcessArguments : string.Empty;
                string line = (processName.Length > 0 ? processName + " " : string.Empty) + file + arguments;
                ExtWindowComands.RunLines(new[] { line }, directory, COMMAND_TIMEOUT_SECONDS);
            }
        }

        /// runs the commands as one script from the project folder, and waits for its end
        private static void ManageProcessToExecute(List<string> toExecute, int timeoutSeconds)
        {
            if (toExecute == null || toExecute.Count == 0)
            {
                return;
            }
            ExtWindowComands.RunLines(toExecute.ToArray(), ExtWindowComands.ProjectFolder, timeoutSeconds);
        }

        #region project changes (copies, hidden and moved folders) and their record

        /// Assets\A\Test/ -> Assets/A/Test (empty when not set)
        private static string Clean(string path)
        {
            return string.IsNullOrEmpty(path) ? string.Empty : ReformatPathForUnity(path).TrimEnd('/');
        }

        /// the path of a folder of the setup: found by its GUID (it follows the folder when it, or the plugin, is moved or
        /// renamed), else the path saved with it (a folder hidden by this build is not in the AssetDatabase any more)
        private static string PathOf(FolderReference folder)
        {
            if (folder == null)
            {
                return string.Empty;
            }
            if (!string.IsNullOrEmpty(folder.Guid))
            {
                string path = AssetDatabase.GUIDToAssetPath(folder.Guid);
                if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path))
                {
                    return Clean(path);
                }
            }
            return Clean(folder.RealPath);
        }

        /// Assets/A/Test -> Assets/A/.Test (Unity ignores the names starting with a dot)
        private static string HiddenPathOf(string folder)
        {
            int slash = folder.LastIndexOf('/');
            return slash < 0 ? "." + folder : folder.Substring(0, slash + 1) + "." + folder.Substring(slash + 1);
        }

        /// the name of a copied file in Assets: ".env" becomes "env.txt", ".name" becomes "name" (Unity skips dot files)
        private static string RuntimeNameOf(string file)
        {
            string fileName = Path.GetFileName(file);
            if (fileName == ".env")
            {
                return "env.txt";
            }
            if (fileName.Length > 1 && fileName[0] == '.')
            {
                return fileName.Substring(1);
            }
            return fileName;
        }

        /// the files of the setup to copy into Assets: (source, destination)
        private static List<PathPair> CopiesOf(BuildSetupItem setup)
        {
            List<PathPair> copies = new List<PathPair>();
            foreach (BuildSetupItem.FileToCopyToRuntime item in setup.FileToMoveToRuntime)
            {
                string folder = PathOf(item.RuntimeFolder);
                if (item.FilePath == null || string.IsNullOrEmpty(item.FilePath.RelativePath) || folder.Length == 0)
                {
                    continue;
                }
                string source = ConvertRelativeToAbsolutePath(item.FilePath.RelativePath, true);
                copies.Add(new PathPair { From = source, To = folder + "/" + RuntimeNameOf(source) });
            }
            return copies;
        }

        /// the folders hidden for this build: the removed folders of the setup and those of the platform built
        private static List<string> FoldersToHide(BuildSetupItem setup, BuildReport report)
        {
            BuildSetupItem.FolderToRemove r = setup.PathToRemoveFromBuild;
            List<FolderReference> references = new List<FolderReference>
            {
                r.Folder1, r.Folder2, r.Folder3, r.Folder4, r.Folder5, r.Folder6, r.Folder7, r.Folder8, r.Folder9, r.Folder10,
                r.Folder11, r.Folder12, r.Folder13, r.Folder14, r.Folder15, r.Folder16, r.Folder17, r.Folder18, r.Folder19, r.Folder20,
                r.Folder21, r.Folder22, r.Folder23, r.Folder24, r.Folder25, r.Folder26, r.Folder27, r.Folder28, r.Folder29, r.Folder30,
            };
            references.AddRange(FoldersToRemoveOfPlatform(setup, report));
            List<string> folders = new List<string>();
            foreach (FolderReference reference in references)
            {
                string path = PathOf(reference);
                if (path.Length > 0 && !folders.Contains(path))
                {
                    folders.Add(path);
                }
            }
            return folders;
        }

        /// <summary>
        /// folders removed only for the platform built (Platform Specific of the setup), on top of PathToRemoveFromBuild
        /// </summary>
        private static List<FolderReference> FoldersToRemoveOfPlatform(BuildSetupItem setup, BuildReport report)
        {
            if (setup.PlatformSpecific == null)
            {
                return new List<FolderReference>();
            }
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(report != null ? report.summary.platform : EditorUserBuildSettings.activeBuildTarget);
            BuildSetupItem.PlatformSpecifics.PlatformSpecificOption current = setup.PlatformSpecific.Current(group);
            return (current != null && current.FoldersToRemove != null ? current.FoldersToRemove : new List<FolderReference>());
        }

        /// the folders of the setup to move: (folder, destination folder)
        private static List<PathPair> MovesOf(BuildSetupItem setup)
        {
            BuildSetupItem.FolderToMove m = setup.pathToMove;
            BuildSetupItem.FolderToMove.FolderBinome[] binomes =
            {
                m.Folder1, m.Folder2, m.Folder3, m.Folder4, m.Folder5, m.Folder6, m.Folder7, m.Folder8, m.Folder9, m.Folder10,
            };
            List<PathPair> moves = new List<PathPair>();
            foreach (BuildSetupItem.FolderToMove.FolderBinome binome in binomes)
            {
                string from = PathOf(binome.From);
                string to = PathOf(binome.To);
                if (from.Length > 0 && to.Length > 0)
                {
                    moves.Add(new PathPair { From = from, To = to });
                }
            }
            return moves;
        }

        /// what is in the way of the pre-build (a folder and its hidden copy, a file or folder already at the destination):
        /// one line per problem, null when none. Nothing is deleted to make room
        private static string FindConflicts(BuildSetupItem setup, BuildReport report)
        {
            List<string> problems = new List<string>();
            foreach (string folder in FoldersToHide(setup, report))
            {
                if (Directory.Exists(folder) && Directory.Exists(HiddenPathOf(folder)))
                {
                    problems.Add("- " + folder + " and its hidden copy " + HiddenPathOf(folder) + " both exist: keep the right one (rename or delete the other by hand).");
                }
            }
            foreach (PathPair move in MovesOf(setup))
            {
                string destination = move.To + "/" + Path.GetFileName(move.From);
                if (Directory.Exists(move.From) && Directory.Exists(destination))
                {
                    problems.Add("- " + move.From + " is moved to " + move.To + ", which already has a folder " + destination + ": move one of them by hand.");
                }
            }
            foreach (PathPair copy in CopiesOf(setup))
            {
                if (File.Exists(copy.From) && File.Exists(copy.To))
                {
                    problems.Add("- " + copy.From + " is copied to " + copy.To + ", which already exists (a copy left by an older build?): delete it, it is copied again at each build.");
                }
            }
            return problems.Count > 0 ? string.Join("\n", problems) : null;
        }

        private static void SaveRecord(RevertRecord record)
        {
            File.WriteAllText(PENDING_REVERT_FLAG_PATH, JsonUtility.ToJson(record, true));
        }

        /// the record, null when there is none or it is from an older version (a date only)
        private static RevertRecord ReadRecord()
        {
            try
            {
                string text = File.ReadAllText(PENDING_REVERT_FLAG_PATH).Trim();
                return text.StartsWith("{") ? JsonUtility.FromJson<RevertRecord>(text) : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// the files of the setup copied into Assets (the .env without the tool's own store passwords)
        private static void CopyFilesToRuntime(BuildSetupItem setup, RevertRecord record)
        {
            bool copied = false;
            foreach (PathPair copy in CopiesOf(setup))
            {
                if (!File.Exists(copy.From))
                {
                    Debug.LogWarning("File to copy into the build not found, skipped: " + copy.From);
                    continue;
                }
                string folder = Path.GetDirectoryName(copy.To);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                    record.CreatedFolders.Add(folder.Replace('\\', '/'));
                }
                //written in the record first: a copy stopped halfway is removed too
                record.Copied.Add(copy.To);
                SaveRecord(record);
                if (Path.GetFileName(copy.From) == ".env")
                {
                    File.WriteAllLines(copy.To, EnvFile.WithoutToolSecrets(File.ReadAllLines(copy.From)));
                    Debug.LogWarning("The build holds the keys of the .env: copied as " + copy.To + " (without the store passwords of this tool). "
                        + "Anyone with the build can read them: keep only what this build needs. Removed from Assets after the build.");
                }
                else
                {
                    File.Copy(copy.From, copy.To, false);
                    Debug.Log("Copied into the build: " + copy.To);
                }
                copied = true;
            }
            if (copied)
            {
                AssetDatabase.Refresh();
            }
        }

        /// hides each folder that exists (never one already hidden: its hidden copy is left as it is)
        private static void Hide(BuildSetupItem setup, BuildReport report, RevertRecord record)
        {
            foreach (string folder in FoldersToHide(setup, report))
            {
                string hidden = HiddenPathOf(folder);
                if (!Directory.Exists(folder))
                {
                    if (Directory.Exists(hidden))
                    {
                        Debug.LogWarning(folder + " is already hidden (" + hidden + "): left as it is. Rename it back by hand if it should not be.");
                    }
                    continue;
                }
                if (MoveWithMeta(folder, hidden))
                {
                    record.Hidden.Add(new PathPair { From = folder, To = hidden });
                    SaveRecord(record);
                }
            }
            AssetDatabase.Refresh();
        }

        /// moves each folder into its destination folder (ex: into a Resources folder for this build)
        private static void MoveFolders(BuildSetupItem setup, RevertRecord record)
        {
            List<PathPair> moves = MovesOf(setup);
            if (moves.Count == 0)
            {
                return;
            }
            foreach (PathPair move in moves)
            {
                if (!Directory.Exists(move.From))
                {
                    Debug.LogWarning("MoveFolder: the folder to move does not exist -> " + move.From);
                    continue;
                }
                if (!Directory.Exists(move.To))
                {
                    Debug.LogWarning("MoveFolder: the destination folder does not exist -> " + move.To);
                    continue;
                }
                string destination = move.To + "/" + Path.GetFileName(move.From);
                if (MoveWithMeta(move.From, destination))
                {
                    record.Moved.Add(new PathPair { From = move.From, To = destination });
                    SaveRecord(record);
                }
            }
            AssetDatabase.Refresh();
        }

        /// moves a folder and its .meta (Unity keeps its GUID); never over something: false when it could not
        private static bool MoveWithMeta(string from, string to)
        {
            if (Directory.Exists(to) || File.Exists(to))
            {
                Debug.LogError("Not moved: " + to + " already exists (" + from + " stays where it is).");
                return false;
            }
            try
            {
                string parent = Path.GetDirectoryName(to);
                if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                {
                    Directory.CreateDirectory(parent);
                }
                Directory.Move(from, to);
            }
            catch (Exception e)
            {
                Debug.LogError("Failed to move " + from + " to " + to + ": " + e.Message);
                return false;
            }
            try
            {
                if (File.Exists(from + ".meta") && !File.Exists(to + ".meta"))
                {
                    File.Move(from + ".meta", to + ".meta");
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("The .meta of " + from + " could not follow it: " + e.Message);
            }
            return true;
        }

        /// <summary>
        /// Puts the project back from the record: moved folders, hidden folders, then the copied files. A folder goes back
        /// only when its place is free (both there: an error, both kept). The record is deleted only when everything is
        /// back; else it stays for the next try ("Exec post-build", the next build or editor start). An older record
        /// (a date only) is rebuilt from the current setup: only the folders whose place is free come back.
        /// </summary>
        private static bool RevertFromRecord()
        {
            RevertRecord record = ReadRecord() ?? RecordOfOlderVersion();
            bool done = true;
            if (record != null)
            {
                for (int i = record.Moved.Count - 1; i >= 0; i--)
                {
                    done &= PutBack(record.Moved[i].To, record.Moved[i].From);
                }
                for (int i = record.Hidden.Count - 1; i >= 0; i--)
                {
                    done &= PutBack(record.Hidden[i].To, record.Hidden[i].From);
                }
                foreach (string file in record.Copied)
                {
                    done &= DeleteCopy(file);
                }
                for (int i = record.CreatedFolders.Count - 1; i >= 0; i--)
                {
                    DeleteIfEmpty(record.CreatedFolders[i]);
                }
            }
            AssetDatabase.Refresh();
            if (done)
            {
                File.Delete(PENDING_REVERT_FLAG_PATH);
            }
            else
            {
                Debug.LogError("Build setup: the project could not be put back entirely (see above). Fix what is said, then use "
                    + "Tools > Exec post-build of the Main Build Setup (the list is kept in " + PENDING_REVERT_FLAG_PATH + ").");
            }
            return done;
        }

        /// from -> to, when "from" is there and "to" is free; true when "to" is in its place in the end
        private static bool PutBack(string from, string to)
        {
            bool isFrom = Directory.Exists(from);
            bool isTo = Directory.Exists(to);
            if (isFrom && isTo)
            {
                Debug.LogError(to + " and " + from + " both exist: nothing deleted. Keep the right one by hand.");
                return false;
            }
            if (!isFrom)
            {
                if (!isTo)
                {
                    Debug.LogWarning(to + " was not found where the build left it (" + from + "): nothing to put back.");
                }
                return true;
            }
            return MoveWithMeta(from, to);
        }

        private static bool DeleteCopy(string file)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
                if (File.Exists(file + ".meta"))
                {
                    File.Delete(file + ".meta");
                }
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("The copy " + file + " could not be removed: " + e.Message + ". Delete it by hand (it must not stay in Assets).");
                return false;
            }
        }

        private static void DeleteIfEmpty(string folder)
        {
            try
            {
                if (Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0)
                {
                    Directory.Delete(folder);
                    if (File.Exists(folder + ".meta"))
                    {
                        File.Delete(folder + ".meta");
                    }
                }
            }
            catch (Exception)
            {
                //an empty folder left: harmless
            }
        }

        /// a record written by an older version (a date only): what can be found of the current setup
        private static RevertRecord RecordOfOlderVersion()
        {
            BuildSetupItem setup = CurrentSetup();
            if (setup == null)
            {
                return null;
            }
            RevertRecord record = new RevertRecord();
            foreach (string folder in FoldersToHide(setup, null))
            {
                if (Directory.Exists(HiddenPathOf(folder)) && !Directory.Exists(folder))
                {
                    record.Hidden.Add(new PathPair { From = folder, To = HiddenPathOf(folder) });
                }
            }
            foreach (PathPair move in MovesOf(setup))
            {
                string destination = move.To + "/" + Path.GetFileName(move.From);
                if (Directory.Exists(destination) && !Directory.Exists(move.From))
                {
                    record.Moved.Add(new PathPair { From = move.From, To = destination });
                }
            }
            foreach (PathPair copy in CopiesOf(setup))
            {
                record.Copied.Add(copy.To);
            }
            return record;
        }

        #endregion

        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        /// <param name="absolutePath"></param>
        /// <returns></returns>
        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        /// <param name="absolutePath"></param>
        /// <returns></returns>
        public static string ConvertAbsoluteToRelativePath(string absolutePath, bool allowOutside = true)
        {
            string gameDataFolder = Application.dataPath;
            absolutePath = ReformatPathForUnity(absolutePath);

            if (absolutePath.StartsWith(gameDataFolder))
            {
                string relativepath = "Assets" + absolutePath.Substring(Application.dataPath.Length);
                return (relativepath);
            }
            else
            {
                if (!allowOutside)
                {
                    Debug.LogWarning("cannot calculate local path");
                    return (absolutePath);
                }

                //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets
                //C:/Users/me/Projects/MyGame/MyGame Unity Project/Temp/AutoSave
                //C:/Users/me/Projects/MyGame/
                //C:/Users/me/other/is/my/mind/

                string[] wordsToAsset = Application.dataPath.Split("/");
                string[] wordsPath = absolutePath.Split("/");
                string finalLocalPath = "";

                int k;
                for (k = 0; k < wordsPath.Length; k++)
                {
                    //C:/Users/[...] -> Application.dataPath
                    //C:/Users/[...] -> absolutePath

                    //C:/Users/me/Projects[...] -> Application.dataPath
                    //C:/Users/me/Projects[...] -> absolutePath

                    //C:/Users/me/Projects/GIT/Unity/[...] -> Application.dataPath
                    //C:/Users/me/Projects/GIT/Unity/[...] -> absolutePath
                    if (wordsPath[k] == wordsToAsset[k])
                    {
                        continue;
                    }

                    //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets -> Application.dataPath
                    //C:/Users/me/Projects/MyGame/MyGame Unity Project/Temp/[...] -> absolutePath

                    //C:/Users/me/Projects/[...] -> Application.dataPath
                    //C:/Users/me/other/-> absolutePath
                    break;
                }

                //C:/Users/me/Projects/MyGame/MyGame Unity Project/Assets -> Application.dataPath
                //C:/Users/me/Projects/MyGame/ -> absolutePath

                int amountOfFolderDataPathRemining = wordsToAsset.Length - k;
                for (int m = 0; m < amountOfFolderDataPathRemining; m++)
                {
                    finalLocalPath += "../";
                }
                for (int m = k; m < wordsPath.Length; m++)
                {
                    finalLocalPath += wordsPath[m] + "/";
                }
                if (finalLocalPath.Length > 0 && finalLocalPath[finalLocalPath.Length - 1] == '/' && absolutePath.Length > 0 && absolutePath[absolutePath.Length - 1] != '/')
                {
                    finalLocalPath = finalLocalPath.Remove(finalLocalPath.Length - 1);
                }
                //Debug.Log("outside asset folder ??");
                //Debug.Log(Application.dataPath);
                //Debug.Log(absolutePath);
                //Debug.Log(finalLocalPath);
                return (finalLocalPath);
            }
        }

        /// <summary>
        /// from an absolutePath, return the relative Path
        /// </summary>
        /// <param name="absolutePath"></param>
        /// <returns></returns>
        public static string ConvertRelativeToAbsolutePath(string relative, bool removeBackwards = false)
        {
            string gameDataFolder = Application.dataPath;
            gameDataFolder = ReformatPathForUnity(gameDataFolder);
            gameDataFolder = ((gameDataFolder + "/" + relative).Replace("Assets/Assets/", "Assets/"));

            //Debug.Log(gameDataFolder);
            
            if (removeBackwards)
            {
                string[] wordsPath = gameDataFolder.Split("/");
                List<string> wordsPathFinal = new List<string>();
                for (int i = 0; i < wordsPath.Length; i++)
                {
                    wordsPathFinal.Add(wordsPath[i]);
                }
                gameDataFolder = "";
                for (int k = wordsPath.Length - 1; k >= 0; k--)
                {
                    int countToRemove = 0;
                    for (int j = k; j >= 0; j--)
                    {
                        if (wordsPath[j] == "..")
                        {
                            countToRemove += 2;
                            continue;
                        }
                        else
                        {
                            break;
                        }
                    }
                    if (countToRemove > 0)
                    {
                        //Debug.Log("to remove: " + countToRemove);
                        int startIndexRemove = k;
                        //Debug.Log("start word to remove: " + startIndexRemove + ", " + wordsPathFinal[startIndexRemove]);
                        for (int i = 0; i < countToRemove; i++)
                        {
                            //Debug.Log("remove: " + startIndexRemove + ", " + wordsPathFinal[startIndexRemove]);
                            wordsPathFinal.RemoveAt(startIndexRemove);
                            startIndexRemove--;
                            k--;
                        }                        
                    }
                    
                    //if (wordsPath[k] == "..")
                    //{
                    //    Debug.Log("remove: " + wordsPathFinal[k]);
                    //    Debug.Log("remove: " + wordsPathFinal[k - 1]);
                    //    wordsPathFinal.RemoveAt(k);
                    //    wordsPathFinal.RemoveAt(k - 1);
                    //}
                }
                for (int i = 0; i < wordsPathFinal.Count; i++)
                {
                    gameDataFolder += wordsPathFinal[i] + "/";
                    //Debug.Log("add: " + wordsPathFinal[i] + "/");
                }

                if (gameDataFolder.Length > 0 && gameDataFolder[gameDataFolder.Length - 1] == '/' && relative.Length > 0 && relative[relative.Length - 1] != '/')
                {
                    gameDataFolder = gameDataFolder.Remove(gameDataFolder.Length - 1);
                }
            }
            return (gameDataFolder);
        }

        public static string ReformatPathForUnity(string path, char characterReplacer = '-')
        {
            if (path == null)
            {
                return ("");
            }
            string formattedPath = path.Replace('\\', '/');
            formattedPath = formattedPath.Replace('|', characterReplacer);
            return (formattedPath);
        }
    }

}
