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
    /// asked for (AppleScript's "choose file", several at once), on Windows the system's Open dialog through PowerShell
    /// (several at once too); elsewhere, or when that one cannot open, Unity's panel, one file.
    /// </summary>
    internal static class FilePicker
    {
        // Windows: the Open dialog, several files allowed, in front of the editor (an invisible topmost owner window: a
        // dialog of a process without a window opened behind Unity). The paths are written as UTF-8 to $out, one per line:
        // read from the console, a name with accents came back in the console's code page. "cancel" when nothing was picked
        private const string PICK_PS1 = @"Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.Application]::EnableVisualStyles()
$owner = New-Object System.Windows.Forms.Form
$owner.TopMost = $true
$owner.ShowInTaskbar = $false
$owner.StartPosition = 'Manual'
$owner.Location = New-Object System.Drawing.Point(-32000, -32000)
$owner.Size = New-Object System.Drawing.Size(1, 1)
$owner.Show()
$owner.Activate()
$dialog = New-Object System.Windows.Forms.OpenFileDialog
$dialog.Title = $title
$dialog.Multiselect = $true
$dialog.Filter = 'All files (*.*)|*.*'
if ($folder -and (Test-Path -LiteralPath $folder)) { $dialog.InitialDirectory = $folder }
$picked = $dialog.ShowDialog($owner)
$owner.Close()
if ($picked -eq [System.Windows.Forms.DialogResult]::OK) {
    [System.IO.File]::WriteAllLines($out, [string[]]$dialog.FileNames, (New-Object System.Text.UTF8Encoding $false))
} else {
    [System.IO.File]::WriteAllText($out, 'cancel')
}
";

        public static async Task<List<string>> Pick(string title, string folder)
        {
            if (WindowsShell.IsWindows)
            {
                List<string> picked = await PickOnWindows(title, folder);
                if (picked != null)
                {
                    return (picked);
                }
            }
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

        /// <summary>The files picked in Windows' Open dialog (empty when cancelled); null when the dialog could not open</summary>
        private static async Task<List<string>> PickOnWindows(string title, string folder)
        {
            string output = Path.Combine(Path.GetTempPath(), "unity-claude-pick-" + Guid.NewGuid().ToString("N") + ".txt");
            string script = WindowsShell.PsScript(PICK_PS1, ("title", title), ("folder", string.IsNullOrEmpty(folder) ? "" : Path.GetFullPath(folder)), ("out", output));
            return (await Task.Run(() =>
            {
                try
                {
                    using (Process p = Process.Start(WindowsShell.PowerShellHidden(script, "-NonInteractive -STA")))
                    {
                        p.WaitForExit(); // the person takes their time: off the main thread
                    }
                    if (!File.Exists(output))
                    {
                        return (null);
                    }
                    string[] lines = File.ReadAllLines(output);
                    return (lines.Length == 1 && lines[0] == "cancel" ? new List<string>() : lines.Where(l => l.Length > 0 && File.Exists(l)).ToList());
                }
                catch (Exception)
                {
                    return (null);
                }
                finally
                {
                    try
                    {
                        File.Delete(output);
                    }
                    catch (Exception) { }
                }
            }));
        }
    }
}
