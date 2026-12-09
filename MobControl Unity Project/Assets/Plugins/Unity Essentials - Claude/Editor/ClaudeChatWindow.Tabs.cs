// The project chip and the conversations' tabs: switch, order, select, rename, close.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    public partial class ClaudeChatWindow
    {
        private void RenderProjectChip()
        {
            if (_projectSlot == null)
            {
                return;
            }
            _projectSlot.Clear();
            ProjectInfo shown = _projects?.FirstOrDefault(p => p.key == _project);
#if !UNITYESSENTIALS_CLAUDE_STORE
            string fallback = string.IsNullOrEmpty(_project) ? "dashboard" : _project.Substring(_project.LastIndexOf('/') + 1);
#else
            string fallback = string.IsNullOrEmpty(_project) ? "this project" : _project.Substring(_project.LastIndexOf('/') + 1);
#endif
            VisualElement chip = null;
            chip = ProjectPicker.Chip(shown, fallback, _project == ProjectKey.Current, () =>
            {
                if (_projects == null || _projects.Count == 0)
                {
                    return;
                }
                ProjectPicker.Open(rootVisualElement, chip, _projects, _project, ProjectKey.Current, SwitchProject);
            });
            _projectSlot.Add(chip);
        }

        /// <summary>Another project's chat, as the dashboard's picker: its latest conversation, the one here closed</summary>
        private void SwitchProject(string key)
        {
            if (key == _project)
            {
                return;
            }
            _project = key;
            _root = null;
            _startingNew = false;
            _thread.Clear();
            _next = null;
            _nextChangedAt = 0;
            _list = ChatCache.LoadList(key); // its last copy at once, its tabs and its latest conversation; then the dashboard
            _root = _list?.latest;
            ShowCopy(_root);
            _shown = FIRST_SHOWN;
            ViewChanged();
            RenderAll(scrollToEnd: true);
            _ = Reload(scrollToEnd: true);
        }

        // closing a tab (the x of a new tab did nothing): the tab beside it opens at once, the closed one
        // shrinks away, the dashboard is told meanwhile
        private string _rootBeforeNew;                                     // the conversation open when + was pressed
        private string _closing;                                           // the tab shrinking away ("new": the new one)
        private readonly HashSet<string> _closedHere = new HashSet<string>(); // hidden here: a refresh before the dashboard has it does not bring it back

        // The tabs keep the order the user gave them (dragged, then stored per project): the dashboard's order follows the last
        // answer, so the tab being talked to jumped to the left. A conversation not in the stored order goes to the right, and
        // is stored there at once: never dragged, the tabs still jumped on each question.
        private string TabOrderKey { get { return ("UnityEssentials.Claude.TabOrder." + (_project ?? "")); } }
        private const int KEPT_TAB_ORDER = 200;

        private List<Ask> OrderedRoots(bool withClosing)
        {
            List<string> order = EditorPrefs.GetString(TabOrderKey, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            List<string> unknown = (_list?.roots ?? new List<Ask>()).Select(r => r.id).Where(id => !string.IsNullOrEmpty(id) && !order.Contains(id)).ToList();
            if (unknown.Count > 0)
            {
                order.AddRange(unknown);
                EditorPrefs.SetString(TabOrderKey, string.Join("\n", order.Skip(Math.Max(0, order.Count - KEPT_TAB_ORDER))));
            }
            return ((_list?.roots ?? new List<Ask>())
                .Where(r => !_closedHere.Contains(r.id) || (withClosing && r.id == _closing))
                .OrderBy(r => { int at = order.IndexOf(r.id); return at < 0 ? int.MaxValue : at; }) // stable: unknown ones keep the dashboard's order
                .ToList());
        }

        /// <summary>A tab was dragged: the row already shows the new order, it is stored</summary>
        private void SaveTabOrder()
        {
            List<string> ids = _tabs.Children().OfType<ChromeTab>().Where(t => t.ConversationId != null).Select(t => t.ConversationId).ToList();
            EditorPrefs.SetString(TabOrderKey, string.Join("\n", ids));
            RenderTabs();
        }

        // A dot on a tab whose answer finished while another conversation was open, gone when it is opened. In SessionState:
        // a script reload (entering Play) neither loses the dots nor the answers being waited for.
        private const string UNREAD_KEY = "UnityEssentials.Claude.UnreadTabs", WAITED_KEY = "UnityEssentials.Claude.WaitedTabs";

        private static HashSet<string> LoadIds(string key)
        {
            return (new HashSet<string>(SessionState.GetString(key, "").Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries)));
        }

        private static void SaveIds(string key, HashSet<string> ids)
        {
            SessionState.SetString(key, string.Join("\n", ids));
        }

        /// <summary>The conversations that were working and no longer are get a dot, unless open; the open one loses its dot</summary>
        private HashSet<string> UnreadRoots()
        {
            // waited for: only what the dashboard's list says is working. The open tab's thread can be its saved copy, taken
            // while it still worked: counted, the dot came back after the tab was opened and left before the fresh read
            HashSet<string> working = WorkingRoots(listOnly: true);
            HashSet<string> unread = LoadIds(UNREAD_KEY);
            HashSet<string> waited = LoadIds(WAITED_KEY);
            bool changed = false;
            HashSet<string> known = new HashSet<string>((_list?.roots ?? new List<Ask>()).Select(r => r.id));
            foreach (string id in waited)
            {
                // still in this project's list but not working: finished (another project's ids are left waiting)
                if (!working.Contains(id) && known.Contains(id) && id != _root)
                {
                    changed |= unread.Add(id);
                }
            }
            waited.RemoveWhere(id => known.Contains(id) && !working.Contains(id));
            changed |= working.Any(id => !waited.Contains(id));
            waited.UnionWith(working);
            changed |= !string.IsNullOrEmpty(_root) && unread.Remove(_root);
            if (changed)
            {
                SaveIds(UNREAD_KEY, unread);
                SaveIds(WAITED_KEY, waited);
            }
            return (unread);
        }

        /// <summary>The conversations Claude is answering in: a working follow-up counts for its conversation's root</summary>
        private HashSet<string> WorkingRoots(bool listOnly = false)
        {
            // the dashboard's own list first: a working follow-up deep in a long conversation comes without its parents
            // (only the 10 latest questions), so the walk below could not reach its tab
            HashSet<string> working = new HashSet<string>(_list?.working ?? new List<string>());
            Dictionary<string, Ask> byId = new Dictionary<string, Ask>();
            List<Ask> known = (_list?.asks ?? new List<Ask>()).Concat(_list?.roots ?? new List<Ask>()).ToList();
            foreach (Ask a in known)
            {
                byId[a.id] = a;
            }
            foreach (Ask a in known)
            {
                if (!a.IsWorking)
                {
                    continue;
                }
                Ask top = a;
                for (int hops = 0; hops < 100 && !string.IsNullOrEmpty(top.parent) && byId.TryGetValue(top.parent, out Ask up); hops++)
                {
                    top = up;
                }
                working.Add(top.id);
            }
            if (!listOnly && !string.IsNullOrEmpty(_root) && _thread.Count > 0 && _thread[_thread.Count - 1].IsWorking)
            {
                working.Add(_root); // the open one, as drawn now (a question just sent is not in the list yet)
            }
            return (working);
        }

        private void RenderTabs()
        {
            if (_tabs.Children().OfType<ChromeTab>().Any(t => t.IsDragging || t.IsEditing))
            {
                return; // a refresh during a drag would pull the tab from under the pointer, during a rename it closed the
                        // field (the 3 s refresh); the drop or the rename draws the row again, the next refresh after Escape
            }
            _tabs.Clear();
            HashSet<string> working = WorkingRoots();
            HashSet<string> unread = UnreadRoots();
            List<Ask> roots = OrderedRoots(true);
            int openAt = string.IsNullOrEmpty(_root) ? roots.Count : roots.FindIndex(r => r.id == _root);
            for (int i = 0; i < roots.Count; i++)
            {
                Ask r = roots[i];
                string id = r.id;
                ChromeTab tab = null;
                tab = new ChromeTab(ClaudeText.Short(string.IsNullOrEmpty(r.title) ? r.prompt : r.title, 60), id == _root && id != _closing,
                    select: () => SelectConversation(id),
                    rename: () => tab.EditTitle(title => _ = RenameConversation(id, title)),
                    close: () => _ = HideConversation(id));
                tab.ConversationId = id;
                tab.Menu = () => TabMenu(id, () => tab.EditTitle(title => _ = RenameConversation(id, title)));
                tab.Working = working.Contains(id);
                tab.Unread = unread.Contains(id) && !working.Contains(id);
                tab.Dropped += SaveTabOrder;
                // a thin line between two closed tabs, none beside the open one (Chrome)
                if (i > 0 && i != openAt && i - 1 != openAt)
                {
                    tab.AddToClassList("ctab-sep");
                }
                if (id == _closing)
                {
                    ShrinkAway(tab);
                }
                _tabs.Add(tab);
            }
            // only after +: a project still loading has no tab open, not a "New conversation" that then vanished
            if (_startingNew || _closing == "new")
            {
                ChromeTab fresh = new ChromeTab("New conversation", _startingNew, () => { }, () => { }, CloseNew);
                if (_closing == "new")
                {
                    ShrinkAway(fresh);
                }
                _tabs.Add(fresh);
            }
            // a project with no conversation yet (its list read): one "Main chat" tab, open, where the first question goes
            else if (_list != null && roots.Count == 0)
            {
                _tabs.Add(new ChromeTab("Main chat", true, () => { }, () => { }, null));
            }
        }

        /// <summary>The closing tab drawn as it was, then narrowed to nothing (USS transition), then gone</summary>
        private void ShrinkAway(VisualElement tab)
        {
            tab.pickingMode = PickingMode.Ignore;
            tab.schedule.Execute(() => tab.AddToClassList("ctab-closing")).ExecuteLater(16); // a frame later: a change, so it animates
            tab.schedule.Execute(() => { _closing = null; RenderTabs(); }).ExecuteLater(220);
        }

        private void SelectConversation(string id)
        {
            // seen: its dot goes, and it is no longer waited for (an answer still coming gets a new dot when it ends)
            HashSet<string> unread = LoadIds(UNREAD_KEY), waited = LoadIds(WAITED_KEY);
            if (unread.Remove(id) | waited.Remove(id))
            {
                SaveIds(UNREAD_KEY, unread);
                SaveIds(WAITED_KEY, waited);
            }
            _root = id;
            _startingNew = false;
            _thread.Clear();
            _next = null;
            _nextChangedAt = 0;
            _shown = FIRST_SHOWN;
            ShowCopy(id);
            ViewChanged();
            RenderAll(scrollToEnd: true);
            _ = Reload(scrollToEnd: true);
        }

        /// <summary>The new tab's x: nothing was sent, so it just goes; the conversation open before it comes back</summary>
        private void CloseNew()
        {
            List<Ask> roots = OrderedRoots(false);
            string back = roots.Any(r => r.id == _rootBeforeNew) ? _rootBeforeNew : roots.FirstOrDefault()?.id;
            if (back == null)
            {
                return; // nothing to go back to: the new one stays, the only tab
            }
            _closing = "new";
            SelectConversation(back);
        }

        /// <summary>A tab's right click: Rename, and the conversation opened elsewhere (OpenTarget: Claude Code in a terminal,
        /// resumed when it ran here, else with its last exchanges; each code editor Unity found; the Finder / Explorer)</summary>
        private void TabMenu(string root, Action rename)
        {
            GenericMenu menu = new GenericMenu();
            menu.AddItem(new GUIContent("Rename"), false, () => rename());
            menu.AddSeparator("");
            foreach (OpenTarget target in OpenTarget.For(root, root == _root ? HistoryText() : null))
            {
                menu.AddItem(new GUIContent("Open in/" + target.label), false, target.Run);
            }
            menu.ShowAsContext();
        }

        private const int HISTORY_TURNS = 5, HISTORY_CHARS = 1500;

        /// <summary>The open conversation's last exchanges as text, for Claude Code or an editor opened on it ("" when none)</summary>
        private string HistoryText()
        {
            List<Ask> turns = _thread.Where(a => !string.IsNullOrWhiteSpace(a.prompt)).ToList();
            if (turns.Count == 0)
            {
                return ("");
            }
            System.Text.StringBuilder text = new System.Text.StringBuilder("# Earlier in this conversation (Unity's Claude chat), last exchanges\n");
            foreach (Ask ask in turns.Skip(Math.Max(0, turns.Count - HISTORY_TURNS)))
            {
                List<AskBlock> blocks = ask.blocks ?? new List<AskBlock>();
                string answer = string.Join("\n\n", blocks.Skip(StepsEnd(blocks, ask.IsWorking)).Where(b => b.kind == "text").Select(b => b.text));
                text.Append("\n## You\n").Append(Cut(ask.prompt)).Append("\n\n## Claude\n").Append(answer.Length > 0 ? Cut(answer) : "(no answer yet)").Append('\n');
            }
            return (text.ToString());
        }

        private static string Cut(string s)
        {
            s = (s ?? "").Trim();
            return (s.Length > HISTORY_CHARS ? s.Substring(0, HISTORY_CHARS) + "…" : s);
        }

        private async Task RenameConversation(string root, string title)
        {
            // optimistic: the list already holds the new name, so a redraw before the answer does not bring the old one back;
            // the reload below restores the server's name if the rename failed
            foreach (Ask a in (_list?.roots ?? new List<Ask>()).Concat(_list?.asks ?? new List<Ask>()))
            {
                if (a.id == root)
                {
                    a.title = title;
                }
            }
            try
            {
                await DashboardClient.Rename(root, title);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: {Reason(e)}");
            }
            await Reload();
        }

        /// <summary>Out of the row on every device, never deleted: the dashboard's Hide (it can bring it back)</summary>
        private async Task HideConversation(string root)
        {
            // at once: the tab beside it opens (the one before, else the one after) and the closed one shrinks away
            List<Ask> roots = OrderedRoots(false);
            int at = roots.FindIndex(r => r.id == root);
            string beside = at > 0 ? roots[at - 1].id : at >= 0 && at + 1 < roots.Count ? roots[at + 1].id : null;
            _closedHere.Add(root);
            _closing = root;
            if (root == _root)
            {
                if (beside != null)
                {
                    SelectConversation(beside);
                }
                else
                {
                    NewConversation();
                }
            }
            else
            {
                RenderTabs();
            }
            try
            {
                await DashboardClient.Hide(root);
            }
            catch (Exception e)
            {
                _closedHere.Remove(root); // not hidden after all: it comes back
                Debug.LogWarning($"Claude chat: the conversation was not closed: {Reason(e)}");
                RenderTabs();
            }
        }
    }
}
