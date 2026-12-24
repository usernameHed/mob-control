using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The agents a question started, under its answer: one line with how many work and how many are done; opened, the list
    /// by state; an agent opened, what it was asked and its last steps, read again every two seconds while it works.
    /// </summary>
    public class AgentsPanel : VisualElement
    {
        private static readonly (string state, string name)[] GROUPS = { ("run", "Working"), ("wait", "Waiting"), ("error", "Failed"), ("stopped", "Stopped"), ("done", "Done") };

        private readonly string _ask;
        private readonly Foldout _fold = new Foldout { value = false };
        private readonly VisualElement _bar = new VisualElement();
        private readonly VisualElement _done = new VisualElement();
        private readonly Dictionary<string, Foldout> _groups = new Dictionary<string, Foldout>();
        private readonly Dictionary<string, AgentRow> _rows = new Dictionary<string, AgentRow>();
        private long _at;
        private bool _running, _reading, _readEnd;

        public AgentsPanel(Ask ask)
        {
            _ask = ask.id;
            AddToClassList("agents");
            _fold.AddToClassList("agents-fold");
            _bar.AddToClassList("agents-bar");
            _done.AddToClassList("agents-bar-done");
            _bar.Add(_done);
            Add(_fold);
            Add(_bar);
            foreach ((string state, string name) in GROUPS)
            {
                Foldout group = new Foldout { value = state == "run" || state == "wait" };
                group.AddToClassList("agents-group");
                group.style.display = DisplayStyle.None;
                _groups[state] = group;
                _fold.Add(group);
            }
            _fold.RegisterValueChangedCallback(e => { if (e.target == _fold && e.newValue) _ = Read(); });
            schedule.Execute(() => { if (_fold.value && (_running || !_readEnd)) _ = Read(); }).Every(3000);
            Show(ask);
        }

        /// <summary>The line and its bar, from the question as last read</summary>
        public void Show(Ask ask)
        {
            _running = ask.IsWorking;
            if (_running)
            {
                _readEnd = false;
            }
            bool busy = _running && ask.agents.run + ask.agents.wait > 0;
            _fold.text = ask.agents.Line(_running);
            _fold.tooltip = busy && ask.agents.answered ? "Claude goes on by itself when they end" : "";
            _bar.style.display = busy && ask.agents.total > 1 ? DisplayStyle.Flex : DisplayStyle.None;
            _done.style.width = Length.Percent(100f * ask.agents.done / Mathf.Max(1, ask.agents.total));
        }

        private async Task Read()
        {
            if (_reading)
            {
                return;
            }
            _reading = true;
            bool running = _running;
            try
            {
                AgentsReply reply = await DashboardClient.Agents(_ask, _at);
                if (reply.agents != null && reply.agents.Count > 0)
                {
                    _at = reply.at;
                    Fill(reply.agents);
                }
                if (!running)
                {
                    Settle();
                    _readEnd = true;
                }
            }
            catch (Exception)
            {
                // offline: read again at the next turn
            }
            finally
            {
                _reading = false;
            }
        }

        private void Fill(List<AskAgent> agents)
        {
            for (int i = 0; i < agents.Count; i++)
            {
                AskAgent agent = agents[i];
                string key = i + "|" + agent.text;
                if (!_rows.TryGetValue(key, out AgentRow row))
                {
                    row = new AgentRow(_ask);
                    _rows[key] = row;
                }
                row.Show(agent);
                Place(row, agent.state);
            }
            Count();
        }

        /// <summary>The run ended: what still showed as working stopped with it</summary>
        private void Settle()
        {
            foreach (AgentRow row in _rows.Values.Where(r => r.State == "run" || r.State == "wait"))
            {
                row.State = "stopped";
                Place(row, "stopped");
            }
            Count();
        }

        private void Place(AgentRow row, string state)
        {
            Foldout group = _groups.TryGetValue(state ?? "", out Foldout g) ? g : _groups["stopped"];
            if (row.parent != group.contentContainer)
            {
                group.Add(row); // moves it, opened or not
            }
        }

        private void Count()
        {
            foreach ((string state, string name) in GROUPS)
            {
                int n = _groups[state].contentContainer.childCount;
                _groups[state].text = $"{name} {n}";
                _groups[state].style.display = n > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }
    }

    /// <summary>One agent: its name, its steps and time, what it does now; opened, what it was asked and its last steps</summary>
    public class AgentRow : VisualElement
    {
        private readonly string _ask;
        private readonly Foldout _fold = new Foldout { value = false };
        private readonly Label _now = new Label();
        private readonly Label _name = new Label();
        private readonly Label _facts = new Label();
        private readonly VisualElement _head = new VisualElement();
        private readonly ScrollView _log = new ScrollView(ScrollViewMode.Vertical);
        private AskAgent _agent = new AskAgent();
        private long _at = -1;
        private int _reads;
        private bool _reading;

        public string State { get { return (_agent.state); } set { _agent.state = value; } }

        public AgentRow(string ask)
        {
            _ask = ask;
            AddToClassList("agent");
            _head.AddToClassList("agent-head");
            _name.AddToClassList("agent-name");
            _facts.AddToClassList("agent-facts");
            _now.AddToClassList("agent-now");
            _log.AddToClassList("agent-log");
            _head.Add(_name);
            _head.Add(_facts);
            _fold.AddToClassList("agent-fold");
            _fold.Q<Toggle>()?.Add(_head);
            _fold.Add(_log);
            Add(_fold);
            Add(_now);
            _fold.RegisterValueChangedCallback(e =>
            {
                if (e.target != _fold)
                {
                    return;
                }
                ShowNow();
                if (e.newValue)
                {
                    _reads = 0;
                    _ = Read();
                }
            });
            // one that is over is read a few times: its computer sends its steps again, then they no longer change
            schedule.Execute(() => { if (_fold.value && (State == "run" || _reads < 5)) _ = Read(); }).Every(2000);
            schedule.Execute(Facts).Every(1000);
        }

        public void Show(AskAgent agent)
        {
            _agent = agent;
            _name.text = agent.text;
            _name.tooltip = agent.text;
            _now.text = (agent.now ?? "").Replace("**", "").Replace("`", "");
            _now.tooltip = agent.now;
            ShowNow();
            _fold.SetEnabled(!string.IsNullOrEmpty(agent.id)); // it waits for its turn: nothing to show yet
            Facts();
        }

        /// <summary>What it does now, while closed: opened, its last steps say it</summary>
        private void ShowNow() { _now.style.display = string.IsNullOrEmpty(_agent.now) || _fold.value ? DisplayStyle.None : DisplayStyle.Flex; }

        private void Facts()
        {
            long took = State == "run" ? ClaudeText.NowMs() - _agent.at : _agent.end > 0 ? _agent.end - _agent.at : 0;
            string steps = _agent.steps > 0 ? $"{_agent.steps} step{(_agent.steps > 1 ? "s" : "")}" : null;
            string said = string.Join(", ", new[] { steps, took >= 1000 ? Took(took) : null }.Where(s => s != null));
            if (_facts.text != said)
            {
                _facts.text = said;
            }
        }

        /// <summary>"12 s", "4 min", "1 h 05"</summary>
        public static string Took(long ms)
        {
            long s = ms / 1000, m = s / 60;
            return (s < 60 ? $"{s} s" : m < 60 ? $"{m} min" : $"{m / 60} h {m % 60:00}");
        }

        private async Task Read()
        {
            if (_reading || string.IsNullOrEmpty(_agent.id))
            {
                return;
            }
            _reading = true;
            try
            {
                AgentLog log = await DashboardClient.AgentSteps(_ask, _agent.id);
                _reads++;
                if (log.at > 0 && log.at != _at)
                {
                    _at = log.at;
                    Draw(log);
                }
                else if (_at < 0)
                {
                    _log.Clear();
                    _log.Add(MarkdownView.Text(_reads < 7 ? "Reading its steps..." : "No steps yet: its computer may be asleep.", "note", rich: false));
                }
            }
            catch (Exception)
            {
                // offline: read again at the next turn
            }
            finally
            {
                _reading = false;
            }
        }

        private void Draw(AgentLog log)
        {
            bool atEnd = _log.verticalScroller.value >= _log.verticalScroller.highValue - 40;
            _log.Clear();
            if (!string.IsNullOrEmpty(log.asked))
            {
                _log.Add(Folded("What it was asked", log.asked));
            }
            foreach (AskBlock b in log.blocks)
            {
                _log.Add(b.kind == "thinking" ? Folded(ClaudeText.Short("Thinking: " + b.text.Trim().Split('\n').Last(), 110), b.text)
                    : b.kind == "tool" ? MarkdownView.Text("›_  " + b.text, "tool", rich: false)
                    : b.kind == "note" ? MarkdownView.Text(b.text, "note", rich: false)
                    : MarkdownView.Render(b.text));
            }
            if (atEnd)
            {
                // once laid out: the newest step at the bottom, unless he scrolled up to read
                _log.schedule.Execute(() => _log.verticalScroller.value = _log.verticalScroller.highValue).ExecuteLater(50);
            }
        }

        private static Foldout Folded(string title, string text)
        {
            Foldout fold = new Foldout { text = title, value = false };
            fold.AddToClassList("think");
            fold.Add(MarkdownView.Text(text, "think-text", rich: false));
            return (fold);
        }
    }
}
