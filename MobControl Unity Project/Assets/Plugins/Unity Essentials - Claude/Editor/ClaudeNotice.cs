using System.Diagnostics;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Tells the user a question was answered: inside Unity a short notice in the Scene view and the chat window,
    /// outside it (another app in front) a native notification (macOS, Windows), since a notice in a window they cannot see says nothing.
    /// </summary>
    internal static class ClaudeNotice
    {
        private const float INSIDE_SECONDS = 2f;

        public static void Answered(string answer, EditorWindow chat)
        {
            if (UnityEditorInternal.InternalEditorUtility.isApplicationActive)
            {
                Inside(chat);
            }
            else
            {
                Native("Claude answered", answer);
            }
        }

        private static void Inside(EditorWindow chat)
        {
            GUIContent notice = new GUIContent("  Claude answered");
            foreach (SceneView view in SceneView.sceneViews)
            {
                view.ShowNotification(notice, INSIDE_SECONDS);
            }
            if (EditorWindow.focusedWindow != chat)
            {
                chat.ShowNotification(notice, INSIDE_SECONDS);
            }
        }

        /// <summary>
        /// macOS: osascript; Windows: a toast from PowerShell (shown as Windows PowerShell's). The script goes to osascript through its standard input, so no quoting of the answer can break a
        /// command line; a thread of its own, since starting a process can pause the editor for a moment.
        /// </summary>
        internal static void Native(string title, string text)
        {
            if (WindowsShell.IsWindows)
            {
                NativeWindows(title, text);
                return;
            }
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                return;
            }
            string script = $"display notification \"{ClaudeText.AppleScript(ClaudeText.Short(text, 110))}\" with title \"{ClaudeText.AppleScript(title)}\" subtitle \"{ClaudeText.AppleScript(Application.productName)}\" sound name \"Glass\"";
            Task.Run(() =>
            {
                try
                {
                    ProcessStartInfo info = ClaudeText.Osascript("-");
                    info.RedirectStandardInput = true;
                    using (Process process = Process.Start(info))
                    {
                        process.StandardInput.Write(script);
                        process.StandardInput.Close();
                        process.WaitForExit(5000);
                    }
                }
                catch (System.Exception) { /* no notification is not worth an error in the console */ }
            });
        }

        /// <summary>A Windows toast through the WinRT notifications PowerShell can reach, under PowerShell's own app id (an
        /// app id of our own would need a Start menu shortcut); nothing shown when notifications are off</summary>
        private static void NativeWindows(string title, string text)
        {
            string xml = "<toast><visual><binding template=\"ToastGeneric\"><text>" + Xml(title) + "</text><text>" + Xml(ClaudeText.Short(text, 110))
                + "</text><text>" + Xml(Application.productName) + "</text></binding></visual></toast>";
            string script = WindowsShell.PsScript(TOAST_PS1, ("xml", xml));
            Task.Run(() =>
            {
                try
                {
                    using (Process process = Process.Start(WindowsShell.PowerShellHidden(script)))
                    {
                        process.WaitForExit(10000);
                    }
                }
                catch (System.Exception) { /* no notification is not worth an error in the console */ }
            });
        }

        // the toast's XML in $xml, shown under Windows PowerShell's own app id (FOLDERID_System\WindowsPowerShell\...)
        private const string TOAST_PS1 = @"[Windows.UI.Notifications.ToastNotificationManager, Windows.UI.Notifications, ContentType = WindowsRuntime] | Out-Null
[Windows.Data.Xml.Dom.XmlDocument, Windows.Data.Xml.Dom.XmlDocument, ContentType = WindowsRuntime] | Out-Null
$x = New-Object Windows.Data.Xml.Dom.XmlDocument
$x.LoadXml($xml)
$id = '{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\WindowsPowerShell\v1.0\powershell.exe'
[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier($id).Show([Windows.UI.Notifications.ToastNotification]::new($x))
";

        /// <summary>Text for the toast's XML: escaped, and without the control characters XML refuses (LoadXml failed on
        /// an answer holding one, and no toast came)</summary>
        private static string Xml(string s)
        {
            System.Text.StringBuilder clean = new System.Text.StringBuilder();
            foreach (char c in s ?? "")
            {
                clean.Append(c < ' ' && c != '\t' && c != '\n' && c != '\r' ? ' ' : c);
            }
            return (System.Security.SecurityElement.Escape(clean.ToString()));
        }
    }
}
