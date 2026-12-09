using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A conversation tab drawn like Chrome's: rounded
    /// top corners on a darker strip, the open tab in the page's colour joined to it by two small outward curves, thin
    /// separators between closed tabs, a close cross on the open or hovered tab. Here the cross hides the conversation.
    /// </summary>
    public class ChromeTab : VisualElement
    {
        private readonly Label _title;
        private const float DRAG_THRESHOLD = 5f; // under it a press is a click, not a drag
        private float _grabDx;
        private bool _pressed, _dragging, _dropped;

        /// <summary>Claude is answering in this conversation: its mark turns before the title, as on the dashboard. The
        /// mark's own timer moves only its rotation (ten steps a second), nothing else is redrawn</summary>
        public bool Working
        {
            set
            {
                if (value && _mark == null)
                {
                    _mark = new ClaudeMark(12) { Spinning = true };
                    _mark.style.marginRight = 6;
                    Insert(0, _mark);
                }
            }
        }

        private ClaudeMark _mark;

        /// <summary>An answer came in this conversation while another one was open: an orange dot after the title, until opened</summary>
        public bool Unread
        {
            set
            {
                if (value && _dot == null)
                {
                    _dot = new VisualElement { tooltip = "New answer" };
                    _dot.AddToClassList("ctab-dot");
                    Insert(IndexOf(_title) + 1, _dot);
                }
            }
        }

        private VisualElement _dot;

        /// <summary>The conversation this tab shows (null: the new one, not movable)</summary>
        public string ConversationId { get; set; }

        /// <summary>Raised on release after a drag: the tabs are already in their new order</summary>
        public event Action Dropped;

        /// <summary>The right click's menu (Rename, Open in...); none: the right click renames</summary>
        public Action Menu;

        public ChromeTab(string title, bool open, Action select, Action rename, Action close)
        {
            AddToClassList("ctab");
            EnableInClassList("ctab-on", open);
            tooltip = title;
            _title = new Label(title);
            _title.AddToClassList("ctab-title");
            Add(_title);
            // no close action: no cross (the project's only tab, "Main chat")
            if (close != null)
            {
                Button cross = new Button(close) { text = "×", tooltip = "Hide this conversation (on every device)" };
                cross.AddToClassList("ctab-x");
                // the cross is its own click: it must not also open the tab under it
                cross.RegisterCallback<ClickEvent>(e => e.StopPropagation());
                Add(cross);
            }
            if (open)
            {
                Add(new Curve(right: false));
                Add(new Curve(right: true));
            }
            // right click: its menu (Rename, Open in...), else it renames as the double click does
            // on release, not on the press: the field opened under a held button lost its focus again at once
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == 1 && ConversationId != null && !(e.target is VisualElement t && t.GetFirstAncestorOfType<TextField>() != null))
                {
                    if (Menu != null)
                    {
                        Menu();
                    }
                    else
                    {
                        rename();
                    }
                }
            });
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<PointerMoveEvent>(OnPointerMove);
            RegisterCallback<PointerUpEvent>(OnPointerUp);
            RegisterCallback<ClickEvent>(e =>
            {
                if (_dropped)
                {
                    return; // the release ending a drag is not a click on the tab
                }
                if (e.clickCount == 2)
                {
                    rename();
                }
                else if (!open)
                {
                    select();
                }
            });
        }

        // ---- Dragging: a copy of the tab follows the pointer on top of the row, the tab itself is the empty slot that moves
        // among the others live. Moving the tab itself drew it under the tabs after it (their text showed through it) and
        // made its offset depend on a layout one frame late.

        private VisualElement _ghost;
        private bool _awaitingLayout; // moved in the row: the others' positions are stale until the next layout

        /// <summary>A drag is going on: the window does not rebuild the row under it</summary>
        public bool IsDragging { get { return (_dragging); } }

        /// <summary>The title is being renamed in place: a redraw of the row would throw the field away</summary>
        public bool IsEditing { get; private set; }

        private void OnPointerDown(PointerDownEvent e)
        {
            VisualElement target = e.target as VisualElement;
            // the cross is its own click and the rename field its own gestures
            if (e.button != 0 || ConversationId == null || target == null || target.ClassListContains("ctab-x") || target.GetFirstAncestorOfType<TextField>() != null)
            {
                return;
            }
            _pressed = true;
            _dragging = false;
            _dropped = false;
            _grabDx = e.position.x - worldBound.x; // where in the tab it was grabbed: the copy keeps that point under the pointer
            this.CapturePointer(e.pointerId);
        }

        private void OnPointerMove(PointerMoveEvent e)
        {
            if (!_pressed)
            {
                return;
            }
            float left = parent.WorldToLocal(e.position).x - _grabDx; // the copy's left edge, in the row's space
            if (!_dragging)
            {
                if (Mathf.Abs(left - layout.x) < DRAG_THRESHOLD)
                {
                    return;
                }
                StartDrag();
            }
            _ghost.style.left = left;
            if (!_awaitingLayout)
            {
                TakePlace(left, left + layout.width);
            }
        }

        private void StartDrag()
        {
            _dragging = true;
            _ghost = new VisualElement { pickingMode = PickingMode.Ignore };
            _ghost.AddToClassList("ctab");
            _ghost.AddToClassList("ctab-on");
            _ghost.AddToClassList("ctab-ghost");
            Label title = new Label(_title.text);
            title.AddToClassList("ctab-title");
            _ghost.Add(title);
            _ghost.style.top = layout.y;
            _ghost.style.width = layout.width;
            parent.Add(_ghost); // last child: drawn over every tab
            style.visibility = Visibility.Hidden;
            RegisterCallback<GeometryChangedEvent>(LayoutCaughtUp);
        }

        /// <summary>The slot moves past a tab as soon as the dragged copy's leading edge crosses that tab's middle (Chrome)</summary>
        private void TakePlace(float left, float right)
        {
            int self = parent.IndexOf(this);
            VisualElement passed = null;
            foreach (VisualElement child in parent.Children())
            {
                ChromeTab other = child as ChromeTab;
                if (other == null || other == this || other.ConversationId == null)
                {
                    continue;
                }
                float middle = other.layout.center.x;
                bool isBefore = parent.IndexOf(other) < self;
                if (isBefore && left < middle && passed == null)
                {
                    passed = other; // the first tab on the left whose middle the copy went past
                }
                else if (!isBefore && right > middle)
                {
                    passed = other; // the last tab on the right whose middle the copy went past
                }
            }
            if (passed == null)
            {
                return;
            }
            if (parent.IndexOf(passed) < self)
            {
                PlaceBehind(passed);
            }
            else
            {
                PlaceInFront(passed);
            }
            _awaitingLayout = true;
        }

        private void LayoutCaughtUp(GeometryChangedEvent e)
        {
            _awaitingLayout = false;
        }

        private void OnPointerUp(PointerUpEvent e)
        {
            if (!_pressed)
            {
                return;
            }
            _pressed = false;
            this.ReleasePointer(e.pointerId);
            if (!_dragging)
            {
                return;
            }
            UnregisterCallback<GeometryChangedEvent>(LayoutCaughtUp);
            _ghost.RemoveFromHierarchy();
            _ghost = null;
            _awaitingLayout = false;
            style.visibility = StyleKeyword.Null;
            _dragging = false;
            // the click that follows this release is still to come: the flag is cleared after it
            _dropped = true;
            schedule.Execute(() => _dropped = false);
            Dropped?.Invoke();
        }

        /// <summary>The title replaced by a field (double-click), as renaming a tab in place</summary>
        public void EditTitle(Action<string> done)
        {
            TextField field = new TextField { value = _title.text };
            field.AddToClassList("ctab-edit");
            _title.style.display = DisplayStyle.None;
            Insert(0, field);
            IsEditing = true;
            bool finished = false;
            void Finish(bool keep)
            {
                if (finished)
                {
                    return;
                }
                finished = true;
                IsEditing = false;
                string typed = field.value.Trim();
                if (keep && typed.Length > 0 && typed != _title.text)
                {
                    _title.text = typed; // at once: the old name must not show while the dashboard is told
                    tooltip = typed;
                    done(typed);
                }
                field.RemoveFromHierarchy();
                _title.style.display = DisplayStyle.Flex;
            }
            field.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    Finish(true);
                }
                else if (e.keyCode == KeyCode.Escape)
                {
                    Finish(false);
                }
            }, TrickleDown.TrickleDown);
            double openedAt = EditorApplication.timeSinceStartup;
            field.RegisterCallback<FocusOutEvent>(_ =>
            {
                // the window settles its own focus right after opening (a right click's menu, the refresh): take it back
                // rather than end the edit before a key was typed
                if (!finished && EditorApplication.timeSinceStartup - openedAt < 0.4)
                {
                    field.schedule.Execute(() => field.Focus());
                    return;
                }
                Finish(true);
            });
            field.schedule.Execute(() => { field.Focus(); field.SelectAll(); }).ExecuteLater(30);
        }

        /// <summary>One of the open tab's two outward curves at its foot, in the tab's own colour</summary>
        private class Curve : VisualElement
        {
            private const float SIZE = 8f;
            private readonly bool _right;

            public Curve(bool right)
            {
                _right = right;
                pickingMode = PickingMode.Ignore;
                AddToClassList("ctab-curve");
                style.position = Position.Absolute;
                style.width = SIZE;
                style.height = SIZE;
                style.bottom = 0;
                if (right)
                {
                    style.right = -SIZE;
                }
                else
                {
                    style.left = -SIZE;
                }
                generateVisualContent -= Draw;
                generateVisualContent += Draw;
            }

            private void Draw(MeshGenerationContext ctx)
            {
                Painter2D p = ctx.painter2D;
                p.fillColor = parent.resolvedStyle.backgroundColor;
                p.BeginPath();
                if (!_right)
                {
                    // the corner left of the tab: filled outside a quarter circle centred at its top left
                    p.MoveTo(new Vector2(SIZE, 0));
                    p.LineTo(new Vector2(SIZE, SIZE));
                    p.LineTo(new Vector2(0, SIZE));
                    p.Arc(Vector2.zero, SIZE, 90f, 0f, ArcDirection.CounterClockwise);
                }
                else
                {
                    p.MoveTo(Vector2.zero);
                    p.LineTo(new Vector2(0, SIZE));
                    p.LineTo(new Vector2(SIZE, SIZE));
                    p.Arc(new Vector2(SIZE, 0), SIZE, 90f, 180f, ArcDirection.Clockwise);
                }
                p.ClosePath();
                p.Fill();
            }
        }
    }
}
