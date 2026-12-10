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

    /// <summary>A sub-agent ("agent") or background command ("command") Claude Code runs beside the answer, by the
    /// description Claude gave it (the dashboard's AskTask)</summary>
    [Serializable]
    public class AskTask
    {
        public string kind;
        public string text;
        public string id; // Claude Code's task id (the guest mode's own runs only)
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

        /// <summary>"3 agents and 1 command running: Fix tower, ..."; empty when none</summary>
        public string TasksLine
        {
            get
            {
                if (!IsWorking || tasks == null || tasks.Count == 0)
                {
                    return ("");
                }
                int agents = tasks.Count(t => t.kind == "agent"), commands = tasks.Count - agents;
                string said = string.Join(" and ", new[] { Count(agents, "agent"), Count(commands, "command") }.Where(c => c != null));
                return ($"{said} running: {string.Join(", ", tasks.Select(t => t.text))}");
            }
        }

        private static string Count(int n, string what) { return (n == 0 ? null : $"{n} {what}{(n > 1 ? "s" : "")}"); }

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

    /// <summary>The models the dashboard offers (shared/ask.ts ASK_MODELS), same ids and order</summary>
    public static class ClaudeModels
    {
        public static readonly string[] Ids = { "claude-fable-5-1", "claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5" };
        public static readonly string[] Names = { "Fable 5.1", "Opus 5.5", "Sonnet 5.5", "Haiku 5.5" };
        public static readonly string[] Efforts = { "low", "medium", "high" };
        // what each is good for and its price per million tokens in / out (dashboard shared/ask.ts ASK_MODELS)
        public static readonly string[] About =
        {
            "The most capable: the hardest reasoning and long, autonomous work. The slowest; uses the plan 2.5 times faster than Opus ($10 / $50).",
            "Strong all-rounder, the default: coding, planning, most work. ($4 / $20)",
            "Fast and capable for everyday coding and edits; half the cost of Opus ($2 / $10).",
            "The quickest and lightest, for small questions and quick fixes; 40 times cheaper than Opus ($0.10 / $0.50).",
        };
        public const string DefaultModel = "claude-opus-5-5";
        public const string DefaultEffort = "medium";

        public static string NameOf(string id)
        {
            int i = Array.IndexOf(Ids, string.IsNullOrEmpty(id) ? DefaultModel : id);
            return (i >= 0 ? Names[i] : id);
        }
    }
}
