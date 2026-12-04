using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEssentials.BuildSetup.PropertyAttribute.file;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Steam, in the box "Launch in Prod" of the build tool (LaunchInProd, Windows / macOS when the store page is Steam).
    /// Same principle as EpicUpload, with the tool of Valve: SteamCMD (SteamPipe).
    /// - Setup: downloads SteamCMD into Stores.SteamCmdFolder (out of git). Once installed, it opens its folder
    /// - a row per platform: the folder of its build (Stores.SteamWindowsBuildFolder / SteamMacOSBuildFolder, the build
    ///   folders by default, or any folder / .zip of a build received from someone else: DesktopBuilds.Find), and a box
    ///   to include it
    /// - Upload: ONE build of the app holding the depot of each included platform (Windows depot: the folder of the .exe;
    ///   macOS depot: the .app, renamed Stores.SteamMacAppName in the depot so the launch option of Steamworks does not
    ///   change with the version). Written as SteamPipe scripts (app_build + depot_build .vdf, in Temp), then
    ///   "steamcmd +login <account> +run_app_build <app_build.vdf> +quit" in a terminal: SteamCMD asks the password and
    ///   the Steam Guard code there (only the first time on this computer), they are never stored by the tool.
    ///   Nothing is set live (unless Stores.SteamSetLiveBranch is filled, never the default branch): the build is set live
    ///   by hand in Steamworks > SteamPipe > Builds
    /// Works from a Mac or a Windows editor (SteamCMD of the editor's OS, .command or .bat script).
    /// The ids and the Steam account (login name, not a secret) are in MainBuildSetup.Stores. Its password is in the .env
    /// of the project (asked once in the red reminder of the tool): the button of the confirmation of Upload copies it and opens
    /// the terminal, to paste it when SteamCMD asks it. It is
    /// never written in a script nor in a command, and the clipboard is emptied a minute after (if it still holds it).
    /// SteamCMD then keeps the login on this computer (in its own folder, out of git): the password is asked again only
    /// when that login expires, the Steam Guard code once per computer.
    /// </summary>
    public static class SteamUpload
    {
        private const string STORE = "Steam";

        private static MainBuildSetup.StoresSettings Stores => MainBuildSetup.Instance.Stores;
        public static string ToolDirectory => LaunchInProd.FromProject(Stores.SteamCmdFolder);
        private static string ToolPath => Path.Combine(ToolDirectory, DesktopBuilds.IsMacEditor ? "steamcmd.sh" : "steamcmd.exe");
        public static bool IsInstalled => File.Exists(ToolPath);

        /// the name of the .app in the macOS depot (the macOS launch option of Steamworks points to it)
        public static string MacAppName => string.IsNullOrEmpty(Stores.SteamMacAppName) ? PlayerSettings.productName + ".app" : Stores.SteamMacAppName;

        #region setup
        /// downloads SteamCMD, or opens its folder once installed
        public static void Setup()
        {
            if (IsInstalled)
            {
                EditorUtility.RevealInFinder(ToolPath);
                return;
            }
            string url = DesktopBuilds.IsMacEditor ? Stores.SteamCmdDownloadMacUrl : Stores.SteamCmdDownloadWindowsUrl;
            EditorApplication.delayCall += () => DesktopBuilds.DownloadTool("SteamCMD", url, ToolDirectory, ToolPath, () => IsInstalled);
        }
        #endregion

        #region password
        private static string s_password = string.Empty;
        private static string Password => EnvFile.Get(Stores.SteamPasswordEnvKey);

        /// the password of the Steam account is not in the .env: on Windows / macOS with Steam
        /// (checked on Layout only, so the Layout and the Repaint draw the same controls)
        private static bool s_missing;
        public static bool IsPasswordMissing()
        {
            if (MainBuildSetup.Instance == null || !LaunchInProd.IsDesktop(EditorUserBuildSettings.activeBuildTarget) || !LaunchInProd.IsSteam)
            {
                return false;
            }
            if (Event.current == null || Event.current.type == EventType.Layout)
            {
                s_missing = string.IsNullOrEmpty(Password);
            }
            return s_missing;
        }

        /// in the red reminder at the top of the tool: the password to give once (saved in the .env)
        public static void DrawPasswordField()
        {
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            s_password = EditorGUILayout.PasswordField(new GUIContent("Password of " + Stores.SteamAccount, "Password of the Steam account that uploads (Settings > To fill: Steam). Saved in the .env, out of git"), s_password);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(s_password)))
            {
                if (GUILayout.Button("Save in the .env (Enter)") || (enter && !string.IsNullOrEmpty(s_password)))
                {
                    EnvFile.Set(Stores.SteamPasswordEnvKey, s_password);
                    s_password = string.Empty;
                    GUI.FocusControl(null);
                    GUIUtility.ExitGUI();
                }
            }
        }
        #endregion

        #region builds
        public static string DefaultFolder(bool mac) => LaunchInProd.FromProject(mac ? Stores.MacOSFolder : Stores.WindowsFolder);

        /// where the build of the platform is looked for (its build folder when not set): a folder, a .app or a .zip
        public static string FolderOf(bool mac)
        {
            ExternalFolderReference folder = mac ? Stores.SteamMacOSBuildFolder : Stores.SteamWindowsBuildFolder;
            return folder == null || folder.IsEmpty ? DefaultFolder(mac) : folder.AbsolutePath;
        }

        /// the build of the platform (null: none), found in its folder by DesktopBuilds.Find. The default folder is made
        /// when missing; a folder picked by hand is never made
        public static DesktopBuilds.Build FindBuild(bool mac, bool now = false)
        {
            string folder = FolderOf(mac);
            if (folder == DefaultFolder(mac) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            return DesktopBuilds.Find(folder, mac, Path.GetFileName(LaunchInProd.DesktopBuildRoot(mac, false)), now);
        }

        public static string DepotOf(bool mac) => mac ? Stores.SteamMacOSDepotId : Stores.SteamWindowsDepotId;

        /// the platform is part of the next upload (box of its row, per computer)
        public static bool IsIncluded(bool mac) => EditorPrefs.GetBool("SteamUpload.Include." + (mac ? "mac" : "win") + "." + Application.dataPath, true);
        public static void SetIncluded(bool mac, bool included) => EditorPrefs.SetBool("SteamUpload.Include." + (mac ? "mac" : "win") + "." + Application.dataPath, included);

        //when each build was uploaded last (EditorPrefs, per project and per build): done while the build is not rebuilt
        private static string UploadedKey(DesktopBuilds.Build build) => "SteamUpload." + Application.dataPath + "." + build.Key;

        public static bool IsUploaded(DesktopBuilds.Build build)
        {
            string ticks = EditorPrefs.GetString(UploadedKey(build), string.Empty);
            return long.TryParse(ticks, out long value) && new DateTime(value) >= build.BuiltAt;
        }
        #endregion

        #region upload
        public static void Upload()
        {
            if (string.IsNullOrEmpty(Stores.SteamAppId))
            {
                EditorUtility.DisplayDialog("Upload to Steam", "The App ID of Steam is not set: build tool > Launch in Prod > Settings.", "Ok");
                return;
            }
            if (!IsInstalled)
            {
                Setup();
                return;
            }
            string account = Stores.SteamAccount;
            if (string.IsNullOrEmpty(account))
            {
                EditorUtility.DisplayDialog("Upload to Steam", "The Steam account (login name) is not set: build tool > Launch in Prod > Settings > To fill: Steam.", "Ok");
                return;
            }

            //the builds of the included platforms
            List<(bool mac, DesktopBuilds.Build build)> builds = new List<(bool, DesktopBuilds.Build)>();
            StringBuilder problems = new StringBuilder();
            foreach (bool mac in new[] { false, true })
            {
                if (!IsIncluded(mac))
                {
                    continue;
                }
                string platform = mac ? "macOS" : "Windows";
                DesktopBuilds.Build build = FindBuild(mac, true);
                if (string.IsNullOrEmpty(DepotOf(mac)))
                {
                    problems.Append("\n- " + platform + ": its depot id is not set (Settings)");
                }
                else if (build == null)
                {
                    problems.Append("\n- " + platform + ": no build in " + FolderOf(mac));
                }
                else
                {
                    builds.Add((mac, build));
                }
            }
            if (problems.Length > 0 || builds.Count == 0)
            {
                EditorUtility.DisplayDialog("Upload to Steam", builds.Count == 0 && problems.Length == 0 ? "No platform is included: tick Windows and / or macOS." : "Cannot upload:" + problems, "Ok");
                return;
            }

            StringBuilder message = new StringBuilder();
            message.Append("Upload to Steam (app " + Stores.SteamAppId + "), as one build:\n");
            foreach ((bool mac, DesktopBuilds.Build build) in builds)
            {
                message.Append("\n" + (mac ? "macOS" : "Windows") + " → depot " + DepotOf(mac) + "\n" + build.Source
                    + (build.Zip != null ? "\n(unzipped first: " + (build.InZip.Length > 0 ? build.InZip : "its root") + ")" : string.Empty)
                    + "\nVersion " + build.Version + (build.VersionFromProject ? " (of the project: not found in the build, check it!)" : string.Empty)
                    + (build.IsDev ? "\nWARNING: this is a DEV build." : string.Empty)
                    + "\nLaunch option in Steamworks: " + (mac ? MacAppName : build.AppLaunch) + "\n");
            }
            if (builds.Count == 1)
            {
                message.Append("\nOnly " + (builds[0].mac ? "macOS" : "Windows") + " is in this build: when it is set live, check in Steamworks that the other platform is still there.\n");
            }
            message.Append(string.IsNullOrEmpty(Password)
                ? "\nSteamCMD asks the password of " + account + " (and a Steam Guard code the first time) in the terminal.\n"
                : "\nThe button copies the password of " + account + " (from the .env) and opens the terminal: when SteamCMD asks \"password:\", paste it ("
                    + (DesktopBuilds.IsMacEditor ? "Cmd+V" : "Ctrl+V") + ": nothing is shown) then Enter. The first time on this computer, it also asks a Steam Guard code (mail, or the Steam mobile app).\n");
            message.Append(string.IsNullOrEmpty(Stores.SteamSetLiveBranch)
                ? "Not set live: set the build live in Steamworks > SteamPipe > Builds after."
                : "Set live on the branch \"" + Stores.SteamSetLiveBranch + "\" after the upload.");
            string password = Password;
            if (!EditorUtility.DisplayDialog("Upload to Steam", message.ToString(),
                    string.IsNullOrEmpty(password) ? "Upload" : "Copy the password and upload", "Cancel"))
            {
                return;
            }

            string appBuild = WriteScripts(builds);
            if (!string.IsNullOrEmpty(password))
            {
                //the password is pasted in the terminal, never written in a script
                EditorGUIUtility.systemCopyBuffer = password;
                //the clipboard is emptied a minute after, if it still holds the password
                double clearAt = EditorApplication.timeSinceStartup + 60d;
                void ClearLater()
                {
                    if (EditorApplication.timeSinceStartup < clearAt)
                    {
                        return;
                    }
                    EditorApplication.update -= ClearLater;
                    ClearClipboard(password);
                }
                EditorApplication.update += ClearLater;
            }
            RunUpload(builds, account, appBuild);
            foreach ((bool _, DesktopBuilds.Build build) in builds)
            {
                EditorPrefs.SetString(UploadedKey(build), DateTime.Now.Ticks.ToString());
            }
        }

        private static void ClearClipboard(string password)
        {
            if (EditorGUIUtility.systemCopyBuffer == password)
            {
                EditorGUIUtility.systemCopyBuffer = string.Empty;
            }
        }

        /// the SteamPipe scripts of the upload, in Temp/SteamUploadScripts: one depot_build per platform and the
        /// app_build that lists them. Returns the path of the app_build
        private static string WriteScripts(List<(bool mac, DesktopBuilds.Build build)> builds)
        {
            string directory = Path.Combine(DesktopBuilds.ProjectDirectory, "Temp", "SteamUploadScripts");
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
            Directory.CreateDirectory(directory);

            StringBuilder depots = new StringBuilder();
            foreach ((bool mac, DesktopBuilds.Build build) in builds)
            {
                string depot = DepotOf(mac);
                string file = "depot_build_" + depot + ".vdf";
                File.WriteAllText(Path.Combine(directory, file),
                    "\"DepotBuildConfig\"\n{\n"
                    + "\t\"DepotID\" \"" + depot + "\"\n"
                    //the folder of the build once unzipped: the folder of the .exe, or the .app
                    + "\t\"ContentRoot\" \"" + Vdf(build.RootAfterUnzip(STORE)) + "/\"\n"
                    + "\t\"FileMapping\"\n\t{\n"
                    + "\t\t\"LocalPath\" \"*\"\n"
                    //Windows: the files at the root of the depot; macOS: inside <product>.app, whatever the name of the build
                    + "\t\t\"DepotPath\" \"" + (mac ? Vdf(MacAppName) : ".") + "\"\n"
                    + "\t\t\"recursive\" \"1\"\n"
                    + "\t}\n"
                    //what Unity puts next to a build and must not be shipped
                    + "\t\"FileExclusion\" \"*.pdb\"\n"
                    + "\t\"FileExclusion\" \"*_BurstDebugInformation_DoNotShip*\"\n"
                    + "\t\"FileExclusion\" \"*_BackUpThisFolder_ButDontShipItWithYourGame*\"\n"
                    + "}\n");
                depots.Append("\t\t\"" + depot + "\" \"" + file + "\"\n");
            }

            string version = string.Join(" / ", builds.Select(b => (b.mac ? "macOS " : "Windows ") + b.build.Version));
            string appBuild = Path.Combine(directory, "app_build_" + Stores.SteamAppId + ".vdf");
            File.WriteAllText(appBuild,
                "\"AppBuild\"\n{\n"
                + "\t\"AppID\" \"" + Stores.SteamAppId + "\"\n"
                + "\t\"Desc\" \"" + Vdf(PlayerSettings.productName + " " + version + " (build tool)") + "\"\n"
                + "\t\"BuildOutput\" \"" + Vdf(Path.Combine(ToolDirectory, "output")) + "/\"\n"
                + "\t\"ContentRoot\" \"\"\n"
                + "\t\"SetLive\" \"" + Vdf(Stores.SteamSetLiveBranch ?? string.Empty) + "\"\n"
                + "\t\"Depots\"\n\t{\n"
                + depots
                + "\t}\n"
                + "}\n");
            return appBuild;
        }

        /// a value for a .vdf: / as separator (\ is an escape there), no quote
        private static string Vdf(string value) => value.Replace('\\', '/').Replace("\"", string.Empty);

        private static void RunUpload(List<(bool mac, DesktopBuilds.Build build)> builds, string account, string appBuild)
        {
            string url = LaunchInProd.SteamBuildsUrl ?? "Steamworks > SteamPipe > Builds";
            string prepare = string.Concat(builds.Select(b => DesktopBuilds.PrepareLines(b.build, b.mac, STORE)));
            string clean = string.Concat(builds.Select(b => DesktopBuilds.CleanLines(b.build, STORE)));
            string command = "+login \"" + account + "\" +run_app_build \"" + appBuild + "\" +quit";
            string what = "Steam upload: " + string.Join(" + ", builds.Select(b => b.build.Name));
            string body;
            if (DesktopBuilds.IsMacEditor)
            {
                body = "cd \"" + ToolDirectory + "\" || exit 1\n"
                    + prepare
                    + "echo \"" + what + "\"\n"
                    + "echo \"SteamCMD asks the password of " + account + " (and a Steam Guard code the first time). The first run of SteamCMD updates it: it takes a while.\"\n"
                    + "./steamcmd.sh " + command + "\n"
                    + clean
                    + "echo\n"
                    + "echo \"If it succeeded, set the build live on a branch: " + url + "\"\n";
            }
            else
            {
                body = "cd /d \"" + ToolDirectory + "\"\r\n"
                    + prepare
                    + "echo " + what + "\r\n"
                    + "echo SteamCMD asks the password of " + account + " (and a Steam Guard code the first time). The first run of SteamCMD updates it: it takes a while.\r\n"
                    + "steamcmd.exe " + command + "\r\n"
                    + clean
                    + "echo.\r\n"
                    + "echo If it succeeded, set the build live on a branch: " + url.Replace("&", "^&") + "\r\n";
            }
            DesktopBuilds.RunInTerminal("SteamUpload", body);
            Debug.Log(what + " started in a terminal (" + appBuild + ")");
        }
        #endregion
    }
}
