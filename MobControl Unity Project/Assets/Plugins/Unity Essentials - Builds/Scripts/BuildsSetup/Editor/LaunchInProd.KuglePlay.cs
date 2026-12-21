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
    /// OWNER ONLY (left out of the store copy: the tool compiles and works without this file).
    /// The owner's web deploy: the private repo kugle-play, next to the repo of the game (Settings > Web Deploy Script:
    /// ../../kugle-play/deploy.mjs), run with Node. deploy.mjs sends a build (Publish), serve.mjs serves it on this
    /// computer (Play > Local). The box shows what this computer misses, with a button for each: Clone kugle-play (git
    /// clone, then npm install), the keys of .env.r2, Node, Git.
    /// Plugged into the generic tool (LaunchInProd.Web.cs, LaunchInProd.ScriptRunner.cs) through its partial methods.
    /// </summary>
    public static partial class LaunchInProd
    {
        private const string KUGLE_PLAY_REPOSITORY = "https://github.com/KugleCorp/kugle-play.git";
        private const string KUGLE_PLAY_ENV_FILE = ".env.r2";
        //the path kugle-play/serve.mjs answers with the folder it serves (the tool's Python servers use the same here)
        private const string KUGLE_PLAY_PROBE = "__kugle_local_server";

        #region hooks
        static partial void OwnerDeployProblem(ref string problem)
        {
            if (!KuglePlayCloned)
            {
                problem = "kugle-play is not on this computer (" + KuglePlayFolder + "): Clone kugle-play, in the Launch in Prod box";
            }
            else if (!File.Exists(WebDeployScriptPath))
            {
                problem = "Deploy script not found: " + WebDeployScriptPath + " (Update kugle-play, in the Launch in Prod box)";
            }
        }

        static partial void OwnerDeployKeysProblem(ref string problem)
        {
            if (problem == null && !HasR2Keys && !HasWranglerLogin)
            {
                problem = "kugle-play/" + KUGLE_PLAY_ENV_FILE + " is missing: ask Ugo for the upload keys (R2 token), to paste in that file";
            }
        }

        static partial void DrawOwnerDeploySetup(ref bool drawn)
        {
            drawn = true;
            DrawKuglePlaySetup();
        }

        static partial void OwnerOnDrawWeb()
        {
            MigrateWebDeployScript();
        }

        static partial void OwnerDeployStartNote(ref string note)
        {
            if (!HasR2Keys)
            {
                note += ", without " + KUGLE_PLAY_ENV_FILE + ": with wrangler";
            }
        }

        static partial void OwnerDeployFailureHint(bool networkTrouble, ref string hint)
        {
            hint = networkTrouble
                ? "the network to Cloudflare is unstable (upload timed out): press Publish again, the files already sent are sent again quickly"
                : HasR2Keys ? "see the [deploy] lines above (keys of kugle-play/" + KUGLE_PLAY_ENV_FILE + " still valid? ask Ugo)"
                : "see the [deploy] lines above (no kugle-play/" + KUGLE_PLAY_ENV_FILE + ": ask Ugo for it; else wrangler logged in? npx wrangler@4 login)";
        }

        static partial void OwnerLocalServer(ref string serveScript)
        {
            serveScript = KuglePlayServer;
        }

        static partial void OwnerLocalServerProbe(ref string probe)
        {
            probe = KUGLE_PLAY_PROBE;
        }

        /// the flags BuildWebFromCommandLine had before -buildSetup / -buildDevelopment, still read
        static partial void OwnerCommandLine(string[] args, ref string setupName, ref bool development)
        {
            int setupArg = Array.IndexOf(args, "-kugleSetup");
            if (setupName == null && setupArg >= 0 && setupArg + 1 < args.Length)
            {
                setupName = args[setupArg + 1];
            }
            development |= args.Contains("-kugleDevelopment");
        }
        #endregion

        #region paths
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
            if (string.IsNullOrEmpty(value) || !value.EndsWith("deploy.sh", StringComparison.OrdinalIgnoreCase)
                || !File.Exists(FromProject(value.Substring(0, value.Length - 3) + ".mjs")))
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
                s_setupError = "Git not found: install Git" + (IsWindowsEditor ? " for Windows" : string.Empty) + " (" + GitDownloadUrl + ", default options), then come back here.";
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
                s_setupError = "Git not found: install Git (" + GitDownloadUrl + "), then come back here.";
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
                s_setupError = title + ": could not start " + start.FileName + " (" + exception.Message + ")";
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
                ClearCache();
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
                return title + ": access denied. The kugle-play repo is private: sign in to GitHub with an account that has access to KugleCorp (ask Ugo for an invite), then try again.";
            }
            if (output.Contains("already exists and is not an empty directory"))
            {
                return title + ": the folder " + KuglePlayFolder + " already exists and is not a clone of kugle-play: rename it, then try again.";
            }
            if (output.Contains("Could not resolve host") || output.Contains("unable to access") || output.Contains("ENOTFOUND") || output.Contains("ETIMEDOUT"))
            {
                return title + ": no Internet connection (or GitHub / npm unreachable): check the connection, then try again.";
            }
            return title + ": failed (code " + code + "), see the [" + title + "] lines in the Console.";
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
                bool hasGit = Cached("owner|git", 10.0, () => FindGit() != null);
                EditorGUILayout.HelpBox("Publish: kugle-play (the tool that sends the web builds) is not on this computer. Clone kugle-play downloads it here:\n" + folder
                    + (hasGit ? string.Empty : "\nGit" + (IsWindowsEditor ? " for Windows" : string.Empty) + " is needed first: " + GitDownloadUrl + " (default options)."), MessageType.Warning);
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
            if (!CachedFileExists(WebDeployScriptPath))
            {
                EditorGUILayout.HelpBox("Publish: " + Path.GetFileName(WebDeployScriptPath) + " not found in " + folder + ": kugle-play is old (or Web Deploy Script is wrong). Update kugle-play updates it (git pull).", MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Update kugle-play", "git pull in " + folder + ", then npm install"), GUILayout.Height(22f)))
                {
                    UpdateKuglePlay();
                }
                return;
            }
            DrawNodeProblem();
            if (!Cached("owner|r2", 3.0, () => HasR2Keys))
            {
                EditorGUILayout.HelpBox("Publish: kugle-play/" + KUGLE_PLAY_ENV_FILE + " is missing: ask Ugo for the upload keys (R2 token), to paste in that file (template: " + KUGLE_PLAY_ENV_FILE + ".example)."
                    + (Cached("owner|wrangler", 10.0, () => HasWranglerLogin) ? "\nMeanwhile, Publish goes through wrangler (logged in on this computer): slower, it fails on a slow connection." : string.Empty), MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Open the kugle-play folder", folder), GUILayout.Height(22f)))
                {
                    string example = Path.Combine(folder, KUGLE_PLAY_ENV_FILE + ".example");
                    EditorUtility.RevealInFinder(File.Exists(example) ? example : folder);
                }
            }
        }
        #endregion
    }
}
