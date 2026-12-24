using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>The dashboard is unreachable (no network, server down): the window falls back to its offline copy</summary>
    public class OfflineException : Exception
    {
        public OfflineException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>The session ended or was refused: the window shows its sign-in page again</summary>
    public class SignedOutException : Exception
    {
#if !UNITYESSENTIALS_CLAUDE_STORE
        public SignedOutException() : base("Signed out of the dashboard") { }
#else
        public SignedOutException() : base("Signed out") { }
#endif
    }

    /// <summary>
#if !UNITYESSENTIALS_CLAUDE_STORE
    /// The dashboard's Ask Claude routes, as its web app calls them (dashboard repo, src/lib/ask.ts and worker/ask.ts).
    /// A session cookie, set by hand: HttpClient's own cookie jar would also need the secure host-only rules of
    /// "__Host-" cookies, and one header is simpler to reason about.
#else
    /// The chat's routes (conversations, questions, files), answered on this computer by GuestChat with Claude Code:
    /// nothing leaves the computer but what Claude Code itself sends to Anthropic.
#endif
    /// </summary>
    public static class DashboardClient
    {
#if !UNITYESSENTIALS_CLAUDE_STORE
        public const string BaseUrl = "https://dashboard.belfiore.me";
        private const string COOKIE_NAME = "__Host-dash";
        // the dashboard helper's local server on this Mac (tools/claude-ask/ask.mjs): makes a one-time app code
        private const string HELPER_CODE_URL = "http://127.0.0.1:47811/note-code";

#endif

        public const double REQUEST_TIMEOUT = 20.0; // seconds, for every request but an upload (a big file takes a while)

#if !UNITYESSENTIALS_CLAUDE_STORE
        private static readonly HttpClient Http = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(120) // an upload of a big file takes a while
        };

        // files read from the dashboard: no time limit on the whole answer (DownloadTo stops on a stall instead)
        private static readonly HttpClient Downloads = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
        {
            Timeout = System.Threading.Timeout.InfiniteTimeSpan
        };

        public static bool SignedIn { get { return (!string.IsNullOrEmpty(SessionStore.Cookie) || GuestChat.Active); } }
#else
        public static bool SignedIn { get { return (GuestChat.Active); } }
#endif
#if !UNITYESSENTIALS_CLAUDE_STORE

        /// <summary>A one-time code from the helper on this Mac, so signing in needs no browser (as the Note app does)</summary>
        public static async Task<string> CodeFromThisMac()
        {
            using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, HELPER_CODE_URL);
            // the helper refuses a request with an Origin (a web page) and wants its own header (a page would need a preflight)
            req.Headers.Add("x-note-app", "1");
            using System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(10));
            HttpResponseMessage sent;
            try
            {
                sent = await Http.SendAsync(req, cts.Token);
            }
            catch (Exception e)
            {
                throw new OfflineException("The dashboard helper on this Mac did not answer", e);
            }
            using HttpResponseMessage res = sent;
            string body = await res.Content.ReadAsStringAsync();
            if ((int)res.StatusCode >= 500)
            {
                // the server may or may not have done it: like an unreachable one, so a question waits in the outbox and is
                // sent again with the same id (the server keeps one), not shown as refused with its text put back
                throw new OfflineException($"The dashboard answered {(int)res.StatusCode}", null);
            }
            if (!res.IsSuccessStatusCode)
            {
                throw new Exception($"The helper answered {(int)res.StatusCode}");
            }
            return (JsonUtility.FromJson<CodeReply>(body).code);
        }

        /// <summary>Trades a one-time code (from the helper, or typed from the dashboard's settings) for a 30-day session</summary>
        public static async Task SignIn(string code)
        {
            if (GuestChat.Active)
            {
                GuestChat.Leave(); // signing in as the dashboard's owner replaces the guest
            }
            string res = await Send(HttpMethod.Post, "/auth/app-code", JsonUtility.ToJson(new CodeRequest { code = code }), needsSession: false);
            if (!SignedIn)
            {
                throw new Exception($"The dashboard refused the code ({res})");
            }
        }

#endif

        public static void SignOut()
        {
            GuestChat.Leave();
#if !UNITYESSENTIALS_CLAUDE_STORE
            SessionStore.Clear();
#endif
        }

        public static async Task<AsksList> GetConversations(string project)
        {
            return (await Parse<AsksList>(await Send(HttpMethod.Get, $"/api/asks?project={Uri.EscapeDataString(project)}")));
        }

        /// <summary>
        /// Read on a worker thread (JsonUtility allows it): a conversation is hundreds of KB, read every few seconds, and
        /// read on the main thread it held the editor about 15 ms each time
        /// </summary>
        private static Task<T> Parse<T>(string json)
        {
            return (Task.Run(() => JsonUtility.FromJson<T>(KeepLimits(json))));
        }

        /// <summary>The plan's usage windows from the last reply that had them; null until a computer reported them</summary>
        public static List<PlanWindow> Limits { get; private set; }

        // "limits":{"windows":{"seven_day":{"utilization":0.24,"resetsAt":1764000000},...},"at":...}: a map, which
        // JsonUtility cannot read, so read here
        private static readonly System.Text.RegularExpressions.Regex Window = new System.Text.RegularExpressions.Regex(
            "\"([a-z0-9_]+)\":\\{\"utilization\":([0-9.eE+-]+),\"resetsAt\":([0-9]+)\\}");

        private static string KeepLimits(string json)
        {
            int at = json.IndexOf("\"limits\":", StringComparison.Ordinal);
            if (at < 0)
            {
                return (json);
            }
            List<PlanWindow> found = new List<PlanWindow>();
            foreach (System.Text.RegularExpressions.Match m in Window.Matches(json, at))
            {
                found.Add(new PlanWindow { key = m.Groups[1].Value, utilization = float.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), resetsAt = long.Parse(m.Groups[3].Value) });
            }
            if (found.Count > 0)
            {
                Limits = found;
            }
            return (json);
        }

        /// <summary>GET /api/asks/models: the Claudes a conversation may ask, as JSON (ClaudeModels keeps it)</summary>
        public static Task<string> GetModelsJson()
        {
            return (Send(HttpMethod.Get, "/api/asks/models"));
        }

        public static async Task<List<ProjectInfo>> GetProjects()
        {
            return (JsonUtility.FromJson<ProjectsReply>(await Send(HttpMethod.Get, "/api/asks/projects")).projects);
        }

        /// <summary>A conversation, by any of its questions; `watch` tells the server it is on screen, as the web app does</summary>
        public static async Task<ThreadReply> GetThread(string id)
        {
            return (await Parse<ThreadReply>(await Send(HttpMethod.Get, $"/api/asks/{id}?thread&watch")));
        }

        /// <summary>One question read again while Claude works; null when it did not change since `since`</summary>
        public static async Task<Ask> Poll(string id, long since)
        {
            ThreadReply reply = JsonUtility.FromJson<ThreadReply>(await Send(HttpMethod.Get, $"/api/asks/{id}?since={since}&watch"));
            return (reply.ask != null && !string.IsNullOrEmpty(reply.ask.id) ? reply.ask : null);
        }

        /// <summary>The agents an answer started; an empty list when none changed since `since`</summary>
        public static async Task<AgentsReply> Agents(string id, long since)
        {
            return (JsonUtility.FromJson<AgentsReply>(await Send(HttpMethod.Get, $"/api/asks/{id}/agents?since={since}")));
        }

        /// <summary>What one of them was asked and its last steps; `at` 0 until its computer sent them</summary>
        public static async Task<AgentLog> AgentSteps(string id, string agent)
        {
            return (JsonUtility.FromJson<AgentLog>(await Send(HttpMethod.Get, $"/api/asks/{id}/agents/{agent}")));
        }

        public static async Task<SendReply> Ask(SendRequest request)
        {
            return (JsonUtility.FromJson<SendReply>(await Send(HttpMethod.Post, "/api/asks", JsonUtility.ToJson(request))));
        }

        /// <summary>The message kept for when Claude is done, written whole (more messages joined); the server sends it to
        /// the Mac when the running answer ends</summary>
        public static Task KeepNext(string root, KeptNext next)
        {
            return (Send(HttpMethod.Put, $"/api/asks/{root}/next", "{\"text\":" + ClaudeText.Json(next.text) + ",\"pics\":[" + string.Join(",", next.pics.Select(ClaudeText.Json)) + "]}"));
        }

        /// <summary>Takes the kept message, once (then this device sends it); also how one is dropped</summary>
        public static async Task<TakeNextReply> TakeNext(string root)
        {
            return (JsonUtility.FromJson<TakeNextReply>(await Send(HttpMethod.Delete, $"/api/asks/{root}/next")));
        }

        /// <summary>A message of the conversation pinned or unpinned; the conversation's pins as they are now</summary>
        public static async Task<List<PinInfo>> Pin(string root, string id, string side, bool on)
        {
            return (JsonUtility.FromJson<PinsReply>(await Send(HttpMethod.Put, $"/api/asks/{root}/pins", "{\"id\":" + ClaudeText.Json(id) + ",\"side\":" + ClaudeText.Json(side) + ",\"on\":" + (on ? "true" : "false") + "}")).pins);
        }

        /// <summary>A message for Claude while it works (POST /api/asks/:id/add): read at its next step, answered, the work goes
        /// on. False when that run is not going (ended meanwhile, the cloud's answer): keep it for when Claude is done</summary>
        public static async Task<bool> Add(string id, AskAdded m)
        {
            string body = "{\"id\":" + ClaudeText.Json(m.id) + ",\"text\":" + ClaudeText.Json(m.text) + ",\"pics\":[" + string.Join(",", (m.pics ?? new List<string>()).Select(ClaudeText.Json)) + "]}";
            return (JsonUtility.FromJson<AddReply>(await Send(HttpMethod.Post, $"/api/asks/{id}/add", body))?.ok ?? false);
        }

        public static Task Cancel(string id)
        {
            return (Send(HttpMethod.Post, $"/api/asks/{id}/cancel", "{}"));
        }

        /// <summary>A conversation renamed (PATCH /api/asks/:root); empty: back to its first question's words</summary>
        public static Task Rename(string root, string title)
        {
            return (Send(new HttpMethod("PATCH"), $"/api/asks/{root}", "{\"title\":" + ClaudeText.Json(title) + "}"));
        }

        /// <summary>
        /// A conversation taken out of the row on every device (the synced setting:ask-hidden, src/lib/ask.ts hideConv):
        /// the record is written whole and the newest wins, so it is read first and this one added, never replaced.
        /// </summary>
        public static async Task Hide(string root)
        {
            if (GuestChat.Active)
            {
                GuestChat.Hide(root);
                return;
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            string all = await Send(HttpMethod.Post, "/api/sync", "{\"since\":0,\"changes\":[]}");
            Dictionary<string, long> hidden = new Dictionary<string, long>();
            int at = all.IndexOf("\"id\":\"setting:ask-hidden\"", StringComparison.Ordinal);
            if (at >= 0)
            {
                int start = all.IndexOf("\"data\":{", at, StringComparison.Ordinal), end = start < 0 ? -1 : all.IndexOf('}', start);
                if (start >= 0 && end > start)
                {
                    foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(all.Substring(start, end - start), "\"([^\"]+)\":(\\d+)"))
                    {
                        hidden[m.Groups[1].Value] = long.Parse(m.Groups[2].Value);
                    }
                }
            }
            long now = ClaudeText.NowMs();
            hidden[root] = now;
            string data = "{" + string.Join(",", hidden.Select(kv => ClaudeText.Json(kv.Key) + ":" + kv.Value)) + "}";
            // a `since` past every record: the server answers with nothing to send back, only the write is done
            await Send(HttpMethod.Post, "/api/sync", "{\"since\":9007199254740000,\"changes\":[{\"id\":\"setting:ask-hidden\",\"type\":\"setting\",\"updatedAt\":" + now + ",\"data\":" + data + "}]}");
#else
            await Task.CompletedTask;
#endif
        }

        // the local login keeps a sent file in the project's Library, under an address shaped like the dashboard's
        // ("/api/upload/<id>?n=<name>&t=<type>&s=<size>"), so the chips, the viewer and the drawings read it the same way
        private const string LOCAL_UPLOAD = "/api/upload/local/";
        // a picture is shown big in the chat (a file is a chip): its address is shaped like the dashboard's pictures
        private const string LOCAL_PICTURE = "/api/files/local/";
        private static string LocalFolder { get { return (ClaudePaths.In("sent")); } }

        /// <summary>A file kept in the Library for the local login, under its dashboard-like address</summary>
        public static string KeepLocal(string name, string type, byte[] bytes, bool picture = false)
        {
            string id = Guid.NewGuid().ToString("N") + System.IO.Path.GetExtension(name);
            System.IO.Directory.CreateDirectory(LocalFolder);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(LocalFolder, id), bytes);
            return (picture ? LOCAL_PICTURE + id : $"{LOCAL_UPLOAD}{id}?n={Uri.EscapeDataString(name)}&t={Uri.EscapeDataString(type)}&s={bytes.Length}");
        }

        /// <summary>The file on this computer of a file sent in the local login; null for one kept by the dashboard</summary>
        public static string LocalPath(string src)
        {
            string prefix = string.IsNullOrEmpty(src) ? null : src.StartsWith(LOCAL_UPLOAD) ? LOCAL_UPLOAD : src.StartsWith(LOCAL_PICTURE) ? LOCAL_PICTURE : null;
            if (prefix == null)
            {
                // a file of this computer named in an answer, previewed as it is
                return (!string.IsNullOrEmpty(src) && !src.StartsWith("/api/") && System.IO.Path.IsPathRooted(src) && System.IO.File.Exists(src) ? src : null);
            }
            int q = src.IndexOf('?');
            string folder = LocalFolder;
            try
            {
                // an address from a conversation's file: "../" in it never leads out of the sent files' folder
                string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, q < 0 ? src.Substring(prefix.Length) : src.Substring(prefix.Length, q - prefix.Length)));
                return (path.StartsWith(folder + System.IO.Path.DirectorySeparatorChar, StringComparison.Ordinal) ? path : null);
            }
            catch (Exception)
            {
                return (null); // not a path
            }
        }

        // what a click on a file opens with its app: pictures, videos, sounds and documents. Anything else (an app, a script,
        // an installer: .app, .command, .sh, .bat, .exe...) is only shown in the Finder / Explorer, never started
        private static readonly HashSet<string> OpenedTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".tif", ".tiff", ".heic", ".svg",
            ".mp4", ".mov", ".webm", ".m4v", ".avi", ".mkv",
            ".wav", ".mp3", ".m4a", ".aac", ".ogg", ".flac",
            ".pdf", ".txt", ".md", ".csv", ".log", ".json", ".xml", ".yaml", ".yml", ".rtf",
            ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".pages", ".numbers", ".key",
        };

        /// <summary>A sent file opened outside Unity: with this computer's app (a picture, a video, a document; anything
        /// else shown in its folder), or the dashboard in the browser</summary>
        public static void OpenSent(string src)
        {
            string local = LocalPath(src);
            if (local != null)
            {
                if (OpenedTypes.Contains(System.IO.Path.GetExtension(local)) && System.IO.File.Exists(local))
                {
                    UnityEditor.EditorUtility.OpenWithDefaultApp(local);
                }
                else
                {
                    UnityEditor.EditorUtility.RevealInFinder(local);
                }
            }
            else
            {
#if !UNITYESSENTIALS_CLAUDE_STORE
                Application.OpenURL(src.StartsWith("/") ? BaseUrl + src : src);
#else
                if (src.StartsWith("http"))
                {
                    Application.OpenURL(src);
                }
#endif
            }
        }

        /// <summary>The most one file may weigh, and one request's share of it: a Worker takes 100 MB a request, so a bigger
        /// file goes in pieces, each a whole number of the server's 2 MB parts (the dashboard's shared/ask.ts FILE_MAX,
        /// UPLOAD_CHUNK; worker/uploads.ts)</summary>
        public const long FILE_MAX = 1_000_000_000;
        private const int UPLOAD_CHUNK = 50_000_000;
        private const int UPLOAD_PART = 2_000_000;

        /// <summary>A file of this computer kept by the dashboard (POST /api/upload, 1 GB at most, over 50 MB in pieces sent
        /// one after the other, a failed piece tried twice more), or in the Library for the local login; its address goes
        /// with the question</summary>
        public static async Task<string> Upload(string path, string name, string type)
        {
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (GuestChat.Active)
            {
                return (await Task.Run(() => KeepLocal(name, type, System.IO.File.ReadAllBytes(path))));
            }
            string query = $"/api/upload?name={Uri.EscapeDataString(name)}&type={Uri.EscapeDataString(type)}";
            long size = new System.IO.FileInfo(path).Length;
            if (size <= UPLOAD_CHUNK)
            {
                byte[] bytes = await Task.Run(() => System.IO.File.ReadAllBytes(path));
                return ((await PostUpload(query, bytes, bytes.Length, type)).url);
            }
            byte[] piece = new byte[UPLOAD_CHUNK]; // one piece in memory at a time, not the whole video
            string id = null;
            using System.IO.FileStream file = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.Read);
            for (long from = 0, n = 0; from < size; from += UPLOAD_CHUNK, n++)
            {
                bool last = from + UPLOAD_CHUNK >= size;
                int count = (int)Math.Min(UPLOAD_CHUNK, size - from);
                await Task.Run(() =>
                {
                    int read = 0;
                    while (read < count)
                    {
                        int got = file.Read(piece, read, count - read);
                        if (got <= 0)
                        {
                            throw new System.IO.IOException("the file got shorter while it was sent");
                        }
                        read += got;
                    }
                });
                string url = query + $"&at={n * (UPLOAD_CHUNK / UPLOAD_PART)}" + (id != null ? "&id=" + id : "") + (last ? $"&end=1&size={size}" : "");
                for (int tries = 0; ; tries++)
                {
                    try
                    {
                        UploadReply got = await PostUpload(url, piece, count, type);
                        if (last)
                        {
                            return (got.url);
                        }
                        id = got.id;
                        break;
                    }
                    catch (Exception) when (tries < 2)
                    {
                    }
                }
            }
            throw new OfflineException("Upload ended early", null);
#else
            return (await Task.Run(() => KeepLocal(name, type, System.IO.File.ReadAllBytes(path))));
#endif
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        private static async Task<UploadReply> PostUpload(string url, byte[] bytes, int count, string type)
        {
            using HttpRequestMessage req = NewRequest(HttpMethod.Post, url, null);
            req.Content = new ByteArrayContent(bytes, 0, count);
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(type);
            // a 50 MB piece on a slow connection takes longer than the usual two minutes: ten at most per piece
            using System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(10));
            HttpResponseMessage sent;
            try
            {
                sent = await Downloads.SendAsync(req, cts.Token);
            }
            catch (Exception e) when (e is HttpRequestException || e is OperationCanceledException)
            {
                throw new OfflineException("Dashboard unreachable", e);
            }
            using HttpResponseMessage res = sent;
            Check(res);
            return (JsonUtility.FromJson<UploadReply>(await res.Content.ReadAsStringAsync()));
        }
#endif

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>Click to talk (ClaudeTalk): a WAV recording written out by the dashboard (POST /api/listen, Whisper on
        /// fal.ai); `lang` once known ("fr", "en"), else Whisper finds it. Never throws: the error is in the reply.</summary>
        public static async Task<Heard> Transcribe(byte[] wav, string lang)
        {
            using HttpRequestMessage req = NewRequest(HttpMethod.Post, "/api/listen" + (string.IsNullOrEmpty(lang) ? "" : "?lang=" + Uri.EscapeDataString(lang)), null);
            req.Content = new ByteArrayContent(wav);
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("audio/wav");
            using System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(45));
            try
            {
                using HttpResponseMessage res = await Http.SendAsync(req, cts.Token);
                if ((int)res.StatusCode == 401)
                {
                    return (new Heard { error = "signed-out" });
                }
                Heard heard = JsonUtility.FromJson<Heard>(await res.Content.ReadAsStringAsync()) ?? new Heard();
                if (!res.IsSuccessStatusCode && string.IsNullOrEmpty(heard.error))
                {
                    heard.error = $"http_{(int)res.StatusCode}";
                }
                heard.text = heard.text ?? "";
                return (heard);
            }
            catch (Exception)
            {
                return (new Heard { error = "offline" });
            }
        }
#endif

        /// <summary>A picture kept by the dashboard (/api/files/...), which needs the session like any /api route</summary>
        public static async Task<byte[]> GetBytes(string path)
        {
            string local = LocalPath(path);
            if (local != null)
            {
                return (await Task.Run(() => System.IO.File.ReadAllBytes(local)));
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (GuestChat.Active)
            {
                throw new OfflineException("No dashboard in the local login", null);
            }
            // a picture is small: the same short limit as the other requests, so a network gone away never leaves it hanging
            using HttpRequestMessage req = NewRequest(HttpMethod.Get, path, null);
            using System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(REQUEST_TIMEOUT));
            HttpResponseMessage sent;
            try
            {
                sent = await Http.SendAsync(req, cts.Token);
            }
            catch (Exception e)
            {
                throw new OfflineException("Dashboard unreachable", e);
            }
            using HttpResponseMessage res = sent;
            Check(res);
            return (await res.Content.ReadAsByteArrayAsync());
#else
            await Task.CompletedTask;
            throw new OfflineException("Not on this computer", null);
#endif
        }

        /// <summary>
        /// A file (a video) written to `file` as it comes, never held whole in memory: read in pieces on a worker thread,
        /// into a temporary file renamed once complete, so a cut download leaves no half video behind
        /// </summary>
        public static async Task DownloadTo(string path, string file)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".part";
            string local = LocalPath(path);
            try
            {
                if (local != null)
                {
                    await Task.Run(() => System.IO.File.Copy(local, temp, true));
                }
                else
                {
#if !UNITYESSENTIALS_CLAUDE_STORE
                    if (GuestChat.Active)
                    {
                        throw new OfflineException("No dashboard in the local login", null);
                    }
                    using HttpRequestMessage req = NewRequest(HttpMethod.Get, path, null);
                    HttpResponseMessage sent;
                    try
                    {
                        // only until the answer starts: the file itself may take minutes
                        sent = await Downloads.SendAsync(req, HttpCompletionOption.ResponseHeadersRead);
                    }
                    catch (Exception e)
                    {
                        throw new OfflineException("Dashboard unreachable", e);
                    }
                    using HttpResponseMessage res = sent;
                    Check(res);
                    await Task.Run(async () =>
                    {
                        // no limit on the whole file (a video of a hundred MB takes minutes): only on a stall, no byte for a minute
                        using (System.IO.Stream from = await res.Content.ReadAsStreamAsync())
                        using (System.IO.FileStream to = new System.IO.FileStream(temp, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None, 81920, true))
                        {
                            byte[] buffer = new byte[81920];
                            while (true)
                            {
                                using System.Threading.CancellationTokenSource stall = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(60));
                                Task<int> reading = from.ReadAsync(buffer, 0, buffer.Length, stall.Token);
                                if (await Task.WhenAny(reading, Task.Delay(TimeSpan.FromSeconds(60))) != reading)
                                {
                                    throw new OfflineException("The download stalled", null);
                                }
                                int got = await reading;
                                if (got <= 0)
                                {
                                    break;
                                }
                                await to.WriteAsync(buffer, 0, got);
                            }
                        }
                    });
#else
                    throw new OfflineException("Not on this computer", null);
#endif
                }
                await Task.Run(() =>
                {
                    if (System.IO.File.Exists(file))
                    {
                        System.IO.File.Delete(file); // the same file, kept by another download meanwhile
                    }
                    System.IO.File.Move(temp, file);
                });
            }
            finally
            {
                try
                {
                    if (System.IO.File.Exists(temp))
                    {
                        System.IO.File.Delete(temp);
                    }
                }
                catch (Exception) { }
            }
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        private static HttpRequestMessage NewRequest(HttpMethod method, string path, string json)
        {
            bool ours = !path.StartsWith("http") || path.StartsWith(BaseUrl + "/");
            HttpRequestMessage req = new HttpRequestMessage(method, ours && !path.StartsWith("http") ? BaseUrl + path : path);
            // the session goes to the dashboard only: a picture an answer links from another site never sees it
            if (SignedIn && ours)
            {
                req.Headers.Add("Cookie", SessionStore.Cookie);
            }
            // the Worker refuses any write that does not say it comes from the dashboard's own site (worker/index.ts)
            if (method != HttpMethod.Get)
            {
                req.Headers.Add("Origin", BaseUrl);
            }
            if (json != null)
            {
                req.Content = new StringContent(json, Encoding.UTF8, "application/json");
            }
            return (req);
        }
#endif

        private static async Task<string> Send(HttpMethod method, string path, string json = null, bool needsSession = true)
        {
            if (needsSession && !SignedIn)
            {
                throw new SignedOutException();
            }
            if (GuestChat.Active)
            {
                return (GuestChat.Handle(method, path, json)); // a guest never reaches the dashboard
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            // a short limit of its own: a network that went away (VPN off, Wi-Fi changed) can leave a request hanging, and
            // the window would wait on it with nothing on screen until Unity restarted
            using System.Threading.CancellationTokenSource cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(REQUEST_TIMEOUT));
            using HttpRequestMessage req = NewRequest(method, path, json);
            HttpResponseMessage sent;
            try
            {
                sent = await Http.SendAsync(req, cts.Token);
            }
            catch (HttpRequestException e)
            {
                throw new OfflineException("Dashboard unreachable", e);
            }
            catch (OperationCanceledException e)
            {
                throw new OfflineException("Dashboard did not answer in time", e);
            }
            using HttpResponseMessage res = sent;
            Check(res);
            return (await res.Content.ReadAsStringAsync());
#else
            await Task.CompletedTask;
            throw new SignedOutException();
#endif
        }

#if !UNITYESSENTIALS_CLAUDE_STORE

        /// <summary>Keeps a renewed cookie (the session extends itself in its last week) and turns a refusal into a sign-out</summary>
        private static void Check(HttpResponseMessage res)
        {
            if (res.Headers.TryGetValues("Set-Cookie", out IEnumerable<string> cookies))
            {
                string mine = cookies.Select(c => c.Split(';')[0].Trim()).FirstOrDefault(c => c.StartsWith(COOKIE_NAME + "="));
                if (mine != null)
                {
                    if (mine.Length > COOKIE_NAME.Length + 1)
                    {
                        SessionStore.Save(mine);
                    }
                    else
                    {
                        SessionStore.Clear(); // an emptied cookie: the server ended the session
                    }
                }
            }
            if ((int)res.StatusCode == 401)
            {
                SessionStore.Clear();
                throw new SignedOutException();
            }
            if ((int)res.StatusCode >= 500)
            {
                // the server is down for a moment, not refusing this question: it stays on screen and in the outbox, and
                // is sent again (a 503 on a first message used to empty the chat and put the text back in the box)
                throw new OfflineException($"The dashboard answered {(int)res.StatusCode}", null);
            }
            if (!res.IsSuccessStatusCode)
            {
                throw new Exception($"The dashboard answered {(int)res.StatusCode}");
            }
        }
#endif
    }
}
