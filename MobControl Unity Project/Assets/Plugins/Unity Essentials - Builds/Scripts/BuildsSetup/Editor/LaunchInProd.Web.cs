using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Launch in Prod on WebGL: the build goes to the prod or the dev folder (Settings > Web Prod / Dev Folder, dev for a
    /// setup whose name has "DEV"), Play opens it (local server, or the deployed dev / prod url), Deploy sends it to the
    /// web host with the deploy script of Settings (any script: Node, Python, bash, PowerShell, cmd: LaunchInProd.ScriptRunner.cs).
    /// Also: the WebGL template of the plugin (WebGLTemplate/UnityEssentialsFullScreen, a plain folder of the plugin: its
    /// index.html is only a text asset there) installed in Assets/WebGLTemplates, the recommended web settings, and
    /// build-info.json written next to index.html after each WebGL build (setup, dev or prod, version, date, git commit:
    /// the web host serves it without cache).
    /// The local servers (Play > Local, the playable's) listen on this computer only, answer the probe and the stop of
    /// the tool only with the token of this editor session, and stop by themselves when the editor quits.
    /// And Play of the Windows / macOS builds and of the Android .apk.
    /// </summary>
    public static partial class LaunchInProd
    {
        public const string WEB_TEMPLATE_NAME = "UnityEssentialsFullScreen";
        private const string WEB_TEMPLATE_SETTING = "PROJECT:" + WEB_TEMPLATE_NAME;
        //the folder of the template in the plugin (a plain folder: a folder ending with ~ is left out of a .unitypackage)
        private const string WEB_TEMPLATE_PLUGIN_FOLDER = "WebGLTemplate";
        public const string WEB_BUILD_INFO_FILE = "build-info.json";
        //the path the local servers of the tool answer (to the tool only) with the folder they serve; /stop stops them
        private const string LOCAL_SERVER_PROBE = "__unityessentials_local_server";
        //the header that carries the token of this editor session to the local servers
        private const string LOCAL_SERVER_TOKEN_HEADER = "X-Server-Token";
        //what LocalServerFolder says when the port is used by a program that is not a server of this editor
        private const string ANOTHER_PROGRAM = "another program";

        /// the probe path of the local servers (the owner's server may have its own)
        private static string LocalServerProbe
        {
            get
            {
                string probe = LOCAL_SERVER_PROBE;
                OwnerLocalServerProbe(ref probe);
                return probe;
            }
        }

        /// a random token of this editor session (kept over the domain reloads): the local servers started by this
        /// editor answer the probe and the stop only with it, so no web page and no other computer can stop them or read
        /// the folder they serve
        private static string ServerToken
        {
            get
            {
                string token = SessionState.GetString("LaunchInProd.ServerToken", string.Empty);
                if (token.Length == 0)
                {
                    token = Guid.NewGuid().ToString("N");
                    SessionState.SetString("LaunchInProd.ServerToken", token);
                }
                return token;
            }
        }

        #region folders and urls
        public static string WebFolder(bool dev) => FromProject(dev ? Stores.WebDevFolder : Stores.WebProdFolder);
        public static bool WebBuilt(bool dev) => CachedFileExists(Path.Combine(WebFolder(dev), "index.html"));
        private static string WebPrefix(bool dev) => Stores.WebGameName + (dev ? "-dev" : string.Empty);
        private static int WebLocalPort(bool dev) => Stores.WebLocalPort + (dev ? 1 : 0);

        /// the deployed url of the build (null: game name or url not set)
        public static string WebUrlOf(bool dev)
        {
            if (string.IsNullOrEmpty(Stores.WebGameName) || string.IsNullOrEmpty(Stores.WebUrl))
            {
                return null;
            }
            return Link(Stores.WebUrl.Replace("{Prefix}", WebPrefix(dev)));
        }

        /// makes the WebGL build go to the prod or the dev folder: Build builds there
        public static void UseWebFolder(bool dev)
        {
            SetUseDev(BuildTarget.WebGL, dev);
            string folder = WebFolder(dev);
            if (EditorUserBuildSettings.GetBuildLocation(BuildTarget.WebGL) != folder)
            {
                EditorUserBuildSettings.SetBuildLocation(BuildTarget.WebGL, folder);
            }
        }
        #endregion

        #region box
        /// a "Switch to <platform>" button for each other platform ticked in the current setup (ex: Web while the editor
        /// is on macOS): its own steps (Web: Build / Play / Deploy) show once the editor is on it. Asks first: the
        /// assets are imported again for that platform
        private static void DrawSwitchToOtherPlatforms()
        {
            MainBuildSetup main = MainBuildSetup.Instance;
            BuildSetupItem setup = main == null ? null : main.Current;
            if (setup == null)
            {
                return;
            }
            BuildSetupItemGUI.Platform current = BuildSetupItemGUI.CurrentPlatform();
            System.Collections.Generic.List<BuildSetupItemGUI.Platform> others = BuildSetupItemGUI.PlatformsOf(setup).FindAll(p => !BuildSetupItemGUI.IsSame(p, current));
            if (others.Count == 0)
            {
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Switch", "Other platforms of " + setup.SetupName + ": their steps show once the editor is on them"), s_stepStyle, GUILayout.Width(46f), GUILayout.Height(20f));
                foreach (BuildSetupItemGUI.Platform platform in others)
                {
                    string name = BuildSetupItemGUI.PlatformName(platform.Target, platform.IsServer);
                    bool installed = BuildSetupItemGUI.IsInstalled(platform);
                    using (new EditorGUI.DisabledScope(!installed))
                    {
                        GUIContent content = new GUIContent("Switch to " + name, BuildSetupItemGUI.PlatformIcon(platform.Target, platform.IsServer),
                            installed ? "Switches the editor to " + name + " (asks first: the assets are imported again, it can take a while)" : name + ": module not installed in this editor (Unity Hub > Installs > Add modules)");
                        if (GUILayout.Button(content, EditorStyles.miniButton, GUILayout.Height(20f)))
                        {
                            BuildSetupItemGUI.Platform chosen = platform;
                            EditorApplication.delayCall += () =>
                            {
                                if (EditorUtility.DisplayDialog("Switch project", "Switch the project to " + name + "?\nThe assets are imported again for this platform: it can take a while.", "Switch", "Cancel")
                                    && !BuildSetupItemGUI.SwitchTo(chosen))
                                {
                                    Debug.LogError("The project could not be switched to " + name + ".");
                                }
                            };
                        }
                    }
                }
            }
        }

        private static void DrawWeb()
        {
            //the build location is set when Build is pressed (BuildWeb), not by drawing the box
            if (Event.current.type == EventType.Layout)
            {
                OwnerOnDrawWeb();
            }
            DrawWebTemplate();
            if (string.IsNullOrEmpty(Stores.WebGameName) || string.IsNullOrEmpty(Stores.WebDeployScript))
            {
                EditorGUILayout.HelpBox("To deploy the web build: fill Web Game Name (the folder in the url, ex: my-game) and Web Deploy Script (ex: Tools/deploy.mjs, deploy.py, deploy.sh, deploy.ps1) in Settings below. Build and Play > Local work without them.", MessageType.Info);
            }
            DrawWebMode("Prod", false);
            DrawWebMode("Dev", true);
            MainBuildSetup current = MainBuildSetup.Instance;
            if (current != null && current.Current != null)
            {
                DrawWebOptimization(current.Current);
            }
            bool dev = UseDev(BuildTarget.WebGL);
            bool built = WebBuilt(dev);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Unity", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(PRIMARY_HEIGHT));
                if (StepButton("Build", "Build of the current setup in the " + (dev ? "dev" : "prod") + " folder: " + WebFolder(dev) + "\n(its Build/ folder is emptied first: the files named after their hash would pile up)", built && IsBuilt, true))
                {
                    BuildWeb(dev);
                }
                if (StepButton("Play ▾", "Local: serves the " + (dev ? "dev" : "prod") + " build on this computer (localhost)\nDev / Prod: opens the deployed build", false, true))
                {
                    ShowWebPlayMenu(dev);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Web", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                string problem = DeployProblem(dev);
                using (new EditorGUI.DisabledScope(problem != null))
                {
                    string tooltip = problem ?? "Sends " + WebFolder(dev) + (WebUrlOf(dev) is string target ? " to " + target : string.Empty) + " with " + WebDeployScriptPath + " (its lines in the Console)" + (WebUrlOf(dev) != null ? ", then opens it" : string.Empty);
                    if (StepButton("Deploy " + (dev ? "dev" : "prod"), tooltip, IsDone("Deploy")))
                    {
                        DeployWeb(dev);
                    }
                }
            }
            DrawDeployProgress();
            DrawDeploySetup();

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Url", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                string url = WebUrlOf(dev);
                if (SelectableLink(url ?? "Url of the web build (Web Game Name or Web Url not filled: Settings)", "The deployed " + (dev ? "dev" : "prod") + " build. Click to select, then Cmd+C", "Open it", url != null))
                {
                    Application.OpenURL(url);
                }
            }
            if (Cached("buildinfo|" + WebFolder(dev), 3.0, () => WebReadBuildInfo(WebFolder(dev))) is string info)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(50f);
                    GUILayout.Label(new GUIContent("→ " + info, WEB_BUILD_INFO_FILE + " of the build"), new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip }, GUILayout.MinWidth(10f));
                }
            }
        }

        /// one mode: a radio to build it, then the path of its folder (selectable, ↗ shows it in the Finder)
        private static void DrawWebMode(string name, bool dev)
        {
            string folder = WebFolder(dev);
            bool built = WebBuilt(dev);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Toggle(UseDev(BuildTarget.WebGL) == dev, new GUIContent(name, dev ? "Build makes a dev build (deployed to the -dev url)" : "Build makes the build of prod"), EditorStyles.radioButton, GUILayout.Width(52f)) && UseDev(BuildTarget.WebGL) != dev)
                {
                    UseWebFolder(dev);
                }
                if (!built)
                {
                    GUILayout.Label(new GUIContent("(not built yet)", "Set in Settings > Web " + name + " Folder"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false), GUILayout.Height(18f));
                }
                if (SelectableLink(folder, "Click to select, then Cmd+C", "Show in the Finder", Cached("dir|" + folder, 2.0, () => Directory.Exists(folder))))
                {
                    EditorUtility.RevealInFinder(built ? Path.Combine(folder, "index.html") : folder);
                }
            }
        }

        /// the template of the page: installed (and up to date) and selected in the Player Settings, else a button
        private static void DrawWebTemplate()
        {
            bool upToDate = Cached("template", 10.0, WebTemplateUpToDate);
            bool selected = PlayerSettings.WebGL.template == WEB_TEMPLATE_SETTING;
            string differences = Cached("websettings", 2.0, () => WebSettingsRecommended(out string different) ? null : different);
            bool settings = differences == null;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Page", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                string tooltip = "Copies the WebGL template of the plugin (full screen canvas, spinner and loading bar, optional Start screen that unlocks the sound, error banner) into Assets/WebGLTemplates/"
                    + WEB_TEMPLATE_NAME + " and selects it in the Player Settings. Only index.html is replaced: TemplateData (Theme.css, Background.png, Logo.png) stays the game's"
                    + (upToDate ? string.Empty : "\nThe installed copy is missing or older than the plugin's");
                if (StepButton(upToDate ? "Template" : "Install template", tooltip, upToDate && selected))
                {
                    InstallWebTemplate();
                }
                if (StepButton("Web settings", "Recommended Player Settings of WebGL: Gzip with decompression fallback, file names as hashes, no threads, WebGL 2 first (WebGPU kept after it when it is in the list), data caching, memory growth up to 2 GB"
                        + (settings ? string.Empty : "\nDifferent now: " + differences), settings))
                {
                    ApplyRecommendedWebSettings();
                }
            }
        }
        #endregion

        #region template and settings
        /// the folder of the plugin (Unity Essentials - Builds), found by the path of this script (looked up again only
        /// after an import: the plugin may have been moved)
        private static string PluginDirectory => Cached("plugin", double.MaxValue, () =>
        {
            string script = AssetDatabase.FindAssets("LaunchInProd t:MonoScript").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => p.EndsWith("/LaunchInProd.cs"));
            if (script == null)
            {
                return null;
            }
            //…/Unity Essentials - Builds/Scripts/BuildsSetup/Editor/LaunchInProd.cs
            return Path.GetFullPath(Path.Combine(ProjectDirectory, Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(script))))));
        });

        private static string WebTemplateSource => PluginDirectory == null ? null : Path.Combine(PluginDirectory, WEB_TEMPLATE_PLUGIN_FOLDER, WEB_TEMPLATE_NAME);

        /// a file of the template folder of the plugin, not a part of the template (the .meta of Unity, the Finder's .DS_Store)
        private static bool IsTemplateExtra(string file) => Path.GetFileName(file) == ".DS_Store" || file.EndsWith(".meta", StringComparison.OrdinalIgnoreCase);
        private static string WebTemplateDestination => Path.Combine(Application.dataPath, "WebGLTemplates", WEB_TEMPLATE_NAME);

        /// the files of the template that Install replaces: the others (TemplateData/Theme.css, and the Background.png /
        /// Logo.png that a game adds) are the game's, only copied when missing
        private static bool IsWebTemplatePage(string relativePath) => relativePath == "index.html";

        /// every file of the template of the plugin is in Assets/WebGLTemplates, the page the same
        private static bool WebTemplateUpToDate()
        {
            string source = WebTemplateSource;
            if (source == null || !Directory.Exists(source))
            {
                return false;
            }
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                if (IsTemplateExtra(file))
                {
                    continue;
                }
                string relative = Path.GetRelativePath(source, file);
                string copy = Path.Combine(WebTemplateDestination, relative);
                if (!File.Exists(copy) || (IsWebTemplatePage(relative) && !File.ReadAllBytes(copy).SequenceEqual(File.ReadAllBytes(file))))
                {
                    return false;
                }
            }
            return true;
        }

        /// copies the template of the plugin into Assets/WebGLTemplates and selects it
        public static void InstallWebTemplate()
        {
            string source = WebTemplateSource;
            if (source == null || !Directory.Exists(source))
            {
                EditorUtility.DisplayDialog("Install template", "The template of the plugin is not found: " + source, "Ok");
                return;
            }
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                if (IsTemplateExtra(file))
                {
                    continue;
                }
                string relative = Path.GetRelativePath(source, file);
                string copy = Path.Combine(WebTemplateDestination, relative);
                //the theme and the images of the game stay: only the page is replaced
                if (File.Exists(copy) && !IsWebTemplatePage(relative))
                {
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(copy));
                File.Copy(file, copy, true);
            }
            AssetDatabase.Refresh();
            PlayerSettings.WebGL.template = WEB_TEMPLATE_SETTING;
            AssetDatabase.SaveAssets();
            ClearCache();
            Debug.Log("WebGL template " + WEB_TEMPLATE_NAME + " installed in " + WebTemplateDestination + " and selected");
        }

        /// the Player Settings of WebGL are the recommended ones (differences: what is not)
        private static bool WebSettingsRecommended(out string differences)
        {
            StringBuilder different = new StringBuilder();
            void Check(bool ok, string name)
            {
                if (!ok)
                {
                    different.Append(different.Length == 0 ? string.Empty : ", ").Append(name);
                }
            }
            Check(PlayerSettings.WebGL.compressionFormat == WebGLCompressionFormat.Gzip, "compression");
            Check(PlayerSettings.WebGL.decompressionFallback, "decompression fallback");
            Check(PlayerSettings.WebGL.nameFilesAsHashes, "file names as hashes");
            Check(!PlayerSettings.WebGL.threadsSupport, "threads");
            Check(PlayerSettings.WebGL.dataCaching, "data caching");
            Check(PlayerSettings.WebGL.memoryGrowthMode == WebGLMemoryGrowthMode.Geometric && PlayerSettings.WebGL.maximumMemorySize >= 2048, "memory growth");
            GraphicsDeviceType[] apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL);
            Check(apis.Length > 0 && apis[0] == GraphicsDeviceType.OpenGLES3, "WebGL 2");
            differences = different.ToString();
            return different.Length == 0;
        }

        /// Gzip with decompression fallback (the page works even when the host does not send Content-Encoding: the
        /// files are .unityweb; a host that sends it loads faster), names as hashes (cached forever by the host), no
        /// threads (no special headers needed), WebGL 2 first (WebGPU stays after it when the project has it), data
        /// caching (IndexedDB), memory growing up to 2 GB
        public static void ApplyRecommendedWebSettings()
        {
            GraphicsDeviceType[] before = PlayerSettings.GetGraphicsAPIs(BuildTarget.WebGL);
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.nameFilesAsHashes = true;
            PlayerSettings.WebGL.threadsSupport = false;
            PlayerSettings.WebGL.dataCaching = true;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.WebGL.maximumMemorySize = 2048;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            //WebGPU (6000.x) is kept, after WebGL 2: the browsers without it still get WebGL 2
            GraphicsDeviceType[] apis = before.Contains(GraphicsDeviceType.WebGPU)
                ? new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.WebGPU }
                : new[] { GraphicsDeviceType.OpenGLES3 };
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, apis);
            AssetDatabase.SaveAssets();
            ClearCache();
            Debug.Log("WebGL: recommended Player Settings applied");
        }
        #endregion

        #region build
        /// builds the current setup in the prod / dev folder, after emptying its Build/ folder
        private static void BuildWeb(bool dev)
        {
            UseWebFolder(dev);
            string folder = WebFolder(dev);
            string files = Path.Combine(folder, "Build");
            //only a folder made by a WebGL build (next to its index.html) is emptied
            if (Directory.Exists(files) && File.Exists(Path.Combine(folder, "index.html")))
            {
                Directory.Delete(files, true);
            }
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main != null && main.Current != null)
            {
                ApplyWebOptimization(main.Current);
            }
            BuildPlayer(false);
        }

        /// <summary>
        /// WebGL build of a setup from the command line (editor closed), in its prod / dev folder (dev: name with "DEV"):
        /// Unity -batchmode -quit -projectPath "…" -buildTarget WebGL -executeMethod UnityEssentials.BuildSetup.LaunchInProd.BuildWebFromCommandLine -buildSetup GAME_DEV [-buildDevelopment]
        /// -buildDevelopment: Development Build (Add logs). The current setup of the MainBuildSetup is left as it was.
        /// Exit code 1 when the build fails (never call it from an open
        /// editor: it quits; BuildWebSetup instead).
        /// </summary>
        public static void BuildWebFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            int setupArg = Array.IndexOf(args, "-buildSetup");
            string setupName = setupArg >= 0 && setupArg + 1 < args.Length ? args[setupArg + 1] : null;
            bool development = args.Contains("-buildDevelopment");
            //the older names of the flags (owner)
            OwnerCommandLine(args, ref setupName, ref development);
            if (!BuildWebSetup(setupName, development))
            {
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// WebGL build of a setup (found by its name) in its prod / dev folder (dev: name with "DEV"), the editor switched
        /// to WebGL first when needed. The current setup and Add logs are left as they were. True when the build succeeded.
        /// From an open editor, call it on a delayCall (a build takes minutes).
        /// </summary>
        public static bool BuildWebSetup(string setupName, bool development)
        {
            MainBuildSetup main = MainBuildSetup.Instance;
            int index = main == null || setupName == null ? -1 : main.BuildsSetups.FindIndex(s => s != null && s.SetupName == setupName);
            if (index < 0)
            {
                Debug.LogError("BuildWebSetup: setup '" + setupName + "' not found in the MainBuildSetup");
                return false;
            }
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
            }
            int previousIndex = main.CurrentIndex;
            bool previousDevelopment = EditorUserBuildSettings.development;
            BuildSetupItem setup = main.BuildsSetups[index];
            bool dev = setupName.ToUpperInvariant().Contains("DEV");
            try
            {
                main.CurrentIndex = index;
                EditorUserBuildSettings.development = development;
                UseWebFolder(dev);
                string folder = WebFolder(dev);
                string files = Path.Combine(folder, "Build");
                if (Directory.Exists(files) && File.Exists(Path.Combine(folder, "index.html")))
                {
                    Directory.Delete(files, true);
                }
                BuildPlayerOptions options = new BuildPlayerOptions
                {
                    scenes = setup.GetScenesPaths(),
                    locationPathName = folder,
                    target = BuildTarget.WebGL,
                    targetGroup = BuildTargetGroup.WebGL,
                    options = development ? BuildOptions.Development : BuildOptions.None,
                };
                ApplyWebOptimization(setup);
                Debug.Log("BuildWebSetup: " + setupName + " -> " + folder + (development ? " (Development Build)" : string.Empty) + ", " + WebOptimizationLabel(ResolveWebOptimization(setup)));
                //selectedBuildTargetGroup = WebGL during the build (URP strips the WebGL decal variants on Standalone)
                UnityEditor.Build.Reporting.BuildReport report = BuildWithSelectedGroup(options);
                Debug.Log("BuildWebSetup: " + report.summary.result + ", " + report.summary.totalErrors + " error(s), " + (report.summary.totalSize / (1024 * 1024)) + " MB, " + report.summary.totalTime);
                return report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded;
            }
            finally
            {
                main.CurrentIndex = previousIndex;
                EditorUserBuildSettings.development = previousDevelopment;
            }
        }

        /// after a WebGL build (post-process): build-info.json next to index.html
        public static void WriteWebBuildInfo(string outputPath)
        {
            //once the build is over, the inspector shows the Main Build Setup again (Play / Deploy are there)
            EditorApplication.delayCall += () =>
            {
                if (MainBuildSetup.Instance != null)
                {
                    Selection.activeObject = MainBuildSetup.Instance;
                }
            };
            if (string.IsNullOrEmpty(outputPath) || !Directory.Exists(outputPath))
            {
                return;
            }
            try
            {
                BuildSetupItem current = MainBuildSetup.Instance == null ? null : MainBuildSetup.Instance.Current;
                string setup = current != null ? current.SetupName ?? string.Empty : string.Empty;
                bool devFolder = Path.GetFullPath(outputPath).TrimEnd('/', '\\') == WebFolder(true).TrimEnd('/', '\\');
                bool devSetup = setup.ToUpperInvariant().Contains("DEV");
                string json = "{\n"
                    + "  \"product\": " + JsonString(PlayerSettings.productName) + ",\n"
                    + "  \"version\": " + JsonString(PlayerSettings.bundleVersion) + ",\n"
                    + "  \"setup\": " + JsonString(setup) + ",\n"
                    + "  \"dev\": " + (devSetup || devFolder ? "true" : "false") + ",\n"
                    + "  \"developmentBuild\": " + (EditorUserBuildSettings.development ? "true" : "false") + ",\n"
                    + "  \"date\": " + JsonString(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ")) + ",\n"
                    + "  \"commit\": " + JsonString(GitCommit()) + ",\n"
                    + "  \"unity\": " + JsonString(Application.unityVersion) + "\n"
                    + "}\n";
                File.WriteAllText(Path.Combine(outputPath, WEB_BUILD_INFO_FILE), json);
                ClearCache();
                Debug.Log(WEB_BUILD_INFO_FILE + " written in " + outputPath);
            }
            catch (Exception exception)
            {
                Debug.LogWarning(WEB_BUILD_INFO_FILE + " not written: " + exception.Message);
            }
        }

        private static string JsonString(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", " ") + "\"";
        }

        /// short hash of the commit of the project, "-dirty" when files are changed (empty: no git)
        private static string GitCommit()
        {
            try
            {
                ProcessStartInfo start = new ProcessStartInfo("git", "describe --always --dirty")
                {
                    WorkingDirectory = ProjectDirectory,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                };
                using (Process process = Process.Start(start))
                {
                    string output = process.StandardOutput.ReadToEnd().Trim();
                    return process.WaitForExit(10000) && process.ExitCode == 0 ? output : string.Empty;
                }
            }
            catch (Exception)
            {
                return string.Empty;
            }
        }

        /// the build-info.json of a build, in one line (null: none)
        private static string WebReadBuildInfo(string folder)
        {
            WebBuildInfo info = WebBuildInfo.Read(folder);
            if (info == null)
            {
                return null;
            }
            return (info.dev ? "DEV" : "prod") + (info.developmentBuild ? " (Development Build)" : string.Empty) + "  ·  " + info.setup + "  ·  " + info.version
                + "  ·  " + info.date + (string.IsNullOrEmpty(info.commit) ? string.Empty : "  ·  " + info.commit);
        }

        [Serializable]
        private class WebBuildInfo
        {
            public string product;
            public string version;
            public string setup;
            public bool dev;
            public bool developmentBuild;
            public string date;
            public string commit;

            public static WebBuildInfo Read(string folder)
            {
                string path = Path.Combine(folder, WEB_BUILD_INFO_FILE);
                if (!File.Exists(path))
                {
                    return null;
                }
                try
                {
                    return JsonUtility.FromJson<WebBuildInfo>(File.ReadAllText(path));
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }
        #endregion

        #region play
        private static void ShowWebPlayMenu(bool dev)
        {
            GenericMenu menu = new GenericMenu();
            //every local build that exists can be played, the one of the current mode first
            foreach (bool localDev in new[] { dev, !dev })
            {
                bool isDev = localDev;
                GUIContent local = new GUIContent(MenuText("Local " + (isDev ? "dev" : "prod") + " build   http://localhost:" + WebLocalPort(isDev) + "/"));
                if (WebBuilt(isDev))
                {
                    menu.AddItem(local, false, () => PlayWebLocal(isDev));
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent(local.text + "   (not built yet)"));
                }
            }
            menu.AddSeparator(string.Empty);
            foreach (bool deployed in new[] { true, false })
            {
                string url = WebUrlOf(deployed);
                GUIContent item = new GUIContent(MenuText("Online " + (deployed ? "dev" : "prod") + "   " + (url ?? "(Web Game Name or Web Url not filled: Settings)")));
                if (url != null)
                {
                    menu.AddItem(item, false, () => Application.OpenURL(url));
                }
                else
                {
                    menu.AddDisabledItem(item);
                }
            }
            menu.ShowAsContext();
        }

        /// the network errors a deploy script prints when the upload did not reach the host (not a login problem)
        private static bool DeployLineIsNetworkError(string line)
        {
            return line.Contains("timed out") || line.Contains("fetch failed") || line.Contains("ECONNRESET")
                || line.Contains("ETIMEDOUT") || line.Contains("network connectivity") || line.Contains("socket hang up")
                || line.Contains("EPIPE") || line.Contains("ENOTFOUND") || line.Contains("EAI_AGAIN") || line.Contains("TimeoutError")
                || line.Contains("RequestTimeout");
        }

        /// a "/" in the text of a GenericMenu item makes a submenu: the slashes of the urls are shown with a look-alike
        private static string MenuText(string text) => text.Replace('/', '∕');

        /// <summary>
        /// Serves the build on 127.0.0.1 (prod: the port of Settings, dev: the next one) and opens it in the browser.
        /// The server is a small Python script (python3; on Windows the py launcher, else python), started in the
        /// background: a process of its own, it survives the recompiles and the domain reloads of the editor (an
        /// HttpListener of the editor would stop at each one), stops by itself when the editor quits, and the next Play
        /// finds it again (it answers the probe, with the token of this editor session, with the folder it serves). It
        /// sends the Content-Type of .wasm / .js / .data and the Content-Encoding of the compressed files (.gz, .br, and
        /// .unityweb when the browser accepts it), without cache. A server of another build on the port is stopped first.
        /// Nothing here waits on the main thread: the probes and the start run in the background.
        /// </summary>
        public static void PlayWebLocal(bool dev)
        {
            string folder = WebFolder(dev);
            int port = WebLocalPort(dev);
            string url = "http://localhost:" + port + "/";
            if (!File.Exists(Path.Combine(folder, "index.html")))
            {
                EditorUtility.DisplayDialog("Play local", "No " + (dev ? "dev" : "prod") + " build in " + folder + ": Build first.", "Ok");
                return;
            }
            string token = ServerToken;
            string probe = LocalServerProbe;
            RunInBackground(() => LocalServerFolder(port, token, probe), served =>
            {
                if (served != null && served != ANOTHER_PROGRAM && string.Equals(Path.GetFullPath(served).TrimEnd('/', '\\'), folder.TrimEnd('/', '\\'),
                        IsWindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    Application.OpenURL(url);
                    return;
                }
                if (served == null)
                {
                    StartWebLocalServer(folder, port, url);
                    return;
                }
                RunInBackground(() => StopLocalServer(port, token, probe), stopped =>
                {
                    if (!stopped)
                    {
                        EditorUtility.DisplayDialog("Play local", "The port " + port + " is used by " + served + ": free it (or change Web Local Port in Settings), then Play again.", "Ok");
                        return;
                    }
                    StartWebLocalServer(folder, port, url);
                });
            });
        }

        /// starts the server of Play > Local (the owner's Node server when there is one, else the Python one)
        private static void StartWebLocalServer(string folder, int port, string url)
        {
            string server = null;
            OwnerLocalServer(ref server);
            if (server != null && NodePath == null && NodeSearching)
            {
                //Node is still being looked for (in the background): start once it is known
                RunInBackground(() =>
                {
                    System.Threading.Thread.Sleep(200);
                    return true;
                }, _ => StartWebLocalServer(folder, port, url));
                return;
            }
            if (server != null && NodePath != null)
            {
                PlayWebLocalWithNode(server, folder, port, url);
                return;
            }
            try
            {
                string script = Path.Combine(ProjectDirectory, "Temp", "UnityEssentialsLocalServer.py");
                Directory.CreateDirectory(Path.GetDirectoryName(script));
                File.WriteAllText(script, LOCAL_SERVER_SCRIPT);
                string python = PythonCommand(out string prefix);
                ProcessStartInfo start = new ProcessStartInfo(python, prefix + Quote(script) + " " + Quote(folder) + " " + port + " " + Quote(LocalServerProbe) + " " + Process.GetCurrentProcess().Id)
                {
                    WorkingDirectory = folder,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                //the token goes through the environment: not visible in the list of processes
                start.EnvironmentVariables["UE_SERVER_TOKEN"] = ServerToken;
                Process process = Process.Start(start);
                //the output is not read: drained so the server never blocks on a full pipe
                process.OutputDataReceived += (_, __) => { };
                process.ErrorDataReceived += (_, __) => { };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                Debug.Log("Play local: " + folder + " served on " + url + " (Python process " + process.Id + ", stopped when the editor quits)");
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("Play local", "The local server could not start: " + exception.Message + "\n\nIt needs Python 3: " + PYTHON_DOWNLOAD_URL, "Ok");
            }
        }

        /// the owner's server script started with Node, then the page opened once it answers (waited in the background)
        private static void PlayWebLocalWithNode(string server, string folder, int port, string url)
        {
            Process process;
            StringBuilder errors = new StringBuilder();
            try
            {
                process = Process.Start(NodeTool(NodePath, Quote(server) + " " + Quote(folder) + " " + port, folder));
                //the output is read (drained) so the server never blocks on a full pipe
                process.OutputDataReceived += (_, __) => { };
                process.ErrorDataReceived += (_, line) => { if (line.Data != null) lock (errors) errors.AppendLine(line.Data); };
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
            }
            catch (Exception exception)
            {
                EditorUtility.DisplayDialog("Play local", "The local server could not start (node " + server + "): " + exception.Message, "Ok");
                return;
            }
            string token = ServerToken;
            string probe = LocalServerProbe;
            //ready in a fraction of a second: waits up to 5 s for it to answer
            RunInBackground(() =>
            {
                for (int i = 0; i < 50 && !process.HasExited; i++)
                {
                    if (LocalServerFolder(port, token, probe) is string served && served != ANOTHER_PROGRAM)
                    {
                        return true;
                    }
                    System.Threading.Thread.Sleep(100);
                }
                return false;
            }, ready =>
            {
                if (!ready)
                {
                    string error;
                    lock (errors)
                    {
                        error = errors.ToString().Trim();
                    }
                    EditorUtility.DisplayDialog("Play local", "The local server did not start on the port " + port + ": " + (error.Length > 0 ? error : "no answer") + "\n(" + server + ")", "Ok");
                    return;
                }
                Debug.Log("Play local: " + folder + " served on " + url + " (node " + Path.GetFileName(server) + ", process " + process.Id + ")");
                Application.OpenURL(url);
            });
        }

        /// <summary>
        /// Stops the local server of Play on this port (only one of ours: it answers the probe with our token). True when
        /// stopped. Runs on a background thread: no Unity API here.
        /// </summary>
        private static bool StopLocalServer(int port, string token, string probe)
        {
            try
            {
                System.Net.HttpWebRequest request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:" + port + "/" + probe + "/stop");
                request.Headers[LOCAL_SERVER_TOKEN_HEADER] = token;
                request.Timeout = 1000;
                using (request.GetResponse())
                {
                }
            }
            catch (Exception)
            {
                return false;
            }
            for (int i = 0; i < 20; i++)
            {
                System.Threading.Thread.Sleep(100);
                if (!IsPortUsed(port))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The folder served on this port by a local server of this editor (null: nothing on the port, ANOTHER_PROGRAM:
        /// something that does not answer our probe). Runs on a background thread: no Unity API here.
        /// </summary>
        private static string LocalServerFolder(int port, string token, string probe)
        {
            try
            {
                using (System.Net.Sockets.TcpClient client = new System.Net.Sockets.TcpClient())
                {
                    if (!client.ConnectAsync("127.0.0.1", port).Wait(300))
                    {
                        return null;
                    }
                }
                System.Net.HttpWebRequest request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:" + port + "/" + probe);
                request.Headers[LOCAL_SERVER_TOKEN_HEADER] = token;
                request.Timeout = 1000;
                using (System.Net.WebResponse response = request.GetResponse())
                using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                {
                    return reader.ReadToEnd().Trim();
                }
            }
            catch (Exception)
            {
                //a port used by something else answers with an error (or not at all): seen as another server
                return IsPortUsed(port) ? ANOTHER_PROGRAM : null;
            }
        }

        private static bool IsPortUsed(int port)
        {
            try
            {
                using (System.Net.Sockets.TcpClient client = new System.Net.Sockets.TcpClient())
                {
                    return client.ConnectAsync("127.0.0.1", port).Wait(300) && client.Connected;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        //what both Python servers share: the probe and the stop answered only to this computer with the editor's token
        //(env UE_SERVER_TOKEN), and a watch that stops the server once the editor (its process id) is gone
        private const string SERVER_SCRIPT_COMMON =
@"import os, sys, threading, time
token = os.environ.get('UE_SERVER_TOKEN', '')

def from_editor(handler):
    # the tool of this editor: from this computer, with the token of its session
    return handler.client_address[0].startswith('127.') and len(token) > 0 and handler.headers.get('" + LOCAL_SERVER_TOKEN_HEADER + @"') == token

def editor_alive(pid):
    if os.name == 'nt':
        import ctypes
        kernel = ctypes.windll.kernel32
        handle = kernel.OpenProcess(0x1000, False, pid)
        if not handle:
            return False
        code = ctypes.c_ulong()
        kernel.GetExitCodeProcess(handle, ctypes.byref(code))
        kernel.CloseHandle(handle)
        return code.value == 259
    try:
        os.kill(pid, 0)
        return True
    except PermissionError:
        return True
    except OSError:
        return False

def stop_with_editor(pid, servers):
    def watch():
        while editor_alive(pid):
            time.sleep(2)
        for server in servers:
            server.shutdown()
    threading.Thread(target=watch, daemon=True).start()
";

        //Play > Local: <folder> <port> <probe> <editor pid>
        private const string LOCAL_SERVER_SCRIPT = SERVER_SCRIPT_COMMON +
@"import http.server, webbrowser
folder, port, probe, editor = os.path.abspath(sys.argv[1]), int(sys.argv[2]), '/' + sys.argv[3], int(sys.argv[4])
TYPES = {'.wasm': 'application/wasm', '.js': 'application/javascript', '.data': 'application/octet-stream',
         '.json': 'application/json', '.html': 'text/html; charset=utf-8', '.css': 'text/css', '.png': 'image/png'}
ENCODINGS = {'.gz': 'gzip', '.br': 'br'}
def split(path):
    base, ext = os.path.splitext(path)
    if ext in ENCODINGS or ext == '.unityweb':
        return os.path.splitext(base)[1], ext
    return ext, None
def unityweb_encoding(path):
    with open(path, 'rb') as file:
        head = file.read(64)
    if head[:2] == b'\x1f\x8b':
        return 'gzip'
    return 'br' if b'UnityWeb Compressed Content (brotli)' in head else None
class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=folder, **kwargs)
    def do_GET(self):
        path = self.path.split('?')[0]
        if path == probe + '/stop' or path == probe:
            if not from_editor(self):
                self.send_error(404)
                return
            body = b'stopping' if path.endswith('/stop') else folder.encode()
            self.send_response(200)
            self.send_header('Content-Type', 'text/plain; charset=utf-8')
            self.send_header('Content-Length', str(len(body)))
            self.end_headers()
            self.wfile.write(body)
            if path.endswith('/stop'):
                threading.Thread(target=server.shutdown, daemon=True).start()
            return
        super().do_GET()
    def guess_type(self, path):
        return TYPES.get(split(path)[0], 'application/octet-stream')
    def end_headers(self):
        path = self.translate_path(self.path)
        compression = split(path)[1]
        encoding = ENCODINGS.get(compression)
        if compression == '.unityweb' and os.path.isfile(path):
            encoding = unityweb_encoding(path)
            # the loader decompresses it itself (decompression fallback) when the browser does not
            if encoding and encoding not in self.headers.get('Accept-Encoding', ''):
                encoding = None
        if encoding:
            self.send_header('Content-Encoding', encoding)
        self.send_header('Cache-Control', 'no-cache')
        super().end_headers()
    def log_message(self, *args):
        pass
server = http.server.ThreadingHTTPServer(('127.0.0.1', port), Handler)
stop_with_editor(editor, [server])
url = 'http://localhost:%d/' % port
print('Ready: ' + url)
webbrowser.open(url)
try:
    server.serve_forever()
except KeyboardInterrupt:
    pass
";
        #endregion

        #region deploy
        /// why Deploy can't run (null: it can)
        private static string DeployProblem(bool dev)
        {
            if (IsDeploying)
            {
                return "Publishing… (see the Console)";
            }
            if (string.IsNullOrEmpty(Stores.WebGameName))
            {
                return "Fill Web Game Name in Settings";
            }
            if (string.IsNullOrEmpty(Stores.WebDeployScript))
            {
                return "Deploy script not set: fill Web Deploy Script in Settings (ex: Tools/deploy.mjs)";
            }
            string problem = null;
            OwnerDeployProblem(ref problem);
            if (problem != null)
            {
                return problem;
            }
            string script = WebDeployScriptPath;
            if (!CachedFileExists(script))
            {
                return "Deploy script not found: " + script;
            }
            if (!WebBuilt(dev))
            {
                return "Build the " + (dev ? "dev" : "prod") + " build first";
            }
            problem = ScriptRunnerProblem(script);
            OwnerDeployKeysProblem(ref problem);
            return problem;
        }

        /// under the Deploy button: what this computer misses to deploy (the owner's own setup box when there is one)
        private static void DrawDeploySetup()
        {
            if (string.IsNullOrEmpty(Stores.WebDeployScript))
            {
                return;
            }
            bool drawn = false;
            DrawOwnerDeploySetup(ref drawn);
            if (!drawn)
            {
                DrawDeployScriptProblem();
            }
        }

        /// sends the build to the web host in a Terminal, then opens its url. Prod: asks first, and never a dev build
        private static void DeployWeb(bool dev)
        {
            string folder = WebFolder(dev);
            WebBuildInfo info = WebBuildInfo.Read(folder);
            if (!dev)
            {
                if (info != null && (info.dev || info.developmentBuild))
                {
                    EditorUtility.DisplayDialog("Deploy prod", "The build in " + folder + " is a dev build (setup " + info.setup + (info.developmentBuild ? ", Development Build" : string.Empty)
                        + "): not sent to prod.\nBuild a prod setup (without Add logs) in the prod folder first.", "Ok");
                    return;
                }
                if (!EditorUtility.DisplayDialog("Deploy prod", "Send the build of prod" + (WebUrlOf(false) is string target ? " to " + target : string.Empty) + "?\n\n" + folder
                        + (info == null ? string.Empty : "\nversion " + info.version + ", built " + info.date + (string.IsNullOrEmpty(info.commit) ? string.Empty : ", commit " + info.commit))
                        + "\n\nThe players get it at their next visit.", "Deploy to prod", "Cancel"))
                {
                    return;
                }
            }
            RunDeployScript(dev);
        }

        //the deploy running (one at a time), and the lines it printed, read on other threads, logged on the main one
        private static Process s_deploy;
        private static int s_deployProgress;
        private static readonly System.Collections.Concurrent.ConcurrentQueue<string> s_deployLines = new System.Collections.Concurrent.ConcurrentQueue<string>();

        public static bool IsDeploying => s_deploy != null;

        //what the Background Task of the deploy shows, drawn in the box too (DrawDeployProgress)
        private static float s_deployFraction;
        private static string s_deployStatus = string.Empty;

        /// under the Deploy button while a deploy runs: the same progress as the Background Task (file x / N, %, time)
        private static void DrawDeployProgress()
        {
            if (!IsDeploying)
            {
                return;
            }
            Rect rect = GUILayoutUtility.GetRect(10f, 18f, GUILayout.ExpandWidth(true));
            rect.xMin += 50f;
            EditorGUI.ProgressBar(rect, s_deployFraction, Mathf.RoundToInt(s_deployFraction * 100f) + "%   " + s_deployStatus);
        }

        /// <summary>
        /// Runs the deploy script without a terminal (by its extension: LaunchInProd.ScriptRunner.cs), as
        /// &lt;script&gt; &lt;Web Game Name&gt; &lt;prod|dev&gt; &lt;build folder&gt;: its lines go to the Console, its progress to the
        /// status bar of Unity (Background Tasks), and the url opens once it is done (exit code 0). The script prints one
        /// line per file sent, "  &lt;path&gt; (&lt;size&gt;)", to move the progress bar. A recompile during the deploy does
        /// not stop the script, but the url is not opened then (and the step is not marked done).
        /// </summary>
        private static void RunDeployScript(bool dev)
        {
            if (s_deploy != null)
            {
                return;
            }
            string script = WebDeployScriptPath;
            string folder = WebFolder(dev);
            string url = WebUrlOf(dev);
            string environment = dev ? "dev" : "prod";
            if (ScriptRunnerProblem(script) is string problem)
            {
                EditorUtility.DisplayDialog("Publish", problem, "Ok");
                return;
            }
            ProcessStartInfo start = ScriptProcess(script, new[] { Stores.WebGameName, environment, folder });
            string context = CurrentContext;
            try
            {
                s_deploy = new Process { StartInfo = start, EnableRaisingEvents = true };
                s_deploy.OutputDataReceived += (_, line) => { if (line.Data != null) s_deployLines.Enqueue(line.Data); };
                s_deploy.ErrorDataReceived += (_, line) => { if (line.Data != null) s_deployLines.Enqueue("! " + line.Data); };
                s_deploy.Start();
                s_deploy.BeginOutputReadLine();
                s_deploy.BeginErrorReadLine();
            }
            catch (Exception exception)
            {
                s_deploy = null;
                EditorUtility.DisplayDialog("Publish", "The deploy script could not start: " + exception.Message, "Ok");
                return;
            }
            //the script prints one line per file sent ("  <game>/<path> (<size>)"): counted against the files of the build
            int total = Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Count(file => !file.EndsWith(".DS_Store") && !file.EndsWith(".meta"));
            int sent = 0;
            bool networkTrouble = false;
            string current = string.Empty;
            double startTime = EditorApplication.timeSinceStartup;
            s_deployProgress = Progress.Start("Publish web " + environment, "Sending " + folder + (url != null ? " to " + url : string.Empty));
            string note = string.Empty;
            OwnerDeployStartNote(ref note);
            Debug.Log("Publish web " + environment + ": " + start.FileName + " " + start.Arguments + " (" + total + " files" + note + ")");
            double lastRefresh = 0;
            void Update()
            {
                while (s_deployLines.TryDequeue(out string line))
                {
                    string text = line.StartsWith("! ") ? line.Substring(2) : line;
                    if (DeployLineIsNetworkError(text))
                    {
                        networkTrouble = true;
                    }
                    if (line.StartsWith("! "))
                    {
                        Debug.LogWarning("[deploy] " + text);
                        if (text.TrimStart().StartsWith("retry"))
                        {
                            current = "network problem, new try: " + text.Trim().Substring(text.Trim().IndexOf(':') + 1).Trim();
                        }
                    }
                    else
                    {
                        Debug.Log("[deploy] " + text);
                        if (text.StartsWith("  ") && text.TrimEnd().EndsWith(")") && text.Contains(" ("))
                        {
                            sent++;
                            current = text.Trim();
                        }
                    }
                }
                //every second: file x / N, what is sent, time spent (the last file stays on screen while it uploads)
                if (EditorApplication.timeSinceStartup - lastRefresh > 1.0)
                {
                    lastRefresh = EditorApplication.timeSinceStartup;
                    TimeSpan spent = TimeSpan.FromSeconds(EditorApplication.timeSinceStartup - startTime);
                    float progress = total > 0 ? Mathf.Clamp01((sent - 0.5f) / total) : 0f;
                    s_deployFraction = Mathf.Max(0f, progress);
                    s_deployStatus = "file " + Mathf.Max(sent, 1) + " / " + total + "   " + current + "   (" + spent.ToString(@"m\:ss") + ")";
                    Progress.Report(s_deployProgress, s_deployFraction, s_deployStatus);
                    //the progress bar of the Launch in Prod box
                    UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                }
                if (s_deploy == null || !s_deploy.HasExited)
                {
                    return;
                }
                //the last lines may still be in the queue: read once more after the exit
                s_deploy.WaitForExit();
                while (s_deployLines.TryDequeue(out string line))
                {
                    Debug.Log("[deploy] " + line);
                }
                int code = s_deploy.ExitCode;
                s_deploy.Dispose();
                s_deploy = null;
                EditorApplication.update -= Update;
                if (code == 0)
                {
                    Progress.Finish(s_deployProgress, Progress.Status.Succeeded);
                    //done only once sent: the step of the build of that mode turns green
                    EditorPrefs.SetString(context + ".Deploy", DateTime.Now.Ticks.ToString());
                    Debug.Log("Publish web " + environment + ": done" + (url != null ? ", " + url : string.Empty));
                    if (url != null)
                    {
                        Application.OpenURL(url);
                    }
                }
                else
                {
                    Progress.Finish(s_deployProgress, Progress.Status.Failed);
                    string hint = RunnerMissingHint(script, code) ?? (networkTrouble
                        ? "the network is unstable (upload timed out): press Publish again"
                        : "see the [deploy] lines above");
                    OwnerDeployFailureHint(networkTrouble, ref hint);
                    Debug.LogError("Publish web " + environment + ": FAILED (exit code " + code + "), " + hint);
                }
            }
            EditorApplication.update += Update;
        }

        /// <summary>
        /// The row of a setup on WebGL, under its card (MainBuildSetup and the inspector of the setup): Build (the
        /// setup, in the dev folder for a setup whose name has "DEV", else prod; Development Build when Add logs is
        /// ticked), Play (the build of that folder, served on this computer) and Publish (sent online, then its url opens).
        /// </summary>
        public static void DrawWebSetupRow(BuildSetupItem setup)
        {
            MainBuildSetup main = MainBuildSetup.Instance;
            if (setup == null || main == null || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            {
                return;
            }
            bool listed = main.BuildsSetups.Contains(setup);
            bool dev = (setup.SetupName ?? string.Empty).ToUpperInvariant().Contains("DEV");
            string mode = dev ? "dev" : "prod";
            bool built = WebBuilt(dev);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!listed || BuildPipeline.isBuildingPlayer))
                {
                    if (GUILayout.Button(new GUIContent("Build (" + mode + ")", BuildSetupItemGUI.PlatformIcon(BuildTarget.WebGL, false),
                            listed ? "WebGL build of " + setup.SetupName + " in " + WebFolder(dev) + (EditorUserBuildSettings.development ? " (Development Build: Add logs is ticked)" : string.Empty)
                                   : setup.SetupName + " is not in the list of the MainBuildSetup"), GUILayout.Height(24f)))
                    {
                        string name = setup.SetupName;
                        bool development = EditorUserBuildSettings.development;
                        EditorApplication.delayCall += () => BuildWebSetup(name, development);
                        GUIUtility.ExitGUI();
                    }
                }
                using (new EditorGUI.DisabledScope(!built))
                {
                    if (GUILayout.Button(new GUIContent("Play", built ? "Plays the " + mode + " build on this computer: http://localhost:" + WebLocalPort(dev) + "/" : "No " + mode + " build yet: Build first"), GUILayout.Height(24f)))
                    {
                        PlayWebLocal(dev);
                    }
                }
                string problem = IsDeploying ? "Publishing…" : DeployProblem(dev);
                using (new EditorGUI.DisabledScope(problem != null))
                {
                    if (GUILayout.Button(new GUIContent(IsDeploying ? "Publishing…" : "Publish (" + mode + ")", problem ?? "Sends the " + mode + " build online" + (WebUrlOf(dev) is string target ? " (" + target + "), then opens it" : string.Empty)), GUILayout.Height(24f)))
                    {
                        EditorApplication.delayCall += () => DeployWeb(dev);
                    }
                }
            }
            DrawWebOptimization(setup);
            if (string.IsNullOrEmpty(Stores.WebGameName) || string.IsNullOrEmpty(Stores.WebDeployScript))
            {
                EditorGUILayout.HelpBox("Publish: fill Web Game Name and Web Deploy Script in Actions > Launch in Prod > Settings.", MessageType.None);
            }
            DrawDeploySetup();
        }

        #endregion

        #region code optimization
        /// the Code Optimization a setup builds with (Auto resolved: Shorter Build Time for a DEV setup, else Runtime Speed)
        public static BuildSetupItem.WebCodeOptimization ResolveWebOptimization(BuildSetupItem setup)
        {
            if (setup == null)
            {
                return BuildSetupItem.WebCodeOptimization.RuntimeSpeed;
            }
            if (setup.WebOptimization != BuildSetupItem.WebCodeOptimization.Auto)
            {
                return setup.WebOptimization;
            }
            return setup.SetupName != null && setup.SetupName.ToUpperInvariant().Contains("DEV")
                ? BuildSetupItem.WebCodeOptimization.ShorterBuildTime : BuildSetupItem.WebCodeOptimization.RuntimeSpeed;
        }

        public static string WebOptimizationLabel(BuildSetupItem.WebCodeOptimization optimization)
        {
            switch (optimization)
            {
                case BuildSetupItem.WebCodeOptimization.ShorterBuildTime: return "Shorter Build Time";
                case BuildSetupItem.WebCodeOptimization.RuntimeSpeed: return "Runtime Speed";
                case BuildSetupItem.WebCodeOptimization.RuntimeSpeedLTO: return "Runtime Speed with LTO";
                case BuildSetupItem.WebCodeOptimization.DiskSize: return "Disk Size";
                case BuildSetupItem.WebCodeOptimization.DiskSizeLTO: return "Disk Size with LTO";
                default: return "Auto";
            }
        }

        /// what to expect from it, in a few words
        private static string WebOptimizationHint(BuildSetupItem.WebCodeOptimization optimization)
        {
            switch (optimization)
            {
                case BuildSetupItem.WebCodeOptimization.ShorterBuildTime: return "fast build, slower game";
                case BuildSetupItem.WebCodeOptimization.RuntimeSpeed: return "faster game, longer build";
                case BuildSetupItem.WebCodeOptimization.RuntimeSpeedLTO: return "fastest game, much longer build";
                case BuildSetupItem.WebCodeOptimization.DiskSize: return "smaller download, longer build";
                case BuildSetupItem.WebCodeOptimization.DiskSizeLTO: return "smallest download, much longer build";
                default: return string.Empty;
            }
        }

        /// <summary>
        /// Before a WebGL build of the setup: the Code Optimization of the Web build profile (UnityEditor.WebGL.
        /// UserBuildSettings.codeOptimization, found by reflection: the tool compiles without the Web module), and the
        /// IL2CPP Code Generation that goes with it (Optimize Speed for Runtime Speed, Optimize Size otherwise: the one
        /// of the fast builds). Left as set after the build (not restored): the Build Profiles window then shows what
        /// the last web build was made with, and a build from there gets the same
        /// </summary>
        //the types of the Web module, looked up once per domain (the module is not referenced: the tool compiles without it)
        private static bool s_webTypesSearched;
        private static Type s_webSettingsType;
        private static Type s_webOptimizationType;

        public static void ApplyWebOptimization(BuildSetupItem setup)
        {
            BuildSetupItem.WebCodeOptimization optimization = ResolveWebOptimization(setup);
            string unityName = optimization == BuildSetupItem.WebCodeOptimization.ShorterBuildTime ? "BuildTimes" : optimization.ToString();
            try
            {
                if (!s_webTypesSearched)
                {
                    s_webTypesSearched = true;
                    //only types looked up by their name (see FindType)
#pragma warning disable UAC0005
                    foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
#pragma warning restore UAC0005
                    {
                        s_webSettingsType = s_webSettingsType ?? assembly.GetType("UnityEditor.WebGL.UserBuildSettings");
                        s_webOptimizationType = s_webOptimizationType ?? assembly.GetType("UnityEditor.WebGL.WasmCodeOptimization");
                    }
                }
                Type settings = s_webSettingsType;
                Type values = s_webOptimizationType;
                System.Reflection.PropertyInfo property = settings?.GetProperty("codeOptimization", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
                if (property == null || values == null || !Enum.IsDefined(values, unityName))
                {
                    Debug.LogWarning("WebGL Code Optimization not set (" + unityName + "): API not found in this Unity (Web module installed?)");
                }
                else
                {
                    object value = Enum.Parse(values, unityName);
                    if (!Equals(property.GetValue(null), value))
                    {
                        property.SetValue(null, value);
                    }
                }
                bool speed = optimization == BuildSetupItem.WebCodeOptimization.RuntimeSpeed || optimization == BuildSetupItem.WebCodeOptimization.RuntimeSpeedLTO;
                Il2CppCodeGeneration generation = speed ? Il2CppCodeGeneration.OptimizeSpeed : Il2CppCodeGeneration.OptimizeSize;
                if (PlayerSettings.GetIl2CppCodeGeneration(NamedBuildTarget.WebGL) != generation)
                {
                    PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, generation);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("WebGL Code Optimization not set: " + exception.Message);
            }
        }

        private static SerializedObject s_optimizationObject;

        /// the Code Optimization of the setup: a compact popup, then what it gives
        private static void DrawWebOptimization(BuildSetupItem setup)
        {
            if (setup == null)
            {
                return;
            }
            //one SerializedObject per setup drawn, not one per repaint
            if (s_optimizationObject == null || s_optimizationObject.targetObject != setup)
            {
                s_optimizationObject = new SerializedObject(setup);
            }
            SerializedObject serialized = s_optimizationObject;
            serialized.Update();
            SerializedProperty property = serialized.FindProperty(nameof(BuildSetupItem.WebOptimization));
            if (property == null)
            {
                return;
            }
            BuildSetupItem.WebCodeOptimization resolved = ResolveWebOptimization(setup);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Optimization", "Code Optimization of the Web build profile, applied before each WebGL build of " + setup.SetupName
                    + " (with the IL2CPP Code Generation that goes with it). Auto: Shorter Build Time for a DEV setup, Runtime Speed for the others"), EditorStyles.miniLabel, GUILayout.Width(74f), GUILayout.Height(18f));
                BuildSetupItem.WebCodeOptimization[] options = (BuildSetupItem.WebCodeOptimization[])Enum.GetValues(typeof(BuildSetupItem.WebCodeOptimization));
                string[] names = options.Select(o => o == BuildSetupItem.WebCodeOptimization.Auto ? "Auto (" + WebOptimizationLabel(ResolveWebOptimization(setup.SetupName)) + ")" : WebOptimizationLabel(o)).ToArray();
                int[] ids = options.Select(o => (int)o).ToArray();
                EditorGUI.BeginChangeCheck();
                int chosen = EditorGUILayout.IntPopup(property.intValue, names, ids, EditorStyles.miniPullDown, GUILayout.Width(170f));
                if (EditorGUI.EndChangeCheck())
                {
                    property.intValue = chosen;
                    serialized.ApplyModifiedProperties();
                    resolved = ResolveWebOptimization(setup);
                }
                GUILayout.Label(WebOptimizationHint(resolved), EditorStyles.miniLabel, GUILayout.Height(18f));
            }
        }

        /// what Auto gives for a setup of this name
        private static BuildSetupItem.WebCodeOptimization ResolveWebOptimization(string setupName)
        {
            return setupName != null && setupName.ToUpperInvariant().Contains("DEV")
                ? BuildSetupItem.WebCodeOptimization.ShorterBuildTime : BuildSetupItem.WebCodeOptimization.RuntimeSpeed;
        }
        #endregion

        #region play desktop / android
        /// this computer can start the build: a .app on a Mac, a .exe on Windows
        private static bool CanRunDesktopBuild(bool mac)
        {
            return mac ? Application.platform == RuntimePlatform.OSXEditor : Application.platform == RuntimePlatform.WindowsEditor;
        }

        private static void RunDesktopBuild(bool mac, bool dev)
        {
            string path = DesktopBuildPath(mac, dev);
            if (mac)
            {
                Process.Start("open", Quote(path));
            }
            else
            {
                Process.Start(new ProcessStartInfo(path) { WorkingDirectory = Path.GetDirectoryName(path), UseShellExecute = true });
            }
        }

        /// adb of the Android SDK used by Unity (Preferences > External Tools, else the one installed with Unity)
        private static string AdbPath
        {
            get
            {
                string sdk = EditorPrefs.GetString("AndroidSdkRoot", string.Empty);
                if (string.IsNullOrEmpty(sdk) || !Directory.Exists(sdk))
                {
                    sdk = Path.Combine(BuildPipeline.GetPlaybackEngineDirectory(BuildTarget.Android, BuildOptions.None), "SDK");
                }
                return Path.Combine(sdk, "platform-tools", Application.platform == RuntimePlatform.WindowsEditor ? "adb.exe" : "adb");
            }
        }

        /// installs the .apk on the plugged device and starts it (in a terminal: the errors of adb are shown). macOS and
        /// Linux: bash; Windows: a .bat
        private static void RunAndroidApk(string apk)
        {
            string adb = AdbPath;
            string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            RunInTerminal("Play Android", values => values.IsBatch
                ? "set \"ADB=" + values.Raw(adb) + "\"\r\n"
                  + "if not exist \"%ADB%\" set \"ADB=adb\"\r\n"
                  + "\"%ADB%\" install -r " + values.Q(apk) + " && \"%ADB%\" shell monkey -p " + values.Q(package) + " -c android.intent.category.LAUNCHER 1 >nul"
                  + " && echo Started on the device. || echo FAILED: device plugged, with USB debugging allowed?\r\n"
                : "ADB=" + values.Q(adb) + "\n"
                  + "[ -x \"$ADB\" ] || ADB=adb\n"
                  + "\"$ADB\" install -r " + values.Q(apk) + " && \"$ADB\" shell monkey -p " + values.Q(package) + " -c android.intent.category.LAUNCHER 1 >/dev/null"
                  + " && echo \"Started on the device.\" || echo \"FAILED: device plugged, with USB debugging allowed?\"\n");
        }
        #endregion
    }

    /// <summary>
    /// Empties the caches of the Launch in Prod box (template up to date, plugin folder, files found) when assets are
    /// imported, moved or deleted: the box reads them again at its next repaint.
    /// </summary>
    internal class LaunchInProdAssetWatcher : AssetPostprocessor
    {
        private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (imported.Length + deleted.Length + moved.Length > 0)
            {
                LaunchInProd.ClearCache();
            }
        }
    }
}
