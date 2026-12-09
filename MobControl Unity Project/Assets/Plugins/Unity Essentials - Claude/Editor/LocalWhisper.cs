using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Better click to talk (2026-12-09): OpenAI's Whisper on this computer, through whisper.cpp, downloaded once on request
    /// (the setup card's "Better speech (Whisper)" line, or the card the microphone shows the first time). Apple's and
    /// Windows' own dictation heard little of what was said ("ne reconnait pas DUTOUT ce qu'on dit"); this writes any
    /// language as well as the dashboard's Whisper, offline and free. Shared by every project, in the user's own folder
    /// (Application Support on a Mac, LocalAppData on Windows): the model (large-v3-turbo, 5-bit, ~550 MB) and the engine.
    /// On a Mac the engine is Apple's framework from whisper.cpp's release with a tiny C program built against it here
    /// (Xcode's command line tools: clang, as the other helpers); on Windows whisper.cpp's own whisper-server.exe. Every
    /// download is checked against its SHA-256 below, a built program against the hash saved when it was built. The engine
    /// is started on the first words asked and kept running for the editor session (the model loads once, a second or
    /// two), stopped before a script reload and when Unity closes.
    /// </summary>
    internal static class LocalWhisper
    {
        // whisper.cpp release b5907 and the model, pinned: a new version means new hashes here
        private const string MODEL_URL = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin";
        private const string MODEL_SHA = "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2";
        private const long MODEL_BYTES = 574041195;
        private const string MAC_URL = "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-b5907-xcframework.zip";
        private const string MAC_SHA = "2482ad38f3c8f25a0521d284c9ad3e5838aaa812f57c936f32624b9b7b1bc36c";
        private const long MAC_BYTES = 67242929;
        private const string WIN_URL = "https://github.com/ggml-org/whisper.cpp/releases/download/b5907/whisper-bin-x64.zip";
        private const string WIN_SHA = "ecca07b277d943e9b9f4712856a144b857271a6b333104e511e1988e80db582b";
        private const long WIN_BYTES = 9168428;
        private const string MAC_SLICE = "build-apple/whisper.xcframework/macos-arm64_x86_64/";
        public const string SIZE_TEXT = "about 600 MB";

        // the Mac engine: kept running, the model loaded once. A line in: "<wav path>\t<language or empty>"; a line out:
        // "<language>\t<text>", or "!\t<why>"
        private const string SOURCE = @"// Unity Essentials Whisper: click to talk's words, written on this computer by whisper.cpp (built by Unity's Claude window)
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <whisper/whisper.h>

static float *read_wav(const char *path, int *n) {
    FILE *f = fopen(path, ""rb"");
    if (!f) return NULL;
    fseek(f, 0, SEEK_END);
    long size = ftell(f);
    if (size <= 44) { fclose(f); return NULL; }
    fseek(f, 44, SEEK_SET);
    *n = (int)((size - 44) / 2);
    short *pcm = malloc((size_t)*n * 2);
    *n = (int)fread(pcm, 2, (size_t)*n, f);
    fclose(f);
    float *out = malloc((size_t)(*n > 0 ? *n : 1) * sizeof(float));
    for (int i = 0; i < *n; i++) out[i] = pcm[i] / 32768.0f;
    free(pcm);
    return out;
}

static void quiet(enum ggml_log_level level, const char *text, void *user) { (void)level; (void)text; (void)user; }

int main(int argc, char **argv) {
    if (argc < 2) { fprintf(stderr, ""usage: whisper <model.bin>\n""); return 2; }
    whisper_log_set(quiet, NULL);
    struct whisper_context *ctx = whisper_init_from_file_with_params(argv[1], whisper_context_default_params());
    if (!ctx) { printf(""!\tthe model could not be loaded\n""); fflush(stdout); return 1; }
    printf(""ready\n"");
    fflush(stdout);
    char line[8192];
    while (fgets(line, sizeof line, stdin)) {
        line[strcspn(line, ""\r\n"")] = 0;
        char *tab = strchr(line, '\t');
        const char *lang = """";
        if (tab) { *tab = 0; lang = tab + 1; }
        int n = 0;
        float *audio = read_wav(line, &n);
        if (!audio || n <= 0) { printf(""!\tunreadable\n""); fflush(stdout); free(audio); continue; }
        struct whisper_full_params p = whisper_full_default_params(WHISPER_SAMPLING_GREEDY);
        p.print_progress = false; p.print_realtime = false; p.print_timestamps = false; p.print_special = false;
        p.no_timestamps = true; p.suppress_blank = true; p.n_threads = 4;
        p.language = lang[0] ? lang : ""auto"";
        if (whisper_full(ctx, p, audio, n) != 0) { printf(""!\tfailed\n""); fflush(stdout); free(audio); continue; }
        free(audio);
        int id = whisper_full_lang_id(ctx);
        printf(""%s\t"", id >= 0 ? whisper_lang_str(id) : """");
        int segs = whisper_full_n_segments(ctx);
        for (int i = 0; i < segs; i++) {
            for (const char *c = whisper_full_get_segment_text(ctx, i); *c; c++) putchar(*c == '\t' || *c == '\n' || *c == '\r' ? ' ' : *c);
        }
        printf(""\n"");
        fflush(stdout);
    }
    whisper_free(ctx);
    return 0;
}
";

        // what Whisper writes for a silence (its training's subtitles): nothing was said (as the dashboard's worker/listen.ts)
        private static readonly HashSet<string> Silent = new HashSet<string>
        {
            "you", "thank you", "thanks for watching", "thank you for watching", "bye", "merci", "merci d'avoir regardé",
            "sous-titres réalisés par la communauté d'amara.org", "sous-titrage st' 501", "продолжение следует", "спасибо", "gracias",
        };

        private static readonly SemaphoreSlim s_one = new SemaphoreSlim(1, 1);
        private static Task<bool> s_installing;
        private static float s_progress;
        private static string s_step = "";
        private static string s_failed;
        private static bool s_installedNow;
        private static Process s_engine;
        private static int s_port;
        private static HttpClient s_local;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            AssemblyReloadEvents.beforeAssemblyReload -= StopEngine;
            AssemblyReloadEvents.beforeAssemblyReload += StopEngine;
            EditorApplication.quitting -= StopEngine;
            EditorApplication.quitting += StopEngine;
        }

        private static bool Mac { get { return (Application.platform == RuntimePlatform.OSXEditor); } }

        /// <summary>Offered here: the Mac editor, and Windows on an x64 processor (whisper.cpp's Windows build)</summary>
        public static bool Supported
        {
            get
            {
                return (Mac || (Application.platform == RuntimePlatform.WindowsEditor && RuntimeInformation.OSArchitecture == Architecture.X64));
            }
        }

        private static string Folder
        {
            get
            {
                return (Mac ? Path.Combine(MacApp.Folder, "Whisper")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Unity Essentials", "Claude", "Whisper"));
            }
        }

        private static string ModelPath { get { return (Path.Combine(Folder, "ggml-large-v3-turbo-q5_0.bin")); } }
        private static string EnginePath { get { return (Mac ? Path.Combine(Folder, "whisper") : Path.Combine(Folder, "Release", "whisper-server.exe")); } }
        private static string ReadyFile { get { return (Path.Combine(Folder, "ready")); } }

        /// <summary>Downloaded, checked and built: it writes the words</summary>
        public static bool Ready
        {
            get
            {
                try
                {
                    return (Supported && File.Exists(ReadyFile) && File.Exists(ModelPath) && File.Exists(EnginePath));
                }
                catch (Exception)
                {
                    return (false);
                }
            }
        }

        public static bool Installing { get { return (s_installing != null && !s_installing.IsCompleted); } }

        /// <summary>Installed in this editor session (the setup card says "added", not "already there")</summary>
        public static bool InstalledNow { get { return (s_installedNow); } }

        /// <summary>Why the last install failed, or null</summary>
        public static string Failed { get { return (s_failed); } }

        /// <summary>What it is doing while it installs: "downloading the model 42%"</summary>
        public static string Progress
        {
            get { return (s_step + (s_progress > 0 && s_progress < 1 ? $" {Mathf.FloorToInt(s_progress * 100)}%" : "")); }
        }

        /// <summary>Downloads and builds it (once; a second call while it runs gets the same task); true when ready</summary>
        public static Task<bool> Install()
        {
            if (Ready)
            {
                return (Task.FromResult(true));
            }
            if (Installing)
            {
                return (s_installing);
            }
            s_failed = null;
            s_progress = 0;
            s_step = "starting";
            bool mac = Mac;
            string folder = Folder, model = ModelPath, engine = EnginePath, ready = ReadyFile;
            s_installing = Task.Run(async () =>
            {
                try
                {
                    Directory.CreateDirectory(folder);
                    if (!File.Exists(model) || new FileInfo(model).Length != MODEL_BYTES)
                    {
                        s_step = "downloading the model";
                        await Download(MODEL_URL, model, MODEL_SHA, MODEL_BYTES);
                    }
                    if (mac)
                    {
                        s_step = "downloading the engine";
                        string zip = Path.Combine(folder, "engine.zip");
                        await Download(MAC_URL, zip, MAC_SHA, MAC_BYTES);
                        s_step = "building the engine";
                        s_progress = 0;
                        BuildMac(folder, zip, engine);
                        File.Delete(zip);
                    }
                    else
                    {
                        s_step = "downloading the engine";
                        string zip = Path.Combine(folder, "engine.zip");
                        await Download(WIN_URL, zip, WIN_SHA, WIN_BYTES);
                        s_step = "unpacking the engine";
                        s_progress = 0;
                        string release = Path.Combine(folder, "Release");
                        if (Directory.Exists(release))
                        {
                            Directory.Delete(release, true);
                        }
                        using (ZipArchive archive = ZipFile.OpenRead(zip))
                        {
                            foreach (ZipArchiveEntry entry in archive.Entries)
                            {
                                // the engine and its libraries only: not the zip's tests and other tools
                                string name = entry.FullName.Replace('\\', '/');
                                if (!name.StartsWith("Release/") || name.Contains("..") || entry.Name.Length == 0
                                    || !(entry.Name.EndsWith(".dll") || entry.Name == "whisper-server.exe"))
                                {
                                    continue;
                                }
                                Directory.CreateDirectory(release);
                                entry.ExtractToFile(Path.Combine(release, entry.Name), true);
                            }
                        }
                        File.Delete(zip);
                        if (!File.Exists(engine))
                        {
                            throw new Exception("whisper-server.exe was not in the download");
                        }
                    }
                    File.WriteAllText(ready, mac ? Hash(engine) : "b5907");
                    s_installedNow = true;
                    s_step = "ready";
                    return (true);
                }
                catch (Exception e)
                {
                    s_failed = e.Message;
                    s_step = "";
                    return (false);
                }
            });
            return (s_installing);
        }

        /// <summary>A file downloaded to `path` (through a .part file), its size and SHA-256 checked; throws why not. No overall
        /// time limit (a big file on a slow line), only a minute without a byte</summary>
        private static async Task Download(string url, string path, string sha, long bytes)
        {
            string part = path + ".part";
            using (HttpClient http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan })
            using (CancellationTokenSource idle = new CancellationTokenSource())
            {
                idle.CancelAfter(TimeSpan.FromMinutes(1));
                using (HttpResponseMessage res = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, idle.Token))
                {
                    if (!res.IsSuccessStatusCode)
                    {
                        throw new Exception($"the download answered {(int)res.StatusCode} ({url})");
                    }
                    using (Stream from = await res.Content.ReadAsStreamAsync())
                    using (FileStream to = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None))
                    using (SHA256 hash = SHA256.Create())
                    {
                        byte[] buffer = new byte[1 << 16];
                        long done = 0;
                        while (true)
                        {
                            idle.CancelAfter(TimeSpan.FromMinutes(1));
                            int n = await from.ReadAsync(buffer, 0, buffer.Length, idle.Token);
                            if (n <= 0)
                            {
                                break;
                            }
                            await to.WriteAsync(buffer, 0, n);
                            hash.TransformBlock(buffer, 0, n, null, 0);
                            done += n;
                            s_progress = Mathf.Clamp01((float)done / bytes);
                        }
                        hash.TransformFinalBlock(buffer, 0, 0);
                        string got = BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
                        if (done != bytes || got != sha)
                        {
                            to.Close();
                            File.Delete(part);
                            throw new Exception("the download was not the expected file (its check failed): try again");
                        }
                    }
                }
            }
            if (File.Exists(path))
            {
                File.Delete(path);
            }
            File.Move(part, path);
        }

        /// <summary>The Mac framework unpacked (unzip keeps its links) and the small program built against it</summary>
        private static void BuildMac(string folder, string zip, string engine)
        {
            string unpacked = Path.Combine(folder, "engine");
            if (Directory.Exists(unpacked))
            {
                Directory.Delete(unpacked, true);
            }
            Directory.CreateDirectory(unpacked);
            if (!MacApp.Run("/usr/bin/unzip", 120000, out _, out string errors, "-q", "-o", zip, MAC_SLICE + "*", "-d", unpacked))
            {
                throw new Exception("the engine could not be unpacked " + errors.Trim());
            }
            string frameworks = Path.Combine(unpacked, MAC_SLICE.TrimEnd('/'));
            if (!Directory.Exists(Path.Combine(frameworks, "whisper.framework")))
            {
                throw new Exception("the engine's framework was not in the download");
            }
            string source = Path.Combine(folder, "whisper.c");
            File.WriteAllText(source, SOURCE);
            MacApp.Run("/usr/bin/xcrun", 180000, out _, out string built, "clang", "-O2", "-o", engine, source, "-F", frameworks, "-framework", "whisper", "-Wl,-rpath," + frameworks);
            if (!File.Exists(engine))
            {
                throw new Exception("the engine was not built (Xcode's command line tools: xcode-select --install) " + built.Trim());
            }
        }

        /// <summary>The words of a WAV (16 kHz mono 16-bit), `lang` once known ("fr"), else found by Whisper</summary>
        public static async Task<Heard> Hear(byte[] wav, string lang)
        {
            if (!Ready)
            {
                return (new Heard { text = "", error = "unavailable" });
            }
            string two = lang != null && lang.Length >= 2 ? lang.Substring(0, 2).ToLowerInvariant() : "";
            await s_one.WaitAsync();
            try
            {
                return (await Task.Run(() => Mac ? HearMac(wav, two) : HearWindows(wav, two)));
            }
            catch (Exception e)
            {
                StopEngine();
                return (new Heard { text = "", error = "unavailable " + e.Message });
            }
            finally
            {
                s_one.Release();
            }
        }

        private static Heard HearMac(byte[] wav, string lang)
        {
            if (s_engine == null || s_engine.HasExited)
            {
                // a program built here: started only when it is still the one built (its hash saved at the end of the install)
                if (File.ReadAllText(ReadyFile).Trim() != Hash(EnginePath))
                {
                    File.Delete(ReadyFile);
                    throw new Exception("the engine changed since it was built: install it again");
                }
                ProcessStartInfo info = new ProcessStartInfo(EnginePath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
                info.ArgumentList.Add(ModelPath);
                info.StandardOutputEncoding = Encoding.UTF8;
                s_engine = Process.Start(info);
                s_engine.ErrorDataReceived += (_, __) => { };
                s_engine.BeginErrorReadLine();
                string first = ReadLine(s_engine, 60000);
                if (first != "ready")
                {
                    throw new Exception(first != null && first.StartsWith("!\t") ? first.Substring(2) : "the engine did not start");
                }
            }
            string file = Path.Combine(Folder, "heard.wav");
            File.WriteAllBytes(file, wav);
            s_engine.StandardInput.WriteLine(file + "\t" + lang);
            s_engine.StandardInput.Flush();
            string line = ReadLine(s_engine, 60000);
            if (line == null)
            {
                throw new Exception("no answer");
            }
            string[] parts = line.Split(new[] { '\t' }, 2);
            if (parts[0] == "!")
            {
                return (new Heard { text = "", error = "unavailable " + (parts.Length > 1 ? parts[1] : "") });
            }
            return (new Heard { text = Clean(parts.Length > 1 ? parts[1] : ""), lang = parts[0] });
        }

        private static Heard HearWindows(byte[] wav, string lang)
        {
            if (s_engine == null || s_engine.HasExited)
            {
                s_port = FreePort();
                ProcessStartInfo info = new ProcessStartInfo(EnginePath) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetDirectoryName(EnginePath) };
                foreach (string arg in new[] { "-m", ModelPath, "--host", "127.0.0.1", "--port", s_port.ToString(), "-l", "auto", "-nlp", "-t", Math.Max(2, Math.Min(8, Environment.ProcessorCount - 1)).ToString() })
                {
                    info.ArgumentList.Add(arg);
                }
                s_engine = Process.Start(info);
                s_engine.OutputDataReceived += (_, __) => { };
                s_engine.ErrorDataReceived += (_, __) => { };
                s_engine.BeginOutputReadLine();
                s_engine.BeginErrorReadLine();
                s_local ??= new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
                Stopwatch wait = Stopwatch.StartNew();
                while (true)
                {
                    if (s_engine.HasExited)
                    {
                        throw new Exception("the engine stopped as it started");
                    }
                    try
                    {
                        using (HttpResponseMessage up = s_local.GetAsync($"http://127.0.0.1:{s_port}/").Result)
                        {
                            break; // it answers: the model is loaded
                        }
                    }
                    catch (Exception)
                    {
                        if (wait.ElapsedMilliseconds > 90000)
                        {
                            throw new Exception("the engine did not start");
                        }
                        Thread.Sleep(250);
                    }
                }
            }
            using (MultipartFormDataContent form = new MultipartFormDataContent())
            {
                ByteArrayContent audio = new ByteArrayContent(wav);
                audio.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
                form.Add(audio, "file", "heard.wav");
                form.Add(new StringContent("verbose_json"), "response_format");
                form.Add(new StringContent(lang.Length > 0 ? lang : "auto"), "language"); // always sent: the server keeps the last one
                using (HttpResponseMessage res = s_local.PostAsync($"http://127.0.0.1:{s_port}/inference", form).Result)
                {
                    string body = res.Content.ReadAsStringAsync().Result;
                    if (!res.IsSuccessStatusCode)
                    {
                        return (new Heard { text = "", error = "unavailable " + (int)res.StatusCode });
                    }
                    Answer answer = JsonUtility.FromJson<Answer>(body) ?? new Answer();
                    return (new Heard { text = Clean(answer.text ?? ""), lang = answer.language });
                }
            }
        }

        [Serializable]
        private class Answer
        {
            public string text;
            public string language;
        }

        /// <summary>The words, or "" when Whisper only wrote one of its sentences for silence ([BLANK_AUDIO], "Thank you.")</summary>
        private static string Clean(string raw)
        {
            string text = string.Join(" ", (raw ?? "").Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            string bare = text.TrimEnd('.', '!', '?', '。').Trim().ToLowerInvariant();
            if (Silent.Contains(bare) || (text.StartsWith("[") && text.EndsWith("]")) || (text.StartsWith("(") && text.EndsWith(")")))
            {
                return ("");
            }
            return (text);
        }

        /// <summary>A line of the engine's output, or null when none came within `ms`</summary>
        private static string ReadLine(Process p, int ms)
        {
            Task<string> line = p.StandardOutput.ReadLineAsync();
            return (line.Wait(ms) ? line.Result?.Trim() : null);
        }

        private static int FreePort()
        {
            System.Net.Sockets.TcpListener listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            int port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return (port);
        }

        private static string Hash(string file)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(file))
            {
                return (BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant());
            }
        }

        private static void StopEngine()
        {
            try
            {
                if (s_engine != null && !s_engine.HasExited)
                {
                    s_engine.Kill();
                }
            }
            catch (Exception)
            {
                // already gone
            }
            s_engine = null;
        }
    }
}
