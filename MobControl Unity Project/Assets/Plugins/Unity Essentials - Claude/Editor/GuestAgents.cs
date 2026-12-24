using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The agents of an answer given on this computer: followed from Claude Code's task lines (a sub-agent by its task; a
    /// workflow's agents all together, at each change of one), and what one of them does, read from the transcript Claude
    /// Code writes for it in the user's own .claude folder.
    /// </summary>
    internal static class GuestAgents
    {
        private const int TAIL = 300_000, NOW_TAIL = 80_000, HEAD = 200_000; // bytes read of a transcript
        private const int SHOWN = 100;                                      // its last steps
        private static readonly Dictionary<string, string> Files = new Dictionary<string, string>();

        #region following them

        public static void Read(Ask ask, CliLine cli)
        {
            ask.agentList ??= new List<AskAgent>();
            List<AskAgent> all = ask.agentList;
            long now = ClaudeText.NowMs();
            if (cli.subtype == "task_started" && cli.task_type == "local_workflow")
            {
                // the same workflow started again (resumed) in this answer: its new list replaces the old one
                all.RemoveAll(a => !string.IsNullOrEmpty(a.flow) && a.flow == cli.workflow_name);
            }
            else if (cli.subtype == "task_started" && (cli.task_type == "local_agent" || !string.IsNullOrEmpty(cli.subagent_type)))
            {
                all.Add(new AskAgent { key = cli.task_id, id = cli.task_id, text = string.IsNullOrEmpty(cli.description) ? "Agent" : cli.description, state = "run", at = now });
            }
            else if (cli.subtype == "task_progress")
            {
                AskAgent one = all.Find(a => a.key == cli.task_id);
                if (one != null && cli.usage != null && cli.usage.tool_uses > 0)
                {
                    one.steps = cli.usage.tool_uses;
                }
                foreach (CliWorkflowAgent p in (cli.workflow_progress ?? new List<CliWorkflowAgent>()).Where(p => p.type == "workflow_agent"))
                {
                    Follow(all, cli, p, now);
                }
                foreach (CliToolCalls c in cli.workflow_agent_tool_calls ?? new List<CliToolCalls>())
                {
                    AskAgent a = all.Find(x => x.key == cli.task_id + "/" + c.index);
                    if (a != null)
                    {
                        a.steps = c.toolCalls;
                    }
                }
            }
            string ended = Ended(cli.subtype == "task_notification" ? cli.status : cli.subtype == "task_updated" ? cli.patch?.status : null);
            if (ended != null)
            {
                foreach (AskAgent a in all.Where(a => a.state == "run" || a.state == "wait"))
                {
                    bool own = a.key == cli.task_id;
                    if (own || a.key.StartsWith(cli.task_id + "/"))
                    {
                        a.state = own ? ended : "stopped";
                        a.end = now;
                    }
                }
            }
            Sum(ask);
        }

        private static void Follow(List<AskAgent> all, CliLine cli, CliWorkflowAgent p, long now)
        {
            string key = cli.task_id + "/" + p.index;
            AskAgent a = all.Find(x => x.key == key);
            if (a == null)
            {
                a = new AskAgent { key = key, flow = cli.workflow_name };
                all.Add(a);
            }
            a.id = p.agentId ?? "";
            a.text = string.IsNullOrEmpty(p.label) ? "Agent " + p.index : p.label;
            a.group = p.phaseTitle;
            a.state = Ended(p.state) ?? (p.startedAt > 0 ? "run" : "wait");
            a.at = p.startedAt > 0 ? p.startedAt : p.queuedAt > 0 ? p.queuedAt : now;
            a.steps = Mathf.Max(a.steps, p.toolCalls);
            if (a.state != "run" && a.state != "wait")
            {
                a.end = a.end > 0 ? a.end : p.durationMs > 0 ? p.startedAt + p.durationMs : p.cached ? p.startedAt : now;
            }
            if (a.state == "done" && !string.IsNullOrEmpty(p.resultPreview))
            {
                a.now = Said(p.resultPreview);
            }
        }

        private static string Ended(string state)
        {
            switch (state)
            {
                case "completed": case "done": return ("done");
                case "failed": case "error": return ("error");
                case "killed": case "stopped": case "cancelled": return ("stopped");
                default: return (null);
            }
        }

        /// <summary>The answer ended: nothing of it still runs</summary>
        public static void Stop(Ask ask)
        {
            foreach (AskAgent a in (ask.agentList ?? new List<AskAgent>()).Where(a => a.state == "run" || a.state == "wait"))
            {
                a.state = "stopped";
                a.end = ClaudeText.NowMs();
            }
            Sum(ask);
        }

        /// <summary>How many of each state; `total` counts those still to come when the names count themselves ("area 3/14: ...")</summary>
        private static void Sum(Ask ask)
        {
            List<AskAgent> all = ask.agentList;
            if (all == null || all.Count == 0)
            {
                return;
            }
            Dictionary<string, int> series = new Dictionary<string, int>();
            int single = 0;
            foreach (AskAgent a in all)
            {
                Match m = Regex.Match(a.text ?? "", @"^(.*?)\s*(\d{1,4})/(\d{1,4})\b");
                if (m.Success && int.Parse(m.Groups[2].Value) <= int.Parse(m.Groups[3].Value))
                {
                    series[m.Groups[1].Value + "/" + m.Groups[3].Value] = int.Parse(m.Groups[3].Value);
                }
                else
                {
                    single++;
                }
            }
            int Of(string state) { return (all.Count(a => a.state == state)); }
            ask.agents = new AgentsSum
            {
                total = Mathf.Max(all.Count, single + series.Values.Sum()), wait = Of("wait"), run = Of("run"), done = Of("done"),
                error = Of("error"), stopped = Of("stopped"), answered = ask.agents != null && ask.agents.answered,
            };
        }

        /// <summary>The longest words of an agent's answer: its text, or the fullest field of an answer in JSON (cut short)</summary>
        private static string Said(string preview)
        {
            string said = !preview.StartsWith("{") ? preview
                : Regex.Matches(preview, "\"\\w+\":\\s*\"((?:[^\"\\\\]|\\\\.)*)").Cast<Match>().Select(m => m.Groups[1].Value.Replace("\\n", " ").Replace("\\\"", "\"")).OrderByDescending(s => s.Length).FirstOrDefault() ?? "";
            return (Line(said));
        }

        private static string Line(string s) { return (ClaudeText.Short(Regex.Replace(s ?? "", @"\s+", " ").Trim(), 200)); }

        #endregion

        #region what one of them does

        /// <summary>The list for the window, each working one with its last words or its last tool</summary>
        public static AgentsReply List(Ask ask, string session, Func<CliBlock, AskBlock> toBlock)
        {
            List<AskAgent> all = ask.agentList ?? new List<AskAgent>();
            foreach (AskAgent a in all.Where(a => a.state == "run" && !string.IsNullOrEmpty(a.id)).Take(20))
            {
                string file = FileOf(session, a.id);
                List<AskBlock> blocks = file == null ? null : Blocks(Part(file, NOW_TAIL, fromEnd: true), toBlock);
                AskBlock last = blocks?.LastOrDefault(b => b.kind == "text") ?? blocks?.LastOrDefault();
                if (last != null)
                {
                    a.now = Line(last.text);
                }
            }
            return (new AgentsReply { agents = all, at = ClaudeText.NowMs() });
        }

        public static AgentLog Log(string session, string agent, Func<CliBlock, AskBlock> toBlock)
        {
            string file = FileOf(session, agent);
            if (file == null)
            {
                return (new AgentLog());
            }
            string asked = "";
            foreach (string line in Part(file, HEAD, fromEnd: false).Split('\n').Where(l => l.Contains("\"role\":\"user\"")).Take(1))
            {
                try { asked = JsonUtility.FromJson<CliReplay>(line).message?.content ?? ""; } catch (Exception) { /* cut or not words */ }
            }
            asked = Regex.Replace(Regex.Replace(asked, @"^\[Workflow harness[\s\S]*?follows:\n", ""), @"^ {2}", "", RegexOptions.Multiline).Trim();
            List<AskBlock> blocks = Blocks(Part(file, TAIL, fromEnd: true), toBlock);
            return (new AgentLog { asked = asked.Length > 6000 ? asked.Substring(0, 6000) : asked, blocks = blocks.Skip(Mathf.Max(0, blocks.Count - SHOWN)).ToList(), at = new DateTimeOffset(File.GetLastWriteTimeUtc(file)).ToUnixTimeMilliseconds() });
        }

        private static List<AskBlock> Blocks(string text, Func<CliBlock, AskBlock> toBlock)
        {
            List<AskBlock> blocks = new List<AskBlock>();
            foreach (string line in text.Split('\n').Where(l => l.Contains("\"role\":\"assistant\"")))
            {
                try
                {
                    blocks.AddRange((JsonUtility.FromJson<CliLine>(line).message?.content ?? new List<CliBlock>()).Select(toBlock).Where(b => b != null));
                }
                catch (Exception) { /* a line cut or still being written */ }
            }
            return (blocks);
        }

        /// <summary>[config]/projects/[folder]/[session]/subagents[/workflows/[run]]/agent-[id].jsonl</summary>
        private static string FileOf(string session, string agent)
        {
            if (!Regex.IsMatch(session ?? "", @"^[\w-]{6,64}$") || !Regex.IsMatch(agent ?? "", @"^[\w-]{6,64}$"))
            {
                return (null);
            }
            string key = session + "/" + agent;
            if (Files.TryGetValue(key, out string known))
            {
                return (known);
            }
            string config = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            string projects = Path.Combine(string.IsNullOrEmpty(config) ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude") : config, "projects");
            if (!Directory.Exists(projects))
            {
                return (null);
            }
            foreach (string folder in Directory.GetDirectories(projects))
            {
                string subs = Path.Combine(folder, session, "subagents");
                if (!Directory.Exists(subs))
                {
                    continue;
                }
                string flows = Path.Combine(subs, "workflows"), name = "agent-" + agent + ".jsonl";
                string file = new[] { subs }.Concat(Directory.Exists(flows) ? Directory.GetDirectories(flows) : new string[0]).Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);
                if (file != null)
                {
                    Files[key] = file;
                    return (file);
                }
            }
            return (null);
        }

        /// <summary>The start or the end of a file being written, whole lines only</summary>
        private static string Part(string file, int size, bool fromEnd)
        {
            try
            {
                using (FileStream f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    long from = fromEnd ? Math.Max(0, f.Length - size) : 0;
                    f.Seek(from, SeekOrigin.Begin);
                    byte[] bytes = new byte[Math.Min(size, f.Length - from)];
                    int got = 0, n;
                    while (got < bytes.Length && (n = f.Read(bytes, got, bytes.Length - got)) > 0)
                    {
                        got += n;
                    }
                    string text = Encoding.UTF8.GetString(bytes, 0, got);
                    return (from > 0 ? text.Substring(text.IndexOf('\n') + 1) : text);
                }
            }
            catch (IOException)
            {
                return ("");
            }
        }

        #endregion
    }
}
