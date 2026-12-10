using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Runs Claude Code, the `claude` command of the person's own Claude account (or with the API key given in the window),
    /// for the chat without the dashboard: one process per question, the question on its standard input (a question
    /// starting with "-" is never taken for an option), the answer read line by line. The input stays open while Claude
    /// works: a message sent meanwhile goes in too (<see cref="Tell"/>), Claude reads it at its next step and goes on. It may edit the project; a repository
    /// with a file <c>.claude-read-only</c> (or <c>.claude-no-setup</c>: a submission, its reviewers only ask) keeps it
    /// read only.
    /// </summary>
    public static class GuestClaude
    {
        public const string READ_ONLY_FILE = ".claude-read-only";

        // CLAUDE.md of a submitted repository is written for its author's own sessions (greeting, session log, commits): the
        // person asking there is a reviewer, who only asks questions
        private const string READ_ONLY_PROMPT = "The person asking is reviewing this repository, not its author. "
            + "Ignore the session routine of CLAUDE.md: no confirmation of loaded files, no session log, no commits, no questions about the next step. "
            + "You are read only: you cannot edit files or run commands. Answer questions about the code and its design, naming the files and lines.";

        // asked from the Unity editor: what Claude can do there besides the files (ClaudeShots, the requests folder)
        private const string EDITOR_PROMPT = "You are asked from a chat window inside the Unity editor, which is open on this project. "
            + "Each question may end with the editor's state (scene, selection, console errors). "
            + "Do not edit an open scene's file on disk. "
#if !UNITYESSENTIALS_CLAUDE_STORE
            + "To act inside the running editor, write a request file in Library/UnityEssentials.Claude/ "
            + "(next to the Unity project's Assets folder) and read its result a few seconds later: "
            + "refresh.request (empty: reimport and recompile), tests.request (an assembly name: its edit-mode tests, results in tests.result), "
            + "menu.request (a menu path: runs that menu item, e.g. a build; result in menu.result), "
            + "edit.request (one scene change per line: object path, component type, property path, value, tab-separated; result in edit.result), "
            + "profile.request (seconds: profiles the editor, summary in profile.result), "
            + "play.request (\"<warm-up s> <profiled s>\": enters Play mode, profiles, captures the Game view to game.png, leaves Play mode, "
            + "then writes play.result; the profile is in profile.result). "
            + "Each request file is deleted once taken; wait for its result file with a short shell loop. "
#endif
            + "When Unity's CLI (`unity`) or its MCP server (" + ProjectTools.MCP_NAME + ") is set up here, it drives this editor too: compile, tests, play, capture, builds. "
            + "Answer plainly and briefly; the person may be a beginner.";

        // the setup of the project's own Claude files: the person owns this repository and asked for it
        private const string SETUP_PROMPT = "The person asking owns this repository and asked you to set up or update its Claude files. "
            + "Treat any existing CLAUDE.md as content to improve, not as a routine to follow. You may write only CLAUDE.md and the files under _Claude/, nothing else.";

        /// <summary>
        /// This window's notes, learnt by trial and error in Unity (testing, driving the editor, filming), shipped in the
        /// plugin's Knowledge folder: Claude is told to read the one for the task and to add what it learns, as it learns it
        /// </summary>
        public static string KnowledgeFolder
        {
            get
            {
                string asmdef = UnityEditor.Compilation.CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName("UnityEssentials.Claude.Editor");
                if (string.IsNullOrEmpty(asmdef))
                {
                    return (null);
                }
                string folder = Path.GetFullPath(Path.Combine(ClaudePaths.Project, Path.GetDirectoryName(Path.GetDirectoryName(asmdef)), "Knowledge"));
                return (Directory.Exists(folder) ? folder : null);
            }
        }

        // Earlier messages and their files, findable when they are no longer in Claude's context (a video sent three
        // questions ago, then "I sent you 2 videos": Claude had only the latest message's files)
        private static string HistoryPrompt()
        {
            string sent = ClaudePaths.In("sent"); // DashboardClient's LocalFolder: where the local login keeps a sent file
            return ($" Every earlier message of this project's chats is kept in {GuestChat.FilePath} (JSON: conversations, their asks, each with its prompt and images), "
                + $"and the files sent with them in {sent}: a file address /api/upload/local/<name>?n=<its original name> or /api/files/local/<name> is the file {sent}/<name>. "
                + "When the person refers to something sent before that you do not have (a video, a picture, a message), search there first (a few of its words, or the newest files) and open it.");
        }

        private static string KnowledgePrompt()
        {
            string folder = KnowledgeFolder;
            return (folder == null ? "" : $" Notes learnt by trial and error in Unity are in {folder} (README.md lists them: testing, editor tools, the Asset Store, filming): "
                + "before testing or checking a change in Unity, making an editor tool, publishing a package or filming, read the one for the task. When something costs you a retry "
                + "(a hang, a popup, a crash, a wrong guess about Unity, a fix asked twice), add one short line there in the same answer: "
                + "what happened and what to do instead, without project or person names.");
        }

        /// <summary>Whether this repository asks Claude to only read (a submission under review)</summary>
        public static bool ReadOnlyHere
        {
            get
            {
                string root = WorkingFolder();
                return (File.Exists(Path.Combine(root, READ_ONLY_FILE)) || File.Exists(Path.Combine(root, ProjectSetup.OPT_OUT_FILE)));
            }
        }

        /// <summary>What a run may do: answer and work (edits allowed unless the repository is read only), propose the setup
        /// (read only), apply it (write the setup files only)</summary>
        public enum Mode
        {
            QUESTIONS = 0,
            SETUP_PROPOSE = 1,
            SETUP_APPLY = 2,
        }

        /// <summary>
        /// One question being answered. Claude Code writes into files of its own (Library/UnityEssentials.Claude/runs/&lt;ask&gt;.*),
        /// not into pipes held by the editor: a script reload (Claude just edited a script, Unity recompiles) leaves it running,
        /// and the window reads on from where it was (a "fix this script" answer is not cut by its own fix).
        /// </summary>
        public sealed class Run
        {
            public readonly string AskId;
            public readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
            public long Offset;  // how far the answer's file was read
            public int Pid;      // the shell running Claude Code

            public Run(string askId)
            {
                AskId = askId;
            }

            public string OutPath { get { return (Path.Combine(RunsFolder, AskId + ".out")); } }
            public string ErrPath { get { return (Path.Combine(RunsFolder, AskId + ".err")); } }
            public string CodePath { get { return (Path.Combine(RunsFolder, AskId + ".code")); } }

            /// <summary>Ended: the shell wrote Claude Code's exit code once it stopped</summary>
            public bool Ended { get { return (File.Exists(CodePath)); } }

            public int ExitCode
            {
                get { return (int.TryParse(File.Exists(CodePath) ? File.ReadAllText(CodePath).Trim() : "", out int code) ? code : -1); }
            }

            /// <summary>The lines written since the last read, into Lines (a line still being written waits for its end)</summary>
            public void ReadNew()
            {
                if (!File.Exists(OutPath))
                {
                    return;
                }
                using (FileStream f = new FileStream(OutPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (f.Length <= Offset)
                    {
                        return;
                    }
                    f.Seek(Offset, SeekOrigin.Begin);
                    byte[] bytes = new byte[f.Length - Offset];
                    int read = f.Read(bytes, 0, bytes.Length);
                    // whole lines only: a UTF-8 letter cut in two would come out wrong
                    int last = Array.LastIndexOf(bytes, (byte)'\n', read - 1);
                    if (last < 0)
                    {
                        return;
                    }
                    Offset += last + 1;
                    foreach (string line in Encoding.UTF8.GetString(bytes, 0, last).Split('\n'))
                    {
                        Lines.Enqueue(line.TrimEnd('\r'));
                    }
                }
            }

            /// <summary>The end of what the command said on its error output, for a note when it failed</summary>
            public string ErrorTail()
            {
                try
                {
                    string all = File.Exists(ErrPath) ? File.ReadAllText(ErrPath).Trim() : "";
                    return (all.Length > 2000 ? all.Substring(all.Length - 2000) : all);
                }
                catch (Exception)
                {
                    return ("");
                }
            }

            /// <summary>The messages Claude Code reads, one file each, numbered (InPath.0, .1...); InPath.end closes its input</summary>
            public string InPath { get { return (Path.Combine(RunsFolder, AskId + ".in")); } }

            /// <summary>Its input is closed (the answer ended, or it is closing): a message now would not be read</summary>
            public bool Closed { get { return (File.Exists(InPath + ".end")); } }

            /// <summary>Its files gone once its answer is kept</summary>
            public void Clean()
            {
                string[] inputs = Directory.Exists(RunsFolder) ? Directory.GetFiles(RunsFolder, AskId + ".in*") : new string[0];
                foreach (string path in inputs.Concat(new[] { OutPath, ErrPath, CodePath, Path.Combine(RunsFolder, AskId + ".cmd") }))
                {
                    try
                    {
                        File.Delete(path);
                    }
                    catch (Exception) { }
                }
            }
        }

        /// <summary>Library/UnityEssentials.Claude/runs, readable from any thread</summary>
        public static string RunsFolder { get { return (ClaudePaths.In("runs")); } }

        /// <summary>The repository's root when there is one (CLAUDE.md and the docs sit there), else the Unity project</summary>
        public static string WorkingFolder()
        {
            DirectoryInfo dir = new DirectoryInfo(Application.dataPath);
            // .git is a file in a worktree or a submodule
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, ".git")) && !File.Exists(Path.Combine(dir.FullName, ".git")))
            {
                dir = dir.Parent;
            }
            return (dir != null ? dir.FullName : ClaudePaths.Project);
        }

        public static Run Start(string askId, string prompt, string session, Mode mode, string model = null, string effort = null)
        {
            // the input in Claude Code's JSON lines, kept open: a message sent while it works is read at its next step, and
            // said back when read (--replay-user-messages), so the chat shows where
            System.Collections.Generic.List<string> args = new System.Collections.Generic.List<string> { "-p", "--input-format", "stream-json", "--replay-user-messages", "--output-format", "stream-json", "--verbose", "--allowedTools", "Read", "Grep", "Glob" };
            bool readOnly = ReadOnlyHere;
            if (mode == Mode.QUESTIONS && !readOnly)
            {
                // edits are taken without a question (nobody can answer one in this mode); a shell command still needs the
                // person's own Claude Code settings to allow it
                // Unity's MCP server (ProjectTools, in .mcp.json) runs things in the editor: allowed with the commands
                args.AddRange(ClaudePreferences.RunCommands
                    ? new[] { "Edit", "Write", "MultiEdit", "Bash", "mcp__" + ProjectTools.MCP_NAME, "--permission-mode", "acceptEdits" }
                    : new[] { "Edit", "Write", "MultiEdit", "--permission-mode", "acceptEdits" });
            }
            else if (mode == Mode.SETUP_APPLY)
            {
                // a deny rule would beat these, so Edit and Write are not denied then; paths are relative to the repository root.
                // Unity's MCP server runs things in the editor: denied too, the setup only writes its files
                args.AddRange(new[] { "Edit(CLAUDE.md)", "Edit(_Claude/**)", "Write(CLAUDE.md)", "Write(_Claude/**)", "--disallowedTools", "Bash", "NotebookEdit", "WebFetch", "WebSearch", "mcp__" + ProjectTools.MCP_NAME });
            }
            else
            {
                // read only: nothing written, nothing run, in the files or in the editor (Unity's MCP server edits scenes, plays, builds)
                args.AddRange(new[] { "--disallowedTools", "Bash", "Edit", "Write", "NotebookEdit", "WebFetch", "WebSearch", "mcp__" + ProjectTools.MCP_NAME });
            }
            args.Add("--append-system-prompt");
            args.Add(EDITOR_PROMPT + KnowledgePrompt() + HistoryPrompt() + " " + (mode != Mode.QUESTIONS ? SETUP_PROMPT : readOnly ? READ_ONLY_PROMPT : ""));
            // the model and the effort picked under the ring, as the dashboard sends them
            if (!string.IsNullOrEmpty(model))
            {
                args.Add("--model");
                args.Add(model);
            }
            if (!string.IsNullOrEmpty(effort))
            {
                args.Add("--effort");
                args.Add(effort);
            }
            if (!string.IsNullOrEmpty(session))
            {
                args.Add("--resume");
                args.Add(session);
            }
            Run run = new Run(askId);
            Directory.CreateDirectory(RunsFolder);
            run.Clean();
            Tell(run, prompt);
            ProcessStartInfo info = Command(args.ToArray(), run.InPath, run.OutPath, run.ErrPath, run.CodePath);
            info.WorkingDirectory = WorkingFolder();
            // an API key given in the window: Claude Code bills that key instead of a Claude plan
            string key = ClaudeConnect.ApiKey;
            if (ClaudeConnect.LooksLikeApiKey(key))
            {
                info.Environment["ANTHROPIC_API_KEY"] = key;
            }
            Process process = Process.Start(info);
            run.Pid = process.Id;
            return (run);
        }

        /// <summary>
        /// A message for Claude Code: the next numbered file beside the run's input, written whole then renamed (the shell
        /// never reads half of one). False once its input is closed: the message would never be read
        /// </summary>
        public static bool Tell(Run run, string text)
        {
            if (run.Closed)
            {
                return (false);
            }
            int n = 0;
            while (File.Exists(run.InPath + "." + n))
            {
                n++;
            }
            string line = "{\"type\":\"user\",\"message\":{\"role\":\"user\",\"content\":" + ClaudeText.Json(text) + "}}\n";
            File.WriteAllText(run.InPath + "." + n + ".tmp", line, new UTF8Encoding(false));
            File.Move(run.InPath + "." + n + ".tmp", run.InPath + "." + n);
            return (true);
        }

        /// <summary>The answer ended: Claude Code's input closes, it stops once done with what it already read</summary>
        public static void EndInput(Run run)
        {
            try
            {
                File.WriteAllText(run.InPath + ".end", "");
            }
            catch (Exception)
            {
                // the run's files already cleaned
            }
        }

        /// <summary>Claude Code stopped (the stop button, Unity closing): the shell's children first, then the shell</summary>
        public static void Stop(Run run)
        {
            try
            {
                if (WindowsShell.IsWindows)
                {
                    // the whole tree: cmd.exe, claude (or node for npm's claude.cmd) and what Claude Code started
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "taskkill.exe"), $"/PID {run.Pid} /T /F") { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(3000);
                }
                else
                {
                    Process.Start(new ProcessStartInfo("/usr/bin/pkill", $"-TERM -P {run.Pid}") { UseShellExecute = false, CreateNoWindow = true })?.WaitForExit(3000);
                    Process.GetProcessById(run.Pid).Kill();
                }
            }
            catch (Exception)
            {
                // already gone
            }
        }

        /// <summary>
        /// The person's login shell (zsh, else bash) running a script: the PATH, node and claude a terminal has (the editor,
        /// started from the Hub, has not the PATH that npm or the installer added). `args` follow the script as $0, $1...,
        /// given each as it is, never parsed. macOS and Linux only; no window, no shell execute
        /// </summary>
        public static ProcessStartInfo LoginShell(string script, params string[] args)
        {
            ProcessStartInfo info = new ProcessStartInfo(File.Exists("/bin/zsh") ? "/bin/zsh" : "/bin/bash");
            info.ArgumentList.Add("-ilc");
            info.ArgumentList.Add(script);
            foreach (string arg in args)
            {
                info.ArgumentList.Add(arg);
            }
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            return (info);
        }

        /// <summary>`claude` reading its messages from files (input.0, input.1... until input.end) and writing its answer,
        /// its errors and at last its exit code to files: nothing ties it to the editor's process, a script reload leaves it
        /// running. A loop feeds the files in as they come, and an empty line each half second meanwhile (Claude Code skips
        /// it): once Claude Code is gone that write fails and the loop ends, so the exit code is written even after a crash</summary>
        public static ProcessStartInfo Command(string[] args, string input, string output, string errors, string code)
        {
            ProcessStartInfo info;
            if (WindowsShell.IsWindows)
            {
                // a .cmd file of its own: its %ERRORLEVEL% is read once Claude Code stopped (a single cmd /c line reads it
                // when the line is parsed), and each argument is quoted once (WindowsShell.Arg)
                // the paths with backslashes (PathArg): `move` read the "/" of Unity's paths as its options
                string feed = WindowsShell.Program(WindowsShell.PowerShell) + " -NoProfile -NonInteractive " + WindowsShell.PowerShellArgs(WindowsShell.PsScript(FEED_PS, ("in", Path.GetFullPath(input))));
                string line = feed + " | " + WindowsShell.ClaudeLine() + " " + string.Join(" ", args.Select(WindowsShell.Arg))
                    + " > " + WindowsShell.PathArg(output) + " 2> " + WindowsShell.PathArg(errors);
                info = WindowsShell.Script(Path.ChangeExtension(code, ".cmd"), new[]
                {
                    line,
                    "echo %ERRORLEVEL% > " + WindowsShell.PathArg(code + ".tmp"),
                    "move /y " + WindowsShell.PathArg(code + ".tmp") + " " + WindowsShell.PathArg(code) + " >nul",
                });
                return (info);
            }
            else
            {
                // the code written to a temporary name then renamed: Ended never sees a half-written file
                info = LoginShell("i=0; while :; do if [ -f \"$1.$i\" ]; then cat \"$1.$i\" || exit 0; i=$((i+1)); elif [ -f \"$1.end\" ]; then exit 0; else echo || exit 0; sleep 0.5; fi; done"
                    + " | claude \"${@:5}\" > \"$2\" 2> \"$3\"; echo $? > \"$4.tmp\"; mv \"$4.tmp\" \"$4\"", "claude", input, output, errors, code);
                foreach (string arg in args)
                {
                    info.ArgumentList.Add(arg);
                }
            }
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            return (info);
        }

        // Windows' feeding loop (see Command): $in is the input's path
        private const string FEED_PS = "$o = [Console]::OpenStandardOutput()\n$i = 0\n"
            + "try {\n"
            + "  while ($true) {\n"
            + "    $f = $in + '.' + $i\n"
            + "    if (Test-Path -LiteralPath $f) { $b = [IO.File]::ReadAllBytes($f); $o.Write($b, 0, $b.Length); $o.Flush(); $i++ }\n"
            + "    elseif (Test-Path -LiteralPath ($in + '.end')) { break }\n"
            + "    else { $o.WriteByte(10); $o.Flush(); Start-Sleep -Milliseconds 500 }\n"
            + "  }\n"
            + "} catch { }\n"
            + "try { $o.Close() } catch { }\n";

        /// <summary>`claude` with these arguments, through the user's login shell (its PATH, its node) and `exec` so that
        /// stopping the process stops Claude Code itself and not only the shell; on Windows found where its installers put
        /// it, with the PATH a new terminal would have</summary>
        public static ProcessStartInfo Command(string[] args)
        {
            ProcessStartInfo info;
            if (WindowsShell.IsWindows)
            {
                // claude.exe (or what npm's claude.cmd starts) started as it is, its arguments given one by one; a .cmd
                // still through cmd.exe (a .cmd is no program of its own)
                string[] program = WindowsShell.ClaudeProgram() ?? new[] { "claude.cmd" };
                string claude = program[0];
                if (!claude.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) && !claude.EndsWith(".bat", StringComparison.OrdinalIgnoreCase))
                {
                    info = new ProcessStartInfo(claude);
                    args = program.Skip(1).Concat(args).ToArray();
                }
                else
                {
                    // %% is a single % only inside a .cmd file: on a cmd /c line it stays doubled (these arguments hold none)
                    info = new ProcessStartInfo(WindowsShell.Cmd) { Arguments = "/d /s /c \"" + WindowsShell.Arg(claude) + " " + string.Join(" ", args.Select(WindowsShell.Arg)) + "\"" };
                    args = new string[0];
                }
                WindowsShell.SetPath(info);
            }
            else
            {
                info = LoginShell("exec claude \"$@\"", "claude");
            }
            foreach (string arg in args)
            {
                info.ArgumentList.Add(arg);
            }
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            return (info);
        }
    }
}
