using System;
using System.Collections.Generic;

namespace UnityEssentials.Claude
{
    // The guest mode's own shapes: what is kept on disk for a guest's conversations, and the few fields read from Claude
    // Code's `--output-format stream-json` lines (JsonUtility ignores every other field).

    /// <summary>A guest conversation: its questions in order (the first is the root), Claude Code's session to resume,
    /// the message kept for when Claude is done, the pinned messages</summary>
    [Serializable]
    public class GuestConversation
    {
        public string session = "";
        public bool hidden;
        public KeptNext next = new KeptNext();
        public List<PinInfo> pins = new List<PinInfo>();
        public List<Ask> asks = new List<Ask>();
    }

    /// <summary>Everything a guest's chat keeps, one file in the project's Library (never in git)</summary>
    [Serializable]
    public class GuestFile
    {
        public List<GuestConversation> conversations = new List<GuestConversation>();
        public List<GuestRun> runs = new List<GuestRun>(); // answers still being written, read on after a script reload
    }

    /// <summary>An answer Claude Code is still writing: which question, its shell, how far its file was read</summary>
    [Serializable]
    public class GuestRun
    {
        public string askId;
        public int pid;
        public long offset;
    }

    /// <summary>One line of Claude Code's stream-json output: the session, an answer's blocks, or the final result</summary>
    [Serializable]
    public class CliLine
    {
        public string type;       // system, assistant, user, result, rate_limit_event
        public string subtype;
        public string session_id;
        public string model;      // on the system "init" line
        public string result;     // on the "result" line: the answer's text, or the error
        public bool is_error;
        public CliMessage message;
        public string parent_tool_use_id; // set on a sub-agent's own messages: its work, not the answer
        // Claude Code's task lines (system "task_started", "task_notification", "task_updated", "background_tasks_changed"):
        // the sub-agents and background commands running beside the answer
        public string task_id;
        public string task_type;   // local_agent, local_bash...
        public string description;
        public string subagent_type;
        public string workflow_name;
        public bool owned_by_subagent; // a command an agent runs: that agent's own step
        public CliUsage usage;         // on "task_progress"
        public List<CliWorkflowAgent> workflow_progress = new List<CliWorkflowAgent>(); // a workflow's agents, all of them, when one changes
        public List<CliToolCalls> workflow_agent_tool_calls = new List<CliToolCalls>(); // between two changes: their counts of tools
        public string status;      // on "task_notification": completed, failed, killed, stopped
        public CliTaskPatch patch; // on "task_updated"
        public List<CliTask> tasks = new List<CliTask>(); // on "background_tasks_changed": every background task still running
    }

    [Serializable]
    public class CliTask
    {
        public string task_id;
        public string task_type;
        public string description;
        public string subagent_type;
    }

    [Serializable]
    public class CliUsage
    {
        public int tool_uses;
    }

    /// <summary>One agent of a workflow (type "workflow_agent"; the phases have a line of their own)</summary>
    [Serializable]
    public class CliWorkflowAgent
    {
        public string type;
        public int index;
        public string label;
        public string phaseTitle;
        public string agentId;
        public string state;    // start, progress, done, error
        public long startedAt;  // 0 while it waits for its turn
        public long queuedAt;
        public long durationMs;
        public int toolCalls;
        public bool cached;     // done in an earlier run of the same workflow
        public string resultPreview;
    }

    [Serializable]
    public class CliToolCalls
    {
        public int index;
        public int toolCalls;
    }

    [Serializable]
    public class CliTaskPatch
    {
        public string status;
    }

    /// <summary>A message Claude Code read, said back (--replay-user-messages): a question or a message sent while it
    /// worked. Read only from the lines marked "isReplay" (a tool's result has a list there, not words)</summary>
    [Serializable]
    public class CliReplay
    {
        public string type;
        public CliReplayMessage message;
    }

    [Serializable]
    public class CliReplayMessage
    {
        public string content;
    }

    /// <summary>POST /api/asks/:id/add body: a message for Claude while it works</summary>
    [Serializable]
    public class GuestAddBody
    {
        public string id;
        public string text;
        public List<string> pics = new List<string>();
    }

    /// <summary>An assistant message: its blocks, in order</summary>
    [Serializable]
    public class CliMessage
    {
        public List<CliBlock> content = new List<CliBlock>();
    }

    /// <summary>One block of an assistant message: thinking, text or a tool call</summary>
    [Serializable]
    public class CliBlock
    {
        public string type;     // thinking, text, tool_use
        public string text;
        public string thinking;
        public string name;
        public CliInput input;
    }

    /// <summary>The fields of a tool call worth showing in one line</summary>
    [Serializable]
    public class CliInput
    {
        public string file_path;
        public string pattern;
        public string path;
        public string command;
        public string description;
    }

    /// <summary>PATCH /api/asks/:root body</summary>
    [Serializable]
    public class GuestTitleBody
    {
        public string title;
    }

    /// <summary>PUT /api/asks/:root/pins body</summary>
    [Serializable]
    public class GuestPinBody
    {
        public string id;
        public string side;
        public bool on;
    }
}
