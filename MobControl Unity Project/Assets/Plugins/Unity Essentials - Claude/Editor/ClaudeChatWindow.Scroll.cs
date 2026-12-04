// Scrolling: back to the end, the place read kept through redraws and resizes, earlier questions loaded at the top.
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
        /// <summary>Shown only scrolled up; its mark turns while Claude works, orange once the answer is ready</summary>
        private void RenderToEnd()
        {
            if (_toEnd == null)
            {
                return;
            }
            _toEnd.style.display = _stick || _thread.Count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            _toEndMark.Spinning = _thread.Any(a => a.IsWorking);
            _toEnd.EnableInClassList("to-end-ready", _answerReady);
            _toEnd.tooltip = _answerReady ? "Answer ready: go to the end" : "Go to the end";
        }

        private void GoToEnd()
        {
            _stick = true;
            _answerReady = false;
            _readPath.Clear();
            _readTurn = null;
            float high = Mathf.Max(0, _body.contentContainer.layout.height - _body.contentViewport.layout.height);
            _body.verticalScroller.highValue = high;
            _body.scrollOffset = new Vector2(0, high);
            RenderToEnd();
        }

        /// <summary>
        /// The paragraph, line or picture at the top of the view, and how far into it: what a resize keeps in front of
        /// him. The smallest element there, not its whole message: a message rewraps, its text above the view grows
        /// or shrinks, and the view drifted to another message.
        /// </summary>
        // the place read, by its question's id and a path inside that question only: a redraw (a refresh, the turn Claude
        // writes, earlier questions loaded above) rebuilds the chat and changes every position in it, and a path from the
        // chat's top then pointed elsewhere, so the view drifted while pictures above came in
        private string _readTurn;

        private void RememberReadPlace(float v)
        {
            _readPath.Clear();
            _readTurn = null;
            if (_stick)
            {
                return;
            }
            float viewTop = _body.contentViewport.worldBound.y;
            VisualElement hit = Deepest(_body.contentContainer, viewTop);
            if (hit == null || hit.worldBound.height <= 0)
            {
                return;
            }
            // the question it belongs to: its turn is a direct child of the chat (hierarchy.parent: parent skips a scroll
            // view's or a foldout's inner container)
            List<int> path = new List<int>();
            VisualElement e = hit;
            while (e != null && e.hierarchy.parent != _body.contentContainer)
            {
                if (e.hierarchy.parent == null)
                {
                    return;
                }
                path.Insert(0, e.hierarchy.parent.hierarchy.IndexOf(e));
                e = e.hierarchy.parent;
            }
            string id = e == null ? null : _turnViews.FirstOrDefault(t => t.Value == e).Key;
            if (id == null)
            {
                // the "earlier" button or the waiting message: the first question below, the view a little above it
                KeyValuePair<string, VisualElement> below = _turnViews.Where(t => t.Value.worldBound.y >= viewTop).OrderBy(t => t.Value.worldBound.y).FirstOrDefault();
                if (below.Value == null)
                {
                    return;
                }
                _readTurn = below.Key;
                _readRatio = (viewTop - below.Value.worldBound.y) / Mathf.Max(1, below.Value.worldBound.height);
                return;
            }
            _readTurn = id;
            _readPath.AddRange(path);
            _readRatio = Mathf.Clamp01((viewTop - hit.worldBound.y) / hit.worldBound.height);
        }

        private VisualElement ReadAnchor()
        {
            if (_readTurn == null || !_turnViews.TryGetValue(_readTurn, out VisualElement turn) || turn.panel == null)
            {
                return (null);
            }
            VisualElement e = turn;
            foreach (int i in _readPath)
            {
                if (i < 0 || i >= e.hierarchy.childCount)
                {
                    return (turn); // the turn changed inside (Claude wrote on): the turn itself
                }
                e = e.hierarchy[i];
            }
            return (e);
        }

        private static VisualElement Deepest(VisualElement parent, float y)
        {
            foreach (VisualElement child in parent.hierarchy.Children()) // the real tree: a foldout's own toggle included
            {
                Rect r = child.worldBound;
                if (r.yMax <= y || r.height <= 0 || child.resolvedStyle.display == DisplayStyle.None)
                {
                    continue; // hidden: a folded step
                }
                if (r.y > y)
                {
                    return (child); // a gap between two: the next one down
                }
                if (child is TextElement || child is Image || child.hierarchy.childCount == 0)
                {
                    return (child);
                }
                return (Deepest(child, y) ?? child);
            }
            return (null);
        }

        private void KeepPlace()
        {
            // where the view should start, decided in this same layout pass: waiting a frame drew the old place once
            // and the text jumped while resizing
            float high = Mathf.Max(0, _body.contentContainer.layout.height - _body.contentViewport.layout.height);
            float target;
            if (_anchorFromEnd >= 0)
            {
                target = high - _anchorFromEnd;
                _anchorFromEnd = -1;
            }
            else if (_stick)
            {
                target = high;
            }
            else if (ReadAnchor() is VisualElement anchorNow)
            {
                Rect r = anchorNow.worldBound;
                target = r.y - _body.contentContainer.worldBound.y + _readRatio * r.height;
            }
            else
            {
                return;
            }
            _body.verticalScroller.highValue = high; // the scroller learns the new height now, not after this pass
            _body.scrollOffset = new Vector2(0, Mathf.Clamp(target, 0, high));
            if (_stick && !_settled && high > 0)
            {
                _body.schedule.Execute(() => _settled = true).ExecuteLater(200);
            }
        }

        private void OnUserScrolled()
        {
            _body.schedule.Execute(() =>
            {
                float v = _body.verticalScroller.value, high = _body.verticalScroller.highValue;
                _stick = v >= high - 40;
                if (_stick)
                {
                    _answerReady = false;
                }
                RenderToEnd();
                RememberReadPlace(v);
                // older questions only when he scrolls up himself, never while a fresh chat is still being laid out
                if (_settled && v <= 20 && high > 0 && _thread.Count > _shown && _anchorFromEnd < 0)
                {
                    LoadEarlier();
                }
            });
        }

        private double _earlierAt;

        /// <summary>
        /// The questions above, drawn over what he reads, which stays in front of him: the place read (RememberReadPlace)
        /// is moved by the turns added above it, so every later layout pass (pictures arriving) keeps it. A distance from
        /// the end, kept for one pass only, let the view slide to the top, which loaded the next ones, then all.
        /// </summary>
        private void LoadEarlier()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now - _earlierAt < 0.8)
            {
                return; // a trackpad's coasting scroll asks again and again: once is enough
            }
            _earlierAt = now;
            _stick = false;
            RememberReadPlace(_body.verticalScroller.value); // by its question: the turns drawn above do not move it
            _shown += PAGE_SIZE;
            RenderThread(scrollToEnd: false);
        }
    }
}
