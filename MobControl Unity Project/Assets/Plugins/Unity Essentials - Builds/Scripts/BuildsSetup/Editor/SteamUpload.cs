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
    /// Steam, in the box "Launch in Prod" of the build tool (LaunchInProd, Windows / macOS when the store is Steam:
    /// Settings > Desktop Store, or the project's LaunchInProd.GetIsSteam). Same principle as EpicUpload, with the tool
    /// of Valve: SteamCMD (SteamPipe).
    /// - Setup: downloads SteamCMD (Valve's official link) into Stores.SteamCmdFolder (out of git). Once installed, it
    ///   opens its folder
    /// - a row per platform: the folder of its build (Stores.SteamWindowsBuildFolder / SteamMacOSBuildFolder, the build
    ///   folders by default, or any folder / .zip of a build received from someone else: DesktopBuilds.Find), and a box
    ///   to include it
    /// - Upload: ONE build of the app holding the depot of each included platform (Windows depot: the folder of the .exe;
    ///   macOS depot: the .app, renamed Stores.SteamMacAppName in the depot so the launch option of Steamworks does not
    ///   change with the version). Written as SteamPipe scripts (app_build + depot_build .vdf, in Temp), then
    ///   "steamcmd +login <account> <password> +run_app_build <app_build.vdf> +quit" in a terminal, where SteamCMD asks
    ///   the Steam Guard code (the first time on this computer). The step turns green once SteamCMD exited with 0.
    ///   Nothing is set live (unless Stores.SteamSetLiveBranch is filled, never the default branch): the build is set live
    ///   by hand in Steamworks > SteamPipe > Builds
    /// Works from a Mac or a Windows editor (SteamCMD of the editor's OS, .command or .bat script); hidden on Linux.
    /// The ids and the Steam account (login name, not a secret) are in MainBuildSetup.Stores. Its password is in the .env
    /// of the project (asked once in the red reminder of the tool): the upload script reads it from the .env itself and
    /// gives it to SteamCMD, so it is never on the clipboard, never written in a script nor in the command Unity starts.
    /// Without it in the .env, SteamCMD asks it in the terminal. SteamCMD then keeps the login on this computer (in its
    /// own folder, out of git).
    /// </summary>
    public static class SteamUpload
    {
        private const string STORE = "Steam";
        //Valve's official links (in the code: an edited asset can never point the download elsewhere)
        private const string DOWNLOAD_MAC_URL = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd_osx.tar.gz";
        private const string DOWNLOAD_WINDOWS_URL = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";
        //the variable the upload script keeps the password in, only while SteamCMD runs
        private const string PASSWORD_VARIABLE = "STEAM_UPLOAD_PASSWORD";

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
            string url = DesktopBuilds.IsMacEditor ? DOWNLOAD_MAC_URL : DOWNLOAD_WINDOWS_URL;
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
            if (MainBuildSetup.Instance == null || !LaunchInProd.IsDesktop(EditorUserBuildSettings.activeBuildTarget) || !LaunchInProd.IsSteam || !DesktopBuilds.HasTerminal
                || string.IsNullOrEmpty(Stores.SteamAccount))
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
            s_password = EditorGUILayout.PasswordField(new GUIContent("Password of " + Stores.SteamAccount, "Password of the Steam account that uploads (Settings > To fill: Steam). Saved in the .env of the project (keep it out of git); the upload script gives it to SteamCMD"), s_password);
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

        /// the build of the platform (null: none), found in its folder by DesktopBuilds.Find. No folder is made here:
        /// Build makes the build folders
        public static DesktopBuilds.Build FindBuild(bool mac, bool now = false)
        {
            string folder = FolderOf(mac);
            return DesktopBuilds.Find(folder, mac, Path.GetFileName(LaunchInProd.DesktopBuildRoot(mac, false)), now);
        }

        public static string DepotOf(bool mac) => mac ? Stores.SteamMacOSDepotId : Stores.SteamWindowsDepotId;

        /// the platform is part of the next upload (box of its row, per computer)
        public static bool IsIncluded(bool mac) => EditorPrefs.GetBool("SteamUpload.Include." + (mac ? "mac" : "win") + "." + Application.dataPath, true);
        public static void SetIncluded(bool mac, bool included) => EditorPrefs.SetBool("SteamUpload.Include." + (mac ? "mac" : "win") + "." + Application.dataPath, included);

        //when each build was uploaded last (EditorPrefs, per project and per build): done while the build is not rebuilt
        private static string UploadedKey(DesktopBuilds.Build build) => "SteamUpload." + Application.dataPath + "." + build.Key;

        /// the build was uploaded (SteamCMD exited with 0) after it was built
        public static bool IsUploaded(DesktopBuilds.Build build)
        {
            return DesktopBuilds.IsDoneSince(UploadedKey(build), DesktopBuilds.SuccessMarker(STORE, UploadedKey(build)), build.BuiltAt);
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
                : "\nThe terminal logs in as " + account + " with the password of the .env. The first time on this computer, SteamCMD asks a Steam Guard code there (mail, or the Steam mobile app).\n");
            message.Append(string.IsNullOrEmpty(Stores.SteamSetLiveBranch)
                ? "Not set live: set the build live in Steamworks > SteamPipe > Builds after."
                : "Set live on the branch \"" + Stores.SteamSetLiveBranch + "\" after the upload.");
            if (!EditorUtility.DisplayDialog("Upload to Steam", message.ToString(), "Upload", "Cancel"))
            {
                return;
            }
            if (!DesktopBuilds.IsSafeEnvKey(Stores.SteamPasswordEnvKey))
            {
                EditorUtility.DisplayDialog("Upload to Steam", "The key of the password in the .env (Settings > Steam Password Env Key) can only have letters, digits, _ . and -.", "Ok");
                return;
            }

            string appBuild = WriteScripts(builds);
            RunUpload(builds, account, appBuild);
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
            DesktopBuilds.ScriptValues values = new DesktopBuilds.ScriptValues();
            string url = LaunchInProd.SteamBuildsUrl ?? "Steamworks > SteamPipe > Builds";
            string prepare = string.Concat(builds.Select(b => DesktopBuilds.PrepareLines(b.build, b.mac, STORE, values)));
            string clean = string.Concat(builds.Select(b => DesktopBuilds.CleanLines(b.build, STORE, values)));
            //one marker per build: each turns green once SteamCMD exited with 0
            List<string> markers = builds.Select(b => DesktopBuilds.SuccessMarker(STORE, UploadedKey(b.build))).ToList();
            string what = "Steam upload: " + string.Join(" + ", builds.Select(b => b.build.Name));
            string key = Stores.SteamPasswordEnvKey;
            string login = "+login " + values.Q(account);
            string run = " +run_app_build " + values.Q(appBuild) + " +quit";
            string body;
            if (!values.IsBatch)
            {
                //the password is read from the .env by the script, kept in a variable only while SteamCMD runs
                body = "cd " + values.Q(ToolDirectory) + " || exit 1\n"
                    + PASSWORD_VARIABLE + "=\"$(grep -E '^" + key.Replace(".", "\\.") + "=' " + values.Q(EnvFile.Path) + " 2>/dev/null | head -1 | cut -d= -f2- | tr -d '\\r' | sed -e 's/^[\"'\\'']//' -e 's/[\"'\\'']$//')\"\n"
                    + prepare
                    + values.Echo(what)
                    + values.Echo("SteamCMD may ask a Steam Guard code (the first time on this computer), and the password when it is not in the .env. Its first run updates it: it takes a while.")
                    + "if [ -n \"$" + PASSWORD_VARIABLE + "\" ]; then\n"
                    + "  ./steamcmd.sh " + login + " \"$" + PASSWORD_VARIABLE + "\"" + run + "\n"
                    + "else\n"
                    + "  ./steamcmd.sh " + login + run + "\n"
                    + "fi\n"
                    + "code=$?\n"
                    + "unset " + PASSWORD_VARIABLE + "\n"
                    + string.Concat(markers.Select(m => DesktopBuilds.SuccessLines(m, values)))
                    + clean
                    + "echo\n"
                    + values.Echo("If it succeeded, set the build live on a branch: " + url);
            }
            else
            {
                body = "cd /d " + values.Q(ToolDirectory) + "\r\n"
                    + "set \"" + PASSWORD_VARIABLE + "=\"\r\n"
                    + "for /f \"tokens=1,* delims==\" %%a in ('findstr /b \"" + key + "=\" " + values.Q(EnvFile.Path) + " 2^>nul') do set \"" + PASSWORD_VARIABLE + "=%%~b\"\r\n"
                    + prepare
                    + values.Echo(what)
                    + values.Echo("SteamCMD may ask a Steam Guard code (the first time on this computer), and the password when it is not in the .env. Its first run updates it: it takes a while.")
                    + "if defined " + PASSWORD_VARIABLE + " (steamcmd.exe " + login + " \"%" + PASSWORD_VARIABLE + "%\"" + run + ") else (steamcmd.exe " + login + run + ")\r\n"
                    + "set \"STEAM_CODE=%errorlevel%\"\r\n"
                    + "set \"" + PASSWORD_VARIABLE + "=\"\r\n"
                    + string.Concat(markers.Select(m => "if \"%STEAM_CODE%\"==\"0\" (type nul > " + values.Q(m) + ")\r\n"))
                    + clean
                    + "echo.\r\n"
                    + values.Echo("If it succeeded, set the build live on a branch: " + url);
            }
            markers.ForEach(DesktopBuilds.ResetMarker);
            if (DesktopBuilds.RunInTerminal("SteamUpload", body, values))
            {
                Debug.Log(what + " sent to a terminal (" + appBuild + "). The step turns green once SteamCMD succeeds.");
            }
        }
        #endregion
    }
}
