using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Click to talk's words on a Mac, by Apple's own speech recognition, on the computer: free, offline, no server, so click
    /// to talk works for everyone, with no account or service behind it. A small macOS tool (Swift source below, built once
    /// by MacApp as a tiny app "Unity Essentials Talk", so macOS asks its permission in its own name and keeps it across
    /// rebuilds) writes out the WAV ClaudeTalk records. macOS 26 and newer: Apple's dictation model (SpeechAnalyzer), no permission asked, one tool kept
    /// running for the editor's session (a file path in on stdin, a JSON line out). Older: SFSpeechRecognizer, on the
    /// device when it can, which needs the Speech Recognition permission: the tool is opened as its own app each time.
    /// The language: the Mac's first two preferred ones, the one the recognizer is surest of (then kept by ClaudeTalk).
    /// Windows, Linux or no swiftc: not offered.
    /// </summary>
    internal static class AppleSpeech
    {
        private const string SOURCE = @"import AVFoundation
import Foundation
import Speech

// Click to talk's words on a Mac, by Apple's speech recognition on this computer (no server, free). Usage:
//   talk <wav> [locales, comma separated] [-o <out.json>]   or   talk --serve (a ""<wav>\t<locales>"" line in, a line out)
// Prints (or writes to -o) one line {""text"",""lang"",""error""}; error: ""not-authorized"", ""unavailable"", ""no-locale"", other.
// macOS 26+: the dictation model (SpeechAnalyzer), no permission asked. Older: SFSpeechRecognizer, which needs the Speech
// Recognition permission: then the tool is run as its own app (open -W), so macOS asks for it in the app's name.
var args = Array(CommandLine.arguments.dropFirst()).filter { $0 != ""--classic"" }
let serve = args.first == ""--serve""
var outPath: String? = nil
if let i = args.firstIndex(of: ""-o""), i + 1 < args.count { outPath = args[i + 1]; args.removeSubrange(i...(i + 1)) }
guard serve || !args.isEmpty else { FileHandle.standardError.write(""usage: talk <wav> [locales] [-o out.json]\n"".data(using: .utf8)!); exit(2) }
let file = URL(fileURLWithPath: args.first ?? """")
func languages(_ list: String?) -> [String] {
    let given = (list ?? """").split(separator: "","").map(String.init)
    return given.isEmpty ? Locale.preferredLanguages : given
}
let asked = languages(args.count > 1 ? args[1] : nil)

func finish(_ text: String, _ lang: String, _ error: String) -> Never {
    let data = (try? JSONSerialization.data(withJSONObject: [""text"": text, ""lang"": lang, ""error"": error])) ?? Data(""{}"".utf8)
    if let outPath = outPath { try? data.write(to: URL(fileURLWithPath: outPath), options: .atomic) }
    else { FileHandle.standardOutput.write(data + Data(""\n"".utf8)) }
    exit(0)
}

func id(_ locale: Locale) -> String { locale.identifier.replacingOccurrences(of: ""_"", with: ""-"") }

// the asked languages (each once, two at most) as the recognizer knows them: fr-NC -> fr-FR, en-NC -> en-US
func pick(_ supported: [Locale], _ asked: [String]) -> [Locale] {
    let usual = [""fr"": ""fr-FR"", ""en"": ""en-US"", ""es"": ""es-ES"", ""de"": ""de-DE"", ""it"": ""it-IT"", ""pt"": ""pt-BR"", ""nl"": ""nl-NL"",
                 ""ru"": ""ru-RU"", ""ja"": ""ja-JP"", ""zh"": ""zh-CN"", ""ko"": ""ko-KR""]
    var found: [Locale] = [], languages = Set<String>()
    for want in asked {
        let language = Locale(identifier: want).language.languageCode?.identifier ?? want
        if languages.contains(language) { continue }
        let wanted = want.replacingOccurrences(of: ""_"", with: ""-"")
        if let l = supported.first(where: { id($0) == wanted }) ?? supported.first(where: { id($0) == usual[language] })
            ?? supported.first(where: { $0.language.languageCode?.identifier == language }) {
            found.append(l)
            languages.insert(language)
        }
        if found.count == 2 { break }
    }
    return found
}

// several languages: the one the recognizer is surest of
func choose(_ tries: [(String, Float, String, String)]) -> (String, String, String) {
    let heard = tries.filter { $0.3.isEmpty }
    guard let top = heard.max(by: { $0.1 < $1.1 }) else { return ("""", """", tries.first?.3 ?? ""unavailable"") }
    return (top.0, top.2, """")
}

func best(_ tries: [(String, Float, String, String)]) -> Never {
    let (text, lang, error) = choose(tries)
    finish(text, lang, error)
}

func line(_ text: String, _ lang: String, _ error: String) {
    let data = (try? JSONSerialization.data(withJSONObject: [""text"": text, ""lang"": lang, ""error"": error])) ?? Data(""{}"".utf8)
    FileHandle.standardOutput.write(data + Data(""\n"".utf8))
}

var ready = Set<String>()

@available(macOS 26.0, *)
func modern(_ file: URL, _ asked: [String]) async -> (String, String, String) {
    let tries = pick(await DictationTranscriber.supportedLocales, asked)
    guard !tries.isEmpty else { return ("""", """", ""no-locale"") }
    var results: [(String, Float, String, String)] = []
    for locale in tries {
        do {
            let transcriber = DictationTranscriber(locale: locale, contentHints: [.shortForm], transcriptionOptions: [.punctuation],
                                                   reportingOptions: [], attributeOptions: [.transcriptionConfidence])
            // the language's model is on this Mac once (downloaded by macOS the first time); asked again only when missing
            if !ready.contains(id(locale)) {
                if await AssetInventory.status(forModules: [transcriber]) != .installed,
                   let install = try await AssetInventory.assetInstallationRequest(supporting: [transcriber]) {
                    try await install.downloadAndInstall()
                }
                ready.insert(id(locale))
            }
            let analyzer = SpeechAnalyzer(modules: [transcriber])
            let audio = try AVAudioFile(forReading: file)
            async let heard: (String, Float, Int) = transcriber.results.reduce(("""", 0, 0)) { sum, result in
                var sure = sum.1, count = sum.2
                for run in result.text.runs {
                    if let c = run.transcriptionConfidence { sure += Float(c); count += 1 }
                }
                return (sum.0 + String(result.text.characters), sure, count)
            }
            if let last = try await analyzer.analyzeSequence(from: audio) {
                try await analyzer.finalizeAndFinish(through: last)
            } else {
                await analyzer.cancelAndFinishNow()
            }
            let (text, sure, count) = try await heard
            results.append((text.trimmingCharacters(in: .whitespacesAndNewlines), count > 0 ? sure / Float(count) : 0, id(locale), """"))
        } catch {
            results.append(("""", -1, id(locale), error.localizedDescription))
        }
    }
    return choose(results)
}

func classic() {
    SFSpeechRecognizer.requestAuthorization { status in
        DispatchQueue.main.async {
            guard status == .authorized else { finish("""", """", ""not-authorized"") }
            let tries = pick(Array(SFSpeechRecognizer.supportedLocales()), asked)
            guard !tries.isEmpty else { finish("""", """", ""no-locale"") }
            var results: [(String, Float, String, String)] = []
            func next() {
                guard results.count < tries.count else { best(results) }
                let locale = tries[results.count]
                guard let recognizer = SFSpeechRecognizer(locale: locale), recognizer.isAvailable else {
                    results.append(("""", -1, id(locale), ""unavailable"")); next(); return
                }
                let request = SFSpeechURLRecognitionRequest(url: file)
                request.shouldReportPartialResults = false
                request.requiresOnDeviceRecognition = recognizer.supportsOnDeviceRecognition
                request.addsPunctuation = true
                var ended = false
                recognizer.recognitionTask(with: request) { result, error in
                    DispatchQueue.main.async {
                        if ended { return }
                        if let result = result, result.isFinal {
                            ended = true
                            let segments = result.bestTranscription.segments
                            let sure = segments.isEmpty ? 0 : segments.map { $0.confidence }.reduce(0, +) / Float(segments.count)
                            results.append((result.bestTranscription.formattedString, sure, id(locale), """"))
                            next()
                        } else if let error = error as NSError? {
                            ended = true
                            let quiet = error.code == 1110 || error.code == 203 || error.code == 301 // nothing heard
                            results.append(("""", quiet ? 0 : -1, id(locale), quiet ? """" : error.localizedDescription))
                            next()
                        }
                    }
                }
            }
            next()
        }
    }
}

if #available(macOS 26.0, *), !CommandLine.arguments.contains(""--classic"") {
    if serve {
        // one tool for a whole recording: a line in ""<wav>\t<locales>"", a line out per file; ends with its input
        Task.detached {
            while let request = readLine() {
                let parts = request.components(separatedBy: ""\t"")
                let (text, lang, error) = await modern(URL(fileURLWithPath: parts[0]), languages(parts.count > 1 ? parts[1] : nil))
                line(text, lang, error)
            }
            exit(0)
        }
    } else {
        DispatchQueue.main.asyncAfter(deadline: .now() + 240) { finish("""", """", ""timeout"") }
        Task { let (text, lang, error) = await modern(file, asked); finish(text, lang, error) }
    }
} else if serve {
    line("""", """", ""no-serve"") // before macOS 26 a file at a time, as an app of its own (the permission is asked in its name)
    exit(0)
} else {
    DispatchQueue.main.asyncAfter(deadline: .now() + 240) { finish("""", """", ""timeout"") }
    classic()
}
dispatchMain()
";

        private const string PLIST = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE plist PUBLIC ""-//Apple//DTD PLIST 1.0//EN"" ""http://www.apple.com/DTDs/PropertyList-1.0.dtd"">
<plist version=""1.0"">
<dict>
	<key>CFBundleIdentifier</key><string>com.unityessentials.claude.talk</string>
	<key>CFBundleName</key><string>Unity Essentials Talk</string>
	<key>CFBundleExecutable</key><string>talk</string>
	<key>CFBundlePackageType</key><string>APPL</string>
	<key>CFBundleShortVersionString</key><string>1.0</string>
	<key>CFBundleVersion</key><string>1</string>
	<key>LSUIElement</key><true/>
	<key>NSSpeechRecognitionUsageDescription</key><string>Click to talk in Unity's Claude window: your words are written in the question box, on this Mac.</string>
</dict>
</plist>
";

        private const string ID = "com.unityessentials.claude.talk";

        private static readonly string Folder = ClaudePaths.In("talk");
        private static readonly SemaphoreSlim s_one = new SemaphoreSlim(1, 1);
        private static Task<string> s_app;
        private static Process s_serve;
        private static bool s_noServe;
        private static int s_count;

        /// <summary>True where it can work: the Mac editor</summary>
        public static bool Supported
        {
            get { return (Application.platform == RuntimePlatform.OSXEditor); }
        }

        /// <summary>The tool built in the background ahead of the first words (a few seconds the very first time)</summary>
        public static void Prepare()
        {
            if (Supported)
            {
                s_app ??= MacApp.PrepareApp("Unity Essentials Talk", ID, "talk", SOURCE, PLIST,
                    "Click to talk's speech tool was not built (Xcode's command line tools: xcode-select --install)");
            }
        }

        /// <summary>The words of a WAV recording; `lang` once known ("fr-FR"), else the Mac's preferred languages.
        /// Errors: "no-tool", "not-authorized", "no-locale", "unavailable", "timeout", or the recognizer's message</summary>
        public static async Task<Heard> Hear(byte[] wav, string lang)
        {
            Prepare();
            string app = s_app == null ? null : await s_app;
            if (app == null)
            {
                return (new Heard { text = "", error = "no-tool" });
            }
            string file = Path.Combine(Folder, $"heard-{Interlocked.Increment(ref s_count)}.wav");
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(file, wav);
                return (await Task.Run(() => Write(app, file, lang ?? "")));
            }
            catch (Exception e)
            {
                return (new Heard { text = "", error = e.Message });
            }
            finally
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception)
                {
                    // gone already
                }
            }
        }

        /// <summary>The words of one file, one at a time: by the running tool, else by the app opened for it</summary>
        private static Heard Write(string app, string file, string lang)
        {
            s_one.Wait();
            try
            {
                if (!s_noServe)
                {
                    Heard heard = Serve(Path.Combine(app, "Contents", "MacOS", "talk"), file, lang);
                    if (heard.error != "no-serve")
                    {
                        return (heard);
                    }
                    s_noServe = true;
                }
                return (Once(app, file, lang));
            }
            finally
            {
                s_one.Release();
            }
        }

        /// <summary>macOS 26+: the running tool writes it out (started again if it ended)</summary>
        private static Heard Serve(string tool, string file, string lang)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (s_serve == null || s_serve.HasExited)
                    {
                        s_serve?.Dispose();
                        ProcessStartInfo start = new ProcessStartInfo(tool)
                        {
                            ArgumentList = { "--serve" },
                            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
                            StandardOutputEncoding = System.Text.Encoding.UTF8,
                        };
                        s_serve = Process.Start(start);
                        AssemblyReloadEvents.beforeAssemblyReload -= Stop;
                        AssemblyReloadEvents.beforeAssemblyReload += Stop;
                        EditorApplication.quitting -= Stop;
                        EditorApplication.quitting += Stop;
                    }
                    s_serve.StandardInput.WriteLine(file + "\t" + lang);
                    s_serve.StandardInput.Flush();
                    Task<string> reading = s_serve.StandardOutput.ReadLineAsync();
                    if (!reading.Wait(TimeSpan.FromSeconds(120)))
                    {
                        Stop();
                        return (new Heard { text = "", error = "timeout" });
                    }
                    if (reading.Result != null)
                    {
                        return (Parse(reading.Result));
                    }
                }
                catch (Exception)
                {
                    // the tool ended: once more with a new one
                }
                Stop();
            }
            return (new Heard { text = "", error = "unavailable" });
        }

        /// <summary>Before macOS 26: the tool opened as its own app for one file, so macOS asks it for Speech Recognition</summary>
        private static Heard Once(string app, string file, string lang)
        {
            string output = file + ".json";
            try
            {
                // the first time macOS asks for the permission and waits for an answer
                if (MacApp.Open(app, true, 180000, file, string.IsNullOrEmpty(lang) ? "," : lang, "-o", output) == "timeout")
                {
                    return (new Heard { text = "", error = "timeout" });
                }
                return (File.Exists(output) ? Parse(File.ReadAllText(output)) : new Heard { text = "", error = "unavailable" });
            }
            finally
            {
                try
                {
                    File.Delete(output);
                }
                catch (Exception)
                {
                    // never written
                }
            }
        }

        private static Heard Parse(string json)
        {
            Heard heard = JsonUtility.FromJson<Heard>(json) ?? new Heard();
            heard.text = heard.text ?? "";
            heard.error = string.IsNullOrEmpty(heard.error) ? null : heard.error;
            return (heard);
        }

        /// <summary>The running tool ends with its input</summary>
        private static void Stop()
        {
            Process p = s_serve;
            s_serve = null;
            if (p == null)
            {
                return;
            }
            try
            {
                if (!p.HasExited)
                {
                    p.StandardInput.Close();
                    if (!p.WaitForExit(300))
                    {
                        p.Kill();
                    }
                }
            }
            catch (Exception)
            {
                // already gone
            }
            p.Dispose();
        }
    }
}
