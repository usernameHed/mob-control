using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// What the window shows when the dashboard is out of reach, like the web app's IndexedDB copies (src/lib/askCopy.ts):
    /// the last list and each conversation read, and the questions typed offline, waiting to be sent (src/lib/askOutbox.ts).
    /// Kept in the project's Library folder: per project, never in git, rebuilt from the server when lost.
    /// </summary>
    public static class ChatCache
    {
        // a guest's copies, drafts and outbox live apart from the dashboard account's: signing out of one and into the other
        // never shows the first one's conversations, nor sends its waiting questions to the second
        private static string Folder { get { return (GuestChat.Active ? ClaudePaths.GuestRoot : ClaudePaths.Root); } }

        /// <summary>The guest mode was switched: the outbox count is read again, from the other folder</summary>
        public static void ModeChanged()
        {
            s_waiting = -1;
        }

        /// <summary>The questions typed offline, saved as one file</summary>
        [Serializable]
        private class Outbox
        {
            public List<SendRequest> items = new List<SendRequest>();
        }

        public static void SaveList(string project, AsksList list)
        {
            WriteLater($"list-{Safe(project)}.json", list);
        }

        public static AsksList LoadList(string project)
        {
            return (Read<AsksList>($"list-{Safe(project)}.json"));
        }

        public static void SaveProjects(List<ProjectInfo> list)
        {
            Write("projects.json", JsonUtility.ToJson(new ProjectsReply { projects = list }));
        }

        public static List<ProjectInfo> LoadProjects()
        {
            return (Read<ProjectsReply>("projects.json")?.projects);
        }

        /// <summary>A conversation's unsent text and pictures, as saved on disk</summary>
        [Serializable]
        public class Draft
        {
            public string text = "";
            public List<string> pics = new List<string>();
        }

        // the last draft saved per conversation, its pictures as their file names: the same again writes nothing
        private static readonly Dictionary<string, Draft> s_savedDrafts = new Dictionary<string, Draft>();

        /// <summary>What is typed in a conversation's box and not sent yet (dashboard: its draft per chat); an empty one
        /// leaves no file. A pasted picture is saved once as a file of its own (PictureFiles), the draft keeps its name</summary>
        public static void SaveDraft(string key, string text, List<string> pics)
        {
            string name = $"draft-{Safe(key)}.json";
            string at = Path.Combine(Folder, name); // the guest's and the dashboard's drafts apart
            Draft draft = new Draft { text = text ?? "", pics = (pics ?? new List<string>()).Select(PictureFiles.Store).ToList() };
            if (s_savedDrafts.TryGetValue(at, out Draft saved) && saved.text == draft.text && saved.pics.SequenceEqual(draft.pics))
            {
                return;
            }
            s_savedDrafts[at] = draft;
            if (draft.text.Length == 0 && draft.pics.Count == 0)
            {
                Delete(name);
                return;
            }
            Write(name, JsonUtility.ToJson(draft));
        }

        public static Draft LoadDraft(string key)
        {
            string name = $"draft-{Safe(key)}.json";
            Draft draft = Read<Draft>(name);
            if (draft != null)
            {
                // a draft of an older version holds its pictures as data URLs: read as they are, saved as files next time
                draft.text ??= "";
                draft.pics = (draft.pics ?? new List<string>()).Select(PictureFiles.Load).Where(p => p != null).ToList();
                s_savedDrafts[Path.Combine(Folder, name)] = new Draft { text = draft.text, pics = draft.pics.Select(PictureFiles.Store).ToList() };
            }
            return (draft);
        }

        public static void SaveThread(string root, ThreadReply thread)
        {
            WriteLater($"thread-{Safe(root)}.json", thread);
        }

        public static ThreadReply LoadThread(string root)
        {
            return (Read<ThreadReply>($"thread-{Safe(root)}.json"));
        }

        /// <summary>The questions waiting to be sent, their pictures read back from their files</summary>
        public static List<SendRequest> Waiting()
        {
            List<SendRequest> items = Read<Outbox>("outbox.json")?.items ?? new List<SendRequest>();
            foreach (SendRequest item in items)
            {
                item.images = (item.images ?? new List<string>()).Select(PictureFiles.Load).Where(p => p != null).ToList();
            }
            return (items);
        }

        // whether anything waits, known in memory: read from disk once, then kept by Queue and Sent. The window asks often,
        // and reading the file each time cost about 15 ms of the editor's time a second (2026-11-28 audit)
        private static int s_waiting = -1;
        public static bool HasWaiting
        {
            get
            {
                if (s_waiting < 0)
                {
                    s_waiting = Read<Outbox>("outbox.json")?.items?.Count ?? 0; // counted, its pictures not read
                }
                return (s_waiting > 0);
            }
        }

        public static void Queue(SendRequest request)
        {
            Outbox box = Read<Outbox>("outbox.json") ?? new Outbox();
            box.items.RemoveAll(r => r.id == request.id);
            box.items.Add(Stored(request));
            Write("outbox.json", JsonUtility.ToJson(box));
            s_waiting = box.items.Count;
        }

        public static void Sent(string id)
        {
            Outbox box = Read<Outbox>("outbox.json");
            if (box == null || box.items.RemoveAll(r => r.id == id) == 0)
            {
                return;
            }
            Write("outbox.json", JsonUtility.ToJson(box));
            s_waiting = box.items.Count;
        }

        /// <summary>The request as the outbox keeps it: the same, its pasted pictures as files (the request sent is untouched)</summary>
        private static SendRequest Stored(SendRequest r)
        {
            return (new SendRequest
            {
                id = r.id,
                prompt = r.prompt,
                project = r.project,
                parent = r.parent,
                images = (r.images ?? new List<string>()).Select(PictureFiles.Store).ToList(),
                machine = r.machine,
                model = r.model,
                effort = r.effort,
                title = r.title,
                via = r.via,
                editor = r.editor,
            });
        }

        /// <summary>Forgets the conversations' copies; the outbox and the drafts stay, so nothing typed is lost</summary>
        public static void ClearCopies()
        {
            if (!Directory.Exists(Folder))
            {
                return;
            }
            foreach (string f in Directory.GetFiles(Folder, "*.json"))
            {
                if (Path.GetFileName(f) != "outbox.json" && !Path.GetFileName(f).StartsWith("draft-"))
                {
                    SafeFile.Delete(f);
                }
            }
        }

        // a draft's key is "project|conversation": on Windows '|' (and <>"?*\) cannot be in a file name, and Path.Combine
        // threw on it, which broke the whole window there (nothing drawn, answers never shown)
        private static readonly char[] s_unsafe = Path.GetInvalidFileNameChars().Concat(new[] { ':', '/', '\\' }).ToArray();

        private static string Safe(string key)
        {
            return (string.IsNullOrEmpty(key) ? "home" : string.Join("_", key.Split(s_unsafe)));
        }

        private static void Delete(string name)
        {
            SafeFile.Delete(Path.Combine(Folder, name));
        }

        /// <summary>
        /// A conversation's copy: made into text here (JsonUtility on the main thread), written on a worker thread, as
        /// hundreds of KB every few seconds written on the main thread held the editor about 10 ms each time. Not written
        /// at all when it did not change. A copy lost to a crash is only the last one: the next read writes it again
        /// </summary>
        private static void WriteLater(string name, object value)
        {
            Write(name, JsonUtility.ToJson(value));
        }

        private static void Write(string name, string json)
        {
            SafeFile.WriteLater(Path.Combine(Folder, name), json);
        }

        private static T Read<T>(string name) where T : class
        {
            string text = SafeFile.Read(Path.Combine(Folder, name));
            if (text == null)
            {
                return (null);
            }
            try
            {
                return (JsonUtility.FromJson<T>(text));
            }
            catch (Exception)
            {
                return (null); // a copy cut by a crash: the server's next answer replaces it
            }
        }
    }

    /// <summary>
    /// The pictures pasted in a draft or a question waiting in the outbox, each saved once as a file of its own in
    /// Library/UnityEssentials.Claude/drafts/ (named by its content), so the draft's JSON, written every few hundred
    /// milliseconds of typing, holds only its name and not a megabyte of base64. Read back as the data URL the box uses.
    /// Files no draft nor outbox names any more are deleted once per editor session, after a day.
    /// </summary>
    internal static class PictureFiles
    {
        private const string PREFIX = "draft-file:";
        private const string SWEPT_KEY = "UnityEssentials.Claude.DraftPicturesSwept";
        private static readonly string s_folder = ClaudePaths.In("drafts");
        // a data URL (this very string) and the name it was saved as: typing on never hashes nor writes it again
        private static readonly ConditionalWeakTable<string, string> s_stored = new ConditionalWeakTable<string, string>();

        /// <summary>A data URL saved as a file, its name returned; anything else (a sent file, an address) as it is</summary>
        public static string Store(string item)
        {
            if (item == null || !item.StartsWith("data:", StringComparison.Ordinal))
            {
                return (item);
            }
            if (s_stored.TryGetValue(item, out string known))
            {
                return (known);
            }
            int comma = item.IndexOf(',');
            string header = comma > 5 ? item.Substring(5, comma - 5) : "";
            if (!header.EndsWith(";base64", StringComparison.Ordinal))
            {
                return (item);
            }
            string mime = header.Substring(0, header.Length - ";base64".Length);
            if (mime.Count(c => c == '/') != 1 || mime.IndexOf('/') <= 0 || !mime.All(c => char.IsLetterOrDigit(c) || c == '/' || c == '+' || c == '-' || c == '.'))
            {
                return (item); // not a plain type/subtype: kept inline, as before
            }
            try
            {
                string name = Hash128.Compute(item) + "." + new string(mime.Substring(mime.IndexOf('/') + 1).Where(char.IsLetterOrDigit).ToArray());
                string path = Path.Combine(s_folder, name);
                if (File.Exists(path))
                {
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // named again: not swept
                }
                else
                {
                    byte[] bytes = Convert.FromBase64String(item.Substring(comma + 1));
                    Directory.CreateDirectory(s_folder);
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    File.WriteAllBytes(temp, bytes);
                    File.Move(temp, path);
                }
                string stored = PREFIX + mime + ":" + name;
                s_stored.AddOrUpdate(item, stored);
                return (stored);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: a pasted picture was kept inside the draft ({e.Message})");
                return (item);
            }
        }

        /// <summary>A saved picture read back as its data URL; anything else as it is; null when its file is gone</summary>
        public static string Load(string item)
        {
            Sweep();
            if (item == null || !item.StartsWith(PREFIX, StringComparison.Ordinal))
            {
                return (item);
            }
            string rest = item.Substring(PREFIX.Length);
            int colon = rest.LastIndexOf(':');
            if (colon <= 0)
            {
                return (null);
            }
            string mime = rest.Substring(0, colon), name = rest.Substring(colon + 1);
            string path = Path.Combine(s_folder, name);
            if (Path.GetFileName(name) != name || !File.Exists(path))
            {
                return (null);
            }
            try
            {
                string data = "data:" + mime + ";base64," + Convert.ToBase64String(File.ReadAllBytes(path));
                s_stored.AddOrUpdate(data, item);
                File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // still in use: not swept
                return (data);
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>Once per editor session, on a worker thread: the files older than a day no draft nor outbox names</summary>
        private static void Sweep()
        {
            if (SessionState.GetBool(SWEPT_KEY, false))
            {
                return;
            }
            SessionState.SetBool(SWEPT_KEY, true);
            string folder = s_folder;
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    if (!Directory.Exists(folder))
                    {
                        return;
                    }
                    List<string> named = new List<string>();
                    foreach (string d in new[] { ClaudePaths.Root, ClaudePaths.GuestRoot })
                    {
                        if (Directory.Exists(d))
                        {
                            named.AddRange(Directory.GetFiles(d, "draft-*.json").Concat(Directory.GetFiles(d, "outbox.json")).Select(File.ReadAllText));
                        }
                    }
                    foreach (FileInfo file in new DirectoryInfo(folder).GetFiles())
                    {
                        if (file.LastWriteTimeUtc < DateTime.UtcNow.AddDays(-1) && !named.Any(t => t.Contains(file.Name)))
                        {
                            file.Delete();
                        }
                    }
                }
                catch (Exception)
                {
                    // tried again next session
                }
            });
        }
    }

    /// <summary>
    /// Files written in the background, one writer per file and in order: the newest text waiting for a file replaces an
    /// older one not written yet, a text equal to what the file holds is not written again, and each write goes to a
    /// temporary file then takes the real name, so a crash or a script reload never leaves a half-written file. Reads see
    /// a text still waiting to be written. What waits is written before the scripts reload and when Unity closes.
    /// </summary>
    internal static class SafeFile
    {
        private static readonly object s_gate = new object();
        private static readonly Dictionary<string, string> s_pending = new Dictionary<string, string>(); // a null text: delete the file
        private static readonly HashSet<string> s_running = new HashSet<string>();
        private static readonly Dictionary<string, long> s_known = new Dictionary<string, long>();      // what each file holds, as a hash
        private static readonly Dictionary<string, object> s_fileLocks = new Dictionary<string, object>();

        [UnityEditor.InitializeOnLoadMethod]
        private static void Hook()
        {
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Flush;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Flush;
            UnityEditor.EditorApplication.quitting -= Flush;
            UnityEditor.EditorApplication.quitting += Flush;
        }

        /// <summary>The text written soon, on a worker thread; nothing done when the file already holds it</summary>
        public static void WriteLater(string path, string text)
        {
            lock (s_gate)
            {
                bool waiting = s_pending.TryGetValue(path, out string queued);
                if (waiting ? queued == text : text != null && s_known.TryGetValue(path, out long held) && held == Key(text))
                {
                    return;
                }
                s_pending[path] = text;
                if (!s_running.Add(path))
                {
                    return; // the writer of this file takes the newest text when it is done with the one it writes
                }
            }
            System.Threading.Tasks.Task.Run(() => Drain(path));
        }

        public static void Delete(string path)
        {
            lock (s_gate)
            {
                if (!s_pending.ContainsKey(path) && !s_known.ContainsKey(path) && !File.Exists(path))
                {
                    return;
                }
            }
            WriteLater(path, null);
        }

        /// <summary>Written now, on this thread (before a reload, when Unity closes), after any write of the file running</summary>
        public static void WriteNow(string path, string text)
        {
            lock (LockOf(path))
            {
                lock (s_gate)
                {
                    s_pending.Remove(path);
                }
                Put(path, text);
            }
        }

        /// <summary>The file's text, or the one waiting to be written to it; null when there is none</summary>
        public static string Read(string path)
        {
            lock (s_gate)
            {
                if (s_pending.TryGetValue(path, out string queued))
                {
                    return (queued);
                }
            }
            try
            {
                if (!File.Exists(path))
                {
                    return (null);
                }
                string text = File.ReadAllText(path);
                lock (s_gate)
                {
                    s_known[path] = Key(text); // written back unchanged later: no write
                }
                return (text);
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>Everything waiting written now</summary>
        public static void Flush()
        {
            List<string> paths;
            lock (s_gate)
            {
                paths = new List<string>(s_pending.Keys);
            }
            foreach (string path in paths)
            {
                lock (LockOf(path))
                {
                    string text;
                    lock (s_gate)
                    {
                        if (!s_pending.TryGetValue(path, out text))
                        {
                            continue;
                        }
                        s_pending.Remove(path);
                    }
                    Put(path, text);
                }
            }
        }

        private static void Drain(string path)
        {
            while (true)
            {
                lock (LockOf(path))
                {
                    string text;
                    lock (s_gate)
                    {
                        if (!s_pending.TryGetValue(path, out text))
                        {
                            s_running.Remove(path);
                            return;
                        }
                        s_pending.Remove(path);
                    }
                    Put(path, text);
                }
            }
        }

        // a temporary name of its own, then the real one: a reader never sees half a file
        private static void Put(string path, string text)
        {
            try
            {
                if (text == null)
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                    lock (s_gate)
                    {
                        s_known.Remove(path);
                    }
                    return;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllText(temp, text);
                // on Windows a file being read at that moment (the window, an antivirus) cannot be replaced: tried again a
                // few times a moment later before the write is given up
                for (int attempt = 1; ; attempt++)
                {
                    try
                    {
                        if (File.Exists(path))
                        {
                            File.Replace(temp, path, null);
                        }
                        else
                        {
                            File.Move(temp, path);
                        }
                        break;
                    }
                    catch (IOException) when (attempt < 4)
                    {
                        System.Threading.Thread.Sleep(30 * attempt);
                    }
                    catch (UnauthorizedAccessException) when (attempt < 4)
                    {
                        System.Threading.Thread.Sleep(30 * attempt);
                    }
                }
                lock (s_gate)
                {
                    s_known[path] = Key(text);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: {Path.GetFileName(path)} was not written: {e.Message}");
            }
        }

        private static object LockOf(string path)
        {
            lock (s_gate)
            {
                if (!s_fileLocks.TryGetValue(path, out object found))
                {
                    s_fileLocks[path] = found = new object();
                }
                return (found);
            }
        }

        // the text's length and hash: two different texts of the same length and hash are not met in practice
        private static long Key(string text)
        {
            return (((long)text.Length << 32) | (uint)text.GetHashCode());
        }
    }
}
