using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Right-click on a video or a picture of the chat: Copy (the file itself, to paste in the Finder, a mail or another
    /// chat), Download (a copy where you choose), Show in Finder / Explorer, and Open (the computer's own player).
    /// A file sent through the dashboard is first read into the media cache, then kept once under its real name, so what
    /// is copied, shown or opened is named like the file that was sent, not like the cache's entry.
    /// </summary>
    internal static class MediaMenu
    {
        private static readonly string NamedFolder = ClaudePaths.In("media/named");

        /// <summary>The menu on this element; its address is read from its userData when the menu opens</summary>
        public static void Attach(VisualElement element)
        {
            element.AddManipulator(new ContextualMenuManipulator(e =>
            {
                string src = element.userData as string;
                if (string.IsNullOrEmpty(src))
                {
                    return;
                }
                e.menu.AppendAction("Copy", _ => Copy(src));
                e.menu.AppendAction("Download...", _ => Download(src));
                e.menu.AppendAction(WindowsShell.IsWindows ? "Show in Explorer" : "Show in Finder", _ => Show(src));
                e.menu.AppendAction("Open", _ => Open(src));
            }));
        }

        /// <summary>The file on this computer, under its real name</summary>
        public static async Task<string> Named(string src)
        {
            string own = DashboardClient.LocalPath(src);
            if (own != null && File.Exists(own))
            {
                return (own);
            }
            if (File.Exists(src))
            {
                return (Path.GetFullPath(src));
            }
            string cached = await MediaFiles.Local(src);
            string name = SentFile.Parse(src)?.name ?? Path.GetFileName(src.Split('?')[0]);
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return (cached);
            }
            string named = Path.Combine(NamedFolder, Hash128.Compute(src).ToString(), name);
            if (!File.Exists(named))
            {
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(named));
                    File.Copy(cached, named, true);
                });
            }
            return (named);
        }

        public static async void Copy(string src)
        {
            try
            {
                string path = await Named(src);
                if (WindowsShell.IsWindows)
                {
                    ProcessStartInfo info = WindowsShell.PowerShellHidden(WindowsShell.PsScript("Set-Clipboard -LiteralPath $p", ("p", path)));
                    await Task.Run(() => Run(info));
                }
                else if (Application.platform == RuntimePlatform.OSXEditor)
                {
                    // the path goes as an argument, never inside the script: no quoting of it can break
                    ProcessStartInfo info = ClaudeText.OsascriptLines(new[] { "on run argv", "set the clipboard to (POSIX file (item 1 of argv))", "end run" });
                    info.ArgumentList.Add(path);
                    await Task.Run(() => Run(info));
                }
                else
                {
                    EditorGUIUtility.systemCopyBuffer = path; // Linux: no file clipboard Unity can reach, the path instead
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: {src} could not be copied: {e.GetBaseException().Message}");
            }
        }

        public static async void Download(string src)
        {
            string name = SentFile.Parse(src)?.name ?? Path.GetFileName(src.Split('?')[0]);
            string to = EditorUtility.SaveFilePanel("Download", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                name, Path.GetExtension(name).TrimStart('.'));
            if (string.IsNullOrEmpty(to))
            {
                return;
            }
            try
            {
                string from = await MediaFiles.Local(src);
                await Task.Run(() => File.Copy(from, to, true));
                EditorUtility.RevealInFinder(to);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: {src} could not be saved: {e.GetBaseException().Message}");
            }
        }

        public static async void Show(string src)
        {
            try
            {
                ClaudeConnect.ShowFile(await Named(src));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: {src} could not be shown: {e.GetBaseException().Message}");
            }
        }

        // the copy the viewer already reads: the dashboard gives a file only with the session cookie, so a browser tab or
        // a download link of its address was refused
        public static async void Open(string src)
        {
            try
            {
                EditorUtility.OpenWithDefaultApp(await Named(src));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: {src} could not be opened: {e.GetBaseException().Message}");
                DashboardClient.OpenSent(src);
            }
        }

        private static void Run(ProcessStartInfo info)
        {
            using (Process process = Process.Start(info))
            {
                // off the main thread: a slow PowerShell start never freezes the window
                process?.WaitForExit(5000);
            }
        }
    }
}
