using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEssentials.Claude
{
    // The dashboard's shapes (dashboard repo, shared/ask.ts), as JsonUtility reads them: plain fields, no properties.
    // One Ask is one question and its answer; a conversation is a chain of them linked by `parent`.

    /// <summary>One part of an answer: thinking, text, a tool call, a note, or a message sent while Claude worked
    /// ("asked", where Claude read it; `id` is its id in <see cref="Ask.added"/>)</summary>
    [Serializable]
    public class AskBlock
    {
        public string kind; // thinking, text, tool, note, asked
        public string text;
        public string id;
    }

    /// <summary>A message sent to a run while Claude works: Claude Code reads it at its next step, answers and goes on</summary>
    [Serializable]
    public class AskAdded
    {
        public string id;
        public string text;
        public List<string> pics = new List<string>();
        public long at;
    }

    /// <summary>POST /api/asks/:id/add: whether the run took it (false: it ended, or it is not a computer's run)</summary>
    [Serializable]
    public class AddReply
    {
        public bool ok;
    }

    /// <summary>A sub-agent ("agent"), a workflow of many ("workflow") or a background command ("command") Claude Code runs beside the answer, by the
    /// description Claude gave it (the dashboard's AskTask)</summary>
    [Serializable]
    public class AskTask
    {
        public string kind;
        public string text;
        public string id; // Claude Code's task id (the guest mode's own runs only)

        /// <summary>"1 workflow, 3 agents and 1 command"</summary>
        public static string Counted(List<AskTask> tasks)
        {
            List<string> said = new[] { "workflow", "agent", "command" }.Select(k => (k, n: tasks.Count(t => t.kind == k))).Where(c => c.n > 0).Select(c => $"{c.n} {c.k}{(c.n > 1 ? "s" : "")}").ToList();
            return (said.Count < 2 ? string.Join("", said) : string.Join(", ", said.Take(said.Count - 1)) + " and " + said[said.Count - 1]);
        }
    }

    /// <summary>One agent of an answer, those of its workflows too: its name, its state (wait, run, done, error, stopped),
    /// what it does now or what it answered</summary>
    [Serializable]
    public class AskAgent
    {
        public string id;    // its transcript's name; empty while it waits for its turn
        public string text;
        public string group;
        public string state;
        public long at;
        public long end;
        public int steps;
        public string now;
        public string key;   // Claude Code's task, and its workflow (the guest mode's own answers only)
        public string flow;
    }

    /// <summary>How many agents an answer started, by state; `answered`: Claude gave its answer and waits for them</summary>
    [Serializable]
    public class AgentsSum
    {
        public int total;
        public int wait;
        public int run;
        public int done;
        public int error;
        public int stopped;
        public bool answered;

        /// <summary>"10 agents working, 78 of 163 done"; once over: "163 agents, 160 done, 3 stopped"</summary>
        public string Line(bool running)
        {
            string failed = error > 0 ? $", {error} failed" : "";
            if (running && run + wait > 0)
            {
                return ((run > 0 ? Many(run) + " working" : Many(wait) + " waiting") + (total > run ? $", {done} of {total} done" : "") + failed);
            }
            int ended = stopped + run + wait, known = done + error + ended;
            return (done == known ? Many(known) + " done" : $"{Many(known)}, {done} done{failed}{(ended > 0 ? $", {ended} stopped" : "")}");
        }

        private static string Many(int n) { return ($"{n} agent{(n > 1 ? "s" : "")}"); }
    }

    /// <summary>GET /api/asks/:id/agents: the list, empty when nothing changed since the last read</summary>
    [Serializable]
    public class AgentsReply
    {
        public List<AskAgent> agents = new List<AskAgent>();
        public long at;
    }

    /// <summary>GET /api/asks/:id/agents/:agent: what an agent was asked and its last steps</summary>
    [Serializable]
    public class AgentLog
    {
        public string asked;
        public List<AskBlock> blocks = new List<AskBlock>();
        public long at;
    }

    /// <summary>How much of the model's context window the conversation uses</summary>
    [Serializable]
    public class AskContext
    {
        public int used;
        public int limit;
    }

    /// <summary>One question and its answer; a conversation is a chain of them linked by `parent`</summary>
    [Serializable]
    public class Ask
    {
        public string id;
        public string project;
        public string parent;
        public string prompt;
        public string engine;
        public string status; // queued, running, done, error, cancelled
        public List<AskBlock> blocks = new List<AskBlock>();
        public long createdAt;
        public long updatedAt;
        public List<string> images = new List<string>();
        public string title;
        public string model;
        public string effort;
        public string device;
        public AskContext context;
        public List<AskAdded> added = new List<AskAdded>(); // messages sent while it ran
        public List<AskTask> tasks = new List<AskTask>(); // sub-agents and background commands running beside it now
        public AgentsSum agents = new AgentsSum(); // how many agents it started, by state
        public List<AskAgent> agentList = new List<AskAgent>(); // the agents themselves (the guest mode's own answers only)

        public bool HasAgents { get { return (agents != null && agents.total > 0); } }

        /// <summary>Claude is at work itself: not only its agents, its answer given</summary>
        public bool IsWriting { get { return (status == "running" && !(HasAgents && agents.answered)); } }

        /// <summary>"1 command running: Build": what runs beside it but the agents, which have their own list; empty when none</summary>
        public string TasksLine
        {
            get
            {
                List<AskTask> shown = IsWorking && tasks != null ? tasks.Where(t => !HasAgents || t.kind == "command").ToList() : new List<AskTask>();
                return (shown.Count == 0 ? "" : $"{AskTask.Counted(shown)} running: {string.Join(", ", shown.Select(t => t.text))}");
            }
        }

        public bool IsWorking { get { return (status == "queued" || status == "running"); } }

        /// <summary>Claude reads a message now, while it works: a computer's run going on (the cloud's answer, or a
        /// question still waiting, keeps it for when Claude is done)</summary>
        public bool TakesMessages { get { return (status == "running" && engine != "api" && updatedAt != 0); } }

        /// <summary>The messages sent while it works that Claude has not read yet</summary>
        public List<AskAdded> Unread
        {
            get { return ((added ?? new List<AskAdded>()).Where(m => !(blocks ?? new List<AskBlock>()).Any(b => b.kind == "asked" && b.id == m.id)).ToList()); }
        }
    }

    /// <summary>A computer that can answer: its name, whether it is awake and busy</summary>
    [Serializable]
    public class Machine
    {
        public string id;
        public string name;
        public bool awake;
        public bool busy;
    }

    /// <summary>GET /api/asks?project=: the project's conversations (their first questions) and the one to open</summary>
    [Serializable]
    public class AsksList
    {
        public List<Ask> asks = new List<Ask>();
        public List<Ask> roots = new List<Ask>();
        public List<string> working = new List<string>(); // the conversations Claude works in now, by their first question
        public string latest;
        public bool awake;
        public bool api; // the cloud (Anthropic's API) can answer when every computer is off
        public List<Machine> machines = new List<Machine>();
    }

    /// <summary>GET /api/asks/:id?thread: a conversation's first question and every follow-up, oldest first</summary>
    [Serializable]
    public class ThreadReply
    {
        public Ask ask;
        public List<Ask> after = new List<Ask>();
        public string root; // set when the id asked for was not the conversation's first question
        public KeptNext next;
        public List<PinInfo> pins = new List<PinInfo>();
        public bool awake;
        public List<Machine> machines = new List<Machine>();
    }

    /// <summary>POST /api/asks: a new question, with its pictures, model, effort and the editor's state</summary>
    [Serializable]
    public class SendRequest
    {
        public string id;
        public string prompt;
        public string project;
        public string parent;
        public List<string> images = new List<string>();
        public string machine = ""; // empty: the first computer awake, as the dashboard's Auto
        public string model;
        public string effort;
        public string title;
        public string via = "computer/unity-editor";
        public string editor = ""; // the editor's state (EditorContext): Claude reads it, the chat does not show it
    }

    /// <summary>The message kept for when Claude is done in a conversation, seen from every device (worker/ask.ts ask_next).
    /// JsonUtility makes an empty one where the server says null.</summary>
    [Serializable]
    public class KeptNext
    {
        public string text = "";
        public List<string> pics = new List<string>();
        public long at;

        public bool IsEmpty { get { return (string.IsNullOrEmpty(text) && (pics == null || pics.Count == 0)); } }
    }

    /// <summary>A message pinned in a conversation (worker/ask.ts pinsOf): a question ("q") or its answer ("a"), with its
    /// first words, so the pinned bar shows one not loaded yet</summary>
    [Serializable]
    public class PinInfo
    {
        public string id;
        public string side;
        public long at;
        public string text;
    }

    /// <summary>PUT /api/asks/:root/pins: the conversation's pins after the change</summary>
    [Serializable]
    public class PinsReply
    {
        public List<PinInfo> pins = new List<PinInfo>();
    }

    /// <summary>DELETE /api/asks/:root/next: the kept message, taken once</summary>
    [Serializable]
    public class TakeNextReply
    {
        public KeptNext next;
        public bool busy; // a question of the conversation still runs: not sent yet
    }

    /// <summary>A project Claude works in (worker/ask.ts projects): `key` is what /api/asks takes, empty for the
    /// dashboard's own</summary>
    [Serializable]
    public class ProjectInfo
    {
        public string id;
        public string key;
        public string name;
        public string color;
        public string logo; // a link or a small data URL; empty: the initials on its colour
        public bool home;
    }

    /// <summary>GET /api/asks/projects: every project Claude works in</summary>
    [Serializable]
    public class ProjectsReply
    {
        public List<ProjectInfo> projects = new List<ProjectInfo>();
    }

    /// <summary>POST /api/asks: the new question's id and who will answer it</summary>
    [Serializable]
    public class SendReply
    {
        public string id;
        public string engine;
        public bool awake;
    }

    /// <summary>The words of a recording (click to talk, ClaudeTalk), or why not: from Apple's speech recognition on a Mac
    /// (AppleSpeech), or the dashboard</summary>
    [Serializable]
    public class Heard
    {
        public string text;
        public string lang;
        public string error;
    }

#if !UNITYESSENTIALS_CLAUDE_STORE
    /// <summary>POST /api/upload: where the dashboard keeps the file</summary>
    [Serializable]
    public class UploadReply
    {
        public string url;
        public string id; // a big file's first piece: the file the next pieces join
    }

    /// <summary>The helper's one-time sign-in code</summary>
    [Serializable]
    public class CodeReply
    {
        public string code;
    }

    /// <summary>POST /auth/app-code: a one-time code traded for a session</summary>
    [Serializable]
    public class CodeRequest
    {
        public string code;
    }
#endif

    /// <summary>One of the plan's usage windows, as a computer's Claude Code last reported it (worker plan_limits)</summary>
    public class PlanWindow
    {
        public string key;          // seven_day, seven_day_opus, five_hour...
        public float utilization;   // 0 to 1
        public long resetsAt;       // seconds
    }

    /// <summary>One Claude the dashboard offers: its id for Claude Code, its name, and what it is good for</summary>
    [Serializable]
    public class ClaudeModel
    {
        public string id;
        public string name;
        public string about;
    }

    /// <summary>GET /api/asks/models: the list, the efforts and the defaults (dashboard shared/ask.ts)</summary>
    [Serializable]
    public class ClaudeModelsReply
    {
        public ClaudeModel[] models;
        public string[] efforts;
        public string defaultModel;
        public string defaultEffort;
    }

    /// <summary>
    /// The models the dashboard offers (shared/ask.ts ASK_MODELS), same ids and order. The list below is the one known when
    /// this file was written; the dashboard's current one is read once per editor session (<see cref="Refresh"/>) and kept
    /// in EditorPrefs, so a new Claude shows here the day the dashboard has it, without a new copy of the plugin.
    /// </summary>
    public static class ClaudeModels
    {
        private const string PREF = "UnityEssentials.Claude.Models"; // the dashboard's last list, as JSON
        private static readonly ClaudeModelsReply BuiltIn = new ClaudeModelsReply
        {
            models = new[]
            {
                new ClaudeModel { id = "claude-opus-5-6", name = "Opus 5.6", about = "The default and the best on most work: coding, planning, professional tasks. Start here ($4 / $20)." },
                new ClaudeModel { id = "claude-fable-5-2", name = "Fable 5.2", about = "For very long, autonomous work and the hardest reasoning, or when Opus on high falls short; uses the plan about twice as fast as Opus ($8 / $40)." },
                new ClaudeModel { id = "claude-sonnet-5-6", name = "Sonnet 5.6", about = "Fast and capable for everyday coding and edits; half the cost of Opus ($2 / $10)." },
                new ClaudeModel { id = "claude-haiku-5-5", name = "Haiku 5.5", about = "The quickest and lightest, for small questions and quick fixes; 40 times cheaper than Opus ($0.10 / $0.50)." },
            },
            efforts = new[] { "low", "medium", "high" },
            defaultModel = "claude-opus-5-6",
            defaultEffort = "medium",
        };
        private static ClaudeModelsReply s_list;
        private static bool s_refreshed;

        private static ClaudeModelsReply List
        {
            get
            {
                if (s_list == null)
                {
                    s_list = Valid(Read(UnityEditor.EditorPrefs.GetString(PREF, ""))) ?? BuiltIn;
                }
                return (s_list);
            }
        }

        public static string[] Ids { get { return (List.models.Select(m => m.id).ToArray()); } }
        public static string[] Names { get { return (List.models.Select(m => m.name).ToArray()); } }
        public static string[] Efforts { get { return (List.efforts); } }
        /// <summary>What each is good for and its price per million tokens in / out (dashboard shared/ask.ts ASK_MODELS)</summary>
        public static string[] About { get { return (List.models.Select(m => m.about).ToArray()); } }
        public static string DefaultModel { get { return (List.defaultModel); } }
        public static string DefaultEffort { get { return (List.defaultEffort); } }

        public static string NameOf(string id)
        {
            ClaudeModel m = List.models.FirstOrDefault(x => x.id == Current(id));
            return (m != null ? m.name : id);
        }

        /// <summary>The id as the list has it now: an older one of the same family (claude-opus-5-5 kept from before the
        /// list changed) becomes the current one (claude-opus-5-6); unknown or empty: the default</summary>
        public static string Current(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return (DefaultModel);
            }
            if (List.models.Any(m => m.id == id))
            {
                return (id);
            }
            int digit = id.IndexOfAny("0123456789".ToCharArray());
            string family = digit > 0 ? id.Substring(0, digit) : null; // "claude-opus-"
            ClaudeModel same = family != null ? List.models.FirstOrDefault(m => m.id.StartsWith(family, StringComparison.Ordinal)) : null;
            return (same != null ? same.id : DefaultModel);
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>The dashboard's current list, once per editor session when signed in to it; quietly keeps the last one
        /// known when it cannot be reached</summary>
        public static async System.Threading.Tasks.Task Refresh()
        {
            if (s_refreshed || !DashboardClient.SignedIn || GuestChat.Active)
            {
                return;
            }
            s_refreshed = true;
            try
            {
                string json = await DashboardClient.GetModelsJson();
                if (Valid(Read(json)) != null)
                {
                    UnityEditor.EditorPrefs.SetString(PREF, json);
                    s_list = null; // read again from the new copy
                }
            }
            catch (Exception)
            {
                s_refreshed = false; // tried again at the next window
            }
        }
#endif

        private static ClaudeModelsReply Read(string json)
        {
            if (string.IsNullOrEmpty(json))
            {
                return (null);
            }
            try
            {
                return (UnityEngine.JsonUtility.FromJson<ClaudeModelsReply>(json));
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>A list worth keeping: at least one model with an id and a name, efforts, and defaults it contains</summary>
        private static ClaudeModelsReply Valid(ClaudeModelsReply r)
        {
            if (r?.models == null || r.models.Length == 0 || r.efforts == null || r.efforts.Length == 0
                || r.models.Any(m => string.IsNullOrEmpty(m?.id) || string.IsNullOrEmpty(m.name))
                || !r.models.Any(m => m.id == r.defaultModel) || Array.IndexOf(r.efforts, r.defaultEffort) < 0)
            {
                return (null);
            }
            foreach (ClaudeModel m in r.models)
            {
                m.about = m.about ?? "";
            }
            return (r);
        }
    }
}
