using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Click to talk (2026-12-01): a microphone button by the question box. A click records from the computer's microphone
    /// and the button turns red with the voice's dots; a click again stops. Every 2 seconds the recording so far is written
    /// out, so the words show in the box as they come, then the whole recording once more at the stop. The words go where
    /// the caret was and the box stays editable before sending; typing meanwhile wins (nothing more is written).
    /// Written by Apple's speech recognition on the Mac (AppleSpeech: on the computer, free, for everyone, 2026-12-02) and
    /// by Windows' own (WindowsSpeech, System.Speech, when a recognizer is installed); not offered on Linux. On a Mac the
    /// voice is recorded by a small app of its own (MacMicrophone), which macOS asks for the microphone in its name: Unity
    /// opened from Unity Hub only ever gets silence from its own Microphone. On Windows by winmm (WindowsMicrophone): Unity's
    /// Microphone finds no device in a project with Unity audio off (FMOD games).
    /// It works only while it records (a 60 ms tick, the Mac app's status read every 250 ms), never on a repaint.
    /// </summary>
    internal sealed class ClaudeTalk : Button
    {
        private const int RATE = 16000;             // what speech recognizers listen at: smaller files
        private const int MAX_SECONDS = 180;
        private const int LIVE_UNTIL_SECONDS = 60;  // past a minute only the last pass: the whole recording each 2 s gets heavy
        private const long TICK_MS = 60;
        private const double STATUS_EVERY = 0.25;   // the Mac microphone app's status file: read 4 times a second, not each tick
        private const double LIVE_EVERY = 2.0;
        private const int DOTS = 18;

        private enum Stage { Off, On, Writing }

        private readonly EditorWindow _window;
        private readonly TextField _input;
        private readonly Func<Vector2Int> _caret;
        private readonly Action<int> _done;
        private readonly VisualElement _icon, _dots, _stop;
        private readonly Label _writing;
        private readonly float[] _levels = new float[DOTS];
        private readonly float[] _meter = new float[512];
        private Stage _stage;
        private int _session;
        private string _device;
        private AudioClip _clip;
        private IMicrophone _mac;      // the Mac's microphone app or Windows' own input (WindowsMicrophone)
        private bool _starting, _asking;
        // the microphone really records: the Mac app takes about a second to open, and words said before were lost (the
        // start of each sentence missing, 2026-12-09), so the button turns red only then
        private bool _live;
        private double _nextStatus;
        private IVisualElementScheduledItem _tick;
        private double _lastLive;
        private int _sentSamples;
        private bool _busy;
        private string _base, _put, _heard, _lang;
        private int _from, _to, _caretAfter;

        /// <summary>`caret`: where the caret was in the box (x cursor, y selection end; -1 when never placed);
        /// `done`: the words are in, the box takes the caret back at this index</summary>
        public ClaudeTalk(EditorWindow window, TextField input, Func<Vector2Int> caret, Action<int> done)
        {
            _window = window;
            _input = input;
            _caret = caret;
            _done = done;
            AddToClassList("icon-button");
            AddToClassList("talk");
            tooltip = "Click to talk: the words go in the box (click again to stop)";
            clicked += OnClick;
            _icon = new VisualElement { pickingMode = PickingMode.Ignore };
            _icon.AddToClassList("talk-icon");
            _icon.generateVisualContent += DrawMicrophone;
            Add(_icon);
            _dots = new VisualElement { pickingMode = PickingMode.Ignore };
            _dots.AddToClassList("talk-dots");
            for (int i = 0; i < DOTS; i++)
            {
                VisualElement dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("talk-dot");
                _dots.Add(dot);
            }
            Add(_dots);
            _stop = new VisualElement { pickingMode = PickingMode.Ignore };
            _stop.AddToClassList("talk-stop");
            Add(_stop);
            _writing = new Label("…") { pickingMode = PickingMode.Ignore };
            _writing.AddToClassList("talk-writing");
            Add(_writing);
            Show(Stage.Off);
            RegisterCallback<PointerEnterEvent>(_ => _icon.MarkDirtyRepaint());
            RegisterCallback<PointerLeaveEvent>(_ => _icon.MarkDirtyRepaint());
            RegisterCallback<AttachToPanelEvent>(_ => Refresh());
            RegisterCallback<DetachFromPanelEvent>(_ => End());
            _input.RegisterCallback<FocusInEvent>(_ => Refresh());
        }

        /// <summary>Shown on a Mac (Apple's speech recognition), on Windows with a speech recognizer installed, and wherever
        /// the dashboard writes the words</summary>
        private void Refresh()
        {
            style.display = ByDashboard || AppleSpeech.Supported || WindowsSpeech.Available || LocalWhisper.Supported ? DisplayStyle.Flex : DisplayStyle.None;
            if (!ByDashboard)
            {
                AppleSpeech.Prepare(); // the speech tool built ahead of the first click
                if (WindowsSpeech.Supported && !WindowsSpeech.Available)
                {
                    _ = ShowWhenWindowsHears();
                }
            }
            _ = MacMicrophone.Prepare(); // and the microphone app
        }

        /// <summary>Windows: shown once its check finds a speech recognizer (asked once per editor session)</summary>
        private async Task ShowWhenWindowsHears()
        {
            if (await WindowsSpeech.Prepare())
            {
                style.display = DisplayStyle.Flex;
            }
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>The owner's dashboard writes the words (Whisper, any language) when he has a session there (its owner, in either
        /// login); never for a buyer, who has Apple's</summary>
        private static bool ByDashboard
        {
            get { return (!ClaudeConnect.AsBuyer && !string.IsNullOrEmpty(SessionStore.Cookie)); }
        }
#else
        private static bool ByDashboard
        {
            get { return (false); }
        }
#endif

        private void OnClick()
        {
            if (_stage == Stage.Off)
            {
                Begin();
            }
            else if (_stage == Stage.On)
            {
                _ = Finish();
            }
        }

        private void Show(Stage stage)
        {
            _stage = stage;
            bool starting = stage == Stage.On && !_live;
            EnableInClassList("talk-on", stage != Stage.Off && !starting);
            EnableInClassList("talk-starting", starting);
            _icon.style.display = stage == Stage.Off ? DisplayStyle.Flex : DisplayStyle.None;
            _dots.style.display = stage == Stage.On && !starting ? DisplayStyle.Flex : DisplayStyle.None;
            _stop.style.display = stage == Stage.On ? DisplayStyle.Flex : DisplayStyle.None;
            _writing.style.display = stage == Stage.Writing || starting ? DisplayStyle.Flex : DisplayStyle.None;
            tooltip = starting ? "Starting the microphone: talk when it turns red" : stage == Stage.On ? "Listening: click to stop, the words go in the box" : stage == Stage.Writing ? "Writing it down" : "Click to talk: the words go in the box (click again to stop)";
            SetEnabled(stage != Stage.Writing);
        }

        private void Begin()
        {
            if (!ByDashboard && LocalWhisper.Supported && !LocalWhisper.Ready && !OfferWhisper())
            {
                return;
            }
            if (MacMicrophone.Supported || WindowsMicrophone.Supported)
            {
                _ = BeginOwn();
                return;
            }
            if (Microphone.devices.Length == 0)
            {
                Say("No microphone found on this computer");
                return;
            }
            _session++;
            _device = null; // the system's default input
            Microphone.GetDeviceCaps(_device, out int min, out int max);
            int rate = min == 0 && max == 0 ? RATE : Mathf.Clamp(RATE, min, max);
            _clip = Microphone.Start(_device, false, MAX_SECONDS, rate);
            if (_clip == null)
            {
                Problem("silent");
                return;
            }
            Listen();
        }

        /// <summary>On a Mac: the microphone app opened (built first if it is the very first click); on Windows: its own
        /// audio input opened</summary>
        private async Task BeginOwn()
        {
            if (_starting)
            {
                return;
            }
            _starting = true;
            (IMicrophone mac, string error) = WindowsMicrophone.Supported ? await WindowsMicrophone.Start(MAX_SECONDS) : await MacMicrophone.Start(MAX_SECONDS);
            _starting = false;
            if (mac == null)
            {
                Problem(error);
                return;
            }
            if (_stage != Stage.Off)
            {
                mac.Stop();
                return;
            }
            _session++;
            _mac = mac;
            Listen();
        }

        /// <summary>Recording: the words will go where the caret was</summary>
        private void Listen()
        {
            Vector2Int caret = _caret();
            _base = _input.value ?? "";
            _put = _base;
            _heard = "";
            _lang = null;
            _from = caret.x < 0 ? _base.Length : Mathf.Min(caret.x, caret.y < 0 ? caret.x : caret.y);
            _to = caret.x < 0 ? _base.Length : Mathf.Max(caret.x, caret.y < 0 ? caret.x : caret.y);
            _caretAfter = _from;
            _sentSamples = 0;
            _busy = false;
            _nextStatus = 0;
#if !UNITYESSENTIALS_CLAUDE_STORE
            _committed = "";
            _commitAt = 0;
#endif
            _lastLive = EditorApplication.timeSinceStartup;
            Array.Clear(_levels, 0, _levels.Length);
            _live = _mac == null || _mac.Status == "recording";
            Show(Stage.On);
            _tick = schedule.Execute(Tick).Every(TICK_MS);
        }

        /// <summary>While recording: the dots, a live pass every 2 s, the 3 minute limit</summary>
        private void Tick()
        {
            if (_stage != Stage.On || (_clip == null && _mac == null))
            {
                return;
            }
            if (_mac != null && !MacTick())
            {
                return;
            }
            int at = Position();
            Array.Copy(_levels, 1, _levels, 0, DOTS - 1);
            _levels[DOTS - 1] = _mac != null ? _mac.Level(at) : Level(at);
            for (int i = 0; i < DOTS; i++)
            {
                float level = _levels[i];
                VisualElement dot = _dots[i];
                dot.style.height = level > 0.06f ? 3 + Mathf.Round(level * 14) : 3;
                dot.style.opacity = level > 0.06f ? 1f : 0.45f;
            }
            double now = EditorApplication.timeSinceStartup;
            if (_clip != null && (at >= _clip.samples - _clip.frequency / 10 || !Microphone.IsRecording(_device)))
            {
                _ = Finish();
                return;
            }
            if (!_busy && now - _lastLive >= LIVE_EVERY && at > _sentSamples && (at < LIVE_UNTIL_SECONDS * Rate || Windowed))
            {
                _lastLive = now;
                _ = LivePass(at);
            }
        }

        /// <summary>The microphone app's state: macOS asking (a card says what to click), a refusal or no input (stops), its time
        /// limit (the recording is kept); false when there is nothing more to do this tick</summary>
        private bool MacTick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now < _nextStatus)
            {
                return (true);
            }
            _nextStatus = now + STATUS_EVERY;
            string status = _mac.Status;
            if (status == "asking" && !_asking)
            {
                _asking = true;
                Say(Why("asking"), "Open Microphone settings", () => Application.OpenURL(MacMicrophone.SETTINGS_URL));
            }
            else if (status == "recording" && _asking)
            {
                _asking = false;
                HideNotice();
            }
            if (status == "recording" && !_live)
            {
                _live = true;
                Show(Stage.On);
            }
            if (status == "denied" || status.StartsWith("no-input"))
            {
                End();
                Problem(status);
                return (false);
            }
            if (status == "done")
            {
                _ = Finish();
                return (false);
            }
            return (true);
        }

        /// <summary>The samples recorded so far</summary>
        private int Position()
        {
            return (_mac != null ? _mac.Samples : _clip != null ? Microphone.GetPosition(_device) : 0);
        }

        private int Rate
        {
            get { return (_mac != null ? _mac.Rate : _clip != null ? _clip.frequency : RATE); }
        }

        /// <summary>The sound of the last few milliseconds, 0 to 1, with a low floor so a quiet room still stirs the dots</summary>
        private float Level(int at)
        {
            int n = Mathf.Min(_meter.Length / _clip.channels, at);
            if (n <= 0)
            {
                return (0);
            }
            _clip.GetData(_meter, at - n);
            float sum = 0;
            int count = n * _clip.channels;
            for (int i = 0; i < count; i++)
            {
                sum += _meter[i] * _meter[i];
            }
            return (Mathf.Clamp01((Mathf.Sqrt(sum / count) - 0.006f) * 8f));
        }

        private async Task LivePass(int at)
        {
            int session = _session;
            _busy = true;
            _sentSamples = at;
            int from = From();
            Heard heard = await Write(from, at);
            _busy = false;
            if (session != _session || _stage != Stage.On)
            {
                return;
            }
            if (!string.IsNullOrEmpty(heard.error))
            {
                if (Stops(heard.error))
                {
                    End();
                    Problem(heard.error);
                }
                return;
            }
            Settle(heard);
            string text = Joined(heard.text);
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (Windowed && at - _commitAt >= COMMIT_SECONDS * Rate)
            {
                // the words so far are kept; the next passes send from a little before here only
                _committed = text;
                _commitAt = at;
            }
#endif
            Put(text);
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        // the dashboard's passes (N4): a pass sends only what came since the last kept words, with a little before it (its
        // words, heard again, are matched and dropped), so each pass is at most ~15 s of sound, not the whole recording
        private const float COMMIT_SECONDS = 12f;   // a pass at least this far past the last kept point keeps its words
        private const float OVERLAP_SECONDS = 2f;   // sent again before the kept point: a word cut there is heard whole
        private const int OVERLAP_WORDS = 10;
        private string _committed = "";
        private int _commitAt;

        private bool Windowed
        {
            get { return (ByDashboard); }
        }

        /// <summary>The first sample a pass sends: the start, or a little before the last kept point</summary>
        private int From()
        {
            return (Windowed && _commitAt > 0 ? Mathf.Max(0, _commitAt - Mathf.RoundToInt(OVERLAP_SECONDS * Rate)) : 0);
        }

        /// <summary>The kept words and a pass's words, without the words both heard in the overlap</summary>
        private string Joined(string heard)
        {
            heard = (heard ?? "").Trim();
            if (!Windowed || _committed.Length == 0)
            {
                return (heard);
            }
            return (JoinOverlap(_committed, heard));
        }

        /// <summary>`next` after `kept`, dropping its first words when they repeat kept's last ones (the overlap's): the
        /// longest run of kept's last words found among next's first few, a cut first word or two skipped; kept's own last
        /// word may be cut short at the pass's end ("re" for "red"): then it is left for next's whole one</summary>
        internal static string JoinOverlap(string kept, string next)
        {
            string[] a = kept.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string[] b = next.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            string Word(string w) => new string(w.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            for (int drop = 0; drop <= 1 && drop < a.Length; drop++)
            {
                int n = a.Length - drop;
                for (int k = Mathf.Min(OVERLAP_WORDS, Mathf.Min(n, b.Length)); k >= 1; k--)
                {
                    for (int skip = 0; skip <= 2 && skip + k <= b.Length; skip++)
                    {
                        bool same = true;
                        for (int i = 0; i < k && same; i++)
                        {
                            same = Word(a[n - k + i]) == Word(b[skip + i]);
                        }
                        if (same && (k >= 2 || Word(b[skip]).Length >= 4))
                        {
                            return (string.Join(" ", a.Take(n).Concat(b.Skip(skip + k))));
                        }
                    }
                }
            }
            return (next.Length == 0 ? kept : kept + " " + next);
        }
#else
        private static bool Windowed
        {
            get { return (false); }
        }

        private static int From()
        {
            return (0);
        }

        private static string Joined(string heard)
        {
            return ((heard ?? "").Trim());
        }
#endif

        /// <summary>Stop and keep: the whole recording written out once more, then the caret after the words</summary>
        private async Task Finish()
        {
            if (_stage != Stage.On)
            {
                return;
            }
            int session = _session;
            _tick?.Pause();
            Show(Stage.Writing);
            Task<Heard> writing;
            if (_mac != null)
            {
                IMicrophone mac = _mac;
                await mac.Stopped(); // its last samples written
                if (session != _session)
                {
                    return;
                }
                int all = mac.Samples;
                writing = all > 0 ? Write(From(), all) : Task.FromResult(new Heard { text = "" });
            }
            else
            {
                int at = _clip != null ? Microphone.GetPosition(_device) : 0;
                writing = at > 0 ? Write(From(), at) : Task.FromResult(new Heard { text = "" });
                if (_clip != null)
                {
                    Microphone.End(_device);
                } // the samples are read: the microphone goes at once
            }
            Heard heard = await writing;
            if (session != _session)
            {
                return;
            }
            if (string.IsNullOrEmpty(heard.error))
            {
                Put(Joined(heard.text));
            }
            else if (string.IsNullOrEmpty(_heard))
            {
                Problem(heard.error);
            }
            if (session != _session)
            {
                return; // typed meanwhile
            }
            bool any = !string.IsNullOrEmpty(_heard);
            End();
            if (any)
            {
                _done(_caretAfter);
            }
        }

        /// <summary>The recording ends for good: whatever is still on its way is dropped</summary>
        private void End()
        {
            _session++;
            _tick?.Pause();
            _tick = null;
            if (_mac != null)
            {
                _mac.Stop();
                _mac = null;
            }
            else if (_clip != null && Microphone.IsRecording(_device))
            {
                // only when Unity's microphone was the one started: with the project's Unity audio off (FMOD games) any
                // Microphone call logs "Failed to get number of recording devices"
                Microphone.End(_device);
            }
            if (_asking)
            {
                _asking = false;
                HideNotice();
            }
            if (_clip != null)
            {
                UnityEngine.Object.DestroyImmediate(_clip);
                _clip = null;
            }
            Show(Stage.Off);
        }

        /// <summary>The recording's samples `from` to `to`, as a WAV, written out by Apple's or Windows' speech recognition
        /// (or the dashboard)</summary>
        private async Task<Heard> Write(int from, int to)
        {
            byte[] wav;
            from = Mathf.Clamp(from, 0, to);
            if (_mac != null)
            {
                IMicrophone mac = _mac;
                wav = await Task.Run(() => Tail(mac.Wav(to), from, mac.Rate));
            }
            else
            {
                int channels = _clip.channels, rate = _clip.frequency;
                float[] data = new float[(to - from) * channels];
                _clip.GetData(data, from);
                wav = await Task.Run(() => Silent(data) ? null : Wav(data, channels, rate));
            }
            if (wav == null)
            {
                // only zeros: the microphone gave silence (muted, or not allowed); nothing to write
                return (new Heard { text = "", error = "silent" });
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (ByDashboard)
            {
                return (await DashboardClient.Transcribe(wav, _lang));
            }
#endif
            if (LocalWhisper.Ready)
            {
                return (await LocalWhisper.Hear(wav, _lang));
            }
            return (WindowsSpeech.Supported ? await WindowsSpeech.Hear(wav, _lang) : await AppleSpeech.Hear(wav, _lang));
        }

        /// <summary>A mono 16-bit WAV from sample `from` on (the whole one when 0), or null when that part is only zeros</summary>
        private static byte[] Tail(byte[] wav, int from, int rate)
        {
            const int HEADER = 44;
            if (wav == null || from <= 0)
            {
                return (wav);
            }
            int start = HEADER + from * 2;
            if (start >= wav.Length)
            {
                return (null);
            }
            bool silent = true;
            for (int i = start; i < wav.Length && silent; i++)
            {
                silent = wav[i] == 0;
            }
            if (silent)
            {
                return (null);
            }
            int length = wav.Length - start;
            byte[] tail = new byte[HEADER + length];
            Buffer.BlockCopy(wav, start, tail, HEADER, length);
            using (MemoryStream header = new MemoryStream(tail, 0, HEADER))
            using (BinaryWriter w = new BinaryWriter(header))
            {
                WavHeader(w, length, 1, rate);
            }
            return (tail);
        }

        private static void WavHeader(BinaryWriter w, int dataBytes, int channels, int rate)
        {
            w.Write(new[] { 'R', 'I', 'F', 'F' });
            w.Write(36 + dataBytes);
            w.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' });
            w.Write(16);
            w.Write((short)1);
            w.Write((short)channels);
            w.Write(rate);
            w.Write(rate * channels * 2);
            w.Write((short)(channels * 2));
            w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' });
            w.Write(dataBytes);
        }

        /// <summary>A language found by the recognizer, kept for the rest of the recording once a few words make it sure</summary>
        private void Settle(Heard heard)
        {
            if (_lang == null && !string.IsNullOrEmpty(heard.lang) && (heard.text ?? "").Trim().Split(' ').Length >= 3)
            {
                _lang = heard.lang;
            }
        }

        /// <summary>The words heard so far, in the box where the caret was; the box typed in meanwhile: it wins</summary>
        private void Put(string heard)
        {
            if (string.IsNullOrEmpty(heard) || heard == _heard)
            {
                return;
            }
            if ((_input.value ?? "") != _put)
            {
                End();
                return;
            }
            _heard = heard;
            _put = InsertHeard(_base, _from, _to, heard, out _caretAfter);
            _input.value = _put;
        }

        /// <summary>`heard` put between text[..from] and text[to..], one space where words would touch (as the dashboard's
        /// src/lib/listen.ts); `caret` is just after the words</summary>
        internal static string InsertHeard(string text, int from, int to, string heard, out int caret)
        {
            text = text ?? "";
            int a = Mathf.Clamp(from, 0, text.Length), b = Mathf.Clamp(to, a, text.Length);
            string before = text.Substring(0, a), after = text.Substring(b);
            string words = (heard ?? "").Trim();
            if (words.Length == 0)
            {
                caret = a;
                return (before + after);
            }
            string left = before.Length > 0 && !char.IsWhiteSpace(before[before.Length - 1]) ? " " : "";
            string right = after.Length > 0 && !char.IsWhiteSpace(after[0]) && ".,;:!?)".IndexOf(after[0]) < 0 ? " " : "";
            string put = before + left + words;
            caret = put.Length;
            return (put + right + after);
        }

        private static bool Silent(float[] data)
        {
            foreach (float s in data)
            {
                if (s != 0f)
                {
                    return (false);
                }
            }
            return (true);
        }

        private static byte[] Wav(float[] data, int channels, int rate)
        {
            using MemoryStream stream = new MemoryStream(44 + data.Length * 2);
            using BinaryWriter w = new BinaryWriter(stream);
            WavHeader(w, data.Length * 2, channels, rate);
            foreach (float s in data)
            {
                w.Write((short)(Mathf.Clamp(s, -1f, 1f) * short.MaxValue));
            }
            w.Flush();
            return (stream.ToArray());
        }

        /// <summary>A problem no later pass can fix: the recording stops at once</summary>
        private static bool Stops(string error)
        {
            switch (error)
            {
                case "no-tool":
                case "not-authorized":
                case "denied":
                case "no-locale":
#if !UNITYESSENTIALS_CLAUDE_STORE
                case "no_key":
                case "no_credit":
                case "no_access":
                case "signed-out":
#endif
                    return (true);
                default:
                    return (false);
            }
        }

        private static string Why(string error)
        {
            switch (error)
            {
                case "silent": return (WindowsSpeech.Supported
                    ? "The microphone gave only silence: check Windows Settings, Privacy & security, Microphone (desktop apps allowed) and the input in Sound, then try again"
                    : "The microphone gave only silence: check the input in System Settings, Sound (and that it is not muted), then try again");
                case "asking": return ("macOS asks if Unity Essentials Microphone may use the microphone: click Allow (asked once, for every project)");
                case "denied": return ("macOS has not allowed the microphone: in System Settings, Privacy & Security, Microphone, turn on Unity Essentials Microphone, then click the microphone again");
                case "no-tool" when WindowsSpeech.Supported: return ("Click to talk needs Windows PowerShell and its speech recognition (System.Speech): neither answered");
                case "no-tool": return ("Click to talk needs Apple's command line tools (swiftc) to build its small microphone and speech tools: install them, then click the microphone again");
                case "not-authorized": return ("macOS has not allowed speech recognition: in System Settings, Privacy & Security, Speech Recognition, turn on UnityEssentials Talk, then click the microphone again");
                case "no-locale" when WindowsSpeech.Supported: return ("Windows has no speech recognizer installed: add one in Settings, Time & language, Speech, then click the microphone again");
                case "no-locale": return ("This Mac's speech recognition knows none of your preferred languages (System Settings, General, Language & Region)");
                case "unavailable" when WindowsSpeech.Supported: return ("Windows' speech recognition did not answer: try again");
                case "unavailable": return ("Speech recognition is not available on this Mac right now: turn on Dictation in System Settings, Keyboard, and try again");
                case "timeout": return ("Speech recognition took too long: try again, or say it in shorter parts");
#if !UNITYESSENTIALS_CLAUDE_STORE
                case "offline": return ("Talk needs the dashboard: the words were not written");
                case "signed-out": return ("Signed out of the dashboard: sign in again to talk");
                case "no_key": return ("Talk needs the dashboard's fal.ai key (FAL_KEY)");
                case "no_credit": return ("Talk paused: the fal.ai account needs credit");
                case "no_access": return ("The fal.ai key cannot use Whisper (wizper)");
#endif
                case "too-big": return ("Too long to write out: say it in shorter parts");
                default: return (error.StartsWith("no-input") ? $"No microphone to record from{error.Substring(8)}" : $"The words could not be written ({error})");
            }
        }

        // a problem shows as a card above the box, not over the whole chat ("make it in-chat, with a button
        // to close it and open it again"): × hides it, the "!" by the microphone shows it again
        private VisualElement _notice;
        private Label _noticeText;
        private Button _again, _noticeAction;

        /// <summary>A problem found while talking, with a button that fixes it when there is one</summary>
        private void Problem(string code)
        {
            if (code == "silent" && Application.platform == RuntimePlatform.OSXEditor)
            {
                Say(Why(code), "Open Sound settings", () => Application.OpenURL("x-apple.systempreferences:com.apple.preference.sound"));
            }
            else if (code == "silent" && WindowsSpeech.Supported)
            {
                Say(Why(code), "Open Microphone settings", () => Application.OpenURL("ms-settings:privacy-microphone"));
            }
            else if (code == "no-locale" && WindowsSpeech.Supported)
            {
                Say(Why(code), "Open Speech settings", () => Application.OpenURL("ms-settings:speech"));
            }
            else if (code == "denied")
            {
                Say(Why(code), "Open Microphone settings", () => Application.OpenURL(MacMicrophone.SETTINGS_URL));
            }
            else if (code == "not-authorized")
            {
                Say(Why(code), "Open Speech Recognition settings", () => Application.OpenURL("x-apple.systempreferences:com.apple.preference.security?Privacy_SpeechRecognition"));
            }
            else if (code == "no-tool")
            {
                Say(Why(code), "Install them in Terminal", () => ClaudeConnect.RunInTerminal("xcode-select --install"));
            }
            else
            {
                Say(Why(code));
            }
        }

        // ---- Whisper on this computer (LocalWhisper): offered once per editor session while the built-in dictation works ----

        private const string WHISPER_OFFERED_KEY = "UnityEssentials.Claude.WhisperOffered";
        private IVisualElementScheduledItem _installing;

        /// <summary>Whisper not there: a card offers it (downloading shows on it). True when the recording goes on with the
        /// computer's own dictation meanwhile, false when there is none to use (Windows without a recognizer) or it installs</summary>
        private bool OfferWhisper()
        {
            bool builtIn = AppleSpeech.Supported || WindowsSpeech.Available;
            if (LocalWhisper.Installing)
            {
                FollowInstall();
                return (false);
            }
            if (builtIn && SessionState.GetBool(WHISPER_OFFERED_KEY, false))
            {
                return (true);
            }
            SessionState.SetBool(WHISPER_OFFERED_KEY, true);
            string pitch = $"Better dictation: Whisper writes what you say, in any language, on this computer, free ({LocalWhisper.SIZE_TEXT} to download once, for every project).";
            Say(builtIn ? pitch + " Until then, your computer's own dictation is used." : pitch, "Download", StartWhisper);
            return (builtIn);
        }

        private void StartWhisper()
        {
            _ = LocalWhisper.Install();
            FollowInstall();
        }

        /// <summary>The card shows the download going, then that it is ready (or why not, with Try again)</summary>
        private void FollowInstall()
        {
            _installing?.Pause();
            Say("Whisper: " + LocalWhisper.Progress + "…");
            _installing = schedule.Execute(() =>
            {
                if (LocalWhisper.Installing)
                {
                    Say("Whisper: " + LocalWhisper.Progress + "…");
                    return;
                }
                _installing.Pause();
                if (LocalWhisper.Ready)
                {
                    Say("Whisper is ready: click the microphone and talk");
                }
                else
                {
                    Say("Whisper was not installed: " + (LocalWhisper.Failed ?? "unknown error"), "Try again", StartWhisper);
                }
            }).Every(500);
        }

        private void Say(string text, string actionLabel = null, Action action = null)
        {
            VisualElement field = parent;
            VisualElement composer = field?.parent;
            if (composer == null)
            {
                _window?.ShowNotification(new GUIContent(text), 4);
                return;
            }
            if (_notice == null)
            {
                _notice = new VisualElement();
                _notice.AddToClassList("talk-notice");
                _noticeText = new Label { enableRichText = false };
                _noticeText.AddToClassList("talk-notice-text");
                _noticeText.selection.isSelectable = true;
                _notice.Add(_noticeText);
                _noticeAction = new Button { text = "" };
                _noticeAction.AddToClassList("talk-notice-action");
                _notice.Add(_noticeAction);
                Button close = new Button(() => ShowNotice(false)) { text = "×", tooltip = "Hide (the ! by the microphone shows it again)" };
                close.AddToClassList("talk-notice-close");
                _notice.Add(close);
                _again = new Button(() => ShowNotice(true)) { text = "!" };
                _again.AddToClassList("talk-again");
            }
            if (_notice.parent != composer)
            {
                composer.Insert(composer.IndexOf(field), _notice);
            }
            if (_again.parent != field)
            {
                field.Insert(field.IndexOf(this) + 1, _again);
            }
            _noticeText.text = text;
            _again.tooltip = text;
            // one handler at a time: a second problem must not keep the first one's button working
            _noticeAction.clickable = action == null ? null : new Clickable(action);
            _noticeAction.text = actionLabel ?? "";
            _noticeAction.style.display = action == null ? DisplayStyle.None : DisplayStyle.Flex;
            ShowNotice(true);
        }

        /// <summary>The card and its "!" gone (what it said is over)</summary>
        private void HideNotice()
        {
            if (_notice != null)
            {
                _notice.style.display = DisplayStyle.None;
                _again.style.display = DisplayStyle.None;
            }
        }

        private void ShowNotice(bool shown)
        {
            if (_notice == null)
            {
                return;
            }
            _notice.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            _again.style.display = shown ? DisplayStyle.None : DisplayStyle.Flex;
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>For the window's screenshots (ClaudeShots): "talk-on" listening with a made-up voice, "talk-off",
        /// "talk-start" / "talk-stop" as the clicks with the real microphone, "talk-undo" the box back as before</summary>
        internal void ForShot(string action)
        {
            style.display = DisplayStyle.Flex;
            if (action == "talk-start" && _stage == Stage.Off)
            {
                Begin();
            }
            else if (action == "talk-stop")
            {
                _ = Finish();
            }
            else if (action == "talk-on" && _stage == Stage.Off)
            {
                Show(Stage.On);
                for (int i = 0; i < DOTS; i++)
                {
                    float level = i < 5 ? 0 : Mathf.Abs(Mathf.Sin(i * 1.7f)) * 0.9f;
                    _dots[i].style.height = level > 0.06f ? 3 + Mathf.Round(level * 14) : 3;
                    _dots[i].style.opacity = level > 0.06f ? 1f : 0.45f;
                }
            }
            else if (action == "talk-off")
            {
                End();
            }
            else if (action == "talk-undo" && _base != null && _input.value == _put)
            {
                _input.value = _base; // the box as before the test
            }
        }
#endif

        /// <summary>A microphone: a rounded capsule, its cradle and stand, in the label colour</summary>
        private void DrawMicrophone(MeshGenerationContext mgc)
        {
            Rect r = _icon.contentRect;
            if (r.width <= 0)
            {
                return;
            }
            Painter2D p = mgc.painter2D;
            float s = Mathf.Min(r.width, r.height) / 16f;
            Vector2 o = new Vector2((r.width - 16 * s) / 2, (r.height - 16 * s) / 2);
            p.strokeColor = _icon.resolvedStyle.color;
            p.lineWidth = 1.5f * s;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.BeginPath();
            p.MoveTo(o + new Vector2(6, 4) * s);
            p.Arc(o + new Vector2(8, 4) * s, 2 * s, Angle.Degrees(180), Angle.Degrees(360));
            p.LineTo(o + new Vector2(10, 8) * s);
            p.Arc(o + new Vector2(8, 8) * s, 2 * s, Angle.Degrees(0), Angle.Degrees(180));
            p.ClosePath();
            p.Stroke();
            p.BeginPath();
            p.Arc(o + new Vector2(8, 7.5f) * s, 4.5f * s, Angle.Degrees(0), Angle.Degrees(180));
            p.Stroke();
            p.BeginPath();
            p.MoveTo(o + new Vector2(8, 12) * s);
            p.LineTo(o + new Vector2(8, 14.5f) * s);
            p.Stroke();
        }
    }
}
