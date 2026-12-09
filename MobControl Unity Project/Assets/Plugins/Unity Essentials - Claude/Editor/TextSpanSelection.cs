using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A selection dragged across the chat's texts, as on a web page: each paragraph, list item or table cell is a label
    /// of its own, and UI Toolkit selects inside one label only. Once a drag leaves the label it started in, this takes
    /// over: the labels between are selected whole, the two ends from the point under the pointer, and Cmd+C (Ctrl+C)
    /// copies the lot. Unity's own highlight is drawn on each label (it draws only on the focused one by itself).
    /// Built on Unity internals found by reflection (the same in 6000.0 to 6000.6); when one is missing, a drag
    /// selects inside one label as before.
    /// </summary>
    internal sealed class TextSpanSelection
    {
        private static readonly PropertyInfo Manipulator = typeof(TextElement).GetProperty("selectingManipulator", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo DrawHighlightingMethod = typeof(TextElement).GetMethod("DrawHighlighting", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo Utilities = Manipulator?.PropertyType.GetField("m_SelectingUtilities", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo MoveCursor = Utilities?.FieldType.GetMethod("MoveCursorToPosition_Internal", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly PropertyInfo SelectedText = Utilities?.FieldType.GetProperty("selectedText", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        // the text's layout is kept in one buffer shared by every label: made again for this one before it is asked
        private static readonly PropertyInfo Handle = typeof(TextElement).GetProperty("uitkTextHandle", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo Layout = Handle?.PropertyType.GetMethod("ComputeSettingsAndUpdate", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        // on the Advanced Text Generator a label's layout lasts one frame unless kept, as Unity keeps the focused label's
        // (its character count reads 0 otherwise, so the span found nothing in it): kept while the span holds it
        private static readonly MethodInfo Keep = Handle?.PropertyType.GetMethod("AddToPermanentCacheAndGenerateMesh", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo Release = Handle?.PropertyType.GetMethod("RemoveFromPermanentCache", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        // a label on the Advanced Text Generator has no textInfo (the highlight above logs and throws there): it draws with this one, as Unity does
        private static readonly MethodInfo DrawNativeHighlightingMethod = typeof(TextElement).GetMethod("DrawNativeHighlighting", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo UseAdvancedText = Handle?.PropertyType.GetProperty("useAdvancedText", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        // set without notice: a notice makes the label the panel's one selected text, which clears the one before
        private static readonly MethodInfo SetCursor = Utilities?.FieldType.GetMethod("SetCursorIndexWithoutNotify", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly MethodInfo SetSelect = Utilities?.FieldType.GetMethod("SetSelectIndexWithoutNotify", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        private static readonly bool Works = DrawHighlightingMethod != null && MoveCursor != null && SelectedText != null && SetCursor != null && SetSelect != null && Layout != null;

        private readonly VisualElement _texts; // the chat's content: the labels a selection may run over
        private readonly List<TextElement> _order = new List<TextElement>();
        private readonly List<TextElement> _span = new List<TextElement>();
        private readonly HashSet<TextElement> _hooked = new HashSet<TextElement>();
        private TextElement _anchor;
        private int _anchorIndex;
        private bool _pressed, _spanning;

        public TextSpanSelection(VisualElement root, VisualElement texts)
        {
            _texts = texts;
            if (!Works)
            {
                return;
            }
            root.RegisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerMoveEvent>(OnRootMove, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(OnRootUp, TrickleDown.TrickleDown);
            root.RegisterCallback<KeyDownEvent>(OnKey, TrickleDown.TrickleDown);
            root.RegisterCallback<ValidateCommandEvent>(e => { if (e.commandName == "Copy" && _span.Count > 1) e.StopPropagation(); }, TrickleDown.TrickleDown);
            root.RegisterCallback<ExecuteCommandEvent>(e => { if (e.commandName == "Copy" && _span.Count > 1) { Copy(); e.StopPropagation(); } }, TrickleDown.TrickleDown);
        }

        /// <summary>The whole selection as text, the blocks apart as in the answer; empty when it is inside one label</summary>
        public string Text
        {
            get
            {
                if (_span.Count < 2)
                {
                    return ("");
                }
                StringBuilder sb = new StringBuilder();
                TextElement before = null;
                foreach (TextElement t in _span)
                {
                    string part = Selected(t);
                    if (before != null)
                    {
                        sb.Append(before.parent == t.parent && t.ClassListContains("md-td") ? "\t" : Joined(before) && Joined(t) ? "\n" : "\n\n");
                    }
                    // a list item keeps its bullet or number (a label of its own, not selectable) when taken from its start
                    if (t.ClassListContains("md-li-text") && t.selection.cursorIndex * t.selection.selectIndex == 0 && t.parent?.Q<Label>(className: "md-li-mark") is Label mark)
                    {
                        sb.Append(mark.text == "•" ? "- " : mark.text + " ");
                    }
                    sb.Append(part);
                    before = t;
                }
                return (sb.ToString());
            }
        }

        // list items and table rows follow each other line by line; paragraphs, headings and code a blank line apart
        private static bool Joined(TextElement t)
        {
            return (t.ClassListContains("md-li-text") || t.ClassListContains("md-td"));
        }

        public void Copy()
        {
            EditorGUIUtility.systemCopyBuffer = Text;
        }

        private void OnDown(PointerDownEvent e)
        {
            if (e.button != 0)
            {
                return;
            }
            Clear();
            _anchor?.UnregisterCallback<PointerMoveEvent>(OnAnchorMove, TrickleDown.TrickleDown);
            _anchor?.UnregisterCallback<PointerUpEvent>(OnAnchorUp, TrickleDown.TrickleDown);
            _anchor = SelectableAt(e.target as VisualElement);
            _pressed = _anchor != null;
            _spanning = false;
            // the label pressed captures the pointer, and a captured move or release goes to it alone, never through
            // the window's root: heard on the label itself
            _anchor?.RegisterCallback<PointerMoveEvent>(OnAnchorMove, TrickleDown.TrickleDown);
            _anchor?.RegisterCallback<PointerUpEvent>(OnAnchorUp, TrickleDown.TrickleDown);
        }

        private void OnAnchorMove(PointerMoveEvent e)
        {
            OnMove(e);
            if (_spanning)
            {
                e.StopImmediatePropagation(); // the label's own selection must not move back
            }
        }

        private void OnAnchorUp(PointerUpEvent e)
        {
            OnUp(e);
        }

        // the root hears what the label pressed does not (the pointer not captured); what reaches that label is its own
        private void OnRootMove(PointerMoveEvent e)
        {
            if (e.target != _anchor)
            {
                OnMove(e);
            }
        }

        private void OnRootUp(PointerUpEvent e)
        {
            if (e.target != _anchor)
            {
                OnUp(e);
            }
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (!_pressed)
            {
                return;
            }
            if ((e.pressedButtons & 1) == 0 && !_anchor.HasPointerCapture(e.pointerId))
            {
                _pressed = false; // let go outside the window: its release never came here
                return;
            }
            if (!_spanning)
            {
                // inside the label it started in, Unity's own selection does it all (words on a double click too)
                if (Contains(_anchor, e.position) || _anchor.panel == null)
                {
                    return;
                }
                _anchorIndex = _anchor.selection.selectIndex;
                _order.Clear();
                _texts.Query<TextElement>().ForEach(t =>
                {
                    if (t.selection.isSelectable && t.resolvedStyle.display != DisplayStyle.None)
                    {
                        _order.Add(t);
                    }
                });
                _spanning = _order.Contains(_anchor);
                if (!_spanning)
                {
                    return;
                }
            }
            TextElement target = Nearest(e.position, out int index);
            if (target != null)
            {
                Select(target, index);
            }
            e.StopPropagation(); // the label the drag started in must not move its own selection back
        }

        private void OnUp(PointerUpEvent e)
        {
            if (!_pressed)
            {
                return;
            }
            _pressed = false;
            if (_spanning)
            {
                // the label the drag started in has the pointer back: whatever it does on release, the span stays as drawn
                List<(TextElement t, int cursor, int select)> kept = new List<(TextElement, int, int)>();
                foreach (TextElement t in _span)
                {
                    kept.Add((t, t.selection.cursorIndex, t.selection.selectIndex));
                }
                _anchor.schedule.Execute(() =>
                {
                    foreach ((TextElement t, int cursor, int select) k in kept)
                    {
                        if (_span.Contains(k.t))
                        {
                            Set(k.t, k.cursor, k.select);
                            k.t.MarkDirtyRepaint();
                        }
                    }
                });
            }
        }

        private void OnKey(KeyDownEvent e)
        {
            if (_span.Count > 1 && e.keyCode == KeyCode.C && (e.commandKey || e.ctrlKey))
            {
                Copy();
                e.StopPropagation();
            }
        }

        /// <summary>From the label the drag started in to the one under the pointer, in reading order</summary>
        private void Select(TextElement target, int index)
        {
            int a = _order.IndexOf(_anchor), b = _order.IndexOf(target);
            if (a < 0 || b < 0)
            {
                return;
            }
            int lo = Mathf.Min(a, b), hi = Mathf.Max(a, b);
            foreach (TextElement t in _span)
            {
                int at = _order.IndexOf(t);
                if (at < lo || at > hi)
                {
                    t.selection.SelectNone();
                    Unkeep(t);
                    t.MarkDirtyRepaint();
                }
            }
            _span.Clear();
            for (int i = lo; i <= hi; i++)
            {
                TextElement t = _order[i];
                if (a == b)
                {
                    Set(t, index, _anchorIndex);
                }
                else if (t == _anchor)
                {
                    Set(t, a < b ? End(t) : 0, _anchorIndex);
                }
                else if (t == target)
                {
                    Set(t, index, a < b ? 0 : End(t));
                }
                else
                {
                    Set(t, End(t), 0);
                }
                _span.Add(t);
                if (_hooked.Add(t))
                {
                    t.generateVisualContent += mgc => Paint(t, mgc);
                }
                t.MarkDirtyRepaint();
            }
        }

        private void Paint(TextElement t, MeshGenerationContext mgc)
        {
            // the focused label draws its own highlight
            if (_span.Count > 1 && _span.Contains(t) && t.focusController?.focusedElement != t && t.selection.HasSelection())
            {
                MethodInfo draw = IsAdvanced(t) ? DrawNativeHighlightingMethod : DrawHighlightingMethod;
                if (draw == null)
                {
                    return;
                }
                try
                {
                    draw.Invoke(t, new object[] { mgc });
                }
                catch (TargetInvocationException)
                {
                    // a label laid out again mid-drag: drawn on the next repaint
                }
            }
        }

        private void Clear()
        {
            foreach (TextElement t in _span)
            {
                t.selection.SelectNone();
                Unkeep(t);
                t.MarkDirtyRepaint();
            }
            _span.Clear();
        }

        // the focused label's layout is Unity's to keep (it lets it go when the label loses focus)
        private static void Unkeep(TextElement t)
        {
            if (Release != null && IsAdvanced(t) && t.focusController?.focusedElement != t)
            {
                Release.Invoke(Handle.GetValue(t), null);
            }
        }

        private static bool IsAdvanced(TextElement t)
        {
            return (UseAdvancedText != null && UseAdvancedText.GetValue(Handle.GetValue(t)) is true);
        }

        /// <summary>The label nearest the pointer and the place in it: its start above it, its end below it</summary>
        private TextElement Nearest(Vector2 p, out int index)
        {
            TextElement best = null;
            float bestDistance = float.MaxValue;
            foreach (TextElement t in _order)
            {
                Rect r = t.worldBound;
                float dx = p.x < r.xMin ? r.xMin - p.x : p.x > r.xMax ? p.x - r.xMax : 0;
                float dy = p.y < r.yMin ? r.yMin - p.y : p.y > r.yMax ? p.y - r.yMax : 0;
                float distance = dy * 1000 + dx; // a line above or below counts before one beside
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = t;
                }
            }
            index = 0;
            if (best == null)
            {
                return (null);
            }
            Rect bound = best.worldBound;
            Rect content = best.contentRect;
            Vector2 local = best.WorldToLocal(p);
            index = p.y < bound.yMin ? 0 : p.y > bound.yMax ? End(best) : IndexAt(best, new Vector2(Mathf.Clamp(local.x, content.xMin, content.xMax), Mathf.Clamp(local.y, content.yMin + 0.5f, content.yMax - 0.5f)));
            return (best);
        }

        private static void Set(TextElement t, int cursor, int select)
        {
            object utilities = Utilities.GetValue(Manipulator.GetValue(t));
            SetCursor.Invoke(utilities, new object[] { cursor });
            SetSelect.Invoke(utilities, new object[] { select });
        }

        /// <summary>The place in a label's text at a point of it, as a click there puts the caret</summary>
        private static int IndexAt(TextElement t, Vector2 local)
        {
            LaidOut(t);
            MoveCursor.Invoke(Utilities.GetValue(Manipulator.GetValue(t)), new object[] { local - t.contentRect.min, false });
            return (t.selection.cursorIndex);
        }

        // the end of its text: Unity clamps an index to the label's characters (a point at the end of its last line found
        // 0 on the Advanced Text Generator; SelectAll would do, but it leaves the label's indices out of step after)
        private static int End(TextElement t)
        {
            LaidOut(t);
            object utilities = Utilities.GetValue(Manipulator.GetValue(t));
            SetCursor.Invoke(utilities, new object[] { int.MaxValue });
            return (t.selection.cursorIndex);
        }

        private static void LaidOut(TextElement t)
        {
            object handle = Handle.GetValue(t);
            if (Keep != null && IsAdvanced(t))
            {
                Keep.Invoke(handle, null);
                return;
            }
            Layout.Invoke(handle, null);
        }

        private static string Selected(TextElement t)
        {
            LaidOut(t);
            object utilities = Utilities.GetValue(Manipulator.GetValue(t));
            return (SelectedText.GetValue(utilities) as string ?? "");
        }

        private static bool Contains(VisualElement e, Vector2 p)
        {
            return (e.worldBound.Contains(p));
        }

        private static TextElement SelectableAt(VisualElement e)
        {
            for (; e != null; e = e.parent)
            {
                if (e is TextElement t && t.selection.isSelectable)
                {
                    return (t);
                }
            }
            return (null);
        }
    }
}
