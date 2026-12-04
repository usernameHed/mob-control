using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Picks files to add to a question. Unity's own panel takes one file at a time, so on macOS the system's picker is
    /// asked for (AppleScript's "choose file", several at once); elsewhere Unity's panel, one file.
    /// </summary>
    internal static class FilePicker
    {
        public static async Task<List<string>> Pick(string title, string folder)
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                string one = EditorUtility.OpenFilePanel(title, folder, "");
                return (string.IsNullOrEmpty(one) ? new List<string>() : new List<string> { one });
            }
            string[] script =
            {
                // System Events brings the picker in front: osascript alone opens it behind the editor
                "tell application \"System Events\"",
                "activate",
                $"set picked to choose file with prompt \"{ClaudeText.AppleScript(title)}\" default location (POSIX file \"{ClaudeText.AppleScript(folder)}\") with multiple selections allowed",
                "end tell",
                "set out to \"\"",
                "repeat with f in picked",
                "set out to out & POSIX path of f & linefeed",
                "end repeat",
                "return out",
            };
            return (await Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo info = ClaudeText.OsascriptLines(script);
                    info.RedirectStandardOutput = true;
                    info.RedirectStandardError = true;
                    using (Process p = Process.Start(info))
                    {
                        p.BeginErrorReadLine(); // Cancel answers with an error: not a failure
                        string output = p.StandardOutput.ReadToEnd();
                        p.WaitForExit();
                        return (output.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && File.Exists(l)).ToList());
                    }
                }
                catch (Exception)
                {
                    return (new List<string>());
                }
            }));
        }
    }
}
