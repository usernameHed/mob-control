using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>What a recording films: the whole screen holding Unity's main window, that window only, an area the
    /// person drags on that screen first, or one editor window (a docked pane or a floating window) clicked first</summary>
    internal enum RecordArea
    {
        FullScreen,
        UnityWindow,
        Selection,
        EditorPane, // last: the choice is kept as its number
    }

    /// <summary>
    /// A short clip of the screen for a question ("Record a clip"): on a Mac the capture app (MacCapture, already allowed to
    /// record the screen) films Unity's main window, the whole screen holding it, or an area dragged on that screen (the
    /// app shows the dimmed overlay itself) or one editor window clicked on (EditorPanes lists them for the app), H.264 at 20 fps with the cursor, a minute at most, into
    /// Library/UnityEssentials.Claude/recordings. On Windows, WindowsRecorder does the same with Windows PowerShell's frames
    /// encoded by Unity (H.264 at 10 fps). One recording at a time; nothing runs between them.
    /// Not on Linux (no recorder there without an extra install): Supported is false and no button shows.
    /// </summary>
    internal static class ScreenRecorder
    {
        public const int MAX_SECONDS = 60;
        public const string CANCELLED = "cancelled"; // the area's choice given up (Esc, a click without a drag)
        private const int KEPT = 10; // the newest clips kept on disk (each is attached by its own upload or copy)
        private const int CHOOSING_SECONDS = 120; // the most an area's choice can take
        private const string AREA_PREF = "UnityEssentials.Claude.RecordArea";
        private const string KEPT_STATE = "UnityEssentials.Claude.Recording"; // a Mac recording going on across a domain reload
        private static readonly string Folder = ClaudePaths.In("recordings");

        private static string s_stop;
        private static string s_draw; // live drawing on the recording: on while this file exists
        private static double s_startedAt;
        private static bool s_stopping;
        private static bool s_filming;
        private static RecordArea s_area;
        private static DateTime s_clickedUtc; // the click on a record choice: the start is timed from it (timing.log)
        private static Task<string> s_warmRun; // the capture app started ahead, idle until told what to film
        private static string s_warmCommand;
        private const int WARM_SECONDS = 45; // its own limit when nothing is asked (the app's --wait)

        public static bool Supported { get { return (Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.WindowsEditor); } }

        /// <summary>From the click to the clip written (or not)</summary>
        public static bool Busy { get { return (s_stop != null); } }

        /// <summary>Stop asked, the clip being written</summary>
        public static bool Stopping { get { return (Busy && s_stopping); } }

        /// <summary>The first frames taken (before: the app or PowerShell starting, or the area being chosen)</summary>
        public static bool Filming { get { return (Busy && s_filming); } }

        /// <summary>The area being dragged on the screen, nothing filmed yet</summary>
        public static bool Choosing { get { return (Busy && !s_filming && !s_stopping && Picks(s_area)); } }

        /// <summary>The area is chosen on the screen first (dragged, or an editor window clicked)</summary>
        public static bool Picks(RecordArea area)
        {
            return (area == RecordArea.Selection || area == RecordArea.EditorPane);
        }

        /// <summary>The capture app's mode for `area`</summary>
        private static string Mode(RecordArea area)
        {
            switch (area)
            {
                case RecordArea.FullScreen: return ("screen");
                case RecordArea.Selection: return ("select");
                case RecordArea.EditorPane: return ("pane");
                default: return ("window");
            }
        }

        public static double Elapsed { get { return (Filming ? EditorApplication.timeSinceStartup - s_startedAt : 0); } }

        /// <summary>✎ while filming: the mouse draws on the recorded area, the strokes filmed (the recorder's own bar ends it
        /// too, so this follows the file it removes)</summary>
        public static bool LiveDrawing { get { return (Filming && s_draw != null && File.Exists(s_draw)); } }

        public static void SetLiveDrawing(bool on)
        {
            if (!Filming || s_draw == null)
            {
                return;
            }
            try
            {
                if (on)
                {
                    File.WriteAllText(s_draw, "");
                }
                else
                {
                    Forget(s_draw);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Claude] Live drawing could not be switched (" + e.Message + ").");
            }
        }

        /// <summary>The last area chosen (the menu's marked row), per Unity user; Unity's window at first</summary>
        public static RecordArea LastArea
        {
            get
            {
                int area = EditorPrefs.GetInt(AREA_PREF, (int)RecordArea.UnityWindow);
                return (Enum.IsDefined(typeof(RecordArea), area) ? (RecordArea)area : RecordArea.UnityWindow);
            }
            set
            {
                EditorPrefs.SetInt(AREA_PREF, (int)value);
            }
        }

        /// <summary>Starts a recording; `ended` gets the clip's path (null when there is none and the reason, null when it was
        /// only cut short) on the main thread</summary>
        public static async void Start(RecordArea area, Action<string, string> ended)
        {
            if (Busy || !Supported)
            {
                return;
            }
            LastArea = area;
            s_clickedUtc = DateTime.UtcNow;
            string folder = Path.GetFullPath(Folder);
            string clip = Path.Combine(folder, DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".mp4");
            string done = clip + ".done", stop = clip + ".stop", go = clip + ".go", draw = clip + ".draw";
            s_stop = stop;
            s_draw = draw;
            s_stopping = false;
            s_filming = false;
            s_area = area;
            s_startedAt = EditorApplication.timeSinceStartup;
            Watch();
            if (area == RecordArea.EditorPane)
            {
                EditorPanes.Begin(clip + ".panes", () => Choosing);
            }
            string reason = null;
            try
            {
                Directory.CreateDirectory(folder);
                Prune(folder);
                if (WindowsShell.IsWindows)
                {
                    if (!s_stopping)
                    {
                        // the timer starts with the first frame (PowerShell takes a second or two to start)
                        reason = await WindowsRecorder.Record(clip, stop, draw, MAX_SECONDS, area, CHOOSING_SECONDS,
                            () => { s_filming = true; s_startedAt = EditorApplication.timeSinceStartup; }, () => s_stopping = true);
                    }
                }
                else
                {
                    reason = await RecordOnMac(done, clip, stop, go, area);
                }
            }
            catch (Exception e)
            {
                reason = e.Message;
            }
            End(clip, reason, ended);
        }

        // On a Mac the capture app films on by itself: entering Play mode or a recompile only hands the recording over to
        // the next domain (it stopped the clip before). On Windows the frames are encoded by this domain, so it stops.
        private static void Watch()
        {
            AssemblyReloadEvents.beforeAssemblyReload += WindowsShell.IsWindows ? (AssemblyReloadEvents.AssemblyReloadCallback)Stop : Keep;
            EditorApplication.quitting += Stop;
        }

        private static void Keep()
        {
            if (s_stop != null)
            {
                SessionState.SetString(KEPT_STATE, string.Join("|", s_stop.Substring(0, s_stop.Length - ".stop".Length), (int)s_area,
                    s_startedAt.ToString(CultureInfo.InvariantCulture), s_filming ? 1 : 0, s_stopping ? 1 : 0));
            }
        }

        [InitializeOnLoadMethod]
        private static async void Resume()
        {
            string[] kept = SessionState.GetString(KEPT_STATE, "").Split('|');
            SessionState.EraseString(KEPT_STATE);
            if (kept.Length != 5 || !Supported || WindowsShell.IsWindows)
            {
                return;
            }
            string clip = kept[0], done = clip + ".done", go = clip + ".go";
            s_stop = clip + ".stop";
            s_draw = clip + ".draw";
            if ((RecordArea)int.Parse(kept[1], CultureInfo.InvariantCulture) == RecordArea.EditorPane && kept[3] != "1")
            {
                EditorPanes.Begin(clip + ".panes", () => Choosing); // still choosing: the windows' places kept fresh again
            }
            s_area = (RecordArea)int.Parse(kept[1], CultureInfo.InvariantCulture);
            s_startedAt = double.Parse(kept[2], CultureInfo.InvariantCulture);
            s_filming = kept[3] == "1";
            s_stopping = kept[4] == "1";
            Watch();
            EditorApplication.delayCall += ClaudeChatWindow.RecordingResumed; // the windows rebuilt meanwhile show the seconds again
            // the app's own limits, from the click: past them it is gone without a word
            double until = s_startedAt + MAX_SECONDS + 30 + (Picks(s_area) ? CHOOSING_SECONDS : 0);
            while (!File.Exists(done) && EditorApplication.timeSinceStartup < until)
            {
                if (!s_filming && File.Exists(go))
                {
                    s_filming = true;
                    s_startedAt = EditorApplication.timeSinceStartup;
                }
                await Task.Delay(100);
            }
            await Task.Delay(200); // the done file fully written
            End(clip, Result(done, clip, null), ClaudeChatWindow.RecordingEndedAfterReload);
        }

        private static void End(string clip, string reason, Action<string, string> ended)
        {
            Forget(clip + ".done");
            Forget(clip + ".stop");
            Forget(clip + ".go");
            Forget(clip + ".draw");
            Forget(clip + ".ready");
            Forget(clip + ".picked");
            Forget(clip + ".area");
            EditorPanes.End();
            Forget(clip + ".panes");
            AssemblyReloadEvents.beforeAssemblyReload -= Stop;
            AssemblyReloadEvents.beforeAssemblyReload -= Keep;
            EditorApplication.quitting -= Stop;
            s_stop = null;
            s_draw = null;
            s_stopping = false;
            s_filming = false;
            bool made = reason == null && File.Exists(clip) && new FileInfo(clip).Length > 0;
            ended?.Invoke(made ? clip : null, made ? null : reason);
        }

        /// <summary>The capture app films the area into the clip (it writes `go` when the first frames come: the timer starts
        /// there); null when written, else why not</summary>
        private static async Task<string> RecordOnMac(string done, string clip, string stop, string go, RecordArea area)
        {
            string app = await MacCapture.Prepare(); // at once when built; the first time, the app is built first
            if (app == null)
            {
                return ("The recording app could not be built (Xcode's command line tools: xcode-select --install).");
            }
            if (s_stopping)
            {
                return (null);
            }
            Rect unity = EditorGUIUtility.GetMainWindowPosition(); // points, from the main screen's top left, as the app reads them
            string mode = Mode(area);
            string[] arguments = { "--record", done, clip, stop, MAX_SECONDS.ToString(CultureInfo.InvariantCulture),
                Number(unity.x), Number(unity.y), Number(unity.width), Number(unity.height), mode };
            int wait = (MAX_SECONDS + 30 + (Picks(area) ? CHOOSING_SECONDS : 0)) * 1000;
            double prepared = (DateTime.UtcNow - s_clickedUtc).TotalMilliseconds;
            Task<string> run = TakeWarm(arguments);
            bool warm = run != null;
            if (run == null)
            {
                run = Task.Run(() => MacApp.Open(app, true, wait, arguments));
            }
            bool timed = false;
            while (!run.IsCompleted)
            {
                if (!timed && File.Exists(clip + ".ready"))
                {
                    timed = true;
                    LogTiming(clip + ".ready", area, warm, prepared);
                }
                if (!s_filming && File.Exists(go))
                {
                    s_filming = true;
                    s_startedAt = EditorApplication.timeSinceStartup;
                }
                await Task.Delay(100); // back on the main thread after each wait
            }
            return (Result(done, clip, await run));
        }

        /// <summary>Mac: the capture app started as the record menu opens, waiting in the background (a launch through `open`
        /// takes 0.2 to 0.7 s, more the first time after a rebuild), so a choice shows its overlay at once. Nothing when it is
        /// not built yet, or already waiting</summary>
        public static void Warm()
        {
            if (WindowsShell.IsWindows || !Supported || Busy || (s_warmRun != null && !s_warmRun.IsCompleted))
            {
                return;
            }
            Task<string> built = MacCapture.Prepare();
            if (!built.IsCompleted || built.Result == null)
            {
                return; // being built: this time starts the usual way
            }
            string app = built.Result;
            try
            {
                string folder = Path.GetFullPath(Folder);
                Directory.CreateDirectory(folder);
                string command = Path.Combine(folder, "warm-" + Guid.NewGuid().ToString("N") + ".command");
                int wait = (WARM_SECONDS + MAX_SECONDS + 30 + CHOOSING_SECONDS) * 1000;
                s_warmCommand = command;
                s_warmRun = Task.Run(() => MacApp.Open(app, true, wait, "--wait", command));
            }
            catch (Exception)
            {
                s_warmCommand = null;
                s_warmRun = null;
            }
        }

        /// <summary>The menu closed without a choice: the waiting app ends</summary>
        public static void Cool()
        {
            string command = s_warmCommand;
            s_warmCommand = null;
            s_warmRun = null;
            if (command != null)
            {
                WriteWhole(command, "quit");
            }
        }

        /// <summary>The waiting app told what to film (one argument per line); null when none is waiting</summary>
        private static Task<string> TakeWarm(string[] arguments)
        {
            Task<string> run = s_warmRun;
            string command = s_warmCommand;
            s_warmRun = null;
            s_warmCommand = null;
            if (run == null || command == null || run.IsCompleted || !WriteWhole(command, string.Join("\n", arguments) + "\n"))
            {
                return (null);
            }
            return (run);
        }

        private static bool WriteWhole(string file, string text)
        {
            try
            {
                File.WriteAllText(file + ".part", text);
                File.Move(file + ".part", file);
                return (true);
            }
            catch (Exception)
            {
                return (false);
            }
        }

        /// <summary>From the click to the overlay up, one line per recording in recordings/timing.log (the app writes the
        /// moment its overlay showed in `ready`)</summary>
        private static void LogTiming(string ready, RecordArea area, bool warm, double prepared)
        {
            try
            {
                double shown = double.Parse(File.ReadAllText(ready).Trim(), CultureInfo.InvariantCulture);
                double ms = (DateTimeOffset.FromUnixTimeMilliseconds((long)(shown * 1000)).UtcDateTime - s_clickedUtc).TotalMilliseconds;
                File.AppendAllText(Path.Combine(Path.GetFullPath(Folder), "timing.log"), string.Format(CultureInfo.InvariantCulture,
                    "{0:yyyy-MM-dd HH:mm:ss} {1} {2}: app ready {3:0} ms, overlay up {4:0} ms after the click\n",
                    DateTime.Now, area, warm ? "warm" : "cold", prepared, ms));
            }
            catch (Exception)
            {
                // timing only
            }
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
            if (lines[0].Trim() == "5")
            {
                return (CANCELLED);
            }
            return (lines[0].Trim() == "3" ? why : (why.Length > 0 ? why : "the clip was not written"));
        }

        /// <summary>The oldest clips removed, the newest kept; frames left by a recording cut short (Windows) deleted</summary>
        private static void Prune(string folder)
        {
            foreach (FileInfo old in new DirectoryInfo(folder).GetFiles("*.mp4").OrderByDescending(f => f.LastWriteTimeUtc).Skip(KEPT))
            {
                Forget(old.FullName);
            }
            foreach (string frames in Directory.GetDirectories(folder))
            {
                try
                {
                    Directory.Delete(frames, true);
                }
                catch (Exception)
                {
                    // still in use: the next prune takes it
                }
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
