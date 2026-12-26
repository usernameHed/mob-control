// Pinned messages: the pin menu, the bar under the tabs and the list of all pins.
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
        // ---- Pinned messages (as Telegram and Discord; the same pins as the dashboard's) ----

        private bool IsPinned(string id, string side)
        {
            return (_pins.Any(p => p.id == id && p.side == side));
        }

        // ---- Reply to one message (the dashboard's askQuote.ts): its words go before the question as a "> " quote, so Claude
        // reads what is answered, and the chat draws it as a small quote above the question ----

        private const int QUOTE_MOST = 280;
        private string _quote;
        private VisualElement _replyBar;
        private Label _replyText;

        private VisualElement BuildReplyBar()
        {
            VisualElement bar = new VisualElement();
            bar.AddToClassList("reply-bar");
            _replyText = new Label { enableRichText = false };
            _replyText.AddToClassList("reply-text");
            bar.Add(_replyText);
            Button close = new Button(() => ReplyTo(null)) { text = "×", tooltip = "Not a reply any more" };
            close.AddToClassList("reply-close");
            bar.Add(close);
            bar.style.display = DisplayStyle.None;
            return (bar);
        }

        /// <summary>The next question answers this message (null: answers none)</summary>
        private void ReplyTo(string words)
        {
            string one = Regex.Replace(SplitQuote(words ?? "").rest, @"\s+", " ").Trim(); // a reply to a reply quotes only its own words
            _quote = one.Length == 0 ? null : one.Length > QUOTE_MOST ? one.Substring(0, QUOTE_MOST).TrimEnd() + "…" : one;
            _replyText.text = _quote ?? "";
            _replyBar.style.display = _quote == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (_quote != null)
            {
                _input?.Focus();
            }
        }

        /// <summary>The question with the quote before it, the quote then dropped</summary>
        private string WithQuote(string prompt)
        {
            if (_quote == null)
            {
                return (prompt);
            }
            string quoted = "> " + _quote + "\n\n" + prompt;
            ReplyTo(null);
            return (quoted);
        }

        /// <summary>A question's quote (its first "> " lines) and the rest</summary>
        internal static (string quote, string rest) SplitQuote(string text)
        {
            string[] lines = (text ?? "").Split('\n');
            int n = 0;
            while (n < lines.Length && lines[n].StartsWith("> "))
            {
                n++;
            }
            if (n == 0)
            {
                return ("", text);
            }
            return (string.Join(" ", lines.Take(n).Select(l => l.Substring(2))), string.Join("\n", lines.Skip(n)).TrimStart('\n'));
        }

        /// <summary>The chat window showing this element</summary>
        internal static ClaudeChatWindow WindowOf(VisualElement element)
        {
            return (Resources.FindObjectsOfTypeAll<ClaudeChatWindow>().FirstOrDefault(w => w.rootVisualElement.panel == element.panel));
        }

        /// <summary>A click on a reply's quote: the message it answers, the nearest one above with those words (a quote
        /// keeps only the start of a message, on one line; a picture or a video is quoted by its kind and file name)</summary>
        private void JumpToQuote(string quote, VisualElement from)
        {
            string key = Regex.Replace(quote ?? "", @"\s+", " ").Trim().TrimEnd('…').TrimEnd();
            Match media = Regex.Match(key, @"^(?:Video|Picture): (.+)$");
            if (key.Length == 0)
            {
                return;
            }
            // a reply answers a message above it: the search starts at the turn before the reply's own, then goes up
            int start = _thread.Count;
            for (VisualElement e = from; e != null; e = e.parent)
            {
                string id = _turnViews.FirstOrDefault(v => v.Value == e).Key;
                if (id != null)
                {
                    start = _thread.FindIndex(a => a.id == id);
                    break;
                }
            }
            for (int i = start - 1; i >= 0; i--)
            {
                Ask ask = _thread[i];
                string answer = string.Join("\n\n", (ask.blocks ?? new List<AskBlock>()).Where(b => b.kind == "text").Select(b => b.text));
                string question = (ask.prompt ?? "") + "\n" + string.Join("\n", ask.images ?? new List<string>());
                bool inAnswer = Said(answer, key, media);
                if (inAnswer || Said(question, key, media))
                {
                    JumpTo(new PinInfo { id = ask.id, side = inAnswer ? "a" : "q" });
                    return;
                }
            }
        }

        private static bool Said(string text, string key, Match media)
        {
            if (media.Success)
            {
                return (text.Contains(media.Groups[1].Value) || text.Contains(Uri.EscapeDataString(media.Groups[1].Value)));
            }
            return (Regex.Replace(SplitQuote(text).rest, @"\s+", " ").Trim().StartsWith(key, StringComparison.Ordinal));
        }

        /// <summary>Reply on a picture or a video of the chat, quoted by its kind and file name (a message's own menu, when
        /// the media sits in an answer, already has one)</summary>
        private void MediaReplyItem(ContextualMenuPopulateEvent e)
        {
            string src = null;
            for (VisualElement v = e.target as VisualElement; v != null && v != _body; v = v.parent)
            {
                if (v.ClassListContains(MediaView.MediaClass) && v.userData is string s && !string.IsNullOrEmpty(s))
                {
                    src = s;
                    break;
                }
            }
            if (src == null || e.menu.MenuItems().Any(m => m is DropdownMenuAction a && a.name == "Reply"))
            {
                return;
            }
            string name = SentFile.Parse(src)?.name ?? Path.GetFileName(src.Split('?')[0]);
            string words = (MarkdownView.IsVideo(src) ? "Video: " : "Picture: ") + name;
            e.menu.AppendSeparator();
            e.menu.AppendAction("Reply", action => ReplyTo(words));
        }

        /// <summary>Right-click on a question or an answer: Reply, copy it whole, Pin or Unpin, beside the text's own Copy</summary>
        private void PinMenu(VisualElement target, Ask ask, string side, string words)
        {
            target.AddManipulator(new ContextualMenuManipulator(e =>
            {
                // as the dashboard's held message: Reply quotes it before the next question
                e.menu.AppendAction("Reply", action => ReplyTo(words),
                    string.IsNullOrWhiteSpace(words) ? DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal);
                // each paragraph is its own label and a selection cannot cross labels: the whole message, as written
                e.menu.AppendAction(side == "q" ? "Copy the whole question" : "Copy the whole answer", action => EditorGUIUtility.systemCopyBuffer = words ?? "",
                    string.IsNullOrWhiteSpace(words) ? DropdownMenuAction.Status.Disabled : DropdownMenuAction.Status.Normal);
                if (IsLocal(ask) || string.IsNullOrEmpty(_root))
                {
                    return;
                }
                bool pinned = IsPinned(ask.id, side);
                e.menu.AppendAction(pinned ? "Unpin" : "Pin", action => { _ = PinMessage(ask.id, side, !pinned, words); });
            }));
        }

        private void MarkPinned(VisualElement turn, string id)
        {
            foreach (VisualElement bubble in turn.Query(className: "q").ToList())
            {
                bubble.EnableInClassList("pinned", IsPinned(id, "q"));
            }
            turn.Q(className: "answer")?.EnableInClassList("pinned", IsPinned(id, "a"));
        }

        /// <summary>At once here, then the server's list (every device reads it with the conversation); put back as it
        /// was when the server refuses</summary>
        private async Task PinMessage(string id, string side, bool on, string words)
        {
            string root = _root;
            List<PinInfo> before = new List<PinInfo>(_pins);
            _pins.RemoveAll(p => p.id == id && p.side == side);
            if (on)
            {
                _pins.Add(new PinInfo { id = id, side = side, at = ClaudeText.NowMs(), text = Regex.Replace(words ?? "", @"\s+", " ").Trim() });
            }
            _pinAt = -1;
            RenderPins();
            try
            {
                List<PinInfo> now = await DashboardClient.Pin(root, id, side, on);
                if (root == _root)
                {
                    _pins = now;
                    RenderPins();
                }
            }
            catch (Exception e)
            {
                if (root == _root)
                {
                    _pins = before;
                    RenderPins();
                }
                Debug.LogWarning($"Claude chat: {(on ? "not pinned" : "not unpinned")}: {Reason(e)}");
            }
        }

        /// <summary>The bar under the tabs, as Telegram's: the newest pin; a click goes to it, the next click to the one
        /// before; the pin button lists them all, each to go to or unpin</summary>
        private void RenderPins()
        {
            if (_pinBar == null)
            {
                return;
            }
            foreach (KeyValuePair<string, VisualElement> view in _turnViews)
            {
                MarkPinned(view.Value, view.Key);
            }
            _pinBar.Clear();
            _pinBar.style.display = _pins.Count > 0 && !string.IsNullOrEmpty(_root) ? DisplayStyle.Flex : DisplayStyle.None;
            if (_pins.Count == 0)
            {
                return;
            }
            int i = _pinAt < 0 || _pinAt >= _pins.Count ? _pins.Count - 1 : _pinAt;
            PinInfo pin = _pins[i];
            VisualElement main = new VisualElement { tooltip = "Go to the pinned message" };
            main.AddToClassList("pin-main");
            Label title = new Label(_pins.Count > 1 ? $"Pinned message {i + 1} of {_pins.Count}" : "Pinned message");
            title.AddToClassList("pin-title");
            main.Add(title);
            Label words = new Label(PinWords(pin));
            words.AddToClassList("pin-words");
            main.Add(words);
            main.RegisterCallback<ClickEvent>(_ =>
            {
                JumpTo(pin);
                _pinAt = (i - 1 + _pins.Count) % _pins.Count;
                RenderPins();
            });
            _pinBar.Add(main);
            Button list = new Button { text = "≡", tooltip = "All pinned messages" };
            list.AddToClassList("icon-button");
            list.clicked += () => OpenPinList(list);
            _pinBar.Add(list);
        }

        /// <summary>Every pin in a list under its button, as the project list: the newest first, a click goes
        /// to it, the cross unpins it; a click beside it or Escape closes it</summary>
        private void OpenPinList(VisualElement button)
        {
            VisualElement root = rootVisualElement;
            VisualElement backdrop = new VisualElement { focusable = true };
            backdrop.AddToClassList("proj-backdrop");
            ScrollView box = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            box.AddToClassList("proj-list");
            box.AddToClassList("pin-list");
            box.style.right = Mathf.Max(6, root.worldBound.xMax - button.worldBound.xMax);
            box.style.top = button.worldBound.yMax - root.worldBound.y + 4;
            Label head = new Label(_pins.Count == 1 ? "1 pinned message" : $"{_pins.Count} pinned messages");
            head.AddToClassList("pin-list-head");
            box.Add(head);
            foreach (PinInfo p in Enumerable.Reverse(_pins))
            {
                PinInfo one = p;
                VisualElement row = new VisualElement();
                row.AddToClassList("proj-row");
                row.AddToClassList("pin-row");
                Label who = new Label(one.side == "q" ? "You" : "Claude");
                who.AddToClassList("pin-who");
                row.Add(who);
                Label words = new Label(PinWords(one));
                words.AddToClassList("pin-row-words");
                row.Add(words);
                Button unpin = new Button(() => { _ = PinMessage(one.id, one.side, false, one.text); backdrop.RemoveFromHierarchy(); }) { text = "×", tooltip = "Unpin" };
                unpin.AddToClassList("pin-unpin");
                row.Add(unpin);
                row.RegisterCallback<ClickEvent>(e => { if (e.target == unpin) return; backdrop.RemoveFromHierarchy(); JumpTo(one); });
                box.Add(row);
            }
            backdrop.Add(box);
            backdrop.RegisterCallback<ClickEvent>(e => { if (e.target == backdrop) backdrop.RemoveFromHierarchy(); });
            backdrop.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { backdrop.RemoveFromHierarchy(); e.StopPropagation(); } });
            root.Add(backdrop);
            backdrop.Focus();
        }

        private static string PinWords(PinInfo p)
        {
            string t = Regex.Replace(p.text ?? "", @"!\[[^\]]*\]\([^)]*\)", "");
            t = Regex.Replace(t, @"\[([^\]]+)\]\([^)]*\)", "$1");
            t = Regex.Replace(t, @"[*_`#>]", "").Trim();
            return (t.Length > 0 ? t : p.side == "q" ? "A question" : "An answer");
        }

        /// <summary>The pinned message brought into view and lit a moment; loaded first when it is further up</summary>
        private void JumpTo(PinInfo pin)
        {
            int index = _thread.FindIndex(a => a.id == pin.id);
            if (index < 0)
            {
                return;
            }
            if (index < _thread.Count - _shown)
            {
                _shown = _thread.Count - index;
                RenderThread(scrollToEnd: false);
            }
            _stick = false;
            _body.schedule.Execute(() =>
            {
                if (!_turnViews.TryGetValue(pin.id, out VisualElement turn))
                {
                    return;
                }
                VisualElement target = pin.side == "q" ? turn.Q(className: "q") ?? turn : turn.Q(className: "answer") ?? turn;
                _body.ScrollTo(target);
                RememberReadPlace(_body.verticalScroller.value);
                RenderToEnd();
                target.AddToClassList("pin-flash");
                target.schedule.Execute(() => target.RemoveFromClassList("pin-flash")).ExecuteLater(1200);
            }).ExecuteLater(60);
        }
    }
}
