using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Launch in Prod of a playable ad: a WebGL setup with "Playable" ticked is built by the Unity Playworks (Luna)
    /// plugin, not by Unity's WebGL build. Its steps are shortcuts to that plugin's window (Settings, Build & upload,
    /// Size breakdown) and Play: the last Build Develop served on this computer and opened in Chrome, with the address
    /// a phone on the same Wi-Fi opens.
    /// The plugin's code is obfuscated: its window is opened by reflection on what stays readable (the static method
    /// taking an EditorTabType, the instance one taking an EditorSectionType), else by its menu; its Build Develop
    /// button is clicked by hand.
    /// Nothing here goes into the playable: this is editor code, and the playable is converted by Luna from the game's
    /// own scripts.
    /// </summary>
    public static partial class LaunchInProd
    {
        private const string LUNA_MENU = "Tools/Unity Playworks Plugin";
        private const string LUNA_WINDOW_TYPE = "Luna.Unity.EditorScripts.Interface.LunaExportWindow";
        private const string LUNA_TAB_TYPE = "Luna.Unity.EditorScripts.Interface.EditorTabs.EditorTabType";
        private const string LUNA_SECTION_TYPE = "Luna.Unity.EditorScripts.Interface.EditorSections.EditorSectionType";
        private const string LUNA_DOWNLOADS_URL = "https://playground.lunalabs.io/downloads";
        private const string LUNA_CREATIVES_URL = "https://playground.lunalabs.io/applications";
        //where Build Develop writes the playable (relative to the project)
        private const string PLAYABLE_DEVELOP_FOLDER = "LunaTemp/stage4/develop";

        /// the current setup is a playable ad (WebGL + Playable ticked)
        public static bool IsPlayableSetup
        {
            get
            {
                MainBuildSetup main = MainBuildSetup.Instance;
                BuildSetupItem current = main == null ? null : main.Current;
                return current != null && current.Playable && EditorUserBuildSettings.activeBuildTarget == BuildTarget.WebGL;
            }
        }

        private static string PlayableFolder => FromProject(PLAYABLE_DEVELOP_FOLDER);
        private static string PlayableIndex => Path.Combine(PlayableFolder, "index.html");
        private static int PlayablePort => Stores.PlayableLocalPort > 0 ? Stores.PlayableLocalPort : 8000;

        private static Type FindType(string fullName)
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType(fullName, false);
                if (type != null)
                {
                    return type;
                }
            }
            return null;
        }

        private static bool LunaInstalled => FindType(LUNA_WINDOW_TYPE) != null;

        private static void DrawPlayable()
        {
            if (!LunaInstalled)
            {
                EditorGUILayout.HelpBox("Playable: the Unity Playworks (Luna) plugin is not in this project. Download it from your Playworks account, unzip it outside the project, then Package Manager > + > Add package from disk > its scripts/package.json.", MessageType.Warning);
                if (GUILayout.Button("Open the Playworks downloads page"))
                {
                    Application.OpenURL(LUNA_DOWNLOADS_URL);
                }
                return;
            }
            GUILayout.Label("Playable ad: built by the Unity Playworks plugin (Luna), not by Unity's Web build.", EditorStyles.wordWrappedMiniLabel);
            bool built = File.Exists(PlayableIndex);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Luna", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                if (StepButton("Settings", "The Unity Playworks window on its Settings (scenes, shadows, batching, ad networks)", false))
                {
                    AfterThisDraw(() => OpenLuna("BasicSettings", "Settings"));
                }
                if (StepButton("Size", "The Unity Playworks window on its Size breakdown (the ad networks cap a playable at 5 MB)", false))
                {
                    AfterThisDraw(() => OpenLuna(null, "Stats"));
                }
                if (StepButton("Creatives", "Your creatives on the Playworks website: upload, preview, the Unity Ads download", false))
                {
                    Application.OpenURL(LUNA_CREATIVES_URL);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Unity", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(PRIMARY_HEIGHT));
                if (StepButton("Build", "Applies the setup (version, icon, scenes), then opens the Unity Playworks window on Build & upload: click its Build Develop (bottom left). It converts the game to JavaScript and writes " + PLAYABLE_DEVELOP_FOLDER, false, true))
                {
                    //Luna does not run Unity's build: the setup is applied here, as Unity's build would
                    AfterThisDraw(() =>
                    {
                        AdditionalActionOnBuild.ApplyBuildSettings(MainBuildSetup.Instance.Current, null);
                        OpenLuna(null, "Develop");
                    });
                }
                using (new EditorGUI.DisabledScope(!built))
                {
                    if (StepButton("Play in Chrome", built ? "Serves the last Build Develop on port " + PlayablePort + " and opens it in Chrome" : "No Build Develop yet", false, true))
                    {
                        AfterThisDraw(PlayPlayable);
                    }
                }
            }

            string phone = LanAddress();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Phone", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                string url = phone == null ? null : "http://" + phone + ":" + PlayablePort + "/";
                if (SelectableLink(url ?? "No network address found", "A phone on the same Wi-Fi opens this address (after Play in Chrome, or Luna's Start server). Click to select, then Cmd+C", "Copy", url != null))
                {
                    EditorGUIUtility.systemCopyBuffer = url;
                }
            }
            if (built)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(50f);
                    GUILayout.Label("→ last Build Develop: " + File.GetLastWriteTime(PlayableIndex).ToString("ddd d MMM HH:mm"), EditorStyles.miniLabel);
                }
            }
        }

        /// runs an action once the inspector has finished drawing: opening a window (or applying a setup) in the middle
        /// of a draw breaks its layout ("EndLayoutGroup: BeginLayoutGroup must be called first"), so the action waits
        /// for the next editor tick and this draw stops here
        private static void AfterThisDraw(Action action)
        {
            EditorApplication.delayCall += () => action();
            GUIUtility.ExitGUI();
        }

        /// the Unity Playworks window, on a tab (EditorTabType) and/or a section (EditorSectionType) when the plugin
        /// still has them, else just open
        private static void OpenLuna(string tab, string section)
        {
            Type window = FindType(LUNA_WINDOW_TYPE);
            try
            {
                Type tabType = FindType(LUNA_TAB_TYPE);
                MethodInfo openOnTab = window == null || tabType == null ? null : window.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .FirstOrDefault(method => method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType == tabType);
                if (openOnTab != null && tab != null && Enum.IsDefined(tabType, tab))
                {
                    openOnTab.Invoke(null, new object[] { Enum.Parse(tabType, tab) });
                }
                else
                {
                    EditorApplication.ExecuteMenuItem(LUNA_MENU);
                }

                Type sectionType = FindType(LUNA_SECTION_TYPE);
                if (window != null && sectionType != null && section != null && Enum.IsDefined(sectionType, section))
                {
                    EditorWindow instance = EditorWindow.GetWindow(window);
                    MethodInfo showSection = window.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                        .FirstOrDefault(method => method.GetParameters().Length == 1 && method.GetParameters()[0].ParameterType == sectionType);
                    showSection?.Invoke(instance, new object[] { Enum.Parse(sectionType, section) });
                }
            }
            catch (Exception exception)
            {
                //a later plugin may have changed: its menu still opens it
                Debug.LogWarning("Launch in Prod: the Unity Playworks window could not be opened on " + (section ?? tab) + " (" + exception.Message + "): opened as is.");
                EditorApplication.ExecuteMenuItem(LUNA_MENU);
            }
        }

        /// the last Build Develop on http://localhost:port (Luna's own server when it runs, else a Python one), in Chrome
        private static void PlayPlayable()
        {
            int port = PlayablePort;
            if (!IsPortUsed(port))
            {
                try
                {
                    ProcessStartInfo start = new ProcessStartInfo(IsWindowsEditor ? "python" : "/usr/bin/env",
                        (IsWindowsEditor ? string.Empty : "python3 ") + "-m http.server " + port + " --bind 0.0.0.0")
                    {
                        WorkingDirectory = PlayableFolder,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                    };
                    Process process = Process.Start(start);
                    //drained so the server never blocks on a full pipe
                    process.OutputDataReceived += (_, __) => { };
                    process.ErrorDataReceived += (_, __) => { };
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    for (int i = 0; i < 30 && !IsPortUsed(port); i++)
                    {
                        System.Threading.Thread.Sleep(100);
                    }
                    Debug.Log("Play playable: " + PlayableFolder + " served on port " + port + " (Python process " + process.Id + ", stop it with: kill " + process.Id + ")");
                }
                catch (Exception exception)
                {
                    EditorUtility.DisplayDialog("Play playable", "No server on the port " + port + " and Python 3 could not start one (" + exception.Message + "): click Start server in the Unity Playworks window, then Play again.", "Ok");
                    return;
                }
            }
            OpenInChrome("http://localhost:" + port + "/");
        }

        /// Chrome when installed (the browser the ad networks and their low-end Android users run), else the default one
        private static void OpenInChrome(string url)
        {
            try
            {
                if (Application.platform == RuntimePlatform.OSXEditor && Directory.Exists("/Applications/Google Chrome.app"))
                {
                    Process.Start("open", "-a \"Google Chrome\" " + url);
                    return;
                }
                if (IsWindowsEditor)
                {
                    Process.Start(new ProcessStartInfo("cmd", "/c start chrome " + url) { CreateNoWindow = true, UseShellExecute = false });
                    return;
                }
            }
            catch (Exception)
            {
                //no Chrome: the default browser below
            }
            Application.OpenURL(url);
        }

        /// the address of this computer on the local network (192.168..., 10..., 172.16-31...), null when offline
        private static string LanAddress()
        {
            try
            {
                foreach (NetworkInterface network in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    foreach (UnicastIPAddressInformation address in network.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork)
                        {
                            continue;
                        }
                        byte[] bytes = address.Address.GetAddressBytes();
                        bool local = bytes[0] == 10 || (bytes[0] == 192 && bytes[1] == 168) || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31);
                        if (local)
                        {
                            return address.Address.ToString();
                        }
                    }
                }
            }
            catch (Exception)
            {
                //no network information on this computer
            }
            return null;
        }
    }
}
