using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Click to talk's recording on a Mac (2026-12-02), by a tiny app of its own, "Unity Essentials Microphone": Unity opened
    /// from Unity Hub is never asked for the microphone by macOS (the Hub answers for it, and never asks), so Unity's own
    /// Microphone records silence. This app, opened with `open`, is its own app for macOS: it is asked once, in its name, and
    /// remembered however Unity is opened afterwards. Built once with swiftc (Swift source below) in the user's Application
    /// Support, shared by every project, and signed with a requirement on its identifier only, so a rebuild keeps the
    /// permission. It records the default input as a 16 kHz mono 16-bit WAV (header right after every write) that
    /// ClaudeTalk reads as it grows, writes its state in a status file, and stops on a stop file, when Unity is gone, or
    /// after a time limit.
    /// </summary>
    internal sealed class MacMicrophone : IMicrophone
    {
        private const string SOURCE = @"import AVFoundation
import Foundation

// Unity Essentials Microphone: records the Mac's default microphone for click to talk in Unity's Claude window. An app of
// its own (opened with `open`), so macOS asks the microphone in its name once, however Unity was opened. Usage:
//   microphone <out.wav> <control folder> [watched pid] [max seconds]
// Writes a 16 kHz mono 16-bit WAV, its header right after every write. <control>/status: asking, recording, done,
// denied, no-input <why>. Stops when <control>/stop appears, the watched process is gone, or after max seconds.
let args = CommandLine.arguments
guard args.count >= 3 else { FileHandle.standardError.write(""usage: microphone <out.wav> <control folder> [pid] [max seconds]\n"".data(using: .utf8)!); exit(2) }
let out = URL(fileURLWithPath: args[1])
let control = URL(fileURLWithPath: args[2])
let watched = args.count > 3 ? Int32(args[3]) ?? 0 : 0
let maxSeconds = args.count > 4 ? Double(args[4]) ?? 180 : 180
let stopFile = control.appendingPathComponent(""stop"").path
let statusFile = control.appendingPathComponent(""status"")
let rate = 16000.0
let engine = AVAudioEngine()
let writing = DispatchQueue(label: ""microphone.write"")
var handle: FileHandle? = nil
var bytes: UInt32 = 0
var started = Date()
var ended = false

func status(_ text: String) {
    try? FileManager.default.createDirectory(at: control, withIntermediateDirectories: true)
    try? Data((text + ""\n"").utf8).write(to: statusFile, options: .atomic)
}

func header(_ size: UInt32) -> Data {
    var d = Data()
    func u32(_ v: UInt32) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
    func u16(_ v: UInt16) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
    d.append(contentsOf: Array(""RIFF"".utf8)); u32(36 + size); d.append(contentsOf: Array(""WAVEfmt "".utf8))
    u32(16); u16(1); u16(1); u32(16000); u32(32000); u16(2); u16(16)
    d.append(contentsOf: Array(""data"".utf8)); u32(size)
    return d
}

func finish(_ text: String) -> Never {
    if !ended {
        ended = true
        engine.inputNode.removeTap(onBus: 0)
        engine.stop()
    }
    writing.sync {
        if let h = handle {
            h.seek(toFileOffset: 0); h.write(header(bytes)); try? h.synchronize(); try? h.close()
            handle = nil
        }
    }
    status(text)
    exit(0)
}

func start() {
    let input = engine.inputNode
    let from = input.outputFormat(forBus: 0)
    guard from.sampleRate > 0, from.channelCount > 0 else { finish(""no-input no microphone"") }
    guard let to = AVAudioFormat(commonFormat: .pcmFormatInt16, sampleRate: rate, channels: 1, interleaved: true),
          let converter = AVAudioConverter(from: from, to: to) else { finish(""no-input no converter"") }
    converter.downmix = true
    FileManager.default.createFile(atPath: out.path, contents: header(0))
    guard let h = FileHandle(forUpdatingAtPath: out.path) else { finish(""no-input cannot write the recording"") }
    handle = h
    input.installTap(onBus: 0, bufferSize: 4096, format: from) { buffer, _ in
        let room = AVAudioFrameCount(Double(buffer.frameLength) * rate / from.sampleRate) + 64
        guard let pcm = AVAudioPCMBuffer(pcmFormat: to, frameCapacity: room) else { return }
        var given = false
        var error: NSError? = nil
        converter.convert(to: pcm, error: &error) { _, state in
            if given { state.pointee = .noDataNow; return nil }
            given = true
            state.pointee = .haveData
            return buffer
        }
        guard pcm.frameLength > 0, let samples = pcm.int16ChannelData else { return }
        let data = Data(bytes: samples[0], count: Int(pcm.frameLength) * 2)
        writing.async {
            guard let h = handle else { return }
            h.seekToEndOfFile(); h.write(data)
            bytes += UInt32(data.count)
            h.seek(toFileOffset: 0); h.write(header(bytes))
        }
    }
    engine.prepare()
    do { try engine.start() } catch { finish(""no-input "" + error.localizedDescription) }
    started = Date()
    status(""recording"")
}

// stop file, watched process, time limit: checked 10 times a second
let timer = DispatchSource.makeTimerSource(queue: .main)
timer.schedule(deadline: .now() + 0.1, repeating: 0.1)
timer.setEventHandler {
    if FileManager.default.fileExists(atPath: stopFile) { finish(""done"") }
    if watched > 0 && kill(watched, 0) != 0 && errno == ESRCH { finish(""done"") }
    if Date().timeIntervalSince(started) > maxSeconds { finish(""done"") }
}
timer.resume()

switch AVCaptureDevice.authorizationStatus(for: .audio) {
case .authorized:
    start()
case .notDetermined:
    status(""asking"")
    started = Date()
    AVCaptureDevice.requestAccess(for: .audio) { allowed in DispatchQueue.main.async { if allowed { start() } else { finish(""denied"") } } }
default:
    finish(""denied"")
}
dispatchMain()
";

        private const string ID = "com.unityessentials.claude.microphone";

        private const string PLIST = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE plist PUBLIC ""-//Apple//DTD PLIST 1.0//EN"" ""http://www.apple.com/DTDs/PropertyList-1.0.dtd"">
<plist version=""1.0"">
<dict>
	<key>CFBundleIdentifier</key><string>com.unityessentials.claude.microphone</string>
	<key>CFBundleName</key><string>Unity Essentials Microphone</string>
	<key>CFBundleExecutable</key><string>microphone</string>
	<key>CFBundlePackageType</key><string>APPL</string>
	<key>CFBundleShortVersionString</key><string>1.0</string>
	<key>CFBundleVersion</key><string>1</string>
	<key>LSUIElement</key><true/>
	<key>NSMicrophoneUsageDescription</key><string>Click to talk in Unity's Claude window: your voice is recorded while the microphone button is red, then written as words in the question box.</string>
</dict>
</plist>
";

        public const string SETTINGS_URL = "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone";
        private const int HEADER = 44;

        private static readonly string Recordings = ClaudePaths.In("talk");
        private static Task<string> s_app;
        private static MacMicrophone s_current;

        private readonly string _control, _wav, _statusFile;
        private readonly byte[] _tail = new byte[1024];

        /// <summary>True where it works: the Mac editor</summary>
        public static bool Supported
        {
            get { return (Application.platform == RuntimePlatform.OSXEditor); }
        }

        /// <summary>The app built in the background ahead of the first click (a few seconds, once per change of its source)</summary>
        public static async Task<bool> Prepare()
        {
            return (await App() != null);
        }

        /// <summary>The app's path once ready, null off a Mac or when it could not be built (MacApp: shared with the capture app)</summary>
        private static Task<string> App()
        {
            if (!Supported)
            {
                return (Task.FromResult<string>(null));
            }
            s_app ??= MacApp.PrepareApp("Unity Essentials Microphone", ID, "microphone", SOURCE, PLIST,
                "Click to talk's microphone app was not built (Xcode's command line tools: xcode-select --install)");
            return (s_app);
        }

        /// <summary>A recording started (the app opened in the background), or null with "no-tool" / the reason in `error`</summary>
        public static async Task<(MacMicrophone, string)> Start(int maxSeconds)
        {
            string app = await App();
            if (app == null)
            {
                return ((null, "no-tool"));
            }
            s_current?.Stop();
            MacMicrophone recording = new MacMicrophone(Path.Combine(Recordings, "mic-" + DateTime.UtcNow.Ticks));
            try
            {
                Clean();
                Directory.CreateDirectory(recording._control);
                // opened by LaunchServices, so macOS asks it for the microphone, not Unity
                string failed = MacApp.Open(app, false, 10000, recording._wav, recording._control, Process.GetCurrentProcess().Id.ToString(), maxSeconds.ToString());
                if (failed != null)
                {
                    return ((null, "no-input " + failed));
                }
            }
            catch (Exception e)
            {
                return ((null, "no-input " + e.Message));
            }
            s_current = recording;
            AssemblyReloadEvents.beforeAssemblyReload -= StopCurrent;
            AssemblyReloadEvents.beforeAssemblyReload += StopCurrent;
            return ((recording, null));
        }

        private MacMicrophone(string control)
        {
            _control = control;
            _wav = Path.Combine(control, "voice.wav");
            _statusFile = Path.Combine(control, "status");
        }

        /// <summary>"" while the app opens, then "asking" (macOS's question on screen), "recording", "done", "denied",
        /// "no-input &lt;why&gt;"</summary>
        public string Status
        {
            get
            {
                try
                {
                    return (File.Exists(_statusFile) ? File.ReadAllText(_statusFile).Trim() : "");
                }
                catch (Exception)
                {
                    return ("");  // being replaced
                }
            }
        }

        /// <summary>The samples recorded so far (16 kHz)</summary>
        public int Samples
        {
            get
            {
                try
                {
                    FileInfo file = new FileInfo(_wav);
                    return (file.Exists ? (int)Math.Max(0, (file.Length - HEADER) / 2) : 0);
                }
                catch (Exception)
                {
                    return (0);
                }
            }
        }

        public int Rate
        {
            get { return (16000); }
        }

        /// <summary>The sound of the last 30 ms, 0 to 1 (as ClaudeTalk's meter on Unity's microphone)</summary>
        public float Level(int samples)
        {
            int n = Math.Min(_tail.Length, samples * 2) & ~1;
            if (n <= 0)
            {
                return (0);
            }
            try
            {
                using (FileStream stream = new FileStream(_wav, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    stream.Seek(HEADER + samples * 2L - n, SeekOrigin.Begin);
                    n = stream.Read(_tail, 0, n) & ~1;
                }
            }
            catch (Exception)
            {
                return (0);
            }
            double sum = 0;
            for (int i = 0; i < n; i += 2)
            {
                double s = (short)(_tail[i] | (_tail[i + 1] << 8)) / 32768.0;
                sum += s * s;
            }
            return (n == 0 ? 0 : Mathf.Clamp01(((float)Math.Sqrt(sum / (n / 2)) - 0.006f) * 8f));
        }

        /// <summary>The recording's first `samples` as a WAV of their own, or null when they are only zeros (nothing heard)</summary>
        public byte[] Wav(int samples)
        {
            byte[] wav = new byte[HEADER + samples * 2];
            int read = 0;
            using (FileStream stream = new FileStream(_wav, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                stream.Seek(HEADER, SeekOrigin.Begin);
                while (read < samples * 2)
                {
                    int n = stream.Read(wav, HEADER + read, samples * 2 - read);
                    if (n <= 0)
                    {
                        break;
                    }
                    read += n;
                }
            }
            read &= ~1;
            bool silent = true;
            for (int i = HEADER; i < HEADER + read && silent; i++)
            {
                silent = wav[i] == 0;
            }
            if (silent)
            {
                return (null);
            }
            if (read < samples * 2)
            {
                Array.Resize(ref wav, HEADER + read);
            }
            using (MemoryStream header = new MemoryStream(wav, 0, HEADER))
            using (BinaryWriter w = new BinaryWriter(header))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + read);
                w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                w.Write(16);
                w.Write((short)1);
                w.Write((short)1);
                w.Write(Rate);
                w.Write(Rate * 2);
                w.Write((short)2);
                w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(read);
            }
            return (wav);
        }

        /// <summary>The app asked to stop (it writes the last samples, then "done")</summary>
        public void Stop()
        {
            try
            {
                if (Directory.Exists(_control))
                {
                    File.WriteAllText(Path.Combine(_control, "stop"), "");
                }
            }
            catch (Exception)
            {
                // the folder is gone: so is the app
            }
            if (s_current == this)
            {
                s_current = null;
            }
        }

        /// <summary>Stopped, and its last samples written (a second at most)</summary>
        public async Task Stopped()
        {
            Stop();
            for (int i = 0; i < 25; i++)
            {
                string status = Status;
                if (status != "recording" && status != "asking" && status != "")
                {
                    return;
                }
                await Task.Delay(40);
            }
        }

        private static void StopCurrent()
        {
            s_current?.Stop();
        }

        /// <summary>Old recordings' folders (each app ends within its time limit) deleted</summary>
        private static void Clean()
        {
            if (!Directory.Exists(Recordings))
            {
                return;
            }
            foreach (string folder in Directory.GetDirectories(Recordings, "mic-*"))
            {
                try
                {
                    if (Directory.GetLastWriteTimeUtc(folder) < DateTime.UtcNow.AddMinutes(-10))
                    {
                        Directory.Delete(folder, true);
                    }
                }
                catch (Exception)
                {
                    // in use
                }
            }
        }
    }
}
