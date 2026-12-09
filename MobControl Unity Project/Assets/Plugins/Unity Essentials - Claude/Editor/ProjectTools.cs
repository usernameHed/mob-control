using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Unity's own tools for coding agents, added by the project's one-click setup, so Claude can drive the editor without
    /// any setup by hand: the Unity CLI (the `unity` command: compile, tests, builds, play and capture), the Pipeline
    /// package (lets the CLI drive this open editor), Unity's MCP server for Claude Code in the project's .mcp.json, and
    /// Unity's plugin for Claude Code (its skills). Each one is looked up (files only, cheap), shown as a line of the setup
    /// card, and installed only when Apply is pressed: in processes of their own that write a log and an exit code under
    /// Library/UnityEssentials.Claude/setup/ (a script reload leaves them running, their state is read from those files).
    /// Nothing throws: a step that cannot run (no network, an old Unity, no `claude`) is logged and shown, the rest goes on.
    /// </summary>
    public static class ProjectTools
    {
        public const string CLI_DOCS_URL = "https://docs.unity.com/en-us/unity-cli/use-unity-cli";
        private const string INSTALL_SH = "curl -fsSL https://unity.com/install.sh | bash";
        // Windows: Unity's installer piped into iex never ends with an error code (it avoids `exit`, which would close the
        // caller's window): whether unity.exe is there afterwards says if it worked. TLS 1.2 and no progress bar for an older
        // Windows PowerShell 5.1
        private const string INSTALL_PS1 = @"$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
irm https://unity.com/install.ps1 | iex
$bin = if ($env:UNITY_CLI_HOME) { Join-Path $env:UNITY_CLI_HOME 'bin' } else { Join-Path $env:LOCALAPPDATA 'Unity\bin' }
if (-not (Test-Path -LiteralPath (Join-Path $bin 'unity.exe'))) { Write-Output ('unity.exe was not installed in ' + $bin); exit 1 }
exit 0
";
        private const string PIPELINE_PACKAGE = "com.unity.pipeline";
        public const string MCP_NAME = "unity-editor-mcp"; // the name Unity's own `unity mcp configure claude-code` gives it
        private const string MARKETPLACE = "anthropics/claude-plugins-official";
        private const string PLUGIN = "unity@claude-plugins-official";

        private const string APPLIED_KEY = "UnityEssentials.Claude.ToolsApplied";
        private const string ADDING_KEY = "UnityEssentials.Claude.PipelineAddingSince";

        public enum State
        {
            MISSING = 0,  // added by Apply
            PRESENT = 1,  // already there
            WORKING = 2,  // being installed
            DONE = 3,     // installed by this setup
            FAILED = 4,   // tried, did not work (the note says why)
            SKIPPED = 5,  // cannot be done here (the note says why)
        }

        public sealed class Item
        {
            public string Id;
            public string Title;
            public State State;
            public string Note;
        }

        private const string CLI = "unity-cli", PIPELINE = "pipeline", MCP = "mcp", SKILLS = "skills";
        public const string WHISPER = "whisper"; // installed by its own button only: never by Apply (a big download)

        // found on the main thread when the scripts load: the background checks never touch Application
        private static string s_root, s_project, s_folder;
        private static bool s_unity6;
        private static string s_cliVersion;
        private static Task s_versionCheck;
        private static List<Item> s_items;
        private static double s_itemsAt = -10;
        private static AddRequest s_adding;

        [InitializeOnLoadMethod]
        private static void FindFolders()
        {
            s_root = GuestClaude.WorkingFolder();
            s_project = ClaudePaths.Project;
            s_folder = ClaudePaths.In("setup");
            int.TryParse(Application.unityVersion.Split('.')[0], out int major);
            s_unity6 = major >= 6000;
            if (Applied)
            {
                // Apply was pressed before this reload: what waits for the CLI is picked up again
                EditorApplication.update -= Follow;
                EditorApplication.update += Follow;
            }
        }

        /// <summary>Apply was pressed in this editor session (kept through script reloads)</summary>
        public static bool Applied
        {
            get { return (SessionState.GetBool(APPLIED_KEY, false)); }
        }

        // ---- What is there ----

        /// <summary>The `unity` command, where Unity's installer, Homebrew or winget put it, or on the PATH; null when absent</summary>
        public static string CliPath()
        {
            bool windows = Application.platform == RuntimePlatform.WindowsEditor;
            string exe = windows ? "unity.exe" : "unity";
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            List<string> places = new List<string>();
            string custom = Environment.GetEnvironmentVariable("UNITY_CLI_HOME");
            if (!string.IsNullOrEmpty(custom))
            {
                places.Add(Path.Combine(custom, "bin", exe));
            }
            if (windows)
            {
                // where install.ps1 and winget put it, then the user's and machine's PATH (the editor's may be older)
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                places.Add(Path.Combine(home, ".unity", "bin", exe));
                places.Add(Path.Combine(local, "Unity", "bin", exe));
                places.Add(Path.Combine(local, "Microsoft", "WinGet", "Links", exe));
                string found = WindowsShell.Find(exe);
                if (found != null)
                {
                    places.Add(found);
                }
            }
            else
            {
                places.Add(Path.Combine(home, ".unity", "bin", exe));
                places.Add(Path.Combine(home, ".local", "bin", exe));
                places.Add("/opt/homebrew/bin/" + exe);
                places.Add("/usr/local/bin/" + exe);
            }
            foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
            {
                try
                {
                    if (!string.IsNullOrEmpty(dir))
                    {
                        // a Windows PATH entry may be in quotes: Path.Combine refused the quote and the whole lookup failed
                        places.Add(Path.Combine(dir.Trim().Trim('"'), exe));
                    }
                }
                catch (ArgumentException)
                {
                    // not a folder name
                }
            }
            return (places.FirstOrDefault(File.Exists));
        }

        /// <summary>Each tool's line, looked up again at most once a second (a few small files read)</summary>
        public static List<Item> Items()
        {
            double now = EditorApplication.timeSinceStartup;
            if (s_items != null && now - s_itemsAt < 1)
            {
                return (s_items);
            }
            s_itemsAt = now;
            s_items = new List<Item> { CliItem(), PipelineItem(), null, SkillsItem() };
            s_items[2] = McpItem(s_items[0]);
            if (LocalWhisper.Supported)
            {
                s_items.Add(WhisperItem());
            }
            return (s_items);
        }

        private static Item CliItem()
        {
            Item item = new Item { Id = CLI, Title = "Unity CLI" };
            string path = CliPath();
            if (path != null)
            {
                CheckVersion(path);
                item.State = JobCode(CLI) == 0 ? State.DONE : State.PRESENT;
                item.Note = "the unity command" + (string.IsNullOrEmpty(s_cliVersion) ? "" : " " + s_cliVersion) + ": compile, tests, builds, play and capture";
                return (item);
            }
            if (Application.platform == RuntimePlatform.LinuxEditor && !File.Exists("/usr/bin/curl") && !File.Exists("/bin/curl"))
            {
                return (Skip(item, "needs curl: see Unity's page to install it by hand"));
            }
            return (FromJob(item, CLI, "installs Unity's unity command (from unity.com, no password asked)"));
        }

        private static Item PipelineItem()
        {
            Item item = new Item { Id = PIPELINE, Title = "Unity Pipeline package" };
            if (!s_unity6)
            {
                return (Skip(item, "needs Unity 6 or newer"));
            }
            if (InManifest())
            {
                if (SessionState.GetFloat(ADDING_KEY, -1) >= 0)
                {
                    // added while the scripts reloaded (the package's own compile): its request was lost, not its result
                    SessionState.EraseFloat(ADDING_KEY);
                    WriteCode(PIPELINE, 0);
                }
                item.State = JobCode(PIPELINE) == 0 ? State.DONE : State.PRESENT;
                item.Note = PIPELINE_PACKAGE + ": lets the CLI and Claude drive this open editor";
                return (item);
            }
            double since = SessionState.GetFloat(ADDING_KEY, -1);
            if ((s_adding != null && !s_adding.IsCompleted) || (since >= 0 && EditorApplication.timeSinceStartup - since < 180))
            {
                item.State = State.WORKING;
                item.Note = "adding " + PIPELINE_PACKAGE + "...";
                return (item);
            }
            return (FromJob(item, PIPELINE, "adds " + PIPELINE_PACKAGE + ": lets the CLI and Claude drive this open editor"));
        }

        private static Item McpItem(Item cli)
        {
            Item item = new Item { Id = MCP, Title = "Unity MCP server" };
            if (ReadOr(McpFile, "").Contains("\"" + MCP_NAME + "\""))
            {
                item.State = JobCode(MCP) == 0 ? State.DONE : State.PRESENT;
                item.Note = ".mcp.json: Claude Code uses the editor through it";
                return (item);
            }
            if (Applied && (cli.State == State.FAILED || cli.State == State.SKIPPED))
            {
                return (Skip(item, "needs the Unity CLI"));
            }
            if (Applied && cli.State == State.WORKING)
            {
                item.State = State.WORKING;
                item.Note = "waits for the Unity CLI";
                return (item);
            }
            return (FromJob(item, MCP, "added to .mcp.json: Claude Code uses the editor through it"));
        }

        private static Item SkillsItem()
        {
            Item item = new Item { Id = SKILLS, Title = "Unity skills for Claude" };
            if (SkillsThere())
            {
                item.State = JobCode(SKILLS) == 0 ? State.DONE : State.PRESENT;
                item.Note = "Unity's plugin for Claude Code: UI, 2D, shaders, in-app purchases...";
                return (item);
            }
            return (FromJob(item, SKILLS, "Unity's plugin for Claude Code, in this project: UI, 2D, shaders, in-app purchases..."));
        }

        private static Item WhisperItem()
        {
            Item item = new Item { Id = WHISPER, Title = "Better speech (Whisper)" };
            if (LocalWhisper.Ready)
            {
                item.State = LocalWhisper.InstalledNow ? State.DONE : State.PRESENT;
                item.Note = "click to talk written by Whisper on this computer, any language";
            }
            else if (LocalWhisper.Installing)
            {
                item.State = State.WORKING;
                item.Note = LocalWhisper.Progress + "...";
            }
            else if (LocalWhisper.Failed != null)
            {
                item.State = State.FAILED;
                item.Note = "did not work: " + LocalWhisper.Failed;
            }
            else
            {
                item.State = State.MISSING;
                item.Note = "click to talk written by Whisper on this computer, any language (" + LocalWhisper.SIZE_TEXT + ", once for every project)";
            }
            return (item);
        }

        private static Item Skip(Item item, string why)
        {
            item.State = State.SKIPPED;
            item.Note = why;
            return (item);
        }

        /// <summary>A tool not there yet: being installed, failed, or to install</summary>
        private static Item FromJob(Item item, string id, string what)
        {
            int code = JobCode(id);
            if (code > 0)
            {
                item.State = State.FAILED;
                item.Note = FailNote(id);
            }
            else if (code < 0 && File.Exists(JobFile(id, "log")) && Applied)
            {
                item.State = State.WORKING;
                item.Note = "installing...";
            }
            else
            {
                item.State = State.MISSING;
                item.Note = what;
            }
            return (item);
        }

        private static string FailNote(string id)
        {
            string log = Tail(id);
            if (Regex.IsMatch(log, "resolve host|network|timed out|connection|offline|unreachable", RegexOptions.IgnoreCase))
            {
                return ("no network? Not installed (Apply again later)");
            }
            if (Regex.IsMatch(log, "command not found|not recognized", RegexOptions.IgnoreCase))
            {
                return (id == SKILLS ? "needs Claude Code's claude command" : "a command it needs is missing");
            }
            return ("did not work: " + (log.Length > 0 ? log.Split('\n').Last(l => l.Trim().Length > 0).Trim() : "see the log"));
        }

        private static bool InManifest()
        {
            return (ReadOr(Path.Combine(s_project, "Packages", "manifest.json"), "").Contains("\"" + PIPELINE_PACKAGE + "\""));
        }

        private static readonly Regex PluginOn = new Regex("\"unity@[^\"]+\"\\s*:\\s*true");

        /// <summary>Unity's plugin on for this project or for every project, or its skills copied by `unity skill install`</summary>
        private static bool SkillsThere()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return (PluginOn.IsMatch(ReadOr(Path.Combine(s_root, ".claude", "settings.json"), ""))
                || PluginOn.IsMatch(ReadOr(Path.Combine(s_root, ".claude", "settings.local.json"), ""))
                || PluginOn.IsMatch(ReadOr(Path.Combine(home, ".claude", "settings.json"), ""))
                || Directory.Exists(Path.Combine(home, ".claude", "skills", "unity-cli")));
        }

        private static string McpFile { get { return (Path.Combine(s_root, ".mcp.json")); } }

        /// <summary>The version of the CLI, asked once off the main thread (it starts a process)</summary>
        private static void CheckVersion(string path)
        {
            if (s_versionCheck != null)
            {
                return;
            }
            s_versionCheck = Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo info = new ProcessStartInfo(path, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true };
                    info.Environment["UNITY_NO_BANNER"] = "1";
                    info.Environment["UNITY_NON_INTERACTIVE"] = "1";
                    using (Process p = Process.Start(info))
                    {
                        p.StandardInput.Close();
                        p.BeginErrorReadLine();
                        Task<string> output = p.StandardOutput.ReadToEndAsync();
                        if (p.WaitForExit(10000))
                        {
                            Match m = Regex.Match(output.Result, @"\d+\.\d+\.\d+[\w.-]*");
                            s_cliVersion = m.Success ? m.Value : "";
                        }
                        else
                        {
                            p.Kill();
                        }
                    }
                }
                catch (Exception)
                {
                    s_cliVersion = "";
                }
            });
        }

        // ---- Apply ----

        /// <summary>
        /// Adds what is missing: the CLI and the skills in processes of their own, the package through the Package Manager
        /// (it answers later), the MCP server once the CLI is there. Returns at once. <paramref name="only"/>: just that tool
        /// (its "Install" button on the card), with the CLI too for the MCP server, which needs it.
        /// </summary>
        public static void Apply(string only = null)
        {
            if (only == WHISPER)
            {
                _ = LocalWhisper.Install();
                s_items = null;
                EditorApplication.update -= Follow;
                EditorApplication.update += Follow;
                return;
            }
            Func<string, bool> wanted = id => only == null || only == id || (only == MCP && id == CLI);
            try
            {
                SessionState.SetBool(APPLIED_KEY, true);
                Directory.CreateDirectory(s_folder);
                s_items = null;
                List<Item> items = Items();
                if (wanted(CLI) && (items[0].State == State.MISSING || items[0].State == State.FAILED))
                {
                    StartJob(CLI, WindowsShell.IsWindows
                        ? WindowsShell.Arg(WindowsShell.PowerShell) + " -NoProfile -NonInteractive " + WindowsShell.PowerShellArgs(INSTALL_PS1)
                        : INSTALL_SH);
                }
                if (wanted(SKILLS) && (items[3].State == State.MISSING || items[3].State == State.FAILED))
                {
                    // the marketplace is Claude Code's official one (often there already: its "already" error is ignored)
                    if (WindowsShell.IsWindows)
                    {
                        // ClaudeLine: claude.exe, or what npm's claude.cmd starts (`call` for a .cmd still: without it the
                        // job's own .cmd file would end there, before its exit code is written)
                        string claude = WindowsShell.ClaudeLine();
                        StartJob(SKILLS, "(" + claude + " plugin marketplace add " + MARKETPLACE + " >nul 2>&1) & " + claude + " plugin install " + PLUGIN + " --scope project", withApiKey: true);
                    }
                    else
                    {
                        StartJob(SKILLS, "claude plugin marketplace add " + MARKETPLACE + " >/dev/null 2>&1; claude plugin install " + PLUGIN + " --scope project", withApiKey: true);
                    }
                }
                if (wanted(PIPELINE) && (items[1].State == State.MISSING || items[1].State == State.FAILED))
                {
                    AddPipeline();
                }
                s_items = null;
                EditorApplication.update -= Follow;
                EditorApplication.update += Follow;
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("Claude setup: the Unity tools could not be added (" + e.Message + "). The rest of the setup goes on.");
            }
        }

        private static double s_nextFollow;

        /// <summary>After Apply: writes the MCP server once the CLI is there, logs what failed; stops when nothing waits</summary>
        private static void Follow()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < s_nextFollow)
            {
                return;
            }
            s_nextFollow = now + 1;
            try
            {
                s_items = null;
                List<Item> items = Items();
                Item cli = items[0], mcp = items[2];
                if ((cli.State == State.PRESENT || cli.State == State.DONE) && (mcp.State == State.MISSING || mcp.State == State.FAILED))
                {
                    WriteMcp();
                    s_items = null;
                    items = Items();
                }
                foreach (Item item in items.Where(i => i.State == State.FAILED && !s_logged.Contains(i.Id)))
                {
                    s_logged.Add(item.Id);
                    UnityEngine.Debug.LogWarning($"Claude setup: {item.Title} not added ({item.Note}).\n{Tail(item.Id)}");
                }
                if (!items.Any(i => i.State == State.WORKING))
                {
                    EditorApplication.update -= Follow;
                }
            }
            catch (Exception e)
            {
                EditorApplication.update -= Follow;
                UnityEngine.Debug.LogWarning("Claude setup: " + e.Message);
            }
        }

        private static readonly HashSet<string> s_logged = new HashSet<string>();

        /// <summary>The package through the Package Manager: the newest one for this Unity, from Unity's registry</summary>
        private static void AddPipeline()
        {
            SessionState.SetFloat(ADDING_KEY, (float)EditorApplication.timeSinceStartup);
            File.Delete(JobFile(PIPELINE, "code"));
            s_adding = Client.Add(PIPELINE_PACKAGE);
            EditorApplication.update -= WaitPipeline;
            EditorApplication.update += WaitPipeline;
        }

        private static void WaitPipeline()
        {
            if (s_adding == null || !s_adding.IsCompleted)
            {
                return;
            }
            EditorApplication.update -= WaitPipeline;
            SessionState.EraseFloat(ADDING_KEY);
            bool ok = s_adding.Status == StatusCode.Success;
            File.WriteAllText(JobFile(PIPELINE, "log"), ok ? "added " + s_adding.Result?.packageId : (s_adding.Error?.message ?? "unknown error"));
            File.WriteAllText(JobFile(PIPELINE, "code"), ok ? "0" : "1");
            s_adding = null;
            s_items = null;
        }

        /// <summary>
        /// The MCP server for Claude Code in the repository's .mcp.json (shared with the team: `unity` from the PATH, the
        /// Unity project by its path from the repository), and allowed in this computer's .claude/settings.local.json so
        /// Claude Code in a terminal does not ask first. Existing entries are kept. The window's own `claude -p` runs load
        /// .mcp.json servers without any approval; a terminal's `claude mcp list` shows "Pending approval" until the folder
        /// is trusted (Claude Code reads settings.local.json approvals only in a trusted folder), then this entry applies.
        /// </summary>
        private static void WriteMcp()
        {
            try
            {
                string relative = PathFromRoot();
                string entry = "\"" + MCP_NAME + "\": {\n      \"type\": \"stdio\",\n      \"command\": " + ClaudeText.Json(McpCommand()) + ",\n      \"args\": [\"mcp\", \"--tool-groups\", \"--project-path\", " + ClaudeText.Json(relative) + "]\n    }";
                string json = ReadOr(McpFile, "").Trim();
                json = json.Length == 0 ? "{\n  \"mcpServers\": {\n    " + entry + "\n  }\n}\n" : InsertInObject(json, "mcpServers", "\n    " + entry);
                File.WriteAllText(McpFile, json, new UTF8Encoding(false));

                string local = Path.Combine(s_root, ".claude", "settings.local.json");
                string settings = ReadOr(local, "").Trim();
                if (!settings.Contains("\"" + MCP_NAME + "\""))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(local));
                    settings = settings.Length == 0
                        ? "{\n  \"enabledMcpjsonServers\": [\"" + MCP_NAME + "\"]\n}\n"
                        : InsertInArray(settings, "enabledMcpjsonServers", "\"" + MCP_NAME + "\"");
                    File.WriteAllText(local, settings, new UTF8Encoding(false));
                }
                File.WriteAllText(JobFile(MCP, "code"), "0");
            }
            catch (Exception e)
            {
                File.WriteAllText(JobFile(MCP, "log"), e.Message);
                File.WriteAllText(JobFile(MCP, "code"), "1");
            }
        }

        /// <summary>`unity` from the PATH (the same for the whole team); on Windows its full path when the CLI's folder is on no
        /// PATH Claude Code would see (Claude Code starts the server without a shell)</summary>
        private static string McpCommand()
        {
            if (!WindowsShell.IsWindows)
            {
                return ("unity");
            }
            string cli = CliPath();
            if (cli == null)
            {
                return ("unity");
            }
            string dir = Path.GetDirectoryName(cli);
            foreach (EnvironmentVariableTarget target in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
            {
                try
                {
                    if ((Environment.GetEnvironmentVariable("PATH", target) ?? "").Split(';').Any(d => string.Equals(d.Trim().TrimEnd('\\'), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)))
                    {
                        return ("unity");
                    }
                }
                catch (Exception) { }
            }
            return (cli.Replace('\\', '/'));
        }

        /// <summary>The Unity project from the repository root: "." when they are the same folder</summary>
        private static string PathFromRoot()
        {
            string relative = Path.GetRelativePath(s_root, s_project).Replace('\\', '/');
            return (string.IsNullOrEmpty(relative) ? "." : relative);
        }

        /// <summary>A member added to the JSON object under this key (the key made when absent); the rest left as written</summary>
        private static string InsertInObject(string json, string key, string member)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\\{");
            if (m.Success)
            {
                int at = m.Index + m.Length;
                bool empty = Regex.IsMatch(json.Substring(at), "^\\s*\\}");
                return (json.Insert(at, member + (empty ? "\n  " : ",")));
            }
            int open = json.IndexOf('{');
            bool bare = Regex.IsMatch(json.Substring(open + 1), "^\\s*\\}");
            return (json.Insert(open + 1, "\n  \"" + key + "\": {" + member + "\n  }" + (bare ? "\n" : ",")));
        }

        /// <summary>A value added to the JSON array under this key (the key made when absent)</summary>
        private static string InsertInArray(string json, string key, string value)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\\[");
            if (m.Success)
            {
                int at = m.Index + m.Length;
                bool empty = Regex.IsMatch(json.Substring(at), "^\\s*\\]");
                return (json.Insert(at, value + (empty ? "" : ", ")));
            }
            int open = json.IndexOf('{');
            bool bare = Regex.IsMatch(json.Substring(open + 1), "^\\s*\\}");
            return (json.Insert(open + 1, "\n  \"" + key + "\": [" + value + "]" + (bare ? "\n" : ",")));
        }

        // ---- Jobs: a command in a process of its own, its output in <id>.log, its exit code in <id>.code at the end ----

        private static string JobFile(string id, string kind)
        {
            return (Path.Combine(s_folder, id + "." + kind));
        }

        /// <summary>The job's exit code: -1 while it runs or when it never ran</summary>
        private static int JobCode(string id)
        {
            return (int.TryParse(ReadOr(JobFile(id, "code"), "").Trim(), out int code) ? code : -1);
        }

        private static void WriteCode(string id, int code)
        {
            try
            {
                Directory.CreateDirectory(s_folder);
                File.WriteAllText(JobFile(id, "code"), code.ToString());
            }
            catch (Exception) { }
        }

        /// <summary>A command run in the background, its output and exit code in the setup folder. `withApiKey`: the API key
        /// given in the window goes in its environment (only `claude` itself needs it, never a downloaded installer)</summary>
        private static void StartJob(string id, string command, bool withApiKey = false)
        {
            string log = JobFile(id, "log"), code = JobFile(id, "code");
            try
            {
                File.Delete(code);
                File.WriteAllText(log, "");
                ProcessStartInfo info;
                if (WindowsShell.IsWindows)
                {
                    // a script file: its %ERRORLEVEL% is read after the command, not when the line is parsed; nothing read
                    // from the keyboard (an installer's question would wait forever)
                    info = WindowsShell.Script(JobFile(id, "cmd"), new[]
                    {
                        "(" + command + ") < nul > " + WindowsShell.PathArg(log) + " 2>&1",
                        "echo %ERRORLEVEL% > " + WindowsShell.PathArg(code + ".tmp"),
                        "move /y " + WindowsShell.PathArg(code + ".tmp") + " " + WindowsShell.PathArg(code) + " >nul",
                    });
                }
                else
                {
                    // a login shell: the PATH a terminal has (claude from npm, curl), as GuestClaude runs claude; pipefail: a
                    // download that failed fails the job, not the shell it was piped into
                    info = GuestClaude.LoginShell("set -o pipefail; { " + command + "; } < /dev/null > \"$1\" 2>&1; echo $? > \"$2.tmp\"; mv \"$2.tmp\" \"$2\"", id, log, code);
                }
                info.WorkingDirectory = s_root;
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.Environment["UNITY_NON_INTERACTIVE"] = "1";
                info.Environment["UNITY_NO_BANNER"] = "1";
                string key = withApiKey ? ClaudeConnect.ApiKey : null;
                if (ClaudeConnect.LooksLikeApiKey(key))
                {
                    info.Environment["ANTHROPIC_API_KEY"] = key;
                }
                Process.Start(info)?.Dispose();
            }
            catch (Exception e)
            {
                File.WriteAllText(log, e.Message);
                File.WriteAllText(code, "1");
            }
        }

        private static string Tail(string id)
        {
            string all = ReadOr(JobFile(id, "log"), "").Trim();
            return (all.Length > 1500 ? all.Substring(all.Length - 1500) : all);
        }

        private static string ReadOr(string path, string fallback)
        {
            try
            {
                return (File.Exists(path) ? File.ReadAllText(path) : fallback);
            }
            catch (Exception)
            {
                return (fallback);
            }
        }

        // ---- For Claude: what the proposal of the setup should say about them ----

        /// <summary>One line per tool for the setup's instructions: there already, or added when Apply is pressed</summary>
        public static string Summary()
        {
            return (string.Join("; ", Items().Select(i => i.Title + ": " + (i.State == State.PRESENT || i.State == State.DONE ? "installed"
                : i.State == State.SKIPPED ? "not available here (" + i.Note + ")" : "added when the user presses Apply"))));
        }

        /// <summary>The Unity project's folder from the repository root, for the commands CLAUDE.md gives</summary>
        public static string ProjectFromRoot { get { return (PathFromRoot()); } }

        // ---- The lines on the setup card ----

        /// <summary>The tools as lines, kept up to date every second while shown (nothing runs once it is gone)</summary>
        public static VisualElement View()
        {
            VisualElement list = new VisualElement();
            list.AddToClassList("setup-tools");
            Fill(list);
            list.schedule.Execute(() => Fill(list)).Every(1000);
            return (list);
        }

        private static void Fill(VisualElement list)
        {
            List<Item> items = Items();
            string key = string.Join("|", items.Select(i => i.State + i.Note));
            if (list.userData as string == key)
            {
                return;
            }
            list.userData = key;
            list.Clear();
            foreach (Item item in items)
            {
                VisualElement row = new VisualElement();
                row.AddToClassList("setup-tool");
                Label mark = new Label(Mark(item.State));
                mark.AddToClassList("setup-tool-mark");
                mark.EnableInClassList("step-done", item.State == State.PRESENT || item.State == State.DONE);
                mark.EnableInClassList("setup-tool-off", item.State == State.FAILED || item.State == State.SKIPPED);
                row.Add(mark);
                VisualElement text = new VisualElement();
                text.AddToClassList("setup-tool-text");
                VisualElement head = new VisualElement();
                head.AddToClassList("setup-tool-head");
                Label title = new Label(item.Title);
                title.AddToClassList("setup-tool-title");
                head.Add(title);
                if (item.State == State.MISSING || item.State == State.FAILED)
                {
                    // installs this one now, without waiting for Apply ("make the + and 'on Apply' a button")
                    string id = item.Id;
                    Action now = () =>
                    {
                        Apply(id);
                        s_items = null;
                        list.userData = null;
                        Fill(list);
                    };
                    Button install = new Button(now) { text = item.State == State.FAILED ? "Try again" : "Install" };
                    install.AddToClassList("setup-tool-install");
                    install.tooltip = "Install " + item.Title + " now";
                    install.RegisterCallback<ClickEvent>(e => e.StopPropagation()); // not the row's own click (Unity's page)
                    head.Add(install);
                    mark.RegisterCallback<ClickEvent>(e =>
                    {
                        e.StopPropagation();
                        now();
                    });
                    mark.tooltip = install.tooltip;
                }
                else
                {
                    Label state = new Label(StateText(item.State));
                    state.AddToClassList("setup-tool-state");
                    state.EnableInClassList("step-done", item.State == State.PRESENT || item.State == State.DONE);
                    state.EnableInClassList("setup-tool-off", item.State == State.SKIPPED);
                    head.Add(state);
                }
                text.Add(head);
                Label note = new Label(item.Note);
                note.AddToClassList("setup-tool-note");
                text.Add(note);
                row.Add(text);
                if (item.Id == CLI && (item.State == State.FAILED || item.State == State.SKIPPED))
                {
                    row.tooltip = "Unity's page about installing it by hand: " + CLI_DOCS_URL;
                    row.RegisterCallback<ClickEvent>(_ => Application.OpenURL(CLI_DOCS_URL));
                }
                list.Add(row);
            }
        }

        private static string StateText(State state)
        {
            switch (state)
            {
                case State.PRESENT:
                    return ("already there");
                case State.DONE:
                    return ("added");
                case State.WORKING:
                    return ("installing");
                case State.FAILED:
                    return ("not added");
                case State.SKIPPED:
                    return ("skipped");
                default:
                    return ("on Apply");
            }
        }

        private static string Mark(State state)
        {
            switch (state)
            {
                case State.PRESENT:
                case State.DONE:
                    return ("✓");
                case State.WORKING:
                    return ("…");
                case State.FAILED:
                    return ("!");
                case State.SKIPPED:
                    return ("–");
                default:
                    return ("+");
            }
        }
    }
}
