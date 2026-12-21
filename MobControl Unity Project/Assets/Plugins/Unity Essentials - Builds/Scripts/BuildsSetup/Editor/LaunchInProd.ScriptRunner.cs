using System;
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
    /// Runs the deploy script of the web build (Settings > Web Deploy Script), the same on macOS, Windows and Linux.
    /// The script is run by its extension: .mjs / .js / .cjs with Node, .py with Python 3, .sh with bash, .ps1 with
    /// PowerShell, .bat / .cmd with cmd, anything else as a program. Its arguments are always
    /// &lt;script&gt; &lt;Web Game Name&gt; &lt;prod|dev&gt; &lt;build folder&gt;, and the keys of the project's .env (without the
    /// tool's own store passwords) are given to it as environment variables, so a script gets its token without a secret
    /// in the project. Also here: finding Node, Python, PowerShell and Git on this computer (Unity started from the Hub
    /// has a short PATH: the usual install places are looked at too), off the main thread.
    /// An owner-only part of the deploy (a separate partial file, left out of the store copy) can plug in through the
    /// partial methods declared at the end: without that file, the calls compile away.
    /// </summary>
    public static partial class LaunchInProd
    {
        private const string NODE_DOWNLOAD_URL = "https://nodejs.org";
        private const string PYTHON_DOWNLOAD_URL = "https://www.python.org/downloads/";
        private const string POWERSHELL_DOWNLOAD_URL = "https://aka.ms/powershell";
        private const int NODE_MIN_MAJOR = 20;
        private static readonly bool s_isWindows = Application.platform == RuntimePlatform.WindowsEditor;
        private static readonly bool s_isLinux = Application.platform == RuntimePlatform.LinuxEditor;
        private static bool IsWindowsEditor => s_isWindows;
        private static bool IsLinuxEditor => s_isLinux;
        private static string GitDownloadUrl => IsWindowsEditor ? "https://git-scm.com/download/win" : "https://git-scm.com/downloads";

        #region deploy script
        /// the deploy script of Settings, made absolute (null: not set)
        public static string WebDeployScriptPath => string.IsNullOrEmpty(Stores.WebDeployScript) ? null : FromProject(Stores.WebDeployScript);

        private enum ScriptKind
        {
            Node,
            Python,
            Bash,
            PowerShell,
            Batch,
            Program,
        }

        private static ScriptKind KindOf(string script)
        {
            switch (Path.GetExtension(script ?? string.Empty).ToLowerInvariant())
            {
                case ".mjs":
                case ".js":
                case ".cjs":
                    return ScriptKind.Node;
                case ".py":
                    return ScriptKind.Python;
                case ".sh":
                    return ScriptKind.Bash;
                case ".ps1":
                    return ScriptKind.PowerShell;
                case ".bat":
                case ".cmd":
                    return ScriptKind.Batch;
                default:
                    return ScriptKind.Program;
            }
        }

        /// why this script can't run on this computer (null: it can, as far as the tool knows)
        private static string ScriptRunnerProblem(string script)
        {
            switch (KindOf(script))
            {
                case ScriptKind.Node:
                    return NodeProblem;
                case ScriptKind.Bash:
                    return IsWindowsEditor ? "A .sh script runs on macOS and Linux only: on Windows, use a .ps1, .bat, .py or .mjs script" : null;
                case ScriptKind.PowerShell:
                    return IsWindowsEditor || PwshPath != null ? null : "A .ps1 script needs PowerShell (pwsh) on this computer: " + POWERSHELL_DOWNLOAD_URL;
                case ScriptKind.Batch:
                    return IsWindowsEditor ? null : "A .bat / .cmd script runs on Windows only: on macOS and Linux, use a .sh, .py or .mjs script";
                default:
                    return null;
            }
        }

        /// <summary>
        /// The process that runs the script by its extension, with these arguments, in the folder of the script: no
        /// window, plain text (no colors), Node and the usual tool folders first in its PATH, and the keys of the
        /// project's .env as environment variables (not the tool's own store passwords, never over a variable already set).
        /// </summary>
        private static ProcessStartInfo ScriptProcess(string script, IEnumerable<string> arguments)
        {
            string args = string.Join(" ", arguments.Select(Quote));
            string file;
            string line;
            switch (KindOf(script))
            {
                case ScriptKind.Node:
                    file = NodePath;
                    line = Quote(script) + " " + args;
                    break;
                case ScriptKind.Python:
                    file = PythonCommand(out string prefix);
                    line = prefix + Quote(script) + " " + args;
                    break;
                case ScriptKind.Bash:
                    file = "/bin/bash";
                    line = Quote(script) + " " + args;
                    break;
                case ScriptKind.PowerShell:
                    file = IsWindowsEditor ? "powershell.exe" : PwshPath ?? "pwsh";
                    line = "-NoProfile -ExecutionPolicy Bypass -File " + Quote(script) + " " + args;
                    break;
                case ScriptKind.Batch:
                    file = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
                    //cmd removes the first and the last quote of the line: the quotes inside stay
                    line = "/D /C \"" + Quote(script) + " " + args + "\"";
                    break;
                default:
                    file = script;
                    line = args;
                    break;
            }
            ProcessStartInfo start = NodeTool(file, line, Path.GetDirectoryName(script));
            HashSet<string> secrets = EnvFile.ToolSecretKeys();
            foreach (KeyValuePair<string, string> pair in EnvFile.Read())
            {
                if (!secrets.Contains(pair.Key) && !start.EnvironmentVariables.ContainsKey(pair.Key))
                {
                    start.EnvironmentVariables[pair.Key] = pair.Value;
                }
            }
            return start;
        }

        /// what is missing to run the deploy script, under the Deploy button: the script itself, or what runs it (with a
        /// download button). Nothing when ready
        private static void DrawDeployScriptProblem()
        {
            string script = WebDeployScriptPath;
            if (script == null)
            {
                return;
            }
            if (!CachedFileExists(script))
            {
                EditorGUILayout.HelpBox("Deploy script not found: " + script + "\n(Settings > Web Deploy Script, relative to the project)", MessageType.Warning);
                return;
            }
            switch (KindOf(script))
            {
                case ScriptKind.Node:
                    DrawNodeProblem();
                    break;
                case ScriptKind.PowerShell:
                    if (ScriptRunnerProblem(script) is string problem)
                    {
                        EditorGUILayout.HelpBox(problem, MessageType.Warning);
                        if (GUILayout.Button(new GUIContent("Download PowerShell", POWERSHELL_DOWNLOAD_URL), GUILayout.Height(22f)))
                        {
                            Application.OpenURL(POWERSHELL_DOWNLOAD_URL);
                        }
                    }
                    break;
                default:
                    if (ScriptRunnerProblem(script) is string other)
                    {
                        EditorGUILayout.HelpBox(other, MessageType.Warning);
                    }
                    break;
            }
        }

        private static void DrawNodeProblem()
        {
            if (NodeProblem is string problem)
            {
                EditorGUILayout.HelpBox(problem, NodeSearching ? MessageType.Info : MessageType.Warning);
                if (!NodeSearching && GUILayout.Button(new GUIContent("Download Node.js LTS", NODE_DOWNLOAD_URL), GUILayout.Height(22f)))
                {
                    Application.OpenURL(NODE_DOWNLOAD_URL);
                }
            }
        }

        /// a hint for a script that could not start or failed at once because its runner is missing (exit code 127 on
        /// macOS / Linux, 9009 on Windows)
        private static string RunnerMissingHint(string script, int code)
        {
            if (code != 127 && code != 9009)
            {
                return null;
            }
            switch (KindOf(script))
            {
                case ScriptKind.Python:
                    return "Python 3 was not found on this computer: " + PYTHON_DOWNLOAD_URL;
                case ScriptKind.PowerShell:
                    return "PowerShell was not found on this computer: " + POWERSHELL_DOWNLOAD_URL;
                default:
                    return null;
            }
        }
        #endregion

        #region node, python, powershell, git
        private static string s_node;
        private static string s_nodeTooOld;
        private static double s_nodeSearchTime = -1000.0;
        private static bool s_nodeSearching;

        /// <summary>
        /// node.exe / node of this computer, version 20 or more, the newest found (null: none yet). The search runs in
        /// the background (it starts each candidate to read its version): the first call starts it and returns null, the
        /// box is repainted once it is done. When nothing is found, it is searched again every 10 s, so a Node installed
        /// while Unity is open is found. Unity started from the Hub has a short PATH: the usual places of Node are looked
        /// at too (installer, nvm, Homebrew, Volta, Scoop).
        /// </summary>
        public static string NodePath
        {
            get
            {
                if (s_node == null && !s_nodeSearching && EditorApplication.timeSinceStartup - s_nodeSearchTime > 10.0)
                {
                    s_nodeSearching = true;
                    RunInBackground(() =>
                    {
                        string node = FindNode(out string tooOld);
                        return (node, tooOld);
                    }, result =>
                    {
                        s_node = result.node;
                        s_nodeTooOld = result.tooOld;
                        s_nodeSearching = false;
                        s_nodeSearchTime = EditorApplication.timeSinceStartup;
                        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
                    });
                }
                return s_node;
            }
        }

        private static bool NodeSearching => s_node == null && s_nodeSearching;

        /// what to say when Node is not found (null: found)
        private static string NodeProblem => NodePath != null ? null
            : s_nodeSearching ? "Looking for Node.js on this computer…"
            : s_nodeTooOld != null ? "Node.js " + s_nodeTooOld + " is too old (needs " + NODE_MIN_MAJOR + "+): install Node.js LTS: " + NODE_DOWNLOAD_URL
            : "Node.js not found. Install Node.js LTS: " + NODE_DOWNLOAD_URL + " (default options), then come back here.";

        /// runs on a background thread: no Unity API here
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

        /// the first of these files found in the PATH, then in the extra places (null: none)
        private static string FindProgram(string executable, params string[] extraPlaces)
        {
            return PathDirectories().Select(directory => Path.Combine(directory, executable)).Concat(extraPlaces).FirstOrDefault(File.Exists);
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

        private static string s_python;
        private static string s_pythonPrefix;

        /// how to start Python 3: on Windows the py launcher ("py -3") when installed, else "python"; on macOS / Linux
        /// python3 found by /usr/bin/env. prefix: the arguments before the script
        private static string PythonCommand(out string prefix)
        {
            if (s_python == null)
            {
                if (IsWindowsEditor)
                {
                    string windows = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows";
                    bool launcher = FindProgram("py.exe", Path.Combine(windows, "py.exe")) != null;
                    s_python = launcher ? "py" : "python";
                    s_pythonPrefix = launcher ? "-3 " : string.Empty;
                }
                else
                {
                    s_python = "/usr/bin/env";
                    s_pythonPrefix = "python3 ";
                }
            }
            prefix = s_pythonPrefix;
            return s_python;
        }

        private static string s_pwsh;
        private static bool s_pwshSearched;

        /// pwsh of this computer, on macOS / Linux (null: not installed)
        private static string PwshPath
        {
            get
            {
                if (!s_pwshSearched)
                {
                    s_pwshSearched = true;
                    s_pwsh = FindProgram(IsWindowsEditor ? "pwsh.exe" : "pwsh", "/opt/homebrew/bin/pwsh", "/usr/local/bin/pwsh", "/usr/bin/pwsh", "/snap/bin/pwsh");
                }
                return s_pwsh;
            }
        }

        /// git of this computer (null: none): the PATH, then the usual places of Git for Windows / of macOS
        internal static string FindGit()
        {
            if (IsWindowsEditor)
            {
                string programFiles = Environment.GetEnvironmentVariable("ProgramFiles") ?? @"C:\Program Files";
                string programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)";
                string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? string.Empty;
                return FindProgram("git.exe", Path.Combine(programFiles, "Git", "cmd", "git.exe"), Path.Combine(programFilesX86, "Git", "cmd", "git.exe"),
                    Path.Combine(localAppData, "Programs", "Git", "cmd", "git.exe"));
            }
            return FindProgram("git", "/opt/homebrew/bin/git", "/usr/local/bin/git", "/usr/bin/git");
        }

        /// the npm-cli.js installed with this node (Windows: next to node.exe; macOS / Linux: in ../lib). Null: not found
        internal static string NpmScript(string node)
        {
            string directory = Path.GetDirectoryName(node);
            string[] paths =
            {
                Path.Combine(directory, "node_modules", "npm", "bin", "npm-cli.js"),
                Path.Combine(directory, "..", "lib", "node_modules", "npm", "bin", "npm-cli.js"),
            };
            return paths.FirstOrDefault(File.Exists);
        }

        /// <summary>
        /// One argument of a command line (ProcessStartInfo.Arguments), quoted only when needed, with the quotes and
        /// the backslashes before them escaped the way Windows and Mono read them back: the program gets the exact text.
        /// </summary>
        internal static string Quote(string argument)
        {
            argument = argument ?? string.Empty;
            if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"', '&', '(', ')', '^', '|', '<', '>', '\'' }) < 0)
            {
                return argument;
            }
            StringBuilder quoted = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char c in argument)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (c == '"')
                {
                    quoted.Append('\\', backslashes * 2 + 1).Append('"');
                }
                else
                {
                    quoted.Append('\\', backslashes).Append(c);
                }
                backslashes = 0;
            }
            return quoted.Append('\\', backslashes * 2).Append('"').ToString();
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
            if (s_node != null)
            {
                path.Add(Path.GetDirectoryName(s_node));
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

        #region background work and caches
        /// <summary>
        /// Runs work on a background thread (no Unity API in it), then then(result) on the main thread, polled from
        /// EditorApplication.update: the editor never waits for a process or the network. A failed work gives default.
        /// </summary>
        private static void RunInBackground<T>(Func<T> work, Action<T> then)
        {
            System.Threading.Tasks.Task<T> task = System.Threading.Tasks.Task.Run(work);
            void Poll()
            {
                if (!task.IsCompleted)
                {
                    return;
                }
                EditorApplication.update -= Poll;
                T result = task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? task.Result : default;
                if (task.IsFaulted)
                {
                    Debug.LogWarning("Launch in Prod: " + task.Exception?.GetBaseException().Message);
                }
                then(result);
            }
            EditorApplication.update += Poll;
        }

        //what the box reads from the disk, kept a few seconds (the box is drawn on every repaint); emptied when assets
        //are imported (LaunchInProdAssetWatcher) and after a build
        private static readonly Dictionary<string, (double time, object value)> s_cache = new Dictionary<string, (double, object)>();

        private static T Cached<T>(string key, double seconds, Func<T> compute)
        {
            double now = EditorApplication.timeSinceStartup;
            if (s_cache.TryGetValue(key, out (double time, object value) entry) && now - entry.time < seconds)
            {
                return (T)entry.value;
            }
            T value = compute();
            s_cache[key] = (now, value);
            return value;
        }

        private static bool CachedFileExists(string path) => Cached("exists|" + path, 2.0, () => File.Exists(path));

        /// forgets what the box read from the disk: read again at the next repaint
        public static void ClearCache()
        {
            s_cache.Clear();
        }
        #endregion

        #region owner hooks
        //An owner-only partial file can implement these (its own web deploy); without it they do nothing.

        /// before the deploy script is checked: a problem of the owner's setup (ex: its tools not on this computer)
        static partial void OwnerDeployProblem(ref string problem);

        /// once the script and the build are ready: a problem of the owner's keys
        static partial void OwnerDeployKeysProblem(ref string problem);

        /// under the Deploy button: the owner's setup box. drawn: set when it drew what this computer misses
        static partial void DrawOwnerDeploySetup(ref bool drawn);

        /// each Layout of the web box (ex: an old setting moved to its new value)
        static partial void OwnerOnDrawWeb();

        /// the end of the log line of a deploy that starts (ex: which keys it uses)
        static partial void OwnerDeployStartNote(ref string note);

        /// what to say after the deploy script failed
        static partial void OwnerDeployFailureHint(bool networkTrouble, ref string hint);

        /// a server script run with Node for Play > Local (null: the Python server of the tool)
        static partial void OwnerLocalServer(ref string serveScript);

        /// the path the local servers answer with the folder they serve (the owner's server has its own)
        static partial void OwnerLocalServerProbe(ref string probe);

        /// BuildWebFromCommandLine: the older names of its flags
        static partial void OwnerCommandLine(string[] args, ref string setupName, ref bool development);
        #endregion
    }
}
