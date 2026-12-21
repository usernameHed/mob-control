using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Runs the shell commands of the setups (before / after a build) and opens a terminal for a step the user watches.
    /// Run / RunLines wait for the end (with a timeout and a cancel button), so a "before build" command is really done
    /// before the build: cmd.exe /C on Windows, a login shell (zsh on macOS, bash on Linux) elsewhere. The commands are
    /// written to a script file in Temp/ (never pasted into an argument line), and only their first word is logged
    /// (a command can hold a token).
    /// </summary>
    public static class ExtWindowComands
    {
        /// default time a command may take before it is stopped (10 min)
        public const int DEFAULT_TIMEOUT_SECONDS = 600;

        private const string SCRIPTS_FOLDER = "Temp/UnityEssentials.Builds";
        private static int s_scriptCount;

        /// runs one command line and waits for it (see RunLines)
        public static void Execute(string commandeLine)
        {
            RunLines(new[] { commandeLine }, null, DEFAULT_TIMEOUT_SECONDS);
        }

        /// Windows: runs the lines one after the other (as cmd's "&" did) and waits for the end. Kept for older callers:
        /// RunLines does the same on every platform
        public static void ExecuteMultiple(params string[] commandeLine)
        {
            RunLines(commandeLine, null, DEFAULT_TIMEOUT_SECONDS);
        }

        /// <summary>
        /// Runs the lines as one script (cmd.exe on Windows, a login shell on macOS / Linux) in workingDirectory (the
        /// project folder when empty), and waits for its end: at most timeoutSeconds, with a progress bar that can
        /// cancel it. Returns true when it ended with the exit code 0. Never throws: a failure is logged.
        /// </summary>
        public static bool RunLines(string[] lines, string workingDirectory, int timeoutSeconds = DEFAULT_TIMEOUT_SECONDS)
        {
            if (lines == null || lines.Length == 0)
            {
                return true;
            }
            string name = Preview(lines);
            if (string.IsNullOrEmpty(workingDirectory))
            {
                workingDirectory = ProjectFolder;
            }
            Process process = null;
            try
            {
                string script = WriteScript(lines, workingDirectory);
                ProcessStartInfo start = new ProcessStartInfo
                {
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                };
#if UNITY_EDITOR_WIN
                start.FileName = "cmd.exe";
                //  /S: the outer quotes are removed and the rest is kept as it is (the path of the script, quoted)
                start.Arguments = "/D /S /C \"\"" + script + "\"\"";
#else
                start.FileName = File.Exists("/bin/zsh") ? "/bin/zsh" : "/bin/bash";
                //a login shell: the PATH of a terminal (Homebrew, pod, python...)
                start.Arguments = "-l " + QuoteArgument(script);
                AddUtf8Locale(start);
#endif
                StringBuilder output = new StringBuilder();
                process = new Process { StartInfo = start };
                process.OutputDataReceived += (sender, e) => Append(output, e.Data);
                process.ErrorDataReceived += (sender, e) => Append(output, e.Data);
                Debug.Log("Running: " + name);
                process.Start();
                //nothing to type: a command that asks for input gets an end of file instead of waiting forever
                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                DateTime end = DateTime.Now.AddSeconds(Mathf.Max(1, timeoutSeconds));
                bool canceled = false;
                bool timedOut = false;
                try
                {
                    while (!process.WaitForExit(200))
                    {
                        if (DateTime.Now > end)
                        {
                            timedOut = true;
                            break;
                        }
                        float waited = (float)(timeoutSeconds - (end - DateTime.Now).TotalSeconds);
                        if (EditorUtility.DisplayCancelableProgressBar("Running " + name, "Waiting for the command to end (" + Mathf.RoundToInt(waited) + " s)", waited / timeoutSeconds))
                        {
                            canceled = true;
                            break;
                        }
                    }
                }
                finally
                {
                    EditorUtility.ClearProgressBar();
                }
                if (canceled || timedOut)
                {
                    Kill(process);
                    Debug.LogError(name + (canceled ? " was canceled." : " was stopped: it took more than " + timeoutSeconds + " s.") + Tail(output));
                    return false;
                }
                //the last lines of output come after the exit
                process.WaitForExit();
                if (process.ExitCode != 0)
                {
                    Debug.LogError(name + " failed (exit code " + process.ExitCode + ")." + Tail(output));
                    return false;
                }
                Debug.Log(name + " done." + Tail(output));
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError("Unable to run " + name + ": " + e.Message);
                return false;
            }
            finally
            {
                process?.Dispose();
            }
        }

        /// <summary>
        /// Opens a terminal running the lines, for a step the user watches (an upload that asks for a code...). Does not
        /// wait. macOS: a .command file opened with Terminal (no AppleScript, nothing to escape). Windows: a new cmd
        /// window that stays open at the end. Linux: no terminal is known, the lines run like RunLines.
        /// </summary>
        public static void ExecuteMultipleOnMac(params string[] commandLine)
        {
            if (commandLine == null || commandLine.Length == 0)
            {
                return;
            }
            try
            {
#if UNITY_EDITOR_OSX
                string script = WriteScript(commandLine, ProjectFolder, ".command");
                Process.Start(new ProcessStartInfo
                {
                    FileName = "/usr/bin/open",
                    Arguments = "-a Terminal " + QuoteArgument(script),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                })?.Dispose();
                Debug.Log("Opened in Terminal: " + Preview(commandLine));
#elif UNITY_EDITOR_WIN
                string script = WriteScript(commandLine, ProjectFolder);
                Process.Start(new ProcessStartInfo
                {
                    FileName = "cmd.exe",
                    Arguments = "/D /S /K \"\"" + script + "\"\"",
                    UseShellExecute = true,
                })?.Dispose();
                Debug.Log("Opened in a terminal: " + Preview(commandLine));
#else
                RunLines(commandLine, null, DEFAULT_TIMEOUT_SECONDS);
#endif
            }
            catch (Exception e)
            {
                Debug.LogError("Unable to open a terminal for " + Preview(commandLine) + ": " + e.Message);
            }
        }

        /// the folder of the project (the parent of Assets)
        public static string ProjectFolder => Path.GetDirectoryName(Application.dataPath);

        /// the first word of the first line (a program name), never its arguments: they can hold a token
        public static string Preview(string[] lines)
        {
            string first = null;
            int count = 0;
            foreach (string line in lines)
            {
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }
                count++;
                if (first == null)
                {
                    string trimmed = line.Trim();
                    int space = trimmed.IndexOf(' ');
                    first = space < 0 ? trimmed : trimmed.Substring(0, space) + " \u2026";
                    if (first.Length > 60)
                    {
                        first = first.Substring(0, 60) + "\u2026";
                    }
                }
            }
            if (first == null)
            {
                return "(empty command)";
            }
            return "\"" + first + "\"" + (count > 1 ? " (+" + (count - 1) + " line" + (count > 2 ? "s" : "") + ")" : string.Empty);
        }

        /// quotes one argument for the command line of a process (the rules of .NET / Mono on every platform)
        public static string QuoteArgument(string argument)
        {
            if (string.IsNullOrEmpty(argument))
            {
                return "\"\"";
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
                    quoted.Append('\\', backslashes * 2 + 1);
                }
                else
                {
                    quoted.Append('\\', backslashes);
                }
                backslashes = 0;
                quoted.Append(c);
            }
            quoted.Append('\\', backslashes * 2);
            quoted.Append('"');
            return quoted.ToString();
        }

        /// writes the lines to a new script in Temp/, starting in workingDirectory; returns its full path
        private static string WriteScript(string[] lines, string workingDirectory, string extension = null)
        {
            string folder = Path.Combine(ProjectFolder, SCRIPTS_FOLDER);
            Directory.CreateDirectory(folder);
            s_scriptCount++;
            StringBuilder text = new StringBuilder();
#if UNITY_EDITOR_WIN
            string path = Path.Combine(folder, "command-" + s_scriptCount + (extension ?? ".cmd"));
            text.Append("@echo off\r\nchcp 65001 >nul\r\n");
            text.Append("cd /d \"").Append(workingDirectory.Replace('/', '\\')).Append("\"\r\n");
            foreach (string line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    //each line runs, as cmd's "&" did; the exit code is the one of the last line
                    text.Append(line).Append("\r\n");
                }
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
#else
            string path = Path.Combine(folder, "command-" + s_scriptCount + (extension ?? ".sh"));
            //a login shell, as in a terminal (used when Terminal opens a .command)
            text.Append(File.Exists("/bin/zsh") ? "#!/bin/zsh -l\n" : "#!/bin/bash -l\n");
            text.Append("cd ").Append(ShellQuote(workingDirectory)).Append(" || exit 1\n");
            foreach (string line in lines)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    text.Append(line).Append('\n');
                }
            }
            File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
            MakeExecutable(path);
#endif
            return path;
        }

        /// one word (a file name, a path) quoted for a line of RunLines: "text" for cmd.exe, 'text' for sh
        public static string QuoteForShell(string text)
        {
#if UNITY_EDITOR_WIN
            return "\"" + (text ?? string.Empty).Replace("\"", string.Empty) + "\"";
#else
            return ShellQuote(text);
#endif
        }

        /// 'text' for sh, safe whatever it holds
        private static string ShellQuote(string text)
        {
            return "'" + (text ?? string.Empty).Replace("'", "'\\''") + "'";
        }

#if !UNITY_EDITOR_WIN
        private static void MakeExecutable(string path)
        {
            try
            {
                using (Process chmod = Process.Start(new ProcessStartInfo
                {
                    FileName = "/bin/chmod",
                    Arguments = "+x " + QuoteArgument(path),
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }))
                {
                    chmod?.WaitForExit(5000);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("chmod +x failed on " + path + ": " + e.Message);
            }
        }

        /// pod and other Ruby tools need a UTF-8 locale; Unity started from the Hub has none (only for this command)
        private static void AddUtf8Locale(ProcessStartInfo start)
        {
            foreach (string name in new[] { "LANG", "LC_ALL" })
            {
                string value = Environment.GetEnvironmentVariable(name);
                if (string.IsNullOrEmpty(value) || value.IndexOf("UTF-8", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    start.EnvironmentVariables[name] = "en_US.UTF-8";
                }
            }
        }
#endif

        private static void Append(StringBuilder output, string line)
        {
            if (line == null)
            {
                return;
            }
            lock (output)
            {
                output.AppendLine(line);
            }
        }

        /// the end of the output, for the Console
        private static string Tail(StringBuilder output)
        {
            string text;
            lock (output)
            {
                text = output.ToString().Trim();
            }
            if (text.Length == 0)
            {
                return string.Empty;
            }
            const int MAX = 4000;
            if (text.Length > MAX)
            {
                text = "\u2026" + text.Substring(text.Length - MAX);
            }
            return "\n" + text;
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill();
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("The command could not be stopped: " + e.Message);
            }
        }

        public static void ShowInExplorer(UnityEngine.Object asset)
        {
            ExtWindowComands.ShowInExplorer(AssetDatabase.GetAssetPath(asset));
        }

        public static void ShowInExplorer(string itemPath)
        {
            if (string.IsNullOrEmpty(itemPath))
            {
                return;
            }
            try
            {
                EditorUtility.RevealInFinder(itemPath);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogError("Unable to show " + itemPath + ": " + e.Message);
            }
        }

        /// <summary>
        /// open the folder panel, wait on output the folder path & folder name
        /// </summary>
        /// <param name="sourceFolderPath">path of the folder selected</param>
        /// <param name="sourceFolderName">name of the folder selected</param>
        /// <returns>false if abort</returns>
        public static bool OpenFolderPanel(ref string sourceFolderPath, ref string sourceFolderName)
        {
            sourceFolderPath = EditorUtility.OpenFolderPanel("Select Folder Source", "", "");
            sourceFolderName = "";

            // Cancelled dialog
            if (string.IsNullOrEmpty(sourceFolderPath))
            {
                return (false);
            }
            if (sourceFolderPath.Contains(Application.dataPath))
            {
                Debug.LogWarning("Choose a folder outside the project.");
                return (false);
            }

            sourceFolderName = Path.GetFileName(sourceFolderPath);

            if (string.IsNullOrEmpty(sourceFolderName))
            {
                UnityEngine.Debug.LogWarning("Couldn't deduce the folder name?");
                return (false);
            }
            return (true);
        }

        //end of class
    }
}
