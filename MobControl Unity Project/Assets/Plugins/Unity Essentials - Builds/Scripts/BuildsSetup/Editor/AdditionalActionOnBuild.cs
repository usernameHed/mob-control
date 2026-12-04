// Copyright (c) Scott Doxey. All Rights Reserved. Licensed under the MIT License. See LICENSE in the project root for license information.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Content;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEssentials.BuildSetup.Extensions;
using UnityEssentials.BuildSetup.PropertyAttribute.file;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    public class AdditionalActionOnBuild : IPreprocessBuildWithReport, IPostprocessBuildWithReport
    {
        public int callbackOrder { get; }

        /// <summary>
        /// Unity never calls OnPostprocessBuild when a build fails or is canceled.
        /// This flag (in Library/, so it survives domain reloads and editor restarts) is written
        /// before we touch the project, and deleted by the post-process. If it's still there once
        /// the build is over, the build failed and we restore the project ourselves.
        /// </summary>
        private const string PENDING_REVERT_FLAG_PATH = "Library/UnityEssentials_BuildSetup_PendingRevert";

        public void OnPreprocessBuild(BuildReport report)
        {
            File.WriteAllText(PENDING_REVERT_FLAG_PATH, DateTime.Now.ToString("O"));
            EditorApplication.delayCall -= RevertIfBuildFailed;
            EditorApplication.delayCall += RevertIfBuildFailed;
            CustomOnPreprocessBuild(report);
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

        [InitializeOnLoadMethod]
        private static void RevertIfBuildFailedAfterReload()
        {
            if (File.Exists(PENDING_REVERT_FLAG_PATH))
            {
                EditorApplication.delayCall -= RevertIfBuildFailed;
                EditorApplication.delayCall += RevertIfBuildFailed;
            }
        }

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
            File.Delete(PENDING_REVERT_FLAG_PATH);

            Debug.LogWarning("Build failed or was canceled: reverting BuildSetup pre-build changes");
            MainBuildSetup build = MainBuildSetup.Instance;
            if (build == null)
            {
                Debug.LogError("build setting cannot be found, cannot revert pre-build changes!");
                return;
            }
            BuildSetupItem buildSettings = build.Current;
            //only restore the project: after-build commands are not executed on a failed build
            ManageFileToMoveBackFromEditorToRunTime(buildSettings);
            Show(buildSettings, null);
            MoveBackFolders(buildSettings);
        }

        public static void ManualOnPreprocessBuild()
        {
            CustomOnPreprocessBuild(null);
        }
        
        private static void CustomOnPreprocessBuild(BuildReport report)
        {
            Debug.Log("OnPreprocessBuild BuildSetup");
            MainBuildSetup build = MainBuildSetup.Instance;
            if (build == null)
            {
                Debug.LogError("build setting cannot be found when building!");
                return;
            }
            BuildSetupItem buildSettings = build.Current;
            ApplyBuildSettings(buildSettings, report);
            //Debug.Log("current: " + build.CurrentIndex);
            CleanUpScriptable(buildSettings);
            ManageFileToMoveFromEditorToRunTime(buildSettings);
            ManageFileToExecute(buildSettings.FileToExecuteBeforeBuild);
            ManageProcessToExecute(buildSettings.CommandToExecuteBeforeBuild);
            Hide(buildSettings, report);
            MoveFolders(buildSettings);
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
            Debug.Log("<color=magenta>ApplyBuildSettings for " + buildTargetGroup + "</color>");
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
            
            
            ExtBuildSettings.SetOnlyThoseSceneActive(setup.GetScenesPaths());
            //the icon of a setup can be empty, or a sprite deleted since
            if (setup.Icon != null)
            {
                ExtBuildSettings.SetIconCurrentPlatform(setup.Icon.texture);
            }
            //ExtBuildSettings.SetDefaultIconCurrentPlatform(_target.BuildSetups[_target.CurrentIndex].Icon.texture);
            PlayerSettings.defaultScreenWidth = setup.DefaultScreenWidth;
            PlayerSettings.defaultScreenHeight = setup.DefaultScreenHeight;
            PlayerSettings.bundleVersion = setup.BundleVersion;
            PlayerSettings.Android.bundleVersionCode = setup.BundleVersionCode;
            PlayerSettings.iOS.buildNumber = setup.BundleVersion;
            PlayerSettings.forceSingleInstance = setup.ForceSingleInstance;
            PlayerSettings.resizableWindow = setup.ResizableWindow;
            PlayerSettings.allowFullscreenSwitch = setup.AllowFullScreenSwitch;
            
            BuildSetupItem.PlatformSpecifics.PlatformSpecificOption current = setup.PlatformSpecific.Current(buildTargetGroup);
            if (current != null)
            {
                PlayerSettings.stripEngineCode = setup.PlatformSpecific.Current(buildTargetGroup).StripEngineCode;
                PlayerSettings.SetManagedStrippingLevel(
                    NamedBuildTarget.FromBuildTargetGroup(buildTargetGroup),
                    (UnityEditor.ManagedStrippingLevel)(int)setup.PlatformSpecific.Current(buildTargetGroup).StrippingLevel
                );
            }
            else
            {
                PlayerSettings.stripEngineCode = false;
                PlayerSettings.SetManagedStrippingLevel(
                    NamedBuildTarget.FromBuildTargetGroup(buildTargetGroup),
                    ManagedStrippingLevel.Disabled
                );
            }
            Debug.Log("PlatformSpecific: " + (current == null ? "not found, default used" : current.Platform.ToString()));
            Debug.Log("stripe: " + PlayerSettings.stripEngineCode);
            Debug.Log("SetManagedStrippingLevel: " + PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.FromBuildTargetGroup(buildTargetGroup)));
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

        public static void ManualOnPostprocessBuild()
        {
            CustomPostProcessBuild(null);
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            Debug.Log("OnPostprocessBuild BuildSetup");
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
            Debug.Log("CustomPostProcessBuild");
            if (File.Exists(PENDING_REVERT_FLAG_PATH))
            {
                File.Delete(PENDING_REVERT_FLAG_PATH);
            }
            MainBuildSetup build = MainBuildSetup.Instance;
            if (build == null)
            {
                Debug.LogError("build setting cannot be found when building!");
                return;
            }
            BuildSetupItem buildSettings = build.Current;
           ManageFileToMoveBackFromEditorToRunTime(buildSettings);
           if (SkipFileToExecuteAfterBuildOnce)
           {
               SkipFileToExecuteAfterBuildOnce = false;
               Debug.Log("FileToExecuteAfterBuild skipped for this build (" + buildSettings.FileToExecuteAfterBuild.Count + " file(s))");
           }
           else
           {
               ManageFileToExecute(buildSettings.FileToExecuteAfterBuild);
           }
           ManageProcessToExecute(buildSettings.CommandToExecuteAfterBuild);
           
           bool isOnIOS = report !=null && report.summary.platform == BuildTarget.iOS;
#if PLATFORM_IOS
            isOnIOS = true;            
#endif
           if (isOnIOS)
           {
                QueueIOSCommandsAfterBuild(buildSettings.CommandToExecuteAfterBuildOnIOS);
           }
           else
           {
               Debug.Log("not iOS build");
           }
           
           Show(buildSettings, report);
           MoveBackFolders(buildSettings);
            
            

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
            ManageProcessToExecute(commands);
        }

        private static void ManageFileToExecute(List<BuildSetupItem.CommandToExecuteOnFile> toExecute)
        {
            for (int i = 0; i < toExecute.Count; i++)
            {
                string editorPathFile = ConvertRelativeToAbsolutePath(toExecute[i].FilePath.RelativePath, true);
                if (File.Exists(editorPathFile))
                {
                    ExtWindowComands.ShowInExplorer(editorPathFile);
                    string fileName = Path.GetFileName(editorPathFile);
                    string directory = editorPathFile.Replace(fileName, "");
                    Debug.Log("dir: " + directory);
                    Debug.Log("file: " + fileName);
#if UNITY_EDITOR_WIN
                    //the setups are written on macOS (venv/bin/python): a Windows venv has its python in venv\Scripts\python.exe
                    string processName = toExecute[i].ProcessName;
                    if (processName.StartsWith("venv/bin/"))
                    {
                        processName = "venv\\Scripts\\" + processName.Substring("venv/bin/".Length) + ".exe";
                    }
                    ExtWindowComands.ExecuteMultiple("echo \"cd " + directory + "\"", "cd /d \"" + directory + "\"", "echo \"" + processName + " " + fileName + (!string.IsNullOrEmpty(toExecute[i].ProcessArguments) ? $" {toExecute[i].ProcessArguments}" : "") + "\"", processName + " " + fileName + (!string.IsNullOrEmpty(toExecute[i].ProcessArguments) ? $" {toExecute[i].ProcessArguments}" : ""), "pause");
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX

                    //python3 ./main.py https://api.kugle.app/eth-api-dev/gameserver/files

                    ExtWindowComands.ExecuteMultipleOnMac(
                        $"cd \"{directory}\"",
                        "ls",
                        toExecute[i].ProcessName + " ./" + fileName + (!string.IsNullOrEmpty(toExecute[i].ProcessArguments) ? $" {toExecute[i].ProcessArguments}" : ""));
                        

#endif
                }
                else
                {
                    Debug.Log("doesn't exist: " + editorPathFile);
                }
            }
        }

        private static void ManageProcessToExecute(List<string> toExecute)
        {
#if UNITY_EDITOR_WIN
            for (int i = 0; i < toExecute.Count; i++)
            {
                ExtWindowComands.Execute(toExecute[i]);
            }
#elif UNITY_EDITOR_OSX || UNITY_EDITOR_LINUX
            if (toExecute.Count > 0)
            {
                List<string> paths = new List<string>(toExecute);
                string currentProjectPath = $"cd \"{ReformatPathForUnity(Directory.GetCurrentDirectory())}\"";
                paths.Insert(0, currentProjectPath);
                ExtWindowComands.ExecuteMultipleOnMac(paths.ToArray());
            }
#endif
            
        }

        private static void ManageFileToMoveFromEditorToRunTime(BuildSetupItem buildSettings)
        {
            bool copied = false;
            for (int i = 0; i < buildSettings.FileToMoveToRuntime.Count; i++)
            {
                string editorPathFile = ConvertRelativeToAbsolutePath(buildSettings.FileToMoveToRuntime[i].FilePath.RelativePath, true);
                string runtimePathFolder = buildSettings.FileToMoveToRuntime[i].RuntimeFolder.RealPath;
                if (File.Exists(editorPathFile))
                {
                    if (!Directory.Exists(runtimePathFolder))
                    {
                        Directory.CreateDirectory(runtimePathFolder);
                    }
                    string fileName = Path.GetFileName(editorPathFile);
                    if (fileName == ".env")
                    {
                        fileName = "env.txt";
                    }
                    else if (!string.IsNullOrEmpty(fileName) && fileName.Length > 0 && fileName[0] == '.')
                    {
                        fileName = fileName.Substring(1);
                    }

                    string destinationFile = runtimePathFolder + fileName;
                    File.Copy(editorPathFile, destinationFile, true);
                    Debug.Log("copy file from " + editorPathFile + " to " + destinationFile);
                    copied = true;
                }
                else
                {
                    Debug.Log("doesn't exist: " + editorPathFile);
                }
            }
            if (copied)
            {
                AssetDatabase.Refresh();
            }
        }

        private static void ManageFileToMoveBackFromEditorToRunTime(BuildSetupItem buildSettings)
        {
            for (int i = 0; i < buildSettings.FileToMoveToRuntime.Count; i++)
            {
                string editorPathFile = ConvertRelativeToAbsolutePath(buildSettings.FileToMoveToRuntime[i].FilePath.RelativePath, true);
                string runtimePathFolder = buildSettings.FileToMoveToRuntime[i].RuntimeFolder.RealPath;
                if (File.Exists(editorPathFile))
                {
                    string fileName = Path.GetFileName(editorPathFile);
                    if (fileName == ".env")
                    {
                        fileName = "env.txt";
                    }
                    else if (!string.IsNullOrEmpty(fileName) && fileName.Length > 0 && fileName[0] == '.')
                    {
                        fileName = fileName.Substring(1);
                    }
                    string destinationFile = runtimePathFolder + fileName;
                    FileUtil.DeleteFileOrDirectory(destinationFile);
                    Debug.Log("delete file from " + destinationFile);
                }
                else
                {
                    Debug.Log("doesn't exist: " + editorPathFile);
                }
            }
        }

        /// <summary>
        /// folders removed only for the platform built (Platform Specific of the setup), on top of PathToRemoveFromBuild
        /// </summary>
        private static List<FolderReference> FoldersToRemoveOfPlatform(BuildSetupItem setup, BuildReport report)
        {
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(report != null ? report.summary.platform : EditorUserBuildSettings.activeBuildTarget);
            BuildSetupItem.PlatformSpecifics.PlatformSpecificOption current = setup.PlatformSpecific.Current(group);
            return (current != null && current.FoldersToRemove != null ? current.FoldersToRemove : new List<FolderReference>());
        }

        private static void Hide(BuildSetupItem buildSettings, BuildReport report)
        {
            AssetDatabase.Refresh();
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder1);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder2);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder3);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder4);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder5);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder6);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder7);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder8);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder9);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder10);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder11);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder12);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder13);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder14);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder15);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder16);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder17);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder18);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder19);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder20);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder21);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder22);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder23);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder24);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder25);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder26);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder27);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder28);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder29);
            HideFolder(buildSettings.PathToRemoveFromBuild.Folder30);
            foreach (FolderReference folder in FoldersToRemoveOfPlatform(buildSettings, report))
            {
                HideFolder(folder);
            }
            AssetDatabase.Refresh();
        }
        private static void HideFolder(FolderReference folder)
        {
            string path = folder.RealPath;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            string newPath = GetHiddenPath(folder);

            Debug.Log("move " + path + " to " + newPath);

            if (Directory.Exists(newPath))
            {
                Debug.Log("DELETE " + newPath);
                FileUtil.DeleteFileOrDirectory(newPath);
            }
            
            int countWait = 100;
            while (Directory.Exists(newPath) && countWait > 0)
            {
                System.Threading.Thread.Sleep(50);
                countWait--;
            }

            try
            {
                FileUtil.MoveFileOrDirectory(path, newPath);
            }
            catch (Exception)
            {
                Debug.LogWarning("Failed to move " + path + " to " + newPath);
            }
            //hide
        }


        /// <summary>
        /// //Assets/_Kugle Project/Editor/.Test/
        /// to
        /// Assets/_Kugle Project/Editor/Test/
        /// </summary>
        private static void Show(BuildSetupItem buildSettings, BuildReport report)
        {
            AssetDatabase.Refresh();

            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder1);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder2);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder3);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder4);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder5);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder6);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder7);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder8);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder9);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder10);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder11);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder12);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder13);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder14);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder15);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder16);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder17);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder18);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder19);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder20);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder21);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder22);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder23);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder24);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder25);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder26);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder27);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder28);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder29);
            ShowFolder(buildSettings.PathToRemoveFromBuild.Folder30);
            foreach (FolderReference folder in FoldersToRemoveOfPlatform(buildSettings, report))
            {
                ShowFolder(folder);
            }

            AssetDatabase.Refresh();
        }

        private static void MoveFolders(BuildSetupItem buildSettings)
        {
            AssetDatabase.Refresh();
            System.Threading.Thread.Sleep(100);
            MoveFolder(buildSettings.pathToMove.Folder1.From, buildSettings.pathToMove.Folder1.To);
            MoveFolder(buildSettings.pathToMove.Folder2.From, buildSettings.pathToMove.Folder2.To);
            MoveFolder(buildSettings.pathToMove.Folder3.From, buildSettings.pathToMove.Folder3.To);
            MoveFolder(buildSettings.pathToMove.Folder4.From, buildSettings.pathToMove.Folder4.To);
            MoveFolder(buildSettings.pathToMove.Folder5.From, buildSettings.pathToMove.Folder5.To);
            MoveFolder(buildSettings.pathToMove.Folder6.From, buildSettings.pathToMove.Folder6.To);
            MoveFolder(buildSettings.pathToMove.Folder7.From, buildSettings.pathToMove.Folder7.To);
            MoveFolder(buildSettings.pathToMove.Folder8.From, buildSettings.pathToMove.Folder8.To);
            MoveFolder(buildSettings.pathToMove.Folder9.From, buildSettings.pathToMove.Folder9.To);
            MoveFolder(buildSettings.pathToMove.Folder10.From, buildSettings.pathToMove.Folder10.To);
            System.Threading.Thread.Sleep(100);
            AssetDatabase.Refresh();
        }
        private static void MoveBackFolders(BuildSetupItem buildSettings)
        {
            AssetDatabase.Refresh();
            System.Threading.Thread.Sleep(100);
            MoveFolderBack(buildSettings.pathToMove.Folder1.From, buildSettings.pathToMove.Folder1.To);
            MoveFolderBack(buildSettings.pathToMove.Folder2.From, buildSettings.pathToMove.Folder2.To);
            MoveFolderBack(buildSettings.pathToMove.Folder3.From, buildSettings.pathToMove.Folder3.To);
            MoveFolderBack(buildSettings.pathToMove.Folder4.From, buildSettings.pathToMove.Folder4.To);
            MoveFolderBack(buildSettings.pathToMove.Folder5.From, buildSettings.pathToMove.Folder5.To);
            MoveFolderBack(buildSettings.pathToMove.Folder6.From, buildSettings.pathToMove.Folder6.To);
            MoveFolderBack(buildSettings.pathToMove.Folder7.From, buildSettings.pathToMove.Folder7.To);
            MoveFolderBack(buildSettings.pathToMove.Folder8.From, buildSettings.pathToMove.Folder8.To);
            MoveFolderBack(buildSettings.pathToMove.Folder9.From, buildSettings.pathToMove.Folder9.To);
            MoveFolderBack(buildSettings.pathToMove.Folder10.From, buildSettings.pathToMove.Folder10.To);
            System.Threading.Thread.Sleep(100);
            AssetDatabase.Refresh();
        }
        private static void MoveFolder(FolderReference from, FolderReference to)
        {
            //move folder from where it is to ressources
            if (from == null || string.IsNullOrEmpty(from.RealPath) || to == null || string.IsNullOrEmpty(to.RealPath))
            {
                return;
            }
            string sourcePath = from.RealPath;
            string destinationPath = to.RealPath;

            // Normalize paths for consistency
            sourcePath = ReformatPathForUnity(sourcePath);
            destinationPath = ReformatPathForUnity(destinationPath);

            // Ensure the source exists
            if (!Directory.Exists(sourcePath))
            {
                Debug.LogWarning("MoveFolder: source path does not exist -> " + sourcePath);
                return;
            }
            if (!Directory.Exists(destinationPath))
            {
                Debug.LogWarning("MoveFolder: source path does not exist -> " + sourcePath);
                return;
            }
            
            Debug.Log(sourcePath);
            Debug.Log(destinationPath);

            string final = destinationPath + Path.GetFileName(sourcePath.TrimEnd('/', '\\'));;
            Debug.Log(final);
            
            if (Directory.Exists(final))
            {
                FileUtil.DeleteFileOrDirectory(final); //delete existing
            }
            
            // Perform the move
            try
            {
                FileUtil.MoveFileOrDirectory(sourcePath, final);
                FileUtil.DeleteFileOrDirectory(sourcePath); // ensure no leftovers
            }
            catch (Exception e)
            {
                Debug.LogError($"MoveFolder: failed to move '{sourcePath}' to '{destinationPath}' — {e.Message}");
            }
        }
        private static void MoveFolderBack(FolderReference from, FolderReference to)
        {
            //move folder from where it is to ressources
            if (from == null || string.IsNullOrEmpty(from.RealPath) || to == null || string.IsNullOrEmpty(to.RealPath))
            {
                return;
            }
            string sourcePath = from.RealPath;
            string destinationPath = to.RealPath;

            // Normalize paths for consistency
            sourcePath = ReformatPathForUnity(sourcePath);
            destinationPath = ReformatPathForUnity(destinationPath);

            // Ensure the source exists
            if (!Directory.Exists(sourcePath))
            {
                Debug.LogWarning("MoveFolder: source path does not exist -> " + sourcePath);
                return;
            }
            if (!Directory.Exists(destinationPath))
            {
                Debug.LogWarning("MoveFolder: source path does not exist -> " + sourcePath);
                return;
            }
            
            Debug.Log(sourcePath);
            Debug.Log(destinationPath);

            string fromPath = destinationPath + Path.GetFileName(sourcePath.TrimEnd('/', '\\'));
            string toPath = sourcePath;
            Debug.Log(fromPath);

            if (Directory.Exists(toPath))
            {
                FileUtil.DeleteFileOrDirectory(toPath); //delete existing
            }
            
            //
            // Perform the move
            try
            {
                FileUtil.MoveFileOrDirectory(fromPath, toPath);
                FileUtil.DeleteFileOrDirectory(fromPath); // ensure no leftovers
            }
            catch (Exception e)
            {
                Debug.LogError($"MoveFolder: failed to move '{fromPath}' to '{toPath}' — {e.Message}");
            }
        }
        
        private static void ShowFolder(FolderReference folder)
        {
            string newPath = folder.RealPath;
            if (string.IsNullOrEmpty(newPath))
            {
                return;
            }
            string path = GetHiddenPath(folder);

            Debug.Log(path + " to " + newPath);

            if (Directory.Exists(newPath) && Directory.Exists(path))
            {
                Debug.Log("DELETE " + newPath);
                FileUtil.DeleteFileOrDirectory(newPath);
            }

            try
            {
                //show
                if (Directory.Exists(path))
                {
                    FileUtil.MoveFileOrDirectory(path, newPath);
                }
            }
            catch (Exception)
            {
                Debug.LogWarning("Failed to move " + path + " to " + newPath);
            }
        }

        private static string GetHiddenPath(FolderReference folder)
        {
            DirectoryInfo currentDirectory = Directory.GetParent(folder.RealPath);
            DirectoryInfo parentDirectory = currentDirectory.Parent;

            string parentPath = parentDirectory.FullName;   //Assets/_Kugle Project/Editor/
            string oldName = currentDirectory.Name;         //Test
            string newName = "." + oldName;                 //.Test
            string newPath = ConvertAbsoluteToRelativePath(parentPath) + "/" + newName;
            return newPath;
        }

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

                //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Assets
                //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Temp/AutoSave
                //C:/Users/ugo/WORK/GIT/Unity/Kugle/
                //C:/Users/ugo/other/is/my/mind/

                string[] wordsToAsset = Application.dataPath.Split("/");
                string[] wordsPath = absolutePath.Split("/");
                string finalLocalPath = "";

                int k;
                for (k = 0; k < wordsPath.Length; k++)
                {
                    //C:/Users/[...] -> Application.dataPath
                    //C:/Users/[...] -> absolutePath

                    //C:/Users/ugo/WORK[...] -> Application.dataPath
                    //C:/Users/ugo/WORK[...] -> absolutePath

                    //C:/Users/ugo/WORK/GIT/Unity/[...] -> Application.dataPath
                    //C:/Users/ugo/WORK/GIT/Unity/[...] -> absolutePath
                    if (wordsPath[k] == wordsToAsset[k])
                    {
                        continue;
                    }

                    //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Assets -> Application.dataPath
                    //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Temp/[...] -> absolutePath

                    //C:/Users/ugo/WORK/[...] -> Application.dataPath
                    //C:/Users/ugo/other/-> absolutePath
                    break;
                }

                //C:/Users/ugo/WORK/GIT/Unity/Kugle/Kugle Unity Project/Assets -> Application.dataPath
                //C:/Users/ugo/WORK/GIT/Unity/Kugle/ -> absolutePath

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
