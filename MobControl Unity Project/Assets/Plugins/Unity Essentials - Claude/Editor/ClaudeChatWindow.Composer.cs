// The box to ask: the draft kept per conversation, its own undo, the caret kept while unfocused, keys, the files waiting in it.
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
        // ---- The draft: what is typed and not sent, kept per conversation through a recompile, a restart, a tab change ----

        private string _draftKey;            // the conversation whose draft the box holds now
        private IVisualElementScheduledItem _draftSave;
        private bool _draftDirty;            // typed here since the last save: only then is it written (another Claude window on the
                                             // same conversation, its box empty, erased the draft when it closed)

        private string DraftKey { get { return ((_project ?? "") + "|" + (string.IsNullOrEmpty(_root) ? "new" : _root)); } }

        private void DraftChanged()
        {
            _draftDirty = true;
            _draftSave?.Pause();
            _draftSave = _input?.schedule.Execute(SaveDraftNow).StartingIn(300);
        }

        private void SaveDraftNow()
        {
            // the screenshot hook's window types and pastes for its tests: never into the user's own drafts
            if (_input == null || _draftKey == null || !_draftDirty || _forShots)
            {
                return;
            }
            ChatCache.SaveDraft(_draftKey, _input.value, _pics.Where(p => !p.StartsWith(UPLOADING)).ToList()); // one still going up is not kept
            _draftDirty = false;
        }

        /// <summary>Another conversation open (or the window rebuilt): the box takes that conversation's draft</summary>
        private void FollowDraft()
        {
            if (_input == null || _draftKey == DraftKey)
            {
                return;
            }
            SaveDraftNow();
            _draftKey = DraftKey;
            ChatCache.Draft draft = ChatCache.LoadDraft(_draftKey);
            _input.SetValueWithoutNotify(draft?.text ?? "");
            _keptCursor = _keptSelect = (draft?.text ?? "").Length; // coming back to it, the cursor is at the end
            _keptScroll = new Vector2(0f, float.MaxValue);
            _undo.Clear();
            _redo.Clear();
            _pics.Clear();
            if (draft?.pics != null)
            {
                _pics.AddRange(draft.pics);
            }
            RenderComposerPics();
            _draftDirty = false; // read, not typed
        }

        // ---- The box's own undo: UI Toolkit's text field has none ----

        private readonly List<KeyValuePair<string, int>> _undo = new List<KeyValuePair<string, int>>();
        private readonly List<KeyValuePair<string, int>> _redo = new List<KeyValuePair<string, int>>();
        private double _lastTyped, _undoneAt;
        private bool _undoing;
        private const double TYPING_PAUSE = 1.0; // a pause this long starts a new undo step, as text editors group words
        private const int UNDO_STEPS = 200;

        private void RememberTyping(string previous)
        {
            if (_undoing)
            {
                return;
            }
            double now = EditorApplication.timeSinceStartup;
            if (_undo.Count == 0 || now - _lastTyped > TYPING_PAUSE)
            {
                _undo.Add(new KeyValuePair<string, int>(previous ?? "", Mathf.Min(_input.cursorIndex, (previous ?? "").Length)));
                if (_undo.Count > UNDO_STEPS)
                {
                    _undo.RemoveAt(0);
                }
            }
            _lastTyped = now;
            _redo.Clear();
        }

        private void UndoTyping(bool redo)
        {
            // Cmd+Z reaches the box twice (the key, then the Edit menu's command): one step only
            double now = EditorApplication.timeSinceStartup;
            if (now - _undoneAt < 0.1)
            {
                return;
            }
            _undoneAt = now;
            List<KeyValuePair<string, int>> from = redo ? _redo : _undo, to = redo ? _undo : _redo;
            if (from.Count == 0)
            {
                return;
            }
            KeyValuePair<string, int> step = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            to.Add(new KeyValuePair<string, int>(_input.value ?? "", _input.cursorIndex));
            _undoing = true;
            _input.value = step.Key;
            _undoing = false;
            _input.SelectRange(step.Value, step.Value);
            _lastTyped = 0; // the next key typed starts its own step
        }

        // ---- The cursor and the scroll kept while the box is not focused ----

        private int _keptCursor = -1, _keptSelect = -1;
        private Vector2 _keptScroll;
        private double _clickedAt;

        private void KeepCaret()
        {
            _keptCursor = _input.cursorIndex;
            _keptSelect = _input.selectIndex;
            ScrollView scroll = _input.Q<ScrollView>();
            _keptScroll = scroll != null ? scroll.scrollOffset : Vector2.zero;
        }

        private void RestoreCaret()
        {
            if (_keptCursor < 0 || EditorApplication.timeSinceStartup - _clickedAt < 0.3)
            {
                return;
            }
            int length = (_input.value ?? "").Length;
            int cursor = Mathf.Min(_keptCursor, length), select = Mathf.Min(_keptSelect, length);
            Vector2 offset = _keptScroll;
            // after the field's own focus handling, which moves both
            _input.schedule.Execute(() =>
            {
                _input.SelectRange(cursor, select);
                ScrollView scroll = _input.Q<ScrollView>();
                if (scroll != null)
                {
                    scroll.scrollOffset = offset;
                }
            });
        }

        private void OnInputKey(KeyDownEvent e)
        {
            if (e.actionKey && (e.keyCode == KeyCode.Z || e.keyCode == KeyCode.Y))
            {
                UndoTyping(e.keyCode == KeyCode.Y || e.shiftKey);
                e.StopImmediatePropagation();
                _input.focusController?.IgnoreEvent(e);
                return;
            }
            // an arrow on a selection lands at its end (down, right) or its start (up, left), as in any Mac text box;
            // Unity's field went to the first character (Cmd+A then down)
            bool arrow = e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.RightArrow || e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.LeftArrow;
            if (arrow && !e.shiftKey && _input.cursorIndex != _input.selectIndex)
            {
                bool toEnd = e.keyCode == KeyCode.DownArrow || e.keyCode == KeyCode.RightArrow;
                int at = toEnd ? Mathf.Max(_input.cursorIndex, _input.selectIndex) : Mathf.Min(_input.cursorIndex, _input.selectIndex);
                _input.SelectRange(at, at);
                e.StopImmediatePropagation();
                _input.focusController?.IgnoreEvent(e);
                return;
            }
            if (e.keyCode == KeyCode.V && e.actionKey && !e.shiftKey && PastePicture())
            {
                e.StopImmediatePropagation();
                _input.focusController?.IgnoreEvent(e);
                return;
            }
            bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter || e.character == '\n';
            if (!enter)
            {
                return;
            }
            if (e.shiftKey)
            {
                // Shift+Enter: a new line. The field let the key through without writing one, so it is written here
                if (e.keyCode != KeyCode.None)
                {
                    InsertNewLine();
                }
                e.StopImmediatePropagation();
                _input.focusController?.IgnoreEvent(e);
                return;
            }
            // Enter sends, as in the dashboard; the text field gets neither the key nor its newline character
            if (e.keyCode != KeyCode.None)
            {
                _ = Send();
            }
            e.StopImmediatePropagation();
            _input.focusController?.IgnoreEvent(e);
        }

        private void InsertNewLine()
        {
            int from = Mathf.Min(_input.cursorIndex, _input.selectIndex), to = Mathf.Max(_input.cursorIndex, _input.selectIndex);
            string text = _input.value ?? "";
            from = Mathf.Clamp(from, 0, text.Length);
            to = Mathf.Clamp(to, from, text.Length);
            _input.value = text.Substring(0, from) + "\n" + text.Substring(to);
            _input.SelectRange(from + 1, from + 1);
        }

        private void RenderComposerPics()
        {
            DraftChanged(); // a picture added or removed is part of the draft
            PlaceRecordButton(); // the box is built (ClaudeChatWindow.Record.cs)
            _composerPics.Clear();
            for (int i = 0; i < _pics.Count; i++)
            {
                int at = i;
                VisualElement wrap = new VisualElement();
                wrap.AddToClassList("pic-chip");
                string item = _pics[i];
                string next = i + 1 < _pics.Count ? _pics[i + 1] : null;
                if (IsPicture(item) && DrawingChip.IsNote(NameOf(next)))
                {
                    // a drawing: its picture and its note, one chip, removed together
                    wrap.Add(DrawingChip.Element(item, next.StartsWith(UPLOADING) ? NameOf(next) : next, NameOf(next), 72));
                    Button both = new Button(() => { _pics.RemoveRange(at, 2); RenderComposerPics(); }) { text = "×" };
                    both.AddToClassList("pic-remove");
                    wrap.Add(both);
                    _composerPics.Add(wrap);
                    i++;
                    continue;
                }
                if (item.StartsWith(UPLOADING))
                {
                    Label going = new Label($"Uploading {item.Substring(item.IndexOf(':', UPLOADING.Length) + 1)}...");
                    going.AddToClassList("file-chip");
                    going.AddToClassList("file-going");
                    wrap.Add(going);
                }
                else if (SentFile.Parse(item) is SentFile file)
                {
                    wrap.Add(FileChip(item, file));
                }
                else
                {
                    wrap.Add(Pictures.Element(item, 200, height: 72)); // big enough to see which screenshot it is
                }
                Button remove = new Button(() => { _pics.RemoveAt(at); RenderComposerPics(); }) { text = "×" };
                remove.AddToClassList("pic-remove");
                wrap.Add(remove);
                _composerPics.Add(wrap);
            }
        }
    }
}
