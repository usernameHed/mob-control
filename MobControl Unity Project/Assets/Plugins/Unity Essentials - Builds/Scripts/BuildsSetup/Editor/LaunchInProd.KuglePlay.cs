using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// The tools of the web build, the same on macOS and Windows: the repo kugle-play (next to the repo of the game,
    /// found from Settings > Web Deploy Script: ../../kugle-play/deploy.mjs), run with Node. deploy.mjs sends a build
    /// (Publish), serve.mjs serves it on this computer (Play > Local). The box shows what is missing on this computer,
    /// with a button for each: Clone kugle-play (git clone, then npm install), the keys of .env.r2, Node, Git.
    /// </summary>
    public static partial class LaunchInProd
    {
        private const string KUGLE_PLAY_REPOSITORY = "https://github.com/KugleCorp/kugle-play.git";
        private const string KUGLE_PLAY_ENV_FILE = ".env.r2";
        private const string NODE_DOWNLOAD_URL = "https://nodejs.org";
        private const int NODE_MIN_MAJOR = 20;
        private static bool IsWindowsEditor => Application.platform == RuntimePlatform.WindowsEditor;
        private static string GitDownloadUrl => IsWindowsEditor ? "https://git-scm.com/download/win" : "https://git-scm.com/downloads";

        #region paths
        /// the deploy script run with Node: Web Deploy Script, its deploy.mjs when it still names deploy.sh (null: not set)
        public static string WebDeployScriptPath
        {
            get
            {
                if (string.IsNullOrEmpty(Stores.WebDeployScript))
                {
                    return null;
                }
                string script = FromProject(Stores.WebDeployScript);
                return script.EndsWith(".sh", StringComparison.OrdinalIgnoreCase) ? script.Substring(0, script.Length - 3) + ".mjs" : script;
            }
        }

        /// the folder of kugle-play on this computer, the one of the deploy script (null: Web Deploy Script not set)
        public static string KuglePlayFolder => WebDeployScriptPath == null ? null : Path.GetDirectoryName(WebDeployScriptPath);
        private static bool KuglePlayCloned => KuglePlayFolder != null && Directory.Exists(KuglePlayFolder);
        private static string KuglePlayEnvFile => Path.Combine(KuglePlayFolder ?? string.Empty, KUGLE_PLAY_ENV_FILE);
        private static bool HasR2Keys => KuglePlayFolder != null && File.Exists(KuglePlayEnvFile);
        /// serve.mjs of kugle-play (null: not there)
        private static string KuglePlayServer => KuglePlayFolder != null && File.Exists(Path.Combine(KuglePlayFolder, "serve.mjs")) ? Path.Combine(KuglePlayFolder, "serve.mjs") : null;

        /// wrangler logged in on this computer (or a token in the environment): deploy.mjs sends without .env.r2, slowly
        private static bool HasWranglerLogin
        {
            get
            {
                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLOUDFLARE_API_TOKEN")))
                {
                    return true;
                }
                string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string appData = Environment.GetEnvironmentVariable("APPDATA") ?? string.Empty;
                string[] configs =
                {
                    Path.Combine(home, "Library", "Preferences", ".wrangler", "config", "default.toml"),
                    Path.Combine(appData, "xdg.config", ".wrangler", "config", "default.toml"),
                    Path.Combine(home, ".config", ".wrangler", "config", "default.toml"),
                    Path.Combine(home, ".wrangler", "config", "default.toml"),
                };
                return configs.Any(File.Exists);
            }
        }

        /// Web Deploy Script still on deploy.sh (bash, macOS only) while deploy.mjs is next to it: set to deploy.mjs
        private static void MigrateWebDeployScript()
        {
            string value = Stores.WebDeployScript;
            if (string.IsNullOrEmpty(value) || !value.EndsWith("deploy.sh", StringComparison.OrdinalIgnoreCase) || !File.Exists(WebDeployScriptPath))
            {
                return;
            }
            EditorApplication.delayCall += () =>
            {
                MainBuildSetup main = MainBuildSetup.Instance;
                if (main == null || main.Stores.WebDeployScript != value)
                {
                    return;
                }
                main.Stores.WebDeployScript = value.Substring(0, value.Length - 3) + ".mjs";
                EditorUtility.SetDirty(main);
                AssetDatabase.SaveAssetIfDirty(main);
                Debug.Log("Web Deploy Script: " + value + " -> " + main.Stores.WebDeployScript + " (run with Node, macOS and Windows)");
            };
        }
        #endregion

        #region node and git
        private static string s_node;
        private static string s_nodeTooOld;
        private static double s_nodeSearchTime = -1000.0;

        /// node.exe / node of this computer, version 20 or more, the newest found (null: none; the search is done again
        /// every 10 s, so a Node installed while Unity is open is found). Unity started from the Hub has a short PATH:
        /// the usual places of Node are looked at too (installer, nvm, Homebrew, Volta, Scoop)
        public static string NodePath
        {
            get
            {
                if (s_node == null && EditorApplication.timeSinceStartup - s_nodeSearchTime > 10.0)
                {
                    s_nodeSearchTime = EditorApplication.timeSinceStartup;
                    s_node = FindNode(out s_nodeTooOld);
                }
                return s_node;
            }
        }

        /// what to say when Node is not found (null: found)
        private static string NodeProblem => NodePath != null ? null
            : s_nodeTooOld != null ? "Node.js " + s_nodeTooOld + " est trop ancien (il faut " + NODE_MIN_MAJOR + "+) : installe Node.js LTS : " + NODE_DOWNLOAD_URL
            : "Node.js introuvable. Installe Node.js LTS : " + NODE_DOWNLOAD_URL + " (options par défaut), puis reviens ici.";

        private static string FindNode(out string tooOld)
        {
            tooOld = null;
            string executable = IsWindowsEditor ? "node.exe" : "node";
            List<string> candidates = new List<string>();
            candidates.AddRange(PathDirectories().Select(directory => Path.Combine(directory, executable)));
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (IsWindowsEditor)
            {
                string programFiles = Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files";
                string programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)";
                string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty;
                string appData = Environment.GetEnvironmentVariable("APPDATA") ?? string.Empty;
                candidates.Add(@"C:\Program Files\nodejs\node.exe");
                candidates.Add(Path.Combine(programFiles, "nodejs", executable));
                candidates.Add(Path.Combine(programFilesX86, "nodejs", executable));
                candidates.Add(Path.Combine(localAppData, "Programs", "nodejs", executable));
                candidates.Add(Path.Combine(Environment.GetEnvironmentVariable("NVM_SYMLINK") ?? Path.Combine(programFiles, "nodejs"), executable));
                candidates.AddRange(VersionFolders(Environment.GetEnvironmentVariable("NVM_HOME")).Select(version => Path.Combine(version, executable)));
                candidates.AddRange(VersionFolders(Path.Combine(appData, "nvm")).Select(version => Path.Combine(version, executable)));
                candidates.Add(Path.Combine(localAppData, "Volta", "bin", executable));
                candidates.Add(Path.Combine(home, "scoop", "apps", "nodejs-lts", "current", executable));
                candidates.Add(Path.Combine(home, "scoop", "apps", "nodejs", "current", executable));
            }
            else
            {
                candidates.Add("/opt/homebrew/bin/node");
                candidates.Add("/usr/local/bin/node");
                candidates.Add("/usr/bin/node");
                candidates.AddRange(VersionFolders(Path.Combine(home, ".nvm", "versions", "node")).Select(version => Path.Combine(version, "bin", "node")));
                candidates.Add(Path.Combine(home, ".volta", "bin", "node"));
            }
            string best = null;
            Version bestVersion = null;
            foreach (string candidate in candidates.Where(c => !string.IsNullOrEmpty(c)).Distinct())
            {
                if (!File.Exists(candidate) || !(NodeVersion(candidate) is Version version))
                {
                    continue;
                }
                if (bestVersion == null || version > bestVersion)
                {
                    best = candidate;
                    bestVersion = version;
                }
            }
            if (bestVersion != null && bestVersion.Major < NODE_MIN_MAJOR)
            {
                tooOld = bestVersion.ToString();
                return null;
            }
            return best;
        }

        /// the folders of the PATH of the editor
        private static IEnumerable<string> PathDirectories()
        {
            return (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator)
                .Select(directory => directory.Trim().Trim('"')).Where(directory => directory.Length > 0);
        }

        /// the v<version> folders of nvm, newest first
        private static IEnumerable<string> VersionFolders(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return Enumerable.Empty<string>();
            }
            return Directory.GetDirectories(root, "v*")
                .Select(folder => (folder, version: Version.TryParse(Path.GetFileName(folder).Substring(1), out Version v) ? v : null))
                .Where(pair => pair.version != null)
                .OrderByDescending(pair => pair.version)
                .Select(pair => pair.folder);
        }

        /// node -v of this binary (null: it does not run)
        private static Version NodeVersion(string node)
        {
            try
            {
                ProcessStartInfo start = new ProcessStartInfo(node, "-v")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
                using (Process process = Process.Start(start))
                {
                    string output = process.StandardOutput.ReadToEnd().Trim().TrimStart('v');
                    if (!process.WaitForExit(5000) || process.ExitCode != 0)
                    {
                        return null;
                    }
                    return Version.TryParse(output, out Version version) ? version : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// git of this computer (null: none): the PATH, then the usual places of Git for Windows / of macOS
        private static string FindGit()
        {
            string executable = IsWindowsEditor ? "git.exe" : "git";
            List<string> candidates = PathDirectories().Select(directory => Path.Combine(directory, executable)).ToList();
            if (IsWindowsEditor)
            {
                string programFiles = Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files";
                string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty;
                candidates.Add(Path.Combine(programFiles, "Git", "cmd", executable));
                candidates.Add(Path.Combine(Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)", "Git", "cmd", executable));
                candidates.Add(Path.Combine(localAppData, "Programs", "Git", "cmd", executable));
            }
            else
            {
                candidates.Add("/opt/homebrew/bin/git");
                candidates.Add("/usr/local/bin/git");
                candidates.Add("/usr/bin/git");
            }
            return candidates.FirstOrDefault(File.Exists);
        }

        /// the npm-cli.js installed with this node (Windows: next to node.exe; macOS / Linux: in ../lib). Null: not found
        private static string NpmScript(string node)
        {
            string directory = Path.GetDirectoryName(node);
            string[] paths =
            {
                Path.Combine(directory, "node_modules", "npm", "bin", "npm-cli.js"),
                Path.Combine(directory, "..", "lib", "node_modules", "npm", "bin", "npm-cli.js"),
            };
            return paths.FirstOrDefault(File.Exists);
        }

        /// an argument of a command line, in quotes when needed (a path never ends with \ here: it would escape the quote)
        private static string Quote(string argument)
        {
            argument = argument ?? string.Empty;
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '"', '&', '(', ')' }) < 0)
            {
                return argument;
            }
            return "\"" + argument.TrimEnd('\\').Replace("\"", "\\\"") + "\"";
        }

        /// a process started without a window, with node first in its PATH and plain text (no colors)
        private static ProcessStartInfo NodeTool(string file, string arguments, string workingDirectory)
        {
            ProcessStartInfo start = new ProcessStartInfo(file, arguments)
            {
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            List<string> path = new List<string>();
            if (NodePath != null)
            {
                path.Add(Path.GetDirectoryName(NodePath));
            }
            if (!IsWindowsEditor)
            {
                path.Add("/opt/homebrew/bin");
                path.Add("/usr/local/bin");
            }
            path.Add(Environment.GetEnvironmentVariable("PATH") ?? string.Empty);
            start.EnvironmentVariables["PATH"] = string.Join(Path.PathSeparator.ToString(), path);
            start.EnvironmentVariables["NO_COLOR"] = "1";
            start.EnvironmentVariables["FORCE_COLOR"] = "0";
            //git: never waits for a user name typed in a terminal (there is none); the login window of Git for Windows still opens
            start.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
            return start;
        }
        #endregion

        #region clone kugle-play
        //the commands of Clone / Update kugle-play, one after the other, their lines read on other threads
        private static Process s_setupProcess;
        private static string s_setupStatus;
        private static string s_setupError;
        private static readonly ConcurrentQueue<string> s_setupLines = new ConcurrentQueue<string>();
        private static bool IsSettingUp => s_setupProcess != null;

        /// git clone of kugle-play where Web Deploy Script expects it, then npm install
        private static void CloneKuglePlay()
        {
            string folder = KuglePlayFolder;
            string git = FindGit();
            if (git == null)
            {
                s_setupError = "Git introuvable : installe Git" + (IsWindowsEditor ? " for Windows" : string.Empty) + " (" + GitDownloadUrl + ", options par défaut), puis reviens ici.";
                return;
            }
            string parent = Path.GetDirectoryName(folder);
            Directory.CreateDirectory(parent);
            RunSetupSteps("Clone kugle-play", new List<ProcessStartInfo>
            {
                NodeTool(git, "clone " + KUGLE_PLAY_REPOSITORY + " " + Quote(folder), parent),
            }, NpmInstallKuglePlay);
        }

        /// git pull of kugle-play (a clone made before deploy.mjs), then npm install
        private static void UpdateKuglePlay()
        {
            string git = FindGit();
            if (git == null)
            {
                s_setupError = "Git introuvable : installe Git (" + GitDownloadUrl + "), puis reviens ici.";
                return;
            }
            RunSetupSteps("Update kugle-play", new List<ProcessStartInfo> { NodeTool(git, "pull --ff-only", KuglePlayFolder) }, NpmInstallKuglePlay);
        }

        /// npm install in kugle-play (deploy.mjs also does it before its first upload, when it was not done here)
        private static void NpmInstallKuglePlay()
        {
            string node = NodePath;
            string npm = node == null ? null : NpmScript(node);
            if (npm == null)
            {
                Debug.LogWarning("kugle-play: npm install not run (" + (node == null ? NodeProblem : "npm not found next to " + node) + "); deploy.mjs runs it before its first upload");
                return;
            }
            RunSetupSteps("npm install (kugle-play)", new List<ProcessStartInfo>
            {
                NodeTool(node, Quote(npm) + " install --no-audit --no-fund", KuglePlayFolder),
            }, () => Debug.Log("kugle-play ready in " + KuglePlayFolder + (HasR2Keys ? string.Empty : ": add the keys of Publish in " + KUGLE_PLAY_ENV_FILE + " (ask Ugo)")));
        }

        /// runs the commands one after the other (lines in the Console, status in the box), then onDone if all succeeded
        private static void RunSetupSteps(string title, List<ProcessStartInfo> steps, Action onDone)
        {
            if (s_setupProcess != null || steps.Count == 0)
            {
                return;
            }
            ProcessStartInfo start = steps[0];
            s_setupError = null;
            StringBuilder output = new StringBuilder();
            try
            {
                s_setupProcess = new Process { StartInfo = start, EnableRaisingEvents = true };
                s_setupProcess.OutputDataReceived += (_, line) => { if (line.Data != null) s_setupLines.Enqueue(line.Data); };
                s_setupProcess.ErrorDataReceived += (_, line) => { if (line.Data != null) s_setupLines.Enqueue(line.Data); };
                s_setupProcess.Start();
                s_setupProcess.BeginOutputReadLine();
                s_setupProcess.BeginErrorReadLine();
            }
            catch (Exception exception)
            {
                s_setupProcess = null;
                s_setupError = title + " : impossible de lancer " + start.FileName + " (" + exception.Message + ")";
                return;
            }
            Debug.Log(title + ": " + start.FileName + " " + start.Arguments);
            double startTime = EditorApplication.timeSinceStartup;
            void Update()
            {
                while (s_setupLines.TryDequeue(out string line))
                {
                    output.AppendLine(line);
                    Debug.Log("[" + title + "] " + line);
                }
                s_setupStatus = title + "…  (" + TimeSpan.FromSeconds(EditorApplication.timeSinceStartup - startTime).ToString(@"m\:ss") + ")";
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                if (s_setupProcess == null || !s_setupProcess.HasExited)
                {
                    return;
                }
                s_setupProcess.WaitForExit();
                while (s_setupLines.TryDequeue(out string line))
                {
                    output.AppendLine(line);
                    Debug.Log("[" + title + "] " + line);
                }
                int code = s_setupProcess.ExitCode;
                s_setupProcess.Dispose();
                s_setupProcess = null;
                s_setupStatus = null;
                EditorApplication.update -= Update;
                if (code != 0)
                {
                    s_setupError = SetupFailure(title, output.ToString(), code);
                    Debug.LogError(s_setupError);
                    return;
                }
                if (steps.Count > 1)
                {
                    RunSetupSteps(title, steps.GetRange(1, steps.Count - 1), onDone);
                }
                else
                {
                    onDone?.Invoke();
                }
            }
            EditorApplication.update += Update;
        }

        /// the failure of a command of the setup, in words
        private static string SetupFailure(string title, string output, int code)
        {
            if (output.Contains("Repository not found") || output.Contains("Authentication failed") || output.Contains("could not read Username") || output.Contains("terminal prompts disabled"))
            {
                return title + " : accès refusé. Le repo kugle-play est privé : connecte-toi à GitHub avec un compte qui a accès à KugleCorp (demande à Ugo de t'inviter), puis recommence.";
            }
            if (output.Contains("already exists and is not an empty directory"))
            {
                return title + " : le dossier " + KuglePlayFolder + " existe déjà sans être un clone de kugle-play : renomme-le, puis recommence.";
            }
            if (output.Contains("Could not resolve host") || output.Contains("unable to access") || output.Contains("ENOTFOUND") || output.Contains("ETIMEDOUT"))
            {
                return title + " : pas de connexion à Internet (ou GitHub / npm injoignable) : vérifie la connexion, puis recommence.";
            }
            return title + " : échec (code " + code + "), voir les lignes [" + title + "] dans la Console.";
        }
        #endregion

        #region box
        /// what this computer misses to Publish (kugle-play, Node, the keys), with a button for each. Nothing when ready
        private static void DrawKuglePlaySetup()
        {
            if (string.IsNullOrEmpty(Stores.WebDeployScript))
            {
                return;
            }
            if (IsSettingUp)
            {
                EditorGUILayout.HelpBox(s_setupStatus ?? "…", MessageType.Info);
                return;
            }
            if (s_setupError != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.HelpBox(s_setupError, MessageType.Error);
                    if (GUILayout.Button(new GUIContent("×", "Hide this message"), GUILayout.Width(22f), GUILayout.Height(22f)))
                    {
                        s_setupError = null;
                    }
                }
            }
            string folder = KuglePlayFolder;
            if (!KuglePlayCloned)
            {
                bool hasGit = FindGit() != null;
                EditorGUILayout.HelpBox("Publish : kugle-play (l'outil qui envoie les builds web) n'est pas sur cet ordinateur. Clone kugle-play le télécharge ici :\n" + folder
                    + (hasGit ? string.Empty : "\nIl faut d'abord Git" + (IsWindowsEditor ? " for Windows" : string.Empty) + " : " + GitDownloadUrl + " (options par défaut)."), MessageType.Warning);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!hasGit))
                    {
                        if (GUILayout.Button(new GUIContent("Clone kugle-play", "git clone " + KUGLE_PLAY_REPOSITORY + " into " + folder + ", then npm install (needs a GitHub account with access to KugleCorp)"), GUILayout.Height(22f)))
                        {
                            CloneKuglePlay();
                        }
                    }
                    if (!hasGit && GUILayout.Button(new GUIContent("Download Git", GitDownloadUrl), GUILayout.Height(22f), GUILayout.Width(110f)))
                    {
                        Application.OpenURL(GitDownloadUrl);
                    }
                }
                DrawNodeProblem();
                return;
            }
            if (!File.Exists(WebDeployScriptPath))
            {
                EditorGUILayout.HelpBox("Publish : " + Path.GetFileName(WebDeployScriptPath) + " introuvable dans " + folder + " : kugle-play est ancien (ou Web Deploy Script est faux). Update kugle-play le met à jour (git pull).", MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Update kugle-play", "git pull in " + folder + ", then npm install"), GUILayout.Height(22f)))
                {
                    UpdateKuglePlay();
                }
                return;
            }
            DrawNodeProblem();
            if (!HasR2Keys)
            {
                EditorGUILayout.HelpBox("Publish : il manque kugle-play/" + KUGLE_PLAY_ENV_FILE + " — demande les clés d'envoi à Ugo (token R2), à coller dans ce fichier (modèle : " + KUGLE_PLAY_ENV_FILE + ".example)."
                    + (HasWranglerLogin ? "\nEn attendant, Publish passe par wrangler (connecté sur cet ordinateur) : plus lent, il échoue sur une connexion lente." : string.Empty), MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Open the kugle-play folder", folder), GUILayout.Height(22f)))
                {
                    string example = Path.Combine(folder, KUGLE_PLAY_ENV_FILE + ".example");
                    EditorUtility.RevealInFinder(File.Exists(example) ? example : folder);
                }
            }
        }

        private static void DrawNodeProblem()
        {
            if (NodeProblem is string problem)
            {
                EditorGUILayout.HelpBox(problem, MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Download Node.js LTS", NODE_DOWNLOAD_URL), GUILayout.Height(22f)))
                {
                    Application.OpenURL(NODE_DOWNLOAD_URL);
                }
            }
        }
        #endregion
    }
}
