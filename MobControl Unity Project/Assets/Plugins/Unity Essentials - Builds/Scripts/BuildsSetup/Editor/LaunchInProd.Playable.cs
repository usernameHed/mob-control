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
                    if (StepButton("Play in Chrome", built ? "Opens the last Build Develop in Chrome, from the playable's server (port " + PhonePort + ": no cache, reloads itself on a new build)" : "No Build Develop yet", false, true))
                    {
                        AfterThisDraw(PlayPlayable);
                    }
                }
            }

            string phone = LanAddress();
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Phone", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                string url = phone == null ? null : "http://" + phone + ":" + PhonePort + "/";
                if (SelectableLink(url ?? "No network address found", "A phone on the same Wi-Fi opens this address (it can be saved to the home screen: it reloads itself on each new Build Develop). Click to select, then Cmd+C", "Copy", url != null))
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

        /// the port of the playable's own server (Play in Chrome, the phone): next to Luna's Start server, not on it
        private static int PhonePort => PlayablePort + 100;
        private static Process s_phoneServer;

        /// the last Build Develop in Chrome, through the playable's own server
        private static void PlayPlayable()
        {
            if (EnsurePlayableServer(true))
            {
                OpenInChrome("http://localhost:" + PhonePort + "/");
            }
        }

        /// Starts the playable's server when it is not running: it serves the Build Develop folder without any cache,
        /// and its page at / wraps the build so a phone (or a home-screen shortcut, which iOS restores instead of
        /// reloading) always shows the newest one: it reloads when it comes back to the screen and a newer build
        /// exists, and shows an Update button meanwhile. True when the server answers
        public static bool EnsurePlayableServer(bool showErrors)
        {
            int port = PhonePort;
            string served = LocalServerFolder(port);
            if (served != null && served != "another program")
            {
                return true;
            }
            if (served == "another program")
            {
                if (showErrors)
                {
                    EditorUtility.DisplayDialog("Play playable", "The port " + port + " is used by another program: free it, or change Playable Local Port in Launch in Prod > Settings (the server uses that port + 100).", "Ok");
                }
                return false;
            }
            try
            {
                string script = Path.Combine(ProjectDirectory, "Temp", "PlayableServer.py");
                Directory.CreateDirectory(Path.GetDirectoryName(script));
                File.WriteAllText(script, PLAYABLE_SERVER_SCRIPT);
                ProcessStartInfo start = new ProcessStartInfo(IsWindowsEditor ? "python" : "/usr/bin/env",
                    (IsWindowsEditor ? string.Empty : "python3 ") + Quote(script) + " " + Quote(PlayableFolder) + " " + port)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                s_phoneServer = Process.Start(start);
                //drained so the server never blocks on a full pipe
                s_phoneServer.OutputDataReceived += (_, __) => { };
                s_phoneServer.ErrorDataReceived += (_, __) => { };
                s_phoneServer.BeginOutputReadLine();
                s_phoneServer.BeginErrorReadLine();
                for (int i = 0; i < 30 && !IsPortUsed(port); i++)
                {
                    System.Threading.Thread.Sleep(100);
                }
                Debug.Log("Playable server: " + PlayableFolder + " on port " + port + " (Python process " + s_phoneServer.Id + ")");
                return true;
            }
            catch (Exception exception)
            {
                if (showErrors)
                {
                    EditorUtility.DisplayDialog("Play playable", "The playable's server could not start (Python 3 needed): " + exception.Message, "Ok");
                }
                return false;
            }
        }

        /// whether the server started by this editor still runs (cheap: no network probe)
        internal static bool PlayableServerRunning => s_phoneServer != null && !s_phoneServer.HasExited;

        internal static bool PlayableBuilt => File.Exists(PlayableIndex);

        //the playable's server: the build folder without cache, / = a page that keeps the newest build on screen,
        ///__build = the time of the build, and the probe of Play's local server (so it is found and stopped the same way)
        private const string PLAYABLE_SERVER_SCRIPT =
@"import http.server, json, os, socketserver, sys, threading
folder, port = os.path.abspath(sys.argv[1]), int(sys.argv[2])
PROBE = '/__kugle_local_server'

def build_time():
    try:
        return os.path.getmtime(os.path.join(folder, 'index.html'))
    except OSError:
        return 0

PAGE = '''<!DOCTYPE html><html><head><meta charset='utf-8'>
<meta name='viewport' content='width=device-width,initial-scale=1,maximum-scale=1,user-scalable=no,viewport-fit=cover'>
<meta name='apple-mobile-web-app-capable' content='yes'><meta name='mobile-web-app-capable' content='yes'>
<title>Playable (dev)</title>
<style>html,body{margin:0;height:100%;background:#000;overflow:hidden}iframe{border:0;width:100%;height:100%;display:block}
#update{position:fixed;left:50%;bottom:24px;transform:translateX(-50%);display:none;padding:12px 22px;border:0;border-radius:24px;
background:#1f6feb;color:#fff;font:600 16px -apple-system,system-ui,sans-serif;box-shadow:0 4px 16px rgba(0,0,0,.4)}</style></head>
<body><iframe id='game' src='/index.html?v=__BUILD__' allow='autoplay; fullscreen'></iframe>
<button id='update'>New build: tap to update</button>
<script>
var loaded = __BUILD__;
var button = document.getElementById('update');
function reload() { location.replace('/?t=' + Date.now()); }
function check(reloadIfNewer) {
  fetch('/__build', { cache: 'no-store' }).then(function (r) { return r.json(); }).then(function (b) {
    if (b.time > loaded) { if (reloadIfNewer) { reload(); } else { button.style.display = 'block'; } }
  }).catch(function () {});
}
button.onclick = reload;
// a home-screen app is restored, not reloaded: check when it comes back, and every few seconds while on screen
document.addEventListener('visibilitychange', function () { if (!document.hidden) { check(true); } });
window.addEventListener('pageshow', function () { check(true); });
setInterval(function () { if (!document.hidden) { check(false); } }, 4000);
</script></body></html>'''

class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=folder, **kwargs)
    def end_headers(self):
        self.send_header('Cache-Control', 'no-store, no-cache, must-revalidate, max-age=0')
        self.send_header('Pragma', 'no-cache')
        self.send_header('Expires', '0')
        super().end_headers()
    def send_text(self, text, kind):
        data = text.encode('utf-8')
        self.send_response(200)
        self.send_header('Content-Type', kind)
        self.send_header('Content-Length', str(len(data)))
        self.end_headers()
        self.wfile.write(data)
    def do_GET(self):
        path = self.path.split('?')[0]
        if path == PROBE:
            return self.send_text(folder, 'text/plain; charset=utf-8')
        if path == PROBE + '/stop':
            self.send_text('stopping', 'text/plain; charset=utf-8')
            threading.Thread(target=self.server.shutdown).start()
            return
        if path == '/__build':
            return self.send_text(json.dumps({'time': build_time()}), 'application/json')
        if path == '/' or path == '':
            return self.send_text(PAGE.replace('__BUILD__', repr(build_time())), 'text/html; charset=utf-8')
        return super().do_GET()
    def log_message(self, *args):
        pass

class Server(socketserver.ThreadingMixIn, http.server.HTTPServer):
    daemon_threads = True
    allow_reuse_address = True

Server(('0.0.0.0', port), Handler).serve_forever()
";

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

    /// <summary>
    /// Keeps the playable's server running while the current setup is a playable and a Build Develop exists, so the
    /// phone's address (and its home-screen shortcut) works without pressing Play first. Checks every 5 seconds,
    /// without touching the network while the server it started is still alive.
    /// </summary>
    [InitializeOnLoad]
    internal static class PlayableServerKeeper
    {
        private static double s_nextCheck;

        static PlayableServerKeeper()
        {
            //a batch run (build, test) must not leave a server behind
            if (!Application.isBatchMode)
            {
                EditorApplication.update += Tick;
            }
        }

        private static void Tick()
        {
            if (EditorApplication.timeSinceStartup < s_nextCheck)
            {
                return;
            }
            s_nextCheck = EditorApplication.timeSinceStartup + 5.0;
            if (LaunchInProd.PlayableServerRunning || !LaunchInProd.IsPlayableSetup || !LaunchInProd.PlayableBuilt)
            {
                return;
            }
            LaunchInProd.EnsurePlayableServer(false);
        }
    }
}
