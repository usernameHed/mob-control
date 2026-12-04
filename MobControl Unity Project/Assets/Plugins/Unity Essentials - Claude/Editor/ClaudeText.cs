using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Small text helpers shared by the window: a line cut short, a string quoted for JSON or for AppleScript, the time in
    /// milliseconds, and an osascript process ready to start.
    /// </summary>
    internal static class ClaudeText
    {
        /// <summary>On one line, trimmed, cut to max characters with "…" at its end when longer</summary>
        public static string Short(string s, int max)
        {
            s = (s ?? "").Replace('\n', ' ').Trim();
            return (s.Length <= max ? s : s.Substring(0, max - 1) + "…");
        }

        /// <summary>A JSON string, quotes included</summary>
        public static string Json(string s)
        {
            return ("\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "") + "\"");
        }

        /// <summary>The inside of an AppleScript string (backslashes and quotes escaped), quotes not included</summary>
        public static string AppleScript(string s)
        {
            return ((s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""));
        }

        /// <summary>Now, in Unix milliseconds</summary>
        public static long NowMs()
        {
            return (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }

        /// <summary>osascript (/usr/bin/osascript) with these arguments, no window, no shell; the caller picks what it
        /// redirects and how long it waits</summary>
        public static ProcessStartInfo Osascript(params string[] arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo("/usr/bin/osascript") { UseShellExecute = false, CreateNoWindow = true };
            foreach (string argument in arguments)
            {
                info.ArgumentList.Add(argument);
            }
            return (info);
        }

        /// <summary>osascript running these lines, each given with -e</summary>
        public static ProcessStartInfo OsascriptLines(IEnumerable<string> lines)
        {
            ProcessStartInfo info = Osascript();
            foreach (string line in lines)
            {
                info.ArgumentList.Add("-e");
                info.ArgumentList.Add(line);
            }
            return (info);
        }
    }
}
