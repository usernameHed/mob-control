// Drawing the chat: the whole thread or one changed turn, its state line, the questions, steps, answers and file chips.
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
        // ---- Drawing ----

        private void RenderAll(bool scrollToEnd)
        {
            FollowDraft();
            BusyCompanion.Root = _root; // what the Claude button shown while Unity is busy opens
            BusyCompanion.History = HistoryText();
            RenderPins();
            RenderProjectChip();
            RenderTabs();
            string drawn = DrawnKey();
            if (drawn != _drawn || scrollToEnd)
            {
                // only some questions changed (Claude writing his answer): those redrawn, not the whole chat, which cost
                // tens of milliseconds on each read while he answered (the editor lagged)
                List<Ask> changed = scrollToEnd ? null : ChangedTurns();
                if (changed == null)
                {
                    RenderThread(scrollToEnd);
                }
                else
                {
                    foreach (Ask ask in changed)
                    {
                        RenderTurn(ask);
                    }
                    _drawn = drawn;
                }
            }
            RenderState();
        }

        /// <summary>The questions whose answer or state changed since the last draw, when nothing else did; null otherwise</summary>
        private List<Ask> ChangedTurns()
        {
            if (_drawnTurns.Count != _thread.Count || _drawnOther != DrawnOther())
            {
                return (null);
            }
            List<Ask> changed = new List<Ask>();
            foreach (Ask ask in _thread)
            {
                if (!_drawnTurns.TryGetValue(ask.id, out string was))
                {
                    return (null); // a question added or removed: the whole chat
                }
                if (was != ask.updatedAt + ":" + ask.status)
                {
                    changed.Add(ask);
                }
            }
            return (changed);
        }

        private readonly Dictionary<string, string> _drawnTurns = new Dictionary<string, string>();
        private string _drawnOther;
        private string DrawnOther()
        {
            return (_offline + "|" + _root + "|" + (_next == null ? "" : _next.text.Length + ":" + _next.pics.Count + ":" + _sendNowArmed));
        }

        private void RememberDrawn()
        {
            _drawnTurns.Clear();
            foreach (Ask ask in _thread)
            {
                _drawnTurns[ask.id] = ask.updatedAt + ":" + ask.status;
            }
            _drawnOther = DrawnOther();
        }

        private void RenderState()
        {
            // Claude works on a computer: a message now is read at its next step, without stopping it
            Ask lastAsk = _thread.LastOrDefault();
            string hint = lastAsk != null && lastAsk.TakesMessages ? "Message Claude: it answers without stopping" : "Ask Claude about this project";
            if (_input != null && _input.textEdition.placeholder != hint)
            {
                _input.textEdition.placeholder = hint;
            }
            if (_state == null)
            {
                return;
            }
            List<Machine> machines = _list?.machines ?? new List<Machine>();
            // the Mac's state is the dashboard's: the local login has no other computer to wait for
            _state.style.display = GuestChat.Active ? DisplayStyle.None : DisplayStyle.Flex;
            string computer = WindowsShell.IsWindows ? "PC" : "Mac"; // a teammate on Windows reads PC
            _state.text = _offline ? "Offline, last copy" : machines.Any(m => m.awake) ? computer + " awake" : computer + " asleep";
            _state.EnableInClassList("state-off", _offline || !machines.Any(m => m.awake));
            bool working = _thread.Any(a => a.IsWorking);
            _stop.style.display = working ? DisplayStyle.Flex : DisplayStyle.None;
            _ring?.Refresh();
            RenderWaiting();
            if (_wasWorking && !working && !_stick)
            {
                _answerReady = true; // done while he reads above: the button says so
            }
            _wasWorking = working;
            PublishActivity();
            NoticeAnswer();
            RenderToEnd();
        }

        /// <summary>No conversation list read yet, from the dashboard or its copy on disk: the spinning mark and why, so a chat
        /// still waiting for the network never looks like an empty one</summary>
        private void RenderWaiting()
        {
            if (_waiting == null)
            {
                return;
            }
            bool waiting = _list == null;
            _waiting.style.display = waiting ? DisplayStyle.Flex : DisplayStyle.None;
            _waitingMark.Spinning = waiting;
#if !UNITYESSENTIALS_CLAUDE_STORE
            _waitingText.text = _loadError == null ? (GuestChat.Active ? "Loading..." : "Connecting to the dashboard...") : $"{_loadError}. Trying again in {OfflineRetry(_failedReads):0} seconds.";
#else
            _waitingText.text = _loadError == null ? "Loading..." : $"{_loadError}. Trying again in {OfflineRetry(_failedReads):0} seconds.";
#endif
        }

        private string _workingId; // the question being answered, to tell "done" from "switched to another conversation"

        /// <summary>A notice when a question finishes, as Claude answers while he works elsewhere: see ClaudeNotice</summary>
        private void NoticeAnswer()
        {
            if (_forShots)
            {
                return;
            }
            Ask working = _thread.LastOrDefault(a => a.IsWorking);
            if (working != null)
            {
                _workingId = working.id;
                return;
            }
            if (_workingId == null)
            {
                return;
            }
            Ask finished = _thread.FirstOrDefault(a => a.id == _workingId);
            _workingId = null;
            if (finished == null || finished.status != "done")
            {
                return;
            }
            string answer = finished.blocks?.LastOrDefault(b => b.kind == "text")?.text;
            ClaudeNotice.Answered(answer, this);
        }

        /// <summary>The toolbar button says "processing" once the running question has used a tool: thinking alone is not shown</summary>
        private void PublishActivity()
        {
            if (_forShots)
            {
                return;
            }
            Ask running = _thread.LastOrDefault(a => a.status == "running");
            AskBlock tool = running?.blocks?.LastOrDefault(b => b.kind == "tool");
            ClaudeToolbarButton.SetProcessing(tool != null, tool != null ? ClaudeText.Short(tool.text ?? "", 80) : "");
        }

        /// <summary>How full the conversation's context was after its latest answer that said so</summary>
        private AskContext LastContext()
        {
            for (int i = _thread.Count - 1; i >= 0; i--)
            {
                if (_thread[i].context != null && _thread[i].context.limit > 0)
                {
                    return (_thread[i].context);
                }
            }
            return (null);
        }

        private void RenderThread(bool scrollToEnd)
        {
            if (scrollToEnd)
            {
                _stick = true;
                _settled = false;
            }
            _body.Clear();
            _turnViews.Clear();
            _turnParts.Clear();
            _drawn = DrawnKey();
            RememberDrawn();
            int first = Math.Max(0, _thread.Count - _shown);
            // a big mark above the hint, not a bare line of text on an empty page; kept at the top of the conversation once
            // it has started (scrolled to its first question)
            if (_thread.Count == 0 || first == 0)
            {
                ClaudeMark logo = new ClaudeMark(72);
                logo.AddToClassList("empty-mark");
                _body.Add(logo);
                bool offlineEmpty = _offline && _thread.Count == 0;
                Label empty = MarkdownView.Text(offlineEmpty ? "Offline: no copy of this conversation yet." : (GuestChat.Active ? "Ask Claude anything about this project. It answers with Claude Code on this computer." : "Ask Claude anything about this project. It answers from Claude Code on your Mac."), "empty", rich: false);
                if (_thread.Count > 0)
                {
                    empty.AddToClassList("empty-started");
                }
                _body.Add(empty);
                if (_thread.Count == 0 && ProjectSetup.Offered && !_offline)
                {
                    _body.Add(BuildSetupCard());
                }
            }
            if (first > 0)
            {
                Button earlier = new Button(LoadEarlier) { text = $"Show {Math.Min(PAGE_SIZE, first)} earlier question{(Math.Min(PAGE_SIZE, first) > 1 ? "s" : "")}" };
                earlier.AddToClassList("earlier");
                _body.Add(earlier);
            }
            for (int i = first; i < _thread.Count; i++)
            {
                _body.Add(_turnViews[_thread[i].id] = BuildTurn(_thread[i]));
            }
            if (_next != null)
            {
                _body.Add(Waiting());
            }
            _applyBar = ShowApply() ? BuildApplyBar() : null;
            if (_applyBar != null)
            {
                _body.Add(_applyBar);
            }
            else if (ShowToolsProgress())
            {
                _body.Add(BuildToolsProgress());
            }
            RenderState();
        }

        /// <summary>One question redrawn in place while Claude writes it, the rest of the chat untouched; inside it, only
        /// what changed (the last block growing, new blocks), so the markdown before it is not read again nor its pictures
        /// reloaded and its GIFs restarted each second</summary>
        private void RenderTurn(Ask ask)
        {
            if (!_turnViews.TryGetValue(ask.id, out VisualElement old))
            {
                RenderThread(scrollToEnd: false);
                return;
            }
            if (!_turnParts.TryGetValue(ask.id, out TurnParts parts) || parts.asked != AskedKey(ask))
            {
                // the question itself changed (rare): the whole turn drawn again
                VisualElement view = BuildTurn(ask);
                int index = _body.contentContainer.IndexOf(old);
                _body.contentContainer.RemoveAt(index);
                _body.contentContainer.Insert(index, view);
                _turnViews[ask.id] = view;
            }
            else
            {
                UpdateTurn(old, parts, ask);
            }
            _drawnTurns[ask.id] = ask.updatedAt + ":" + ask.status;
            // the setup's proposal just finished (or Apply was sent): the Apply bar comes or goes with it
            // (and when the answer under a greyed Apply ends: Apply comes back, once)
            if (ShowApply() != (_applyBar != null) || (_applyBar != null && _applyBusy && ask == _thread.LastOrDefault() && !ask.IsWorking))
            {
                RenderThread(scrollToEnd: false);
            }
        }

        /// <summary>What a drawn turn is made of, so a new read of its question changes only what differs: the question's
        /// bubbles (children before askedEnd), the folded steps, the answer's blocks, the state line under it</summary>
        private sealed class TurnParts
        {
            public string asked;
            public int askedEnd;
            public bool working;
            public Foldout steps;
            public readonly List<string> stepKeys = new List<string>();
            public VisualElement answer;
            public readonly List<string> answerKeys = new List<string>();
            public VisualElement tail;
            public string tailKey;
            public VisualElement head;     // the parts before the last, and the last one's message and reply (Cut)
            public string headKey;
            public VisualElement unread;   // the messages sent while Claude works, not read yet
            public string unreadKey;
            public AgentsPanel agents;     // the agents it started, kept as it is (opened, scrolled) while the turn changes
        }

        private readonly Dictionary<string, TurnParts> _turnParts = new Dictionary<string, TurnParts>();

        private static string AskedKey(Ask ask)
        {
            // a picture can be a data URL of a megabyte: its length and ends stand for it
            return (ask.prompt + "\u0001" + (ask.images == null ? "" : string.Join("\u0001", ask.images.Select(i => i == null || i.Length <= 512 ? i : i.Length + ":" + i.Substring(0, 128) + i.Substring(i.Length - 128)))));
        }

        private static string BlockKey(AskBlock b)
        {
            return (b.kind + "\u0001" + b.text);
        }

        /// <summary>The turn under its question: everything after the bubbles drawn again when Claude starts or stops
        /// working (pins, file previews and the state line change then), else only the blocks that changed</summary>
        private void UpdateTurn(VisualElement turn, TurnParts parts, Ask ask)
        {
            if (parts.working != ask.IsWorking || !ask.IsWorking)
            {
                while (turn.childCount > parts.askedEnd)
                {
                    turn.RemoveAt(turn.childCount - 1);
                }
                parts.steps = null;
                parts.stepKeys.Clear();
                parts.answer = null;
                parts.answerKeys.Clear();
                parts.tail = null;
                parts.tailKey = null;
                parts.head = null;
                parts.headKey = null;
                parts.unread = null;
                parts.unreadKey = null;
            }
            FillTurn(turn, parts, ask);
        }

        /// <summary>The blocks drawn as keys say: those equal to what is drawn are left alone, from the first that differs
        /// on everything is drawn again (in practice the last block, still growing, and the new ones)</summary>
        private static void SyncBlocks(VisualElement box, List<string> drawn, List<string> keys, Func<int, VisualElement> build)
        {
            int same = 0;
            while (same < drawn.Count && same < keys.Count && drawn[same] == keys[same])
            {
                same++;
            }
            while (box.childCount > same)
            {
                box.RemoveAt(box.childCount - 1);
            }
            for (int i = same; i < keys.Count; i++)
            {
                box.Add(build(i));
            }
            drawn.Clear();
            drawn.AddRange(keys);
        }

        /// <summary>The pictures and videos of this computer an answer names, shown under it ("a preview that
        /// stays in the chat, and expands"): a still each, a click opens it big in the viewer (the chat's other pictures too)</summary>
        private static void AddFilePreviews(VisualElement answer, IEnumerable<string> texts)
        {
            List<string> files = MarkdownView.LocalMedia(string.Join("\n", texts)).Take(6).ToList();
            if (files.Count == 0)
            {
                return;
            }
            VisualElement row = new VisualElement();
            row.AddToClassList("file-previews");
            foreach (string path in files)
            {
                row.Add(PreviewCard(path, Path.GetFileName(path), MarkdownView.IsVideo(path)));
            }
            answer.Add(row);
        }

        /// <summary>A picture or video of the chat as a card: its still (a video's made once, ▶ on it), its name under it,
        /// in the pictures' black frame; a click opens it big, a right-click copies, downloads, shows or opens it.
        /// The address is a file of this computer, or a file the dashboard keeps (read into the cache for its still)</summary>
        internal static VisualElement PreviewCard(string src, string fileName, bool video)
        {
            VisualElement card = new VisualElement { userData = src, tooltip = fileName + "\nClick to watch it here; right-click to copy, download, show or open it" };
            card.AddToClassList("file-preview");
            card.AddToClassList(MediaView.MediaClass);
            if (video)
            {
                card.AddToClassList(MediaView.VideoClass);
            }
            VisualElement still = new VisualElement();
            still.AddToClassList("file-preview-still");
            card.Add(still);
            if (video)
            {
                string made = MediaThumbs.PathFor(src);
                if (made != null)
                {
                    still.Add(MediaThumbs.Element(made, 120));
                }
                else
                {
                    AddStillWhenMade(still, src);
                }
                Label play = new Label("▶");
                play.AddToClassList("file-preview-play");
                still.Add(play);
            }
            else
            {
                Pictures.Load(src, tex =>
                {
                    Image picture = new Image { image = tex, scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore, style = { height = 120, width = 120f * tex.width / Mathf.Max(1, tex.height) } };
                    still.Add(picture);
                    Pictures.Animate(picture, src);
                }, () => { }, still);
            }
            Label name = new Label(fileName);
            name.AddToClassList("file-preview-name");
            card.Add(name);
            MediaMenu.Attach(card);
            card.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == 0)
                {
                    MediaView.Open(card);
                }
                e.StopPropagation();
            });
            return (card);
        }

        /// <summary>A video's still made by Quick Look (a moment), then shown: back on the main thread after the await. A
        /// file the dashboard keeps is read into the media cache first (once: the still is kept by its address)</summary>
        private static async void AddStillWhenMade(VisualElement still, string src)
        {
            try
            {
                string local = File.Exists(src) ? src : await MediaFiles.Local(src);
                if (await MediaThumbs.Make(local, src) && MediaThumbs.PathFor(src) is string made)
                {
                    still.Insert(0, MediaThumbs.Element(made, 120));
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: no still for {src}: {e.GetBaseException().Message}");
            }
        }

        private VisualElement BuildTurn(Ask ask)
        {
            VisualElement turn = new VisualElement();
            turn.AddToClassList("turn");
            Asked(turn, ask.prompt, ask.images);
            foreach (VisualElement bubble in turn.Query(className: "q").ToList())
            {
                PinMenu(bubble, ask, "q", ask.prompt);
            }
            TurnParts parts = new TurnParts { asked = AskedKey(ask), askedEnd = turn.childCount };
            _turnParts[ask.id] = parts;
            FillTurn(turn, parts, ask);
            return (turn);
        }

        /// <summary>The steps, the answer and the state line of a turn, made or brought up to date</summary>
        private void FillTurn(VisualElement turn, TurnParts parts, Ask ask)
        {
            bool fresh = parts.answer == null;
            parts.working = ask.IsWorking;
            List<AskBlock> blocks = ask.blocks ?? new List<AskBlock>();
            // cut at the messages sent while Claude worked: the parts before the last one in a box of their own, drawn
            // again only when they change; the last part's steps and answer as a turn's always were
            List<Part> cut = Cut(blocks, ask.IsWriting); // its agents still at work, its answer given: shown as an answer
            Part last = cut[cut.Count - 1];
            string headKey = cut.Count == 1 ? "" : string.Join("\u0002", cut.Take(cut.Count - 1).SelectMany(c => (c.asked != null ? new[] { c.asked } : new AskBlock[0]).Concat(c.reply).Concat(c.steps))
                .Concat(new[] { last.asked }).Concat(last.reply).Select(BlockKey));
            if (headKey != parts.headKey)
            {
                parts.head?.RemoveFromHierarchy();
                parts.head = headKey.Length == 0 ? null : Head(ask, cut);
                parts.headKey = headKey;
                if (parts.head != null)
                {
                    turn.Insert(parts.askedEnd, parts.head);
                }
            }

            List<AskBlock> steps = last.steps.Where(b => !string.IsNullOrWhiteSpace(b.text)).ToList();
            if (steps.Count > 0)
            {
                if (parts.steps == null)
                {
                    parts.steps = StepsFold(ask);
                    turn.Insert(parts.askedEnd + (parts.head != null ? 1 : 0), parts.steps);
                }
                string latest = steps[steps.Count - 1].text.Trim().Split('\n').Last();
                parts.steps.text = ClaudeText.Short(ask.IsWriting || ask.status == "queued" ? latest : $"{steps.Count} step{(steps.Count > 1 ? "s" : "")}", 120);
                SyncBlocks(parts.steps, parts.stepKeys, steps.Select(BlockKey).ToList(), i => Step(ask, steps[i], i));
            }
            else if (parts.steps != null)
            {
                parts.steps.RemoveFromHierarchy();
                parts.steps = null;
                parts.stepKeys.Clear();
            }

            // the answer in one box: its right-click pins it, its mark shows it pinned
            List<AskBlock> said = last.answer.Where(b => b.kind == "note" || (b.kind == "text" && !string.IsNullOrWhiteSpace(b.text))).ToList();
            if (fresh)
            {
                parts.answer = new VisualElement();
                parts.answer.AddToClassList("answer");
                turn.Add(parts.answer);
            }
            SyncBlocks(parts.answer, parts.answerKeys, said.Select(BlockKey).ToList(),
                i => said[i].kind == "note" ? MarkdownView.Text(said[i].text, "note", rich: false) : MarkdownView.Render(said[i].text));
            if (fresh && !ask.IsWorking)
            {
                List<AskBlock> answered = last.answer.Count > 0 || last.asked == null ? last.answer : last.reply;
                PinMenu(parts.answer, ask, "a", string.Join("\n\n", answered.Where(b => b.kind == "text").Select(b => b.text)));
                AddFilePreviews(parts.answer, last.answer.Where(b => b.kind == "text").Select(b => b.text));
            }
            MarkPinned(turn, ask.id);

            // sent while Claude works, not read yet: under its work, faded, saying Claude reads it without stopping
            List<AskAdded> unread = ask.status == "running" ? ask.Unread : new List<AskAdded>();
            string unreadKey = string.Join(",", unread.Select(m => m.id));
            if (unreadKey != parts.unreadKey)
            {
                parts.unread?.RemoveFromHierarchy();
                parts.unread = null;
                parts.unreadKey = unreadKey;
                if (unread.Count > 0)
                {
                    parts.unread = new VisualElement();
                    foreach (AskAdded m in unread)
                    {
                        parts.unread.Add(Added(m.text, m.pics, read: false));
                    }
                    parts.unread.Add(SendUnreadNow());
                    turn.Insert(turn.IndexOf(parts.answer) + 1, parts.unread);
                }
            }

            if (ask.HasAgents)
            {
                if (parts.agents == null)
                {
                    parts.agents = new AgentsPanel(ask);
                    turn.Insert(turn.IndexOf(parts.answer) + 1, parts.agents);
                }
                parts.agents.Show(ask);
            }

            string tailKey = TailKey(ask);
            if (tailKey != parts.tailKey)
            {
                parts.tail?.RemoveFromHierarchy();
                parts.tail = ask.IsWorking ? Working(ask)
                    : ask.status == "error" ? ErrorTail(last.answer)
                    : ask.status == "cancelled" ? MarkdownView.Text("Stopped.", "note", rich: false)
                    : null;
                parts.tailKey = tailKey;
                if (parts.tail != null)
                {
                    turn.Add(parts.tail);
                }
            }
        }

        /// <summary>"Claude stopped on an error", and when Claude Code's own message says what fixes it (too old for the model,
        /// signed out), that fix as a button: no Claude ran to explain it (Coralie, 2026-12-18: "Claude Code 2.1.207 does
        /// not support this model", repeated with nothing to click)</summary>
        private static VisualElement ErrorTail(List<AskBlock> blocks)
        {
            VisualElement tail = new VisualElement();
            tail.Add(MarkdownView.Text("Claude stopped on an error.", "note note-error", rich: false));
            string said = string.Join("\n", (blocks ?? new List<AskBlock>()).Where(b => b.kind == "text" || b.kind == "note").Select(b => b.text));
            string why = null, label = null, command = null;
            if (Regex.IsMatch(said, @"does not support this model|claude update|version [\d.]+ or newer is required", RegexOptions.IgnoreCase))
            {
                why = "Claude Code on this computer is too old for this model: update it, then ask again.";
                label = "Update Claude Code";
                command = "claude update";
            }
            else if (Regex.IsMatch(said, @"/login|not logged in|Invalid API key|OAuth token has expired|authentication_error", RegexOptions.IgnoreCase))
            {
                why = "Claude Code is signed out on this computer: sign in again, then ask again.";
                label = "Sign in to Claude";
                command = ClaudeConnect.SIGN_IN_COMMAND;
            }
            if (command == null)
            {
                return (tail);
            }
            VisualElement fix = new VisualElement();
            fix.AddToClassList("md-code");
            fix.Add(MarkdownView.Text(why, "md-code-text", rich: false));
            VisualElement actions = new VisualElement();
            actions.AddToClassList("md-code-actions");
            Button run = new Button(() => ClaudeConnect.RunInTerminal(command)) { text = label, tooltip = "Runs `" + command + "` in a terminal" };
            run.AddToClassList("md-code-run");
            actions.Add(run);
            fix.Add(actions);
            tail.Add(fix);
            return (tail);
        }

        /// <summary>The parts of a turn before its last one (see <see cref="Cut"/>): each one's work folded, each message sent
        /// while Claude worked as a bubble where Claude read it, with Claude's words about it; and the last part's message
        /// and words (its work and answer are drawn by FillTurn)</summary>
        private VisualElement Head(Ask ask, List<Part> cut)
        {
            VisualElement head = new VisualElement();
            for (int k = 0; k < cut.Count; k++)
            {
                Part part = cut[k];
                if (part.asked != null)
                {
                    head.Add(Added(part.asked.text, ask.added?.FirstOrDefault(m => m.id == part.asked.id)?.pics, read: true));
                }
                foreach (AskBlock b in part.reply.Where(b => !string.IsNullOrWhiteSpace(b.text)))
                {
                    head.Add(b.kind == "note" ? MarkdownView.Text(b.text, "note", rich: false) : MarkdownView.Render(b.text));
                }
                List<AskBlock> steps = part.steps.Where(b => !string.IsNullOrWhiteSpace(b.text)).ToList();
                if (k < cut.Count - 1 && steps.Count > 0)
                {
                    string key = ask.id + "#part" + k;
                    Foldout fold = new Foldout { text = $"{steps.Count} step{(steps.Count > 1 ? "s" : "")}", value = _openFolds.Contains(key) };
                    fold.AddToClassList("steps");
                    fold.RegisterValueChangedCallback(e => { if (e.target == fold) { if (e.newValue) _openFolds.Add(key); else _openFolds.Remove(key); } });
                    for (int i = 0; i < steps.Count; i++)
                    {
                        fold.Add(Step(ask, steps[i], 1000 * (k + 1) + i));
                    }
                    head.Add(fold);
                }
            }
            return (head);
        }

        /// <summary>A message sent while Claude worked: its bubble, and a line under it saying whether Claude read it (it
        /// answers it, then goes on with its work)</summary>
        private static VisualElement Added(string text, List<string> pics, bool read)
        {
            VisualElement box = new VisualElement();
            box.AddToClassList("added");
            box.EnableInClassList("added-unread", !read);
            Asked(box, text, pics ?? new List<string>());
            Label meta = new Label(read ? "✓  Read while working" : "Claude reads it at its next step, without stopping");
            meta.AddToClassList("added-meta");
            box.Add(meta);
            return (box);
        }

        /// <summary>Under the messages Claude has not read yet: a first click asks "Send now?", a second stops Claude and
        /// they go at once as the next question (a stopped run keeps its unread messages as the kept one)</summary>
        private VisualElement SendUnreadNow()
        {
            VisualElement meta = new VisualElement();
            meta.AddToClassList("kept-meta");
            Button now = new Button { text = "↑  Send now", tooltip = "Stop Claude and send it at once" };
            now.AddToClassList("kept-send");
            bool armed = false;
            void Arm(bool on)
            {
                armed = on;
                now.text = on ? "Send now?" : "↑  Send now";
                now.EnableInClassList("kept-armed", on);
            }
            now.clicked += () =>
            {
                if (armed)
                {
                    Arm(false);
                    _ = SendKeptNow();
                    return;
                }
                Arm(true);
                now.schedule.Execute(() => Arm(false)).ExecuteLater(3000);
            };
            meta.Add(now);
            return (meta);
        }

        /// <summary>What the line under a turn says depends on: drawn again only when this changes</summary>
        private string TailKey(Ask ask)
        {
            if (!ask.IsWorking)
            {
                return (ask.status);
            }
            bool awake = _list?.machines?.Any(m => m.awake) ?? false;
            return ("working|" + IsLocal(ask) + "|" + _offline + "|" + ask.status + "|" + awake + "|" + ask.IsWriting + "|" + ask.TasksLine);
        }

        /// <summary>A question's own messages, each its own bubble with its pictures above it (several when written while
        /// Claude answered, then joined: KeptMessages)</summary>
        private static void Asked(VisualElement turn, string text, List<string> images)
        {
            foreach (KeptMessages.Part part in KeptMessages.Split(text, images))
            {
                if (part.pics.Count > 0)
                {
                    VisualElement pics = new VisualElement();
                    pics.AddToClassList("q-pics");
                    for (int i = 0; i < part.pics.Count; i++)
                    {
                        string src = part.pics[i], next = i + 1 < part.pics.Count ? part.pics[i + 1] : null;
                        if (IsPicture(src) && DrawingChip.IsNote(NameOf(next)))
                        {
                            pics.Add(DrawingChip.Element(src, next, NameOf(next), 72));
                            i++;
                            continue;
                        }
                        pics.Add(SentFile.Parse(src) is SentFile file ? FileChip(src, file) : Pictures.Element(src, 96));
                    }
                    turn.Add(pics);
                }
                if (string.IsNullOrEmpty(part.text))
                {
                    continue;
                }
                // the bubble in a row pushed right: its text then wraps at the bubble's own width, also after a resize
                // (aligned right inside a column, the layout measured it at the column's width and it spilled over)
                (string quote, string said) = SplitQuote(part.text);
                if (quote.Length > 0)
                {
                    // a reply: the message answered, small above the question
                    VisualElement quoted = new VisualElement();
                    quoted.AddToClassList("q-row");
                    Label quoteText = MarkdownView.Text(quote, "q-quote", rich: false);
                    quoteText.tooltip = "Go to this message";
                    quoteText.RegisterCallback<ClickEvent>(e => { if (e.button == 0) WindowOf(quoteText)?.JumpToQuote(quote, quoteText); });
                    quoted.Add(quoteText);
                    turn.Add(quoted);
                }
                if (said.Length == 0)
                {
                    continue;
                }
                VisualElement row = new VisualElement();
                row.AddToClassList("q-row");
                Label bubble = MarkdownView.Text(said, "q", rich: false);
                row.Add(bubble);
                // its widest in pixels, from the row's real width: a percentage max-width was measured wrong and the
                // wrapped lines spilled out of the bubble
                row.RegisterCallback<GeometryChangedEvent>(e =>
                {
                    float max = Mathf.Floor(e.newRect.width * 0.88f);
                    if (Mathf.Abs(bubble.resolvedStyle.maxWidth.value - max) > 1f)
                    {
                        bubble.style.maxWidth = max;
                    }
                });
                turn.Add(row);
            }
        }

        /// <summary>The message kept for when Claude is done, under the answer being written (dashboard Waiting): a first
        /// click on its line asks "Send now?", a second stops Claude and sends it; the cross drops it</summary>
        private VisualElement Waiting()
        {
            VisualElement turn = new VisualElement();
            turn.AddToClassList("turn");
            turn.AddToClassList("waiting-turn");
            Asked(turn, _next.text, _next.pics);
            VisualElement meta = new VisualElement();
            meta.AddToClassList("kept-meta");
            Button now = new Button { text = _sendNowArmed ? "Send now?" : "↑  Sent when Claude is done", tooltip = "Send it now: Claude stops" };
            now.AddToClassList("kept-send");
            now.EnableInClassList("kept-armed", _sendNowArmed);
            now.clicked += () =>
            {
                if (_sendNowArmed)
                {
                    _ = SendKeptNow();
                    return;
                }
                _sendNowArmed = true;
                RenderThread(scrollToEnd: false);
                now.schedule.Execute(() => { if (_sendNowArmed) { _sendNowArmed = false; RenderThread(scrollToEnd: false); } }).ExecuteLater(3000);
            };
            meta.Add(now);
            Button drop = new Button(DropKept) { text = "×", tooltip = "Do not send it" };
            drop.AddToClassList("kept-x");
            meta.Add(drop);
            turn.Add(meta);
            return (turn);
        }

        private string DrawnKey()
        {
            return (_offline + "|" + _root + "|" + string.Join(",", _thread.Select(a => a.id + ":" + a.updatedAt + ":" + a.status))
                + "|" + (_next == null ? "" : _next.text.Length + ":" + _next.pics.Count + ":" + _sendNowArmed));
        }

        /// <summary>The steps before the answer, folded on one line as in the dashboard: "N steps", or the latest one while
        /// working (its title and steps filled by FillTurn)</summary>
        private Foldout StepsFold(Ask ask)
        {
            Foldout fold = new Foldout { value = _openFolds.Contains(ask.id) };
            fold.AddToClassList("steps");
            fold.RegisterValueChangedCallback(e => { if (e.target == fold) { if (e.newValue) _openFolds.Add(ask.id); else _openFolds.Remove(ask.id); } });
            return (fold);
        }

        /// <summary>One step in the fold: a thinking (folded too), a tool used, a note or a text</summary>
        private VisualElement Step(Ask ask, AskBlock b, int i)
        {
            if (b.kind == "thinking")
            {
                string key = ask.id + "#" + i;
                Foldout think = new Foldout { text = ClaudeText.Short("Thinking: " + b.text.Trim().Split('\n').Last(), 110), value = _openFolds.Contains(key) };
                think.AddToClassList("think");
                think.RegisterValueChangedCallback(e => { if (e.target == think) { if (e.newValue) _openFolds.Add(key); else _openFolds.Remove(key); } });
                think.Add(MarkdownView.Text(b.text, "think-text", rich: false));
                return (think);
            }
            if (b.kind == "tool")
            {
                return (MarkdownView.Text("›_  " + b.text, "tool", rich: false));
            }
            if (b.kind == "note")
            {
                return (MarkdownView.Text(b.text, "note", rich: false));
            }
            VisualElement text = MarkdownView.Render(b.text);
            text.AddToClassList("step-text");
            return (text);
        }

        private VisualElement Working(Ask ask)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("working");
            ClaudeMark mark = new ClaudeMark(14) { Spinning = true };
            row.Add(mark);
            bool awake = _list?.machines?.Any(m => m.awake) ?? false;
            string what = IsLocal(ask) ? (_offline ? "Waiting to send: offline" : "Sending...")
                : ask.status == "queued" ? (awake ? "Waiting for Claude..." : "Waiting for your Mac to wake up...")
                : ask.IsWriting ? "Claude is working..." : "Claude waits for its agents, then goes on";
            row.Add(new Label(what));
            // the sub-agents and background commands running beside it (the dashboard's same line), so none runs unseen
            string tasks = ask.TasksLine;
            if (tasks.Length == 0)
            {
                return (row);
            }
            VisualElement box = new VisualElement();
            box.Add(row);
            Label line = new Label(tasks);
            line.AddToClassList("working-tasks");
            box.Add(line);
            return (box);
        }

        /// <summary>A file sent with a question, as the dashboard's chip: a picture or a video opens big here, any other
        /// file in the browser</summary>
        internal static VisualElement FileChip(string src, SentFile file)
        {
            VisualElement chip = new VisualElement { userData = src, tooltip = file.name };
            chip.AddToClassList("file-chip");
            string thumb = MediaThumbs.PathFor(src);
            if (thumb != null)
            {
                // a still of the video or the GIF, its kind marked on it; the name and size stay under it
                chip.AddToClassList("file-chip-thumb");
                VisualElement still = new VisualElement();
                still.AddToClassList("file-still");
                still.Add(MediaThumbs.Element(thumb, 72));
                Label kind = new Label(file.IsVideo ? "▶" : "GIF");
                kind.AddToClassList("file-kind");
                still.Add(kind);
                chip.Add(still);
            }
            Label icon = new Label(file.IsVideo ? "▶" : file.IsPicture ? "▣" : "▤");
            icon.AddToClassList("file-icon");
            chip.Add(icon);
            Label name = new Label(file.name);
            name.AddToClassList("file-name");
            chip.Add(name);
            Label weight = new Label(file.Weight);
            weight.AddToClassList("file-size");
            chip.Add(weight);
            if (file.IsVideo || file.IsPicture)
            {
                chip.AddToClassList(MediaView.MediaClass);
                if (file.IsVideo)
                {
                    chip.AddToClassList(MediaView.VideoClass);
                }
                chip.RegisterCallback<ClickEvent>(e => { if (e.button == 0) MediaView.Open(chip); });
                MediaMenu.Attach(chip);
            }
            else
            {
                chip.RegisterCallback<ClickEvent>(_ => DashboardClient.OpenSent(src));
            }
            return (chip);
        }
    }
}
