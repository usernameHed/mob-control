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
                    string d = dir.Trim().Trim('"');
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
            File.WriteAllText(file, "@echo off\r\nchcp 65001 >nul\r\n" + string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
            ProcessStartInfo info = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true };
            // /s: only the outer quotes are taken off, the file's own quotes stay (its path may hold spaces)
            info.Arguments = "/d /s /c \"\"" + file + "\"\"";
            info.Environment["PATH"] = FullPath();
            return (info);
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

        /// <summary>The first lines of a terminal script: the full PATH (a terminal opened from the editor has the editor's)</summary>
        public static string PsPathLine()
        {
            return ("$env:Path = " + PsQuote(FullPath()) + "\n");
        }
    }
}
