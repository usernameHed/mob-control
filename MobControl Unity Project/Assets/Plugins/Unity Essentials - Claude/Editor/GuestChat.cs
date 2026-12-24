using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The chat for someone who is not signed in to the dashboard (a reviewer who cloned the project): the window keeps
    /// asking the routes of the dashboard, and in guest mode they are answered here, from a file in the project's
    /// Library and from Claude Code run on this computer with the guest's own account. One project, read only. Nothing
    /// of the dashboard, nor of its owner, is reachable from here.
    /// </summary>
    public static class GuestChat
    {
        // per project (editor preferences are shared by every Unity project of the computer): a demo project in the local
        // login leaves another project on the dashboard
        private static string PREF_KEY { get { return ("UnityEssentials.Claude.Guest." + Hash128.Compute(Application.dataPath)); } }
        private const string FIRST_TITLE = "Main chat";

        // an answer coming in changes the chat about every second: its file is written at most this often meanwhile, and
        // at once on a question, a stop, a script reload or Unity closing
        private const double SAVE_EVERY = 3.0;

        private static int s_active = -1;
        private static GuestFile s_file;
        private static readonly List<GuestClaude.Run> Runs = new List<GuestClaude.Run>();
        private static bool s_dirty;
        private static double s_savedAt;
        private static bool s_saveWaiting;

        /// <summary>True when the guest mode is on for this computer</summary>
        public static bool Active
        {
            get
            {
                if (s_active < 0)
                {
                    s_active = EditorPrefs.GetBool(PREF_KEY, false) ? 1 : 0;
                }
                return (s_active == 1);
            }
        }

        public static void Enter()
        {
            s_active = 1;
            EditorPrefs.SetBool(PREF_KEY, true);
            ChatCache.ModeChanged();
        }

        public static void Leave()
        {
            StopAll();
            s_active = 0;
            EditorPrefs.SetBool(PREF_KEY, false);
            ChatCache.ModeChanged();
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            // a script reload (often Claude's own edit of a script) leaves Claude Code running: where each answer was read
            // is kept, and read on once the scripts are back. Unity closing stops them.
            AssemblyReloadEvents.beforeAssemblyReload -= KeepRuns;
            AssemblyReloadEvents.beforeAssemblyReload += KeepRuns;
            EditorApplication.quitting -= StopAll;
            EditorApplication.quitting += StopAll;
        }

        #region store

        /// <summary>Every local chat of this project, with the addresses of the files sent (Claude is told where: GuestClaude)</summary>
        internal static string FilePath { get { return (Path.Combine(ClaudePaths.Library, "UnityEssentialsClaudeGuest.json")); } }

        private static GuestFile Store
        {
            get
            {
                if (s_file == null)
                {
                    string text = SafeFile.Read(FilePath);
                    try
                    {
                        s_file = text != null ? JsonUtility.FromJson<GuestFile>(text) ?? new GuestFile() : new GuestFile();
                    }
                    catch (Exception e)
                    {
                        Debug.LogWarning($"Claude chat: the local chats could not be read ({e.Message}); starting a new list");
                        s_file = new GuestFile();
                    }
                    s_file.runs = s_file.runs ?? new List<GuestRun>();
                    // an answer still being written (the scripts reloaded meanwhile): read on from where it was; one with no
                    // run left (Unity was closed) never finished: say so, as it would be asked again
                    foreach (GuestRun kept in s_file.runs)
                    {
                        if (Runs.All(r => r.AskId != kept.askId))
                        {
                            Runs.Add(new GuestClaude.Run(kept.askId) { Pid = kept.pid, Offset = kept.offset });
                        }
                    }
                    foreach (Ask ask in s_file.conversations.SelectMany(c => c.asks).Where(a => a.IsWorking && Runs.All(r => r.AskId != a.id)))
                    {
                        Interrupt(ask);
                    }
                }
                return (s_file);
            }
        }

        /// <summary>The chats made into text here (JsonUtility, main thread) and written on a worker thread; `now`: written
        /// on this thread before returning (a script reload, Unity closing)</summary>
        private static void Save(bool now = false)
        {
            // where each running answer was read, for after a script reload
            Store.runs = Runs.Select(r => new GuestRun { askId = r.AskId, pid = r.Pid, offset = r.Offset }).ToList();
            string json = JsonUtility.ToJson(Store);
            if (now)
            {
                SafeFile.WriteNow(FilePath, json);
            }
            else
            {
                SafeFile.WriteLater(FilePath, json);
            }
            s_dirty = false;
            s_savedAt = EditorApplication.timeSinceStartup;
        }

        /// <summary>Saved within <see cref="SAVE_EVERY"/> seconds, even when nothing asks the routes meanwhile (window closed)</summary>
        private static void SaveSoon()
        {
            if (!s_dirty)
            {
                return;
            }
            if (EditorApplication.timeSinceStartup - s_savedAt >= SAVE_EVERY)
            {
                Save();
                return;
            }
            if (!s_saveWaiting)
            {
                s_saveWaiting = true;
                EditorApplication.update += SaveWhenDue;
            }
        }

        private static void SaveWhenDue()
        {
            if (EditorApplication.timeSinceStartup - s_savedAt < SAVE_EVERY)
            {
                return;
            }
            EditorApplication.update -= SaveWhenDue;
            s_saveWaiting = false;
            if (s_dirty)
            {
                Save();
            }
        }

        private static void Interrupt(Ask ask)
        {
            ask.status = "error";
            ask.updatedAt = ClaudeText.NowMs();
            ask.blocks.Add(new AskBlock { kind = "note", text = "Stopped before the end (the editor reloaded its scripts). Ask again." });
            NoteStoppedTasks(ask);
        }

        private static void KeepRuns()
        {
            if (Runs.Count > 0 || s_dirty)
            {
                Save(now: true);
            }
        }

        private static void StopAll()
        {
            if (Runs.Count == 0)
            {
                return;
            }
            foreach (GuestClaude.Run run in Runs)
            {
                GuestClaude.Stop(run);
                Ask ask = FindAsk(run.AskId);
                if (ask != null && ask.IsWorking)
                {
                    Interrupt(ask);
                }
            }
            Runs.Clear();
            Save(now: true);
        }

        #endregion

        #region reading the answers

        /// <summary>Takes what Claude Code printed since the last call into the asks; called by every route, on the main thread,
        /// so the window's own polling moves the answer along</summary>
        private static void Pump()
        {
            for (int i = Runs.Count - 1; i >= 0; i--)
            {
                GuestClaude.Run run = Runs[i];
                Ask ask = FindAsk(run.AskId);
                bool ended = run.Ended; // read before the last lines: what is written before the end is all read below
                run.ReadNew();
                while (ask != null && run.Lines.TryDequeue(out string line))
                {
                    // the answer ended: Claude Code stops once done with what it read; not while a sub-agent or a workflow works,
                    // so it hears the agent finish and answers again, as in a terminal (a result never comes while a
                    // foreground one runs)
                    if (Apply(ask, line) && !ask.tasks.Any(t => t.kind != "command"))
                    {
                        GuestClaude.EndInput(run);
                    }
                }
                if (ended && run.Lines.IsEmpty)
                {
                    Finish(run, ask);
                    run.Clean();
                    Runs.RemoveAt(i);
                    s_dirty = true;
                }
            }
            SaveSoon();
        }

        /// <summary>One line of Claude Code's into the ask; true on the answer's final result</summary>
        private static bool Apply(Ask ask, string line)
        {
            if (!line.StartsWith("{"))
            {
                return (false); // what the shell's startup files printed
            }
            if (line.Contains("\"isReplay\":true"))
            {
                Read(ask, line);
                return (false);
            }
            CliLine cli;
            try
            {
                cli = JsonUtility.FromJson<CliLine>(line);
            }
            catch (Exception)
            {
                return (false);
            }
            bool final = false;
            GuestConversation conv = ConversationOf(ask.id);
            if (cli.type == "system" && cli.subtype == "init")
            {
                if (!string.IsNullOrEmpty(cli.session_id) && conv != null)
                {
                    conv.session = cli.session_id;
                }
                ask.model = cli.model ?? ask.model;
            }
            else if (cli.type == "system")
            {
                ReadTask(ask, cli);
                GuestAgents.Read(ask, cli);
            }
            else if (cli.type == "assistant" && cli.message?.content != null && string.IsNullOrEmpty(cli.parent_tool_use_id))
            {
                ask.agents.answered = false;
                foreach (CliBlock block in cli.message.content)
                {
                    AskBlock made = ToBlock(block);
                    if (made != null)
                    {
                        ask.blocks.Add(made);
                    }
                }
            }
            // the answer's own final result only: Claude Code also writes small "result" lines while it works (a command
            // finished...), without a subtype, which used to end the answer early
            else if (cli.type == "result" && !string.IsNullOrEmpty(cli.subtype))
            {
                if (!string.IsNullOrEmpty(cli.session_id) && conv != null)
                {
                    conv.session = cli.session_id;
                }
                if (cli.is_error)
                {
                    // for example not signed in: the command says what to do
                    ask.blocks.Add(new AskBlock { kind = "text", text = string.IsNullOrEmpty(cli.result) ? "Claude Code reported an error." : cli.result });
                    ask.status = "error";
                }
                // done once Claude Code has stopped (Finish): a message sent just before the end is still being answered
                final = true;
                ask.agents.answered = true;
            }
            ask.updatedAt = ClaudeText.NowMs();
            s_dirty = true;
            return (final);
        }

        private static readonly string[] TASK_ENDS = { "completed", "failed", "killed", "stopped", "cancelled" };

        /// <summary>Claude Code's task lines into the ask's running tasks: a task started (a sub-agent, a background command),
        /// the background list (one missed is added), a task ended</summary>
        private static void ReadTask(Ask ask, CliLine cli)
        {
            ask.tasks ??= new List<AskTask>();
            if (cli.subtype == "task_started" && !cli.owned_by_subagent)
            {
                AddTask(ask, cli.task_id, cli.task_type, cli.subagent_type, cli.description);
            }
            else if (cli.subtype == "background_tasks_changed")
            {
                foreach (CliTask t in cli.tasks ?? new List<CliTask>())
                {
                    AddTask(ask, t.task_id, t.task_type, t.subagent_type, t.description);
                }
            }
            string ended = cli.subtype == "task_notification" ? cli.status : cli.subtype == "task_updated" ? cli.patch?.status : null;
            if (ended != null && TASK_ENDS.Contains(ended))
            {
                ask.tasks.RemoveAll(t => t.id == cli.task_id);
            }
        }

        private static void AddTask(Ask ask, string id, string type, string agentType, string description)
        {
            if (string.IsNullOrEmpty(id) || ask.tasks.Any(t => t.id == id))
            {
                return;
            }
            string kind = type == "local_workflow" ? "workflow" : type == "local_agent" || !string.IsNullOrEmpty(agentType) ? "agent" : "command";
            ask.tasks.Add(new AskTask { id = id, kind = kind, text = string.IsNullOrEmpty(description) ? agentType ?? "Task" : description });
        }

        /// <summary>What still ran when the answer ended stopped with it: said in a note, not silent</summary>
        private static void NoteStoppedTasks(Ask ask)
        {
            GuestAgents.Stop(ask);
            if (ask.tasks == null || ask.tasks.Count == 0)
            {
                return;
            }
            ask.blocks.Add(new AskBlock { kind = "note", text = $"The run ended with {AskTask.Counted(ask.tasks)} still running, stopped with it: {string.Join(", ", ask.tasks.Select(t => t.text))}." });
            ask.tasks.Clear();
        }

        /// <summary>What Claude Code gets before a message sent while it works</summary>
        private const string ADDED_NOTE = "[Sent while you were working on the request above: answer it now, in a few words, then go on with that work, unless it changes what is wanted.]";

        /// <summary>A message sent while Claude works, as Claude Code gets it: the note, the words, the files sent with it</summary>
        private static string Told(AskAdded m)
        {
            List<string> files = (m.pics ?? new List<string>()).Select(src => (src, path: DashboardClient.LocalPath(src))).Where(f => f.path != null && File.Exists(f.path))
                .Select(f => $"- {f.path} ({SentFile.Parse(f.src)?.name ?? Path.GetFileName(f.path)})").ToList();
            return (ADDED_NOTE + "\n\n" + m.text + (files.Count > 0 ? "\n\n[Files sent with it, on this computer: read them]\n" + string.Join("\n", files) : ""));
        }

        /// <summary>Claude Code said back a message it read: one sent while it worked is marked there in the answer</summary>
        private static void Read(Ask ask, string line)
        {
            string said;
            try
            {
                said = JsonUtility.FromJson<CliReplay>(line)?.message?.content;
            }
            catch (Exception)
            {
                return;
            }
            AskAdded m = string.IsNullOrEmpty(said) ? null : ask.Unread.FirstOrDefault(x => Told(x) == said);
            if (m != null)
            {
                ask.blocks.Add(new AskBlock { kind = "asked", id = m.id, text = m.text });
                ask.updatedAt = ClaudeText.NowMs();
                s_dirty = true;
            }
        }

        /// <summary>A message for Claude while it works: given to its run at once; false when that run is not going (ended,
        /// closing), the window then keeps it for when Claude is done</summary>
        private static bool Add(string id, GuestAddBody body)
        {
            Ask ask = FindAsk(id);
            GuestClaude.Run run = Runs.FirstOrDefault(r => r.AskId == id);
            if (ask == null || ask.status != "running" || run == null || run.Ended)
            {
                return (false);
            }
            ask.added = ask.added ?? new List<AskAdded>();
            if (ask.added.Any(x => x.id == body.id))
            {
                return (true); // sent again
            }
            AskAdded m = new AskAdded { id = string.IsNullOrEmpty(body.id) ? "add_" + Guid.NewGuid().ToString("N").Substring(0, 16) : body.id, text = body.text ?? "", pics = (body.pics ?? new List<string>()).Select(KeptPicture).ToList(), at = ClaudeText.NowMs() };
            if (!GuestClaude.Tell(run, Told(m)))
            {
                return (false);
            }
            ask.added.Add(m);
            ask.updatedAt = ClaudeText.NowMs();
            Save();
            return (true);
        }

        /// <summary>The messages sent to a run that Claude never read (it ended or was stopped first): kept for when Claude is
        /// done, so they still go, as the next question</summary>
        private static void KeepUnread(Ask ask)
        {
            GuestConversation conv = ConversationOf(ask.id);
            if (conv == null)
            {
                return;
            }
            foreach (AskAdded m in ask.Unread)
            {
                conv.next = KeptMessages.Join(conv.next, m.text, m.pics ?? new List<string>());
            }
        }

        private static AskBlock ToBlock(CliBlock block)
        {
            if (block.type == "text" && !string.IsNullOrEmpty(block.text))
            {
                return (new AskBlock { kind = "text", text = block.text });
            }
            if (block.type == "thinking" && !string.IsNullOrEmpty(block.thinking))
            {
                return (new AskBlock { kind = "thinking", text = block.thinking });
            }
            if (block.type == "tool_use")
            {
                CliInput input = block.input;
                string detail = input?.file_path ?? input?.pattern ?? input?.path ?? input?.command ?? input?.description ?? "";
                string root = GuestClaude.WorkingFolder() + Path.DirectorySeparatorChar;
                // Windows: Claude Code may write the path with "/" or another case of the drive letter ("c:\")
                string shown = WindowsShell.IsWindows
                    ? System.Text.RegularExpressions.Regex.Replace(detail, System.Text.RegularExpressions.Regex.Escape(root).Replace("\\\\", "[\\\\/]"), "", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    : detail.Replace(root, "");
                return (new AskBlock { kind = "tool", text = $"{block.name} {shown}".Trim() });
            }
            return (null);
        }

        private static void Finish(GuestClaude.Run run, Ask ask)
        {
            if (ask == null)
            {
                return;
            }
            KeepUnread(ask);
            if (!ask.IsWorking)
            {
                return;
            }
            NoteStoppedTasks(ask);
            if (run.ExitCode != 0)
            {
                string why = run.ErrorTail();
                ask.blocks.Add(new AskBlock { kind = "note", text = string.IsNullOrEmpty(why) ? $"Claude Code stopped with code {run.ExitCode}." : why });
                ask.status = "error";
            }
            else
            {
                ask.status = "done";
            }
            ask.updatedAt = ClaudeText.NowMs();
            s_dirty = true;
        }

        #endregion

        #region routes

        /// <summary>Answers a request of the window as the dashboard would, in the same JSON</summary>
        public static string Handle(HttpMethod method, string path, string json)
        {
            Pump();
            int q = path.IndexOf('?');
            string route = q < 0 ? path : path.Substring(0, q);
            string query = q < 0 ? "" : path.Substring(q + 1);
            string[] parts = route.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries); // api, asks, ...
            string verb = method.Method;
            if (parts.Length >= 2 && parts[1] == "asks")
            {
                if (parts.Length == 2 && verb == "GET")
                {
                    return (JsonUtility.ToJson(ListAll()));
                }
                if (parts.Length == 2 && verb == "POST")
                {
                    return (JsonUtility.ToJson(Create(JsonUtility.FromJson<SendRequest>(json))));
                }
                if (parts.Length == 3 && parts[2] == "projects")
                {
                    return (JsonUtility.ToJson(new ProjectsReply { projects = new List<ProjectInfo> { Project() } }));
                }
                if (parts.Length == 3 && verb == "GET")
                {
                    return (JsonUtility.ToJson(ThreadOf(parts[2], query)));
                }
                if (parts.Length == 3 && verb == "PATCH")
                {
                    Rename(parts[2], JsonUtility.FromJson<GuestTitleBody>(json).title);
                    return ("{}");
                }
                if (parts.Length >= 4 && parts[3] == "agents" && verb == "GET")
                {
                    Ask of = FindAsk(parts[2]);
                    string session = ConversationOf(parts[2])?.session;
                    return (of == null ? "{}" : JsonUtility.ToJson(parts.Length == 4 ? (object)GuestAgents.List(of, session, ToBlock) : GuestAgents.Log(session, parts[4], ToBlock)));
                }
                if (parts.Length == 4)
                {
                    return (Sub(parts[2], parts[3], verb, json));
                }
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            throw new Exception("This is only on the dashboard.");
#else
            throw new Exception("Not available here.");
#endif
        }

        private static string Sub(string id, string what, string verb, string json)
        {
            GuestConversation conv = ConversationOf(id);
            if (conv == null)
            {
                return ("{}");
            }
            if (what == "cancel" && verb == "POST")
            {
                Cancel(id);
            }
            else if (what == "next" && verb == "PUT")
            {
                conv.next = JsonUtility.FromJson<KeptNext>(json);
                s_dirty = true;
            }
            else if (what == "next" && verb == "DELETE")
            {
                bool busy = conv.asks.Any(a => a.IsWorking);
                TakeNextReply taken = new TakeNextReply { next = conv.next, busy = busy };
                if (!busy)
                {
                    conv.next = new KeptNext();
                    s_dirty = true;
                }
                Save();
                return (JsonUtility.ToJson(taken));
            }
            else if (what == "add" && verb == "POST")
            {
                return (JsonUtility.ToJson(new AddReply { ok = Add(id, JsonUtility.FromJson<GuestAddBody>(json)) }));
            }
            else if (what == "pins" && verb == "PUT")
            {
                Pin(conv, JsonUtility.FromJson<GuestPinBody>(json));
                return (JsonUtility.ToJson(new PinsReply { pins = conv.pins }));
            }
            if (s_dirty)
            {
                Save();
            }
            return ("{}");
        }

        /// <summary>
        /// The conversations' first questions, without their answers (the list asked every few seconds would otherwise be
        /// the whole history made into text each time), and the questions being answered, each pointing to its
        /// conversation's first question so the window marks the right tab as working
        /// </summary>
        private static AsksList ListAll()
        {
            List<GuestConversation> shown = Store.conversations.Where(c => !c.hidden && c.asks.Count > 0).ToList();
            GuestConversation latest = shown.OrderByDescending(c => c.asks.Max(a => a.updatedAt)).FirstOrDefault();
            List<Ask> working = new List<Ask>();
            foreach (GuestConversation c in Store.conversations.Where(c => c.asks.Count > 0))
            {
                foreach (Ask a in c.asks.Where(a => a.IsWorking))
                {
                    Ask light = Light(a);
                    light.parent = a == c.asks[0] ? "" : c.asks[0].id;
                    working.Add(light);
                }
            }
            return (new AsksList
            {
                asks = working,
                roots = shown.Select(c => Light(c.asks[0])).ToList(),
                latest = latest?.asks[0].id,
                awake = true,
                api = false,
                machines = Machines(),
            });
        }

        /// <summary>A question without its answer's blocks: what the list of conversations shows</summary>
        private static Ask Light(Ask a)
        {
            return (new Ask
            {
                id = a.id, project = a.project, parent = a.parent, prompt = a.prompt, engine = a.engine, status = a.status,
                createdAt = a.createdAt, updatedAt = a.updatedAt, images = a.images, title = a.title, model = a.model,
                effort = a.effort, device = a.device, context = a.context,
            });
        }

        private static ThreadReply ThreadOf(string id, string query)
        {
            GuestConversation conv = ConversationOf(id);
            if (conv == null)
            {
                return (new ThreadReply { machines = Machines(), awake = true });
            }
            // a poll (since=): only the question asked about, and only when it changed
            System.Text.RegularExpressions.Match since = System.Text.RegularExpressions.Regex.Match(query, @"since=(\d+)");
            if (since.Success)
            {
                Ask asked = conv.asks.FirstOrDefault(a => a.id == id) ?? conv.asks[0];
                return (new ThreadReply { ask = asked.updatedAt > long.Parse(since.Groups[1].Value) ? asked : new Ask(), machines = Machines(), awake = true });
            }
            return (new ThreadReply
            {
                ask = conv.asks[0],
                after = conv.asks.Skip(1).ToList(),
                root = conv.asks[0].id != id ? conv.asks[0].id : "",
                next = conv.next,
                pins = conv.pins,
                machines = Machines(),
                awake = true,
            });
        }

        /// <summary>A picture sent inline ("data:image/png;base64,..."): kept as a file, so Claude Code can read it and the
        /// chat's file stays small</summary>
        private static string KeptPicture(string src)
        {
            if (string.IsNullOrEmpty(src) || !src.StartsWith("data:"))
            {
                return (src);
            }
            int comma = src.IndexOf(',');
            int semi = src.IndexOf(';');
            string type = semi > 5 ? src.Substring(5, semi - 5) : "image/png";
            try
            {
                byte[] bytes = Convert.FromBase64String(src.Substring(comma + 1));
                return (DashboardClient.KeepLocal("picture" + (type.EndsWith("jpeg") ? ".jpg" : "." + type.Substring(type.IndexOf('/') + 1)), type, bytes, picture: true));
            }
            catch (Exception)
            {
                return (src);
            }
        }

        private static SendReply Create(SendRequest request)
        {
            // one question can arrive twice (the outbox sends it again): the same id is kept once
            if (FindAsk(request.id) != null)
            {
                return (new SendReply { id = request.id, engine = "claude-code", awake = true });
            }
            GuestConversation conv = string.IsNullOrEmpty(request.parent) ? null : ConversationOf(request.parent);
            if (conv == null)
            {
                conv = new GuestConversation();
                Store.conversations.Add(conv);
            }
            long now = ClaudeText.NowMs();
            Ask ask = new Ask
            {
                id = request.id,
                project = request.project,
                parent = conv.asks.Count > 0 ? conv.asks[conv.asks.Count - 1].id : "",
                prompt = request.prompt,
                images = (request.images ?? new List<string>()).Select(KeptPicture).ToList(),
                engine = "claude-code",
                status = "running",
                createdAt = now,
                updatedAt = now,
                title = conv.asks.Count == 0 && Store.conversations.Count(c => c.asks.Count > 0) == 0 ? FIRST_TITLE : "",
                model = string.IsNullOrEmpty(request.model) ? "Claude Code" : ClaudeModels.NameOf(request.model),
                device = "This computer",
            };
            conv.asks.Add(ask);
            // the setup's instructions are not the editor's state: they go as they are
            bool setup = ProjectSetup.IsSetupInstruction(request.editor);
            GuestClaude.Mode mode = !setup ? GuestClaude.Mode.QUESTIONS : request.editor.StartsWith(ProjectSetup.APPLY_MARKER) ? GuestClaude.Mode.SETUP_APPLY : GuestClaude.Mode.SETUP_PROPOSE;
            string asked = string.IsNullOrEmpty(request.editor) ? request.prompt
                : setup ? request.prompt + "\n\n" + request.editor
                : request.prompt + "\n\n[The Unity editor when this was sent]\n" + request.editor;
            // the files sent with it, kept in the Library: Claude Code reads them (pictures too) from their path
            List<string> files = ask.images.Select(src => (src, path: DashboardClient.LocalPath(src))).Where(f => f.path != null && System.IO.File.Exists(f.path))
                .Select(f => $"- {f.path} ({SentFile.Parse(f.src)?.name ?? System.IO.Path.GetFileName(f.path)})").ToList();
            if (files.Count > 0)
            {
                asked += "\n\n[Files sent with this question, on this computer: read them]\n" + string.Join("\n", files);
            }
            try
            {
                Runs.Add(GuestClaude.Start(ask.id, asked, conv.session, mode, request.model, request.effort));
            }
            catch (Exception e)
            {
                ask.status = "error";
                ask.blocks.Add(new AskBlock { kind = "note", text = "Claude Code could not be started: " + e.Message });
            }
            Save();
            return (new SendReply { id = ask.id, engine = "claude-code", awake = true });
        }

        private static void Cancel(string id)
        {
            GuestClaude.Run run = Runs.FirstOrDefault(r => r.AskId == id);
            Ask ask = FindAsk(id);
            if (run != null)
            {
                GuestClaude.Stop(run);
                run.Clean();
                Runs.Remove(run);
            }
            if (ask != null && ask.IsWorking)
            {
                ask.status = "cancelled";
                ask.updatedAt = ClaudeText.NowMs();
                KeepUnread(ask);
                s_dirty = true;
            }
        }

        private static void Rename(string id, string title)
        {
            GuestConversation conv = ConversationOf(id);
            if (conv != null && conv.asks.Count > 0)
            {
                conv.asks[0].title = title ?? "";
                conv.asks[0].updatedAt = ClaudeText.NowMs();
                Save();
            }
        }

        private static void Pin(GuestConversation conv, GuestPinBody body)
        {
            conv.pins.RemoveAll(p => p.id == body.id && p.side == body.side);
            Ask ask = conv.asks.FirstOrDefault(a => a.id == body.id);
            if (body.on && ask != null)
            {
                string text = body.side == "q" ? ask.prompt : string.Join(" ", ask.blocks.Where(b => b.kind == "text").Select(b => b.text));
                conv.pins.Add(new PinInfo { id = body.id, side = body.side, at = ClaudeText.NowMs(), text = text.Length > 80 ? text.Substring(0, 80) : text });
            }
            Save();
        }

        /// <summary>The conversation taken out of the row (the dashboard's Hide)</summary>
        public static void Hide(string id)
        {
            GuestConversation conv = ConversationOf(id);
            if (conv != null)
            {
                conv.hidden = true;
                Save();
            }
        }

        private static ProjectInfo Project()
        {
            string key = ProjectKey.Current;
            string name = key.Contains("/") ? key.Substring(key.LastIndexOf('/') + 1) : Application.productName;
            return (new ProjectInfo { id = key, key = key, name = name, color = "#d97757", logo = "", home = false });
        }

        private static List<Machine> Machines()
        {
            return (new List<Machine> { new Machine { id = "this-computer", name = "This computer", awake = true, busy = Runs.Count > 0 } });
        }

        #endregion

        /// <summary>Claude Code's session of a local conversation (for `claude --resume`), or null</summary>
        public static string SessionOf(string root)
        {
            string session = ConversationOf(root)?.session;
            return (string.IsNullOrEmpty(session) ? null : session);
        }

        private static GuestConversation ConversationOf(string askId)
        {
            return (Store.conversations.FirstOrDefault(c => c.asks.Any(a => a.id == askId)));
        }

        private static Ask FindAsk(string id)
        {
            return (Store.conversations.SelectMany(c => c.asks).FirstOrDefault(a => a.id == id));
        }
    }
}
