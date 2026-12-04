using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Every picture and video of the chat in a film strip under the one shown big, as in a photo
    /// app and the dashboard's viewer: portrait thumbnails, the chosen one outlined and the
    /// others dimmed, a fade and an arrow on a side where more wait. Only the thumbnails near what the strip shows are
    /// loaded, once it rests: a long chat does not fetch all its pictures to open one.
    /// </summary>
    public class MediaStrip : VisualElement
    {
        private const float THUMB_WIDTH = 42, THUMB_HEIGHT = 56, GAP = 4, SIDE = 12; // SIDE: the row's padding at each end (USS .ms-row)
        private const int LOAD_BEYOND = 3; // thumbnails loaded past each edge of the strip's view, so a short scroll finds them ready

        private readonly List<VisualElement> _items;
        private readonly List<VisualElement> _thumbs = new List<VisualElement>();
        private readonly bool[] _asked;
        private readonly ScrollView _scroll = new ScrollView(ScrollViewMode.Horizontal);
        private readonly VisualElement _fadeLeft, _fadeRight;
        private readonly Action<int> _select;
        private IVisualElementScheduledItem _rest;
        private int _at;

        public MediaStrip(List<VisualElement> items, Action<int> select)
        {
            _items = items;
            _select = select;
            _asked = new bool[items.Count];
            AddToClassList("ms");
            _scroll.AddToClassList("ms-scroll");
            _scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            _scroll.contentContainer.AddToClassList("ms-row");
            Add(_scroll);
            for (int i = 0; i < items.Count; i++)
            {
                _scroll.Add(Thumb(i));
            }
            _fadeLeft = Fade("‹", "ms-left", -1);
            _fadeRight = Fade("›", "ms-right", 1);

            // a mouse wheel turns vertically: here it moves the strip sideways
            _scroll.RegisterCallback<WheelEvent>(e =>
            {
                _scroll.scrollOffset += new Vector2((e.delta.y + e.delta.x) * 18f, 0);
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            _scroll.horizontalScroller.valueChanged += _ => Moved();
            _scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => Select(_at)); // its width known: centred
        }

        /// <summary>The chosen one outlined and brought to the middle of the strip</summary>
        public void Select(int at)
        {
            _at = at;
            for (int i = 0; i < _thumbs.Count; i++)
            {
                _thumbs[i].EnableInClassList("ms-on", i == at);
            }
            float view = _scroll.contentViewport.layout.width;
            if (float.IsNaN(view) || view <= 0)
            {
                return;
            }
            float content = _items.Count * (THUMB_WIDTH + GAP) - GAP + 2 * SIDE;
            float x = SIDE + at * (THUMB_WIDTH + GAP) + THUMB_WIDTH / 2 - view / 2;
            _scroll.scrollOffset = new Vector2(Mathf.Clamp(x, 0, Mathf.Max(0, content - view)), 0);
            Moved();
        }

        private VisualElement Thumb(int i)
        {
            VisualElement thumb = new VisualElement();
            thumb.AddToClassList("ms-thumb");
            thumb.style.width = THUMB_WIDTH;
            thumb.style.height = THUMB_HEIGHT;
            thumb.style.marginRight = i < _items.Count - 1 ? GAP : 0;
            Image image = new Image { scaleMode = ScaleMode.ScaleAndCrop, pickingMode = PickingMode.Ignore };
            image.AddToClassList("ms-image");
            thumb.Add(image);
            if (_items[i].ClassListContains(MediaView.VideoClass))
            {
                Label play = new Label("▶") { pickingMode = PickingMode.Ignore };
                play.AddToClassList("ms-play");
                thumb.Add(play);
            }
            thumb.RegisterCallback<ClickEvent>(e => { _select(i); e.StopPropagation(); });
            _thumbs.Add(thumb);
            return (thumb);
        }

        private VisualElement Fade(string arrow, string side, int step)
        {
            Button fade = new Button(() =>
            {
                if (_at + step >= 0 && _at + step < _items.Count)
                {
                    _select(_at + step);
                }
            }) { text = arrow };
            fade.AddToClassList("ms-fade");
            fade.AddToClassList(side);
            fade.style.height = THUMB_HEIGHT;
            Add(fade);
            return (fade);
        }

        /// <summary>The fades follow at once; the loading waits until the strip rests (90 ms, as the dashboard's)</summary>
        private void Moved()
        {
            float x = _scroll.scrollOffset.x, view = _scroll.contentViewport.layout.width;
            float content = _items.Count * (THUMB_WIDTH + GAP) - GAP + 2 * SIDE;
            _fadeLeft.style.display = x > 4 ? DisplayStyle.Flex : DisplayStyle.None;
            _fadeRight.style.display = x + view < content - 4 ? DisplayStyle.Flex : DisplayStyle.None;
            _rest?.Pause();
            _rest = schedule.Execute(LoadInView).StartingIn(90);
        }

        private void LoadInView()
        {
            float x = _scroll.scrollOffset.x, view = _scroll.contentViewport.layout.width;
            if (float.IsNaN(view) || view <= 0)
            {
                return;
            }
            int first = Mathf.Max(0, Mathf.FloorToInt((x - SIDE) / (THUMB_WIDTH + GAP)) - LOAD_BEYOND);
            int last = Mathf.Min(_items.Count - 1, Mathf.CeilToInt((x + view - SIDE) / (THUMB_WIDTH + GAP)) + LOAD_BEYOND);
            for (int i = first; i <= last; i++)
            {
                Load(i);
            }
            Load(_at);
        }

        private void Load(int i)
        {
            if (_asked[i] || _items[i].ClassListContains(MediaView.VideoClass))
            {
                return;
            }
            _asked[i] = true;
            VisualElement thumb = _thumbs[i];
            Pictures.Load(_items[i].userData as string ?? "", tex =>
            {
                ((Image)thumb[0]).image = tex;
                thumb.AddToClassList("ms-ready");
            }, () => thumb.AddToClassList("ms-missing"), thumb);
        }
    }
}
