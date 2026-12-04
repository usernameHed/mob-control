using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// What the window needs to run commands on Windows, so it works there as on a Mac. The editor,
    /// started from the Hub before Claude Code was installed, has an old PATH: the folders the installers add (the native
    /// installer's %USERPROFILE%\.local\bin, npm's %APPDATA%\npm) are added again from the registry and their usual places.
    /// Commands go through small .cmd files (one line each, no command line parsed twice) and PowerShell gets its scripts
    /// encoded (-EncodedCommand), so quotes, spaces and accents in paths or prompts never break them.
    /// </summary>
    public static class WindowsShell
    {
        public const string GIT_URL = "https://git-scm.com/downloads/win";

        public static bool IsWindows
        {
            get { return (Application.platform == RuntimePlatform.WindowsEditor); }
        }

        /// <summary>The PATH a new terminal would have: this process's, the user's and the machine's from the registry, and
        /// where Claude Code, npm, Node and Git install themselves</summary>
        public static string FullPath()
        {
            List<string> dirs = new List<string>();
            void Add(string list)
            {
                foreach (string dir in (list ?? "").Split(';'))
                {
                    // the registry's PATH may hold %USERPROFILE%-like names (REG_EXPAND_SZ): a program is only found by
                    // a real folder name
                    string d = Environment.ExpandEnvironmentVariables(dir.Trim().Trim('"'));
                    if (d.Length > 0 && !dirs.Contains(d, StringComparer.OrdinalIgnoreCase))
                    {
                        dirs.Add(d);
                    }
                }
            }
            Add(Environment.GetEnvironmentVariable("PATH"));
            foreach (EnvironmentVariableTarget target in new[] { EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
            {
                try
                {
                    Add(Environment.GetEnvironmentVariable("PATH", target));
                }
                catch (Exception)
                {
                    // the registry not readable: this process's PATH and the known places still count
                }
            }
            Add(string.Join(";", KnownFolders()));
            return (string.Join(";", dirs));
        }

        private static IEnumerable<string> KnownFolders()
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            yield return (Path.Combine(home, ".local", "bin"));        // Claude Code's native installer (install.ps1)
            yield return (Path.Combine(roaming, "npm"));               // npm install -g @anthropic-ai/claude-code
            yield return (Path.Combine(programs, "nodejs"));
            yield return (Path.Combine(programs, "Git", "cmd"));       // Git for Windows: Claude Code runs its bash
            yield return (Path.Combine(local, "Programs", "Git", "cmd"));
            yield return (Path.Combine(home, ".unity", "bin"));        // Unity's CLI
            yield return (Path.Combine(local, "Unity", "bin"));
            yield return (Path.Combine(local, "Microsoft", "WinGet", "Links"));
        }

        /// <summary>The first of these file names found in a folder of <see cref="FullPath"/>, or null</summary>
        public static string Find(params string[] names)
        {
            foreach (string dir in FullPath().Split(';'))
            {
                foreach (string name in names)
                {
                    try
                    {
                        string path = Path.Combine(dir, name);
                        if (File.Exists(path))
                        {
                            return (path);
                        }
                    }
                    catch (Exception)
                    {
                        // a PATH entry that is no folder name
                    }
                }
            }
            return (null);
        }

        /// <summary>Claude Code: the native installer's claude.exe first, else npm's claude.cmd; null when not installed</summary>
        public static string Claude()
        {
            return (Find("claude.exe", "claude.cmd"));
        }

        /// <summary>
        /// What runs Claude Code, as a program and the arguments that come first: claude.exe itself; for npm's claude.cmd,
        /// what that small file starts (node.exe and Claude Code's script, or the program it points to). A .cmd can only run
        /// through cmd.exe and `call`, and `call` reads the line twice: a % or a ^ in a path or an argument came out changed.
        /// Null when Claude Code is not installed; the .cmd itself when what it starts is not found.
        /// </summary>
        public static string[] ClaudeProgram()
        {
            string claude = Claude();
            if (claude == null || claude.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                return (claude == null ? null : new[] { claude });
            }
            try
            {
                // npm's shim: ... "%_prog%"  "%dp0%\node_modules\@anthropic-ai\claude-code\cli.js" %*
                string dir = Path.GetDirectoryName(claude);
                System.Text.RegularExpressions.Match target = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(claude), "\"%~?dp0%?\\?([^\"%]+\\.(js|mjs|cjs|exe))\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    .Cast<System.Text.RegularExpressions.Match>().LastOrDefault();
                if (target != null)
                {
                    string script = Path.GetFullPath(Path.Combine(dir, target.Groups[1].Value.TrimStart('\\')));
                    if (File.Exists(script))
                    {
                        if (script.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        {
                            return (new[] { script });
                        }
                        string node = File.Exists(Path.Combine(dir, "node.exe")) ? Path.Combine(dir, "node.exe") : Find("node.exe");
                        if (node != null)
                        {
                            return (new[] { node, script });
                        }
                    }
                }
            }
            catch (Exception)
            {
                // unreadable: the .cmd itself
            }
            return (new[] { claude });
        }

        /// <summary>Claude Code at the start of a .cmd line: its program and first arguments quoted, `call` only for a
        /// .cmd still (see <see cref="ClaudeProgram"/>); "call claude" when it is not found (the PATH may still have it)</summary>
        public static string ClaudeLine()
        {
            string[] program = ClaudeProgram();
            if (program == null)
            {
                return ("call claude");
            }
            return (Program(program[0]) + string.Concat(program.Skip(1).Select(a => " " + Arg(a))));
        }

        /// <summary>Claude Code on Windows runs its commands in Git's bash: Git for Windows is needed</summary>
        public static bool GitMissing()
        {
            string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            return (Find("git.exe") == null && !File.Exists(Path.Combine(programs, "Git", "bin", "bash.exe"))
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH")));
        }

        /// <summary>One argument for a line of a .cmd file: in quotes, and nothing in it that cmd would read twice (a quote
        /// inside would end the quoting there and let a &lt; or &amp; after it be read as a command: our arguments are our own
        /// texts, their quotes become single quotes)</summary>
        public static string Arg(string s)
        {
            s = (s ?? "").Replace('"', '\'').Replace("\r", " ").Replace("\n", " ").Replace("%", "%%");
            // a backslash at the end would escape the closing quote for the program reading its arguments
            int trailing = s.Length - s.TrimEnd('\\').Length;
            return ("\"" + s + new string('\\', trailing) + "\"");
        }

        /// <summary>The command that runs a program from a .cmd file: `call` for a .cmd one (without it the file would stop
        /// there and never write the exit code)</summary>
        public static string Program(string path)
        {
            return ((path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".bat", StringComparison.OrdinalIgnoreCase) ? "call " : "") + Arg(path));
        }

        /// <summary>A .cmd file run by cmd.exe without a window; its lines read as UTF-8 (a user name with accents in a path)</summary>
        public static ProcessStartInfo Script(string file, IEnumerable<string> lines)
        {
            // the first line in plain ASCII: cmd reads the file in the console's code page until chcp has run
            File.WriteAllText(file, "@echo off\r\nchcp 65001 >nul\r\n" + string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
            ProcessStartInfo info = new ProcessStartInfo(Cmd) { UseShellExecute = false, CreateNoWindow = true };
            // /s: only the outer quotes are taken off, the file's own quotes stay (its path may hold spaces)
            // /d: no AutoRun command of the registry; /v:off: a ! stays a ! even where delayed expansion is on by default
            info.Arguments = "/d /v:off /s /c \"\"" + Path.GetFullPath(file) + "\"\"";
            SetPath(info);
            return (info);
        }

        /// <summary>
        /// A path as one argument of a .cmd line (see <see cref="Arg"/>), with Windows' own backslashes: cmd's built-in
        /// commands (move, del...) read a "/" as the start of an option, and Unity's paths come with "/"
        /// </summary>
        public static string PathArg(string path)
        {
            return (Arg(Path.GetFullPath(path)));
        }

        /// <summary>
        /// The full PATH (<see cref="FullPath"/>) given to a process to start. Unity's Mono keeps the environment in a
        /// case-sensitive table: Windows names it "Path", so setting "PATH" beside it gave the process two of them, and
        /// Windows reads the first one it meets (often the editor's old one). Every spelling is taken out first.
        /// </summary>
        public static void SetPath(ProcessStartInfo info)
        {
            string full = FullPath();
            foreach (string key in info.Environment.Keys.Where(k => string.Equals(k, "PATH", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                info.Environment.Remove(key);
            }
            info.Environment[IsWindows ? "Path" : "PATH"] = full;
        }

        /// <summary>Windows PowerShell 5.1 by its full path (System32): found even when the PATH the editor got is broken</summary>
        public static string PowerShell
        {
            get
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
                return (File.Exists(path) ? path : "powershell.exe");
            }
        }

        /// <summary>cmd.exe by its full path (%ComSpec%, else System32)</summary>
        public static string Cmd
        {
            get
            {
                string comspec = Environment.GetEnvironmentVariable("ComSpec");
                if (!string.IsNullOrEmpty(comspec) && File.Exists(comspec))
                {
                    return (comspec);
                }
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "cmd.exe");
                return (File.Exists(path) ? path : "cmd.exe");
            }
        }

        /// <summary>
        /// A PowerShell script made of a fixed body and its values: one line `$name = 'value'` per value (PowerShell
        /// literals, nothing in them is read as code), then the body. The bodies are constants, so each one can be checked
        /// by PowerShell's own parser outside Unity (_Claude/WINDOWS_CHECK.md)
        /// </summary>
        public static string PsScript(string body, params (string name, string value)[] values)
        {
            StringBuilder s = new StringBuilder();
            foreach ((string name, string value) in values)
            {
                s.Append('$').Append(name).Append(" = ").Append(PsQuote(value)).Append('\n');
            }
            return (s.Append(body).ToString());
        }

        /// <summary>A hidden Windows PowerShell running this script, nothing read from a profile</summary>
        public static ProcessStartInfo PowerShellHidden(string script, string options = "-NonInteractive")
        {
            return (new ProcessStartInfo(PowerShell, "-NoProfile " + options + " " + PowerShellArgs(script)) { UseShellExecute = false, CreateNoWindow = true });
        }

        /// <summary>A PowerShell script as PowerShell's arguments: encoded, so no quoting of it can break</summary>
        public static string PowerShellArgs(string script, bool keepOpen = false)
        {
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            return ((keepOpen ? "-NoExit " : "") + "-NoLogo -ExecutionPolicy Bypass -EncodedCommand " + encoded);
        }

        /// <summary>A PowerShell string literal (single quotes: nothing in it is expanded)</summary>
        public static string PsQuote(string s)
        {
            return ("'" + (s ?? "").Replace("'", "''") + "'");
        }

        /// <summary>
        /// The first lines of a terminal script: the PATH a new terminal has (a terminal opened from the editor has the
        /// editor's), read from the registry by PowerShell itself, then the known folders. Built there rather than written
        /// out: a long PATH written into the encoded script made its command line many thousand characters long. Also TLS
        /// 1.2 for downloads (an older Windows PowerShell 5.1 may still offer only TLS 1.0) and no progress bar (it slows
        /// Invoke-WebRequest down many times in 5.1)
        /// </summary>
        public static string PsPathLine()
        {
            return ("$env:Path = (@($env:Path, [Environment]::GetEnvironmentVariable('Path', 'User'), [Environment]::GetEnvironmentVariable('Path', 'Machine')) + @("
                + string.Join(", ", KnownFolders().Select(PsQuote)) + ") | Where-Object { $_ }) -join ';'\n"
                + "try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }\n"
                + "$ProgressPreference = 'SilentlyContinue'\n");
        }
    }
}
