using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A short clip of the screen for a question ("Record a clip"): on a Mac the capture app (MacCapture, already allowed to
    /// record the screen) films the screen holding Unity's main window, cropped to it, H.264 at 20 fps with the cursor, a
    /// minute at most, into Library/UnityEssentials.Claude/recordings. One recording at a time; nothing runs between them.
    /// Not on Windows or Linux yet (no recorder there without an extra install): Supported is false and no button shows.
    /// </summary>
    internal static class ScreenRecorder
    {
        public const int MAX_SECONDS = 60;
        private const int KEPT = 10; // the newest clips kept on disk (each is attached by its own upload or copy)
        private static readonly string Folder = ClaudePaths.In("recordings");

        private static string s_stop;
        private static double s_startedAt;
        private static bool s_stopping;

        public static bool Supported { get { return (Application.platform == RuntimePlatform.OSXEditor); } }

        /// <summary>From the click to the clip written (or not)</summary>
        public static bool Busy { get { return (s_stop != null); } }

        /// <summary>Stop asked, the clip being written</summary>
        public static bool Stopping { get { return (Busy && s_stopping); } }

        public static double Elapsed { get { return (Busy ? EditorApplication.timeSinceStartup - s_startedAt : 0); } }

        /// <summary>Starts a recording; `ended` gets the clip's path (null when there is none and the reason, null when it was
        /// only cut short) on the main thread</summary>
        public static async void Start(Action<string, string> ended)
        {
            if (Busy || !Supported)
            {
                return;
            }
            string folder = Path.GetFullPath(Folder);
            string clip = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".mp4");
            string done = clip + ".done", stop = clip + ".stop";
            s_stop = stop;
            s_stopping = false;
            s_startedAt = EditorApplication.timeSinceStartup;
            AssemblyReloadEvents.beforeAssemblyReload += Stop; // a recompile or Unity quitting never leaves the app filming
            EditorApplication.quitting += Stop;
            string reason = null;
            try
            {
                Directory.CreateDirectory(folder);
                Prune(folder);
                string app = await MacCapture.Prepare(); // at once when built; the first time, the app is built first
                if (app == null)
                {
                    reason = "The recording app could not be built (Xcode's command line tools: xcode-select --install).";
                }
                else if (!s_stopping)
                {
                    s_startedAt = EditorApplication.timeSinceStartup;
                    Rect unity = EditorGUIUtility.GetMainWindowPosition(); // points, from the main screen's top left, as the app reads them
                    string[] arguments = { "--record", done, clip, stop, MAX_SECONDS.ToString(CultureInfo.InvariantCulture),
                        Number(unity.x), Number(unity.y), Number(unity.width), Number(unity.height) };
                    string opened = await Task.Run(() => MacApp.Open(app, true, (MAX_SECONDS + 30) * 1000, arguments));
                    reason = Result(done, clip, opened);
                }
            }
            catch (Exception e)
            {
                reason = e.Message;
            }
            Forget(done);
            Forget(stop);
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            EditorApplication.quitting -= Stop;
            s_stop = null;
            s_stopping = false;
            bool made = reason == null && File.Exists(clip) && new FileInfo(clip).Length > 0;
            ended?.Invoke(made ? clip : null, made ? null : reason);
        }

        /// <summary>Ends the recording: the app sees the stop file, writes the clip's end and quits</summary>
        public static void Stop()
        {
            string stop = s_stop;
            if (stop == null || s_stopping)
            {
                return;
            }
            s_stopping = true;
            try
            {
                File.WriteAllText(stop, "");
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Claude] The recording could not be stopped (" + e.Message + "), it ends by itself after " + MAX_SECONDS + " s.");
            }
        }

        /// <summary>Null when the clip is written, else why not ("denied" first when macOS did not allow it)</summary>
        private static string Result(string done, string clip, string opened)
        {
            string text = File.Exists(done) ? File.ReadAllText(done) : null;
            if (text == null)
            {
                return (opened ?? "the recording app ended without a word");
            }
            string[] lines = text.Split(new[] { '\n' }, 2);
            if (lines[0].Trim() == "0" && File.Exists(clip))
            {
                return (null);
            }
            string why = lines.Length > 1 ? lines[1].Trim() : "";
            return (lines[0].Trim() == "3" ? why : (why.Length > 0 ? why : "the clip was not written"));
        }

        /// <summary>The oldest clips removed, the newest kept</summary>
        private static void Prune(string folder)
        {
            foreach (FileInfo old in new DirectoryInfo(folder).GetFiles("*.mp4").OrderByDescending(f => f.LastWriteTimeUtc).Skip(KEPT))
            {
                Forget(old.FullName);
            }
        }

        private static string Number(float value)
        {
            return (Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture));
        }

        private static void Forget(string file)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (Exception)
            {
                // left there: the next prune takes it
            }
        }
    }
}
