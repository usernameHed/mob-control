using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEssentials.BuildSetup.PropertyAttribute.file;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Epic Games Store, in the box "Launch in Prod" of the build tool (LaunchInProd, Windows / macOS with Epic):
    /// - Setup: downloads BuildPatchTool (the tool of Epic to send a build, from Epic's official link) into
    ///   Stores.EpicBuildPatchToolFolder (out of git). Once installed, it opens its folder
    /// - Publish (Windows) / Publish (macOS), both shown whatever the platform of the editor: sends the build found in the
    ///   folder of the platform (Stores.EpicWindowsBuildFolder / EpicMacOSBuildFolder, the build folders by default, or
    ///   any folder / .zip of a build received from someone else: DesktopBuilds.Find) with BuildPatchTool (mode
    ///   UploadBinary), in a terminal. Nothing is published: the binary is then given to its platform in the Epic Dev Portal.
    ///   The step turns green once BuildPatchTool exited with 0 (the script leaves a marker)
    /// Works from a Mac or a Windows editor (BuildPatchTool of the editor's OS, .command or .bat script); hidden on Linux.
    /// The ids of the product are in MainBuildSetup.Stores; the client id and the client secret come from the .env of
    /// the project (asked once in the red reminder of the tool when missing). The secret is given to BuildPatchTool
    /// through an environment variable, never written in the command.
    /// </summary>
    public static class EpicUpload
    {
        private const string SECRET_VARIABLE = "EPIC_BPT_CLIENT_SECRET";
        //Epic's official link (in the code: an edited asset can never point the download elsewhere)
        private const string DOWNLOAD_URL = "https://launcher-public-service-prod06.ol.epicgames.com/launcher/api/installer/download/BuildPatchTool.zip";
        private const string STORE = "Epic";

        private static MainBuildSetup.StoresSettings Stores => MainBuildSetup.Instance.Stores;
        public static string ToolDirectory => LaunchInProd.FromProject(Stores.EpicBuildPatchToolFolder);
        private static string ToolPath => DesktopBuilds.IsMacEditor
            ? Path.Combine(ToolDirectory, "Engine", "Binaries", "Mac", "BuildPatchTool")
            : Path.Combine(ToolDirectory, "Engine", "Binaries", "Win64", "BuildPatchTool.exe");

        public static bool IsInstalled => File.Exists(ToolPath);

        /// the version of a build for Epic: its version, "m" in front for macOS (each one must be new for the artifact)
        public static string VersionOf(bool mac, string version)
        {
            return (mac ? "m" : string.Empty) + version;
        }

        #region build to send
        public static string DefaultFolder(bool mac) => LaunchInProd.FromProject(mac ? Stores.MacOSFolder : Stores.WindowsFolder);

        /// where the build of the platform is looked for (its build folder when not set): a folder, a .app or a .zip
        public static string FolderOf(bool mac)
        {
            ExternalFolderReference folder = mac ? Stores.EpicMacOSBuildFolder : Stores.EpicWindowsBuildFolder;
            return folder == null || folder.IsEmpty ? DefaultFolder(mac) : folder.AbsolutePath;
        }

        /// the build to send for the platform (null: none), found in its folder by DesktopBuilds.Find (folder, .app or
        /// .zip, made here or received from someone else). No folder is made here: Build makes the build folders
        public static DesktopBuilds.Build FindBuild(bool mac, bool now = false)
        {
            string folder = FolderOf(mac);
            return DesktopBuilds.Find(folder, mac, Path.GetFileName(LaunchInProd.DesktopBuildRoot(mac, false)), now);
        }
        #endregion

        #region setup
        /// downloads BuildPatchTool, or opens its folder once installed
        public static void Setup()
        {
            if (IsInstalled)
            {
                EditorUtility.RevealInFinder(ToolPath);
                return;
            }
            EditorApplication.delayCall += () => DesktopBuilds.DownloadTool("BuildPatchTool", DOWNLOAD_URL, ToolDirectory, ToolPath, () => IsInstalled);
        }
        #endregion

        #region secrets
        private static string s_clientId = string.Empty;
        private static string s_secret = string.Empty;

        private static bool HasClientId => !string.IsNullOrEmpty(EnvFile.Get(Stores.EpicClientIdEnvKey));
        private static bool HasSecret => !string.IsNullOrEmpty(EnvFile.Get(Stores.EpicClientSecretEnvKey));

        /// the client id or the secret of the BuildPatchTool client is not in the .env: on Windows / macOS with Epic
        /// (checked on Layout only, so the Layout and the Repaint draw the same controls)
        private static bool s_missing;
        public static bool IsSecretMissing()
        {
            if (MainBuildSetup.Instance == null || !LaunchInProd.IsDesktop(EditorUserBuildSettings.activeBuildTarget) || !LaunchInProd.IsEpic || !DesktopBuilds.HasTerminal)
            {
                return false;
            }
            if (Event.current == null || Event.current.type == EventType.Layout)
            {
                s_missing = !HasClientId || !HasSecret;
            }
            return s_missing;
        }

        /// in the red reminder at the top of the tool: the fields to give them once (saved in the .env)
        public static void DrawSecretFields()
        {
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            bool needId = !HasClientId;
            bool needSecret = !HasSecret;
            if (needId)
            {
                s_clientId = EditorGUILayout.TextField(new GUIContent("Client ID", "Epic Dev Portal > Product settings > BuildPatchTool clients"), s_clientId);
            }
            if (needSecret)
            {
                s_secret = EditorGUILayout.PasswordField(new GUIContent("Client secret", "Of the BuildPatchTool client: shown once by the Epic Dev Portal when the client is made"), s_secret);
            }
            bool ready = (!needId || !string.IsNullOrEmpty(s_clientId)) && (!needSecret || !string.IsNullOrEmpty(s_secret));
            using (new EditorGUI.DisabledScope(!ready))
            {
                if (GUILayout.Button("Save in the .env (Enter)") || (enter && ready))
                {
                    if (needId)
                    {
                        EnvFile.Set(Stores.EpicClientIdEnvKey, s_clientId.Trim());
                    }
                    if (needSecret)
                    {
                        EnvFile.Set(Stores.EpicClientSecretEnvKey, s_secret.Trim());
                    }
                    s_clientId = string.Empty;
                    s_secret = string.Empty;
                    GUI.FocusControl(null);
                    GUIUtility.ExitGUI();
                }
            }
        }
        #endregion

        #region publish
        //when each build was sent last (EditorPrefs, per project and per build): done while the build is not rebuilt
        private static string PublishedKey(DesktopBuilds.Build build) => "EpicUpload." + Application.dataPath + "." + build.Key;
        private static string Marker(DesktopBuilds.Build build) => DesktopBuilds.SuccessMarker(STORE, PublishedKey(build));

        /// the build was sent (BuildPatchTool exited with 0) after it was built
        public static bool IsPublished(DesktopBuilds.Build build)
        {
            return DesktopBuilds.IsDoneSince(PublishedKey(build), Marker(build), build.BuiltAt);
        }

        public static void Publish(bool mac)
        {
            if (string.IsNullOrEmpty(Stores.EpicOrganizationId) || string.IsNullOrEmpty(Stores.EpicProductId) || string.IsNullOrEmpty(Stores.EpicArtifactId))
            {
                EditorUtility.DisplayDialog("Publish on Epic", "The ids of the Epic product are not set: build tool > Launch in Prod > Settings.", "Ok");
                return;
            }
            if (!IsInstalled)
            {
                Setup();
                return;
            }
            string clientId = EnvFile.Get(Stores.EpicClientIdEnvKey);
            if (string.IsNullOrEmpty(clientId) || !HasSecret)
            {
                EditorUtility.DisplayDialog("Publish on Epic", "The client id or the client secret of BuildPatchTool is missing: type it in the red box at the top of the build tool (saved in the .env).", "Ok");
                return;
            }
            string platform = mac ? "macOS" : "Windows";
            DesktopBuilds.Build build = FindBuild(mac, true);
            if (build == null)
            {
                EditorUtility.DisplayDialog("Publish on Epic", "No " + platform + " build in:\n" + FolderOf(mac) + "\n\nBuild it, or pick the folder of the build in the " + platform + " row.", "Ok");
                return;
            }
            string version = VersionOf(mac, build.Version);
            if (!EditorUtility.DisplayDialog("Publish on Epic",
                    "Send this " + platform + " build to the Epic Games Store?\n\n" + build.Source + (build.Zip != null ? "\n(unzipped first: " + (build.InZip.Length > 0 ? build.InZip : "its root") + ")" : string.Empty)
                    + "\nLaunched: " + build.AppLaunch + "\n\nBuild version: " + version
                    + "\n(must be new for this artifact)" + (build.VersionFromProject ? "\nNot found in the build nor in its name: it is the version of the project, check it!" : string.Empty)
                    + (build.IsDev ? "\n\nWARNING: this is a DEV build." : string.Empty)
                    + "\n\nIt is only uploaded, not published: give it to " + platform + " in the Epic Dev Portal after.",
                    "Upload", "Cancel"))
            {
                return;
            }
            RunUpload(build, clientId, mac, version);
        }

        private static void RunUpload(DesktopBuilds.Build build, string clientId, bool mac, string version)
        {
            if (!DesktopBuilds.IsSafeEnvKey(Stores.EpicClientSecretEnvKey))
            {
                EditorUtility.DisplayDialog("Publish on Epic", "The key of the client secret in the .env (Settings > Epic Client Secret Env Key) can only have letters, digits, _ . and -.", "Ok");
                return;
            }
            DesktopBuilds.ScriptValues values = new DesktopBuilds.ScriptValues();
            string root = build.RootAfterUnzip(STORE);
            string cloudDir = Path.Combine(ToolDirectory, "CloudDir");
            string marker = Marker(build);
            //each value in quotes of the script (bash: single quotes; .bat: an environment variable), so no name runs
            string arguments = "-OrganizationId=" + values.Q(Stores.EpicOrganizationId) + " -ProductId=" + values.Q(Stores.EpicProductId)
                + " -ArtifactId=" + values.Q(Stores.EpicArtifactId) + " -ClientId=" + values.Q(clientId)
                + " -ClientSecretEnvVar=" + SECRET_VARIABLE + " -mode=UploadBinary"
                + " -BuildRoot=" + values.Q(root) + " -CloudDir=" + values.Q(cloudDir) + " -BuildVersion=" + values.Q(version)
                + " -AppLaunch=" + values.Q(build.AppLaunch) + " -AppArgs=\"\"";

            //the secret is read from the .env by the script itself, into an environment variable: it is never written in
            //the script nor in the command
            string portal = LaunchInProd.EpicPortalUrl ?? "the Epic Dev Portal";
            string key = Stores.EpicClientSecretEnvKey;
            string body;
            if (!values.IsBatch)
            {
                body = "cd " + values.Q(Path.GetDirectoryName(ToolPath)) + " || exit 1\n"
                    + "export " + SECRET_VARIABLE + "=\"$(grep -E '^" + key.Replace(".", "\\.") + "=' " + values.Q(EnvFile.Path) + " | head -1 | cut -d= -f2- | tr -d '\\r' | sed -e 's/^[\"'\\'']//' -e 's/[\"'\\'']$//')\"\n"
                    + DesktopBuilds.PrepareLines(build, mac, STORE, values)
                    + values.Echo("Epic upload: " + build.Name + " (" + version + ")")
                    + DesktopBuilds.RunAndKeepCode("./BuildPatchTool " + arguments, values)
                    + DesktopBuilds.SuccessLines(marker, values)
                    + "unset " + SECRET_VARIABLE + "\n"
                    + DesktopBuilds.CleanLines(build, STORE, values)
                    + "echo\n"
                    + values.Echo("If the upload succeeded, give the binary to its platform: " + portal);
            }
            else
            {
                body = "cd /d " + values.Q(Path.GetDirectoryName(ToolPath)) + "\r\n"
                    + "for /f \"tokens=1,* delims==\" %%a in ('findstr /b \"" + key + "=\" " + values.Q(EnvFile.Path) + "') do set \"" + SECRET_VARIABLE + "=%%~b\"\r\n"
                    + DesktopBuilds.PrepareLines(build, mac, STORE, values)
                    + values.Echo("Epic upload: " + build.Name + " (" + version + ")")
                    + DesktopBuilds.RunAndKeepCode("BuildPatchTool.exe " + arguments, values)
                    + DesktopBuilds.SuccessLines(marker, values)
                    + "set \"" + SECRET_VARIABLE + "=\"\r\n"
                    + DesktopBuilds.CleanLines(build, STORE, values)
                    + "echo.\r\n"
                    + values.Echo("If the upload succeeded, give the binary to its platform: " + portal);
            }
            DesktopBuilds.ResetMarker(marker);
            if (DesktopBuilds.RunInTerminal("EpicUpload", body, values))
            {
                Debug.Log("Epic upload sent to a terminal: " + build.Source + " (" + version + "). The step turns green once BuildPatchTool succeeds.");
            }
        }
        #endregion


    }
}
