using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.Video;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A picture or a video of the chat shown big inside the window, as the dashboard's PicsView: previewed in
    /// Unity first, the browser only for links and artifacts. Left and right go through every picture and video of
    /// the chat, Escape or a click beside it closes it, ↗ opens it in its app, ↓ saves a copy, Cmd/Ctrl+C copies it. The wheel zooms where the mouse is, a drag
    /// moves the zoomed picture, a double-click zooms in or back. ✎ draws on a picture (PictureDraw): the drawn copy joins the
    /// question box.
    /// </summary>
    public class MediaView : VisualElement
    {
        /// <summary>The class every previewable element of the chat carries, its address in userData</summary>
        public const string MediaClass = "media";
        public const string VideoClass = "media-video";

        private readonly List<VisualElement> _items;
        private readonly Image _image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        private readonly Label _count = new Label(), _wait = new Label("Loading...");
        private readonly MediaIcon _play = new MediaIcon(MediaIcon.Shape.Pause), _sound = new MediaIcon(MediaIcon.Shape.Sound);
        private static bool s_muted; // the sound button's choice, kept for the next video
        private static float s_volume = 1f;
        // the viewer on the top 2/3 of the window, the chat's end and the question box left in sight under it (a toggle, kept)
        private const string SPLIT_KEY = "UnityEssentials.Claude.ViewerSplit";
        private static bool Split
        {
            get { return (UnityEditor.EditorPrefs.GetBool(SPLIT_KEY, false)); }
            set { UnityEditor.EditorPrefs.SetBool(SPLIT_KEY, value); }
        }
        private VideoSound _soundtrack; // the sound on a Mac, played beside the picture (the VideoPlayer plays none in edit mode)
        private string _soundFor;
        private readonly SeekBar _volume = new SeekBar(Color.white) { tooltip = "Volume" };
        private readonly MediaStrip _strip;
        private readonly ScrollView _note = new ScrollView(); // a drawing's note (DrawingChip), under its picture
        private readonly VisualElement _seekRow = new VisualElement(); // a video's time bar, under it
        private readonly SeekBar _seek = new SeekBar(new Color(1f, 0f, 0.2f));
        private readonly Label _time = new Label(), _length = new Label();
        private double _seekedAt = -1; // when the person last moved the bar: the playing time does not pull it back meanwhile
        private int _redraw;           // frames still to draw after a seek while paused
        // hovering the bar: a small preview above the pointer, that moment's frame and time. The frame comes from a second
        // player, silent and never playing, that jumps to the hovered time (the one on screen keeps playing)
        private readonly VisualElement _peek = new VisualElement { pickingMode = PickingMode.Ignore };
        private readonly Image _peekFrame = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
        private readonly Label _peekTime = new Label { pickingMode = PickingMode.Ignore };
        private VideoPlayer _scrub;
        private string _videoPath;
        private double _scrubWant = -1; // the hovered time still to show; -1: shown
        private bool _scrubSeeking;
        private int _scrubPump;         // player loop updates still to run for the preview's frame (edit mode)
        private int _at;
        private VideoPlayer _video;
        private RenderTexture _frames;
        private const float MAX_ZOOM = 8f;
        private float _zoom = 1f;
        private Vector2 _pan;          // the picture's shift from its centred place, in this view's points
        private bool _panning, _panned;
        private Vector2 _panFrom;
        private PictureDraw _draw;     // the drawing under way on the picture shown, else null
        private readonly Button _drawButton;
        private readonly bool _inBox;  // opened from the question box: a drawing takes the place of the picture it was made on

        /// <summary>Opens the element clicked among its group: every picture and video of the chat, or every one waiting
        /// in the box to be sent (to go through what Enter will send)</summary>
        public static void Open(VisualElement clicked)
        {
            VisualElement root = clicked, group = null;
            while (root.hierarchy.parent != null && !root.ClassListContains("claude-root"))
            {
                if (group == null && (root.ClassListContains("body") || root.ClassListContains("pics")))
                {
                    group = root;
                }
                root = root.hierarchy.parent;
            }
            List<VisualElement> items = group != null ? group.Query(className: MediaClass).ToList() : new List<VisualElement> { clicked };
            MediaView view = new MediaView(items, Math.Max(0, items.IndexOf(clicked)), group != null && group.ClassListContains("pics"));
            root.Add(view);
            view.Focus();
        }

        /// <summary>A picture or a video of this computer, named in an answer, opened in the viewer over the chat</summary>
        public static void OpenFile(VisualElement from, string path)
        {
            VisualElement root = from;
            while (root.hierarchy.parent != null && !root.ClassListContains("claude-root"))
            {
                root = root.hierarchy.parent;
            }
            VisualElement item = new VisualElement { userData = path };
            item.AddToClassList(MediaClass);
            if (MarkdownView.IsVideo(path))
            {
                item.AddToClassList(VideoClass);
            }
            MediaView view = new MediaView(new List<VisualElement> { item }, 0, false);
            root.Add(view);
            view.Focus();
        }

        private MediaView(List<VisualElement> items, int at, bool inBox)
        {
            _items = items;
            _inBox = inBox;
            AddToClassList("mv");
            focusable = true;
            style.overflow = Overflow.Hidden; // a zoomed picture stays inside the view
            _image.AddToClassList("mv-image");
            Add(_image);
            _wait.AddToClassList("mv-wait");
            Add(_wait);
            _note.AddToClassList("mv-note");
            Add(_note);
            // a video's own bar at the bottom, as the dashboard's player (the familiar red video-site look): play, time,
            // the red bar to move in it, length, sound
            _seekRow.AddToClassList("mv-seek-row");
            _play.tooltip = "Play or pause (Space)";
            _play.RegisterCallback<ClickEvent>(_ => TogglePlay());
            _seekRow.Add(_play);
            _time.AddToClassList("mv-time");
            _seekRow.Add(_time);
            _seek.AddToClassList("mv-seek");
            _seek.Moved += Seek;
            _seek.Hovered += Peek;
            _seekRow.Add(_seek);
            _length.AddToClassList("mv-time");
            _seekRow.Add(_length);
            _sound.tooltip = "Sound on or off";
            _sound.RegisterCallback<ClickEvent>(_ => ToggleSound());
            _sound.Set(s_muted ? MediaIcon.Shape.Muted : MediaIcon.Shape.Sound);
            _seekRow.Add(_sound);
            _volume.AddToClassList("mv-volume");
            _volume.SetValueWithoutNotify(s_volume);
            _volume.Moved += v =>
            {
                s_volume = v;
                if (s_muted && v > 0f)
                {
                    ToggleSound(); // moving the volume up turns the sound back on
                }
                ApplySound();
            };
            _seekRow.Add(_volume);
            Add(_seekRow);
            _peek.AddToClassList("mv-peek");
            _peekFrame.AddToClassList("mv-peek-frame");
            _peek.Add(_peekFrame);
            _peekTime.AddToClassList("mv-peek-time");
            _peek.Add(_peekTime);
            Add(_peek);

            VisualElement bar = new VisualElement();
            bar.AddToClassList("mv-bar");
            _count.AddToClassList("mv-count");
            bar.Add(_count);
            bar.Add(new VisualElement { style = { flexGrow = 1 } });
            _drawButton = BarButton(bar, "✎", "Draw on it to show Claude where: the drawing joins your question", StartDrawing);
            Button split = BarButton(bar, "", "Keep the question box in sight: the viewer takes the top 2/3", null);
            split.AddToClassList("mv-split-button");
            VisualElement frame = new VisualElement(); // drawn: a window whose bottom third is the question box
            frame.AddToClassList("mv-split-icon");
            VisualElement box = new VisualElement();
            box.AddToClassList("mv-split-icon-box");
            frame.Add(box);
            split.Add(frame);
            split.clicked += () =>
            {
                Split = !Split;
                ApplySplit(split);
            };
            ApplySplit(split);
            Button copy = BarButton(bar, "", "Copy it, to paste in another app (Cmd or Ctrl + C)", CopyIt);
            copy.AddToClassList("mv-split-button");
            VisualElement sheets = new VisualElement(); // drawn: two sheets, one over the other
            sheets.AddToClassList("mv-copy-icon");
            foreach (string sheet in new[] { "mv-copy-icon-back", "mv-copy-icon-front" })
            {
                VisualElement one = new VisualElement();
                one.AddToClassList("mv-copy-icon-sheet");
                one.AddToClassList(sheet);
                sheets.Add(one);
            }
            copy.Add(sheets);
            BarButton(bar, "↓", "Save it (a picture as PNG, where you choose)", SaveCopy);
            BarButton(bar, "↗", "Open it in its app", OpenOutside);
            BarButton(bar, "×", "Close (Escape)", Close);
            Add(bar);
            if (items.Count > 1)
            {
                SideButton("‹", "mv-prev", () => Step(-1));
                SideButton("›", "mv-next", () => Step(1));
                _strip = new MediaStrip(items, Show);
                Add(_strip);
                AddToClassList("mv-with-strip");
            }

            // a click beside the picture closes it; on it, a video plays or pauses and a double-click zooms a picture in or
            // back; the end of a drag is not a click
            RegisterCallback<ClickEvent>(e =>
            {
                if (e.target != this || _draw != null)
                {
                    return; // while drawing, a click beside the picture never throws the drawing away
                }
                if (_panned)
                {
                    _panned = false;
                    return;
                }
                if (!_image.worldBound.Contains(e.position))
                {
                    Close();
                }
                else if (_video != null)
                {
                    TogglePlay();
                }
                else if (e.clickCount == 2)
                {
                    ZoomAt(this.WorldToLocal(e.position), _zoom > 1f ? 1f : 2.5f);
                }
            });
            RegisterCallback<WheelEvent>(e =>
            {
                ZoomAt(this.WorldToLocal(e.mousePosition), _zoom * Mathf.Exp(-e.delta.y * 0.05f));
                e.StopPropagation(); // the chat under it does not scroll
            });
            RegisterCallback<PointerDownEvent>(e =>
            {
                // while drawing the left button draws: the right or the middle one moves the zoomed picture
                bool grabs = _draw != null ? e.button != 0 : e.button == 0 && e.target == this;
                if (!grabs || _zoom <= 1f || !_image.worldBound.Contains(e.position))
                {
                    return;
                }
                _panning = true;
                _panned = false;
                _panFrom = e.position;
                this.CapturePointer(e.pointerId);
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!_panning)
                {
                    return;
                }
                Vector2 delta = (Vector2)e.position - _panFrom;
                _panFrom = e.position;
                _panned |= _draw == null && delta.sqrMagnitude > 0f;
                _pan += delta;
                ApplyZoom();
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                if (_panning)
                {
                    _panning = false;
                    this.ReleasePointer(e.pointerId);
                }
            });
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (_draw != null)
                {
                    _draw.OnKey(e);
                    e.StopPropagation(); // an arrow does not leave the picture being drawn on
                    return;
                }
                if (e.keyCode == KeyCode.Escape)
                {
                    Close();
                }
                // on a video the arrows move 5 s in it, as YouTube's; the ‹ › buttons still go to the next one
                else if (e.keyCode == KeyCode.LeftArrow)
                {
                    if (!SkipBy(-5))
                    {
                        Step(-1);
                    }
                }
                else if (e.keyCode == KeyCode.RightArrow)
                {
                    if (!SkipBy(5))
                    {
                        Step(1);
                    }
                }
                else if (e.keyCode == KeyCode.Space)
                {
                    TogglePlay();
                }
                else if (e.keyCode == KeyCode.C && e.actionKey)
                {
                    CopyIt();
                }
                else
                {
                    return;
                }
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            RegisterCallback<DetachFromPanelEvent>(_ => StopVideo());
            MediaMenu.Attach(this, () => _draw != null ? null : Src); // while drawing, the right button moves the picture
            Show(at);
        }

        private string Src { get { return (_items[_at].userData as string ?? ""); } }

        private Button BarButton(VisualElement bar, string text, string tip, Action click)
        {
            Button b = new Button(click) { text = text, tooltip = tip };
            b.AddToClassList("mv-button");
            bar.Add(b);
            return (b);
        }

        private void ApplySplit(Button button)
        {
            EnableInClassList("mv-split", Split);
            button.EnableInClassList("mv-button-on", Split);
        }

        private void OpenOutside()
        {
            MediaMenu.Open(Src);
        }

        private void CopyIt()
        {
            MediaMenu.Copy(Src);
        }

        private void SaveCopy()
        {
            MediaMenu.Download(Src);
        }

        private void SideButton(string text, string cls, Action click)
        {
            Button b = new Button(click) { text = text };
            b.AddToClassList("mv-side");
            b.AddToClassList(cls);
            Add(b);
        }

        private void Step(int by)
        {
            if (_items.Count > 1)
            {
                Show((_at + by + _items.Count) % _items.Count);
            }
        }

        /// <summary>Zoomed to <paramref name="zoom"/>, the point under <paramref name="at"/> (in this view) staying where it is</summary>
        private void ZoomAt(Vector2 at, float zoom)
        {
            zoom = Mathf.Clamp(zoom, 1f, MAX_ZOOM);
            Vector2 centre = _image.layout.center;
            // the picture point under the mouse is centre + pan + zoom * (q - centre): keep it there with the new zoom
            Vector2 fromCentre = at - centre;
            _pan = fromCentre - (zoom / _zoom) * (fromCentre - _pan);
            _zoom = zoom;
            ApplyZoom();
        }

        private void ApplyZoom()
        {
            if (_zoom <= 1f)
            {
                _zoom = 1f;
                _pan = Vector2.zero;
            }
            // never pushed further than its own edges: some of it always fills the view
            Vector2 slack = _image.layout.size * (_zoom - 1f) * 0.5f;
            _pan = new Vector2(Mathf.Clamp(_pan.x, -slack.x, slack.x), Mathf.Clamp(_pan.y, -slack.y, slack.y));
            _image.style.scale = new Scale(new Vector3(_zoom, _zoom, 1f));
            _image.style.translate = new Translate(_pan.x, _pan.y);
        }

        private void StartDrawing()
        {
            if (_draw != null || _video != null || _image.image == null)
            {
                return; // not loaded yet
            }
            string src = Src;
            // a GIF stands still on its first frame meanwhile: the drawing is made on that one
            Pictures.Load(src, tex => _image.image = tex, () => { });
            _draw = new PictureDraw(_image, () => _zoom, EndDrawing, strokes => FinishDrawing(src, strokes));
            AddToClassList("mv-drawing");
            Add(_draw.Bar);
            Focus();
        }

        private void EndDrawing()
        {
            if (_draw == null)
            {
                return;
            }
            _draw.Remove();
            _draw = null;
            RemoveFromClassList("mv-drawing");
            Pictures.Animate(_image, Src);
            Focus();
        }

        /// <summary>The drawn copy into the question box, the viewer closed on it: the words are typed next</summary>
        private async void FinishDrawing(string src, List<PictureDraw.Stroke> strokes)
        {
            ClaudeChatWindow window = ClaudeChatWindow.WindowOf(this);
            try
            {
                string path = await PictureDraw.Save(src, strokes);
                window?.AddDrawnPicture(path, _inBox ? src : null);
                Close();
            }
            catch (Exception e)
            {
                // the drawing stays on screen: Done can be pressed again
                Debug.LogWarning($"Claude: the drawing could not be saved: {e.GetBaseException().Message}");
                _draw?.Retry();
            }
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        internal void DrawForShot(bool done)
        {
            StartDrawing();
            schedule.Execute(() => _draw?.CircleForShot(done)).ExecuteLater(200); // the canvas laid out first
        }
#endif

        private void Show(int at)
        {
            EndDrawing();
            StopVideo();
            _zoom = 1f; // each picture opens whole
            ApplyZoom();
            _at = at;
            _image.image = null;
            _wait.text = "Loading...";
            _wait.style.display = DisplayStyle.Flex;
            _count.text = _items.Count > 1 ? $"{at + 1} / {_items.Count}" : "";
            _strip?.Select(at);
            ShowNote(DrawingChip.NoteOf(Src));
            bool video = _items[at].ClassListContains(VideoClass);
            EnableInClassList("mv-with-video", video);
            _drawButton.style.display = video ? DisplayStyle.None : DisplayStyle.Flex;
            _seek.SetValueWithoutNotify(0f);
            _time.text = _length.text = "";
            string src = Src;
            if (video)
            {
                PlayVideo(src);
            }
            else
            {
                Pictures.Load(src, tex =>
                {
                    if (Src != src)
                    {
                        return; // moved on meanwhile
                    }
                    _image.image = tex;
                    _wait.style.display = DisplayStyle.None;
                    Pictures.Animate(_image, src);
                }, () =>
                {
                    if (Src == src)
                    {
                        _wait.text = "Not available offline";
                    }
                }, this);
            }
            // the ones before and after fetched already, so the next arrow shows its picture at once
            foreach (int near in new[] { at - 1, at + 1 })
            {
                if (near >= 0 && near < _items.Count && !_items[near].ClassListContains(VideoClass))
                {
                    Pictures.Load(_items[near].userData as string ?? "", _ => { }, () => { });
                }
            }
        }

        /// <summary>A drawing shows what was read from it under the picture; any other picture takes the whole view</summary>
        private void ShowNote(string note)
        {
            EnableInClassList("mv-with-note", note != null);
            _note.Clear();
            if (note == null)
            {
                return;
            }
            string src = Src;
            DrawingChip.Load(note, text =>
            {
                if (Src == src)
                {
                    _note.Clear();
                    _note.Add(MarkdownView.Render(text));
                }
            });
        }

        // ---- Video: a VideoPlayer on a hidden object, its frames drawn in the Image ----

        private async void PlayVideo(string src)
        {
            string path;
            try
            {
                path = await MediaFiles.Local(src);
                // a file already on this computer comes back at once, while the viewer is still being built: wait until it is
                // on screen, else it gave up ("Loading..." forever)
                await System.Threading.Tasks.Task.Yield();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: the video {src} could not be read: {e.GetBaseException().Message}");
                if (Src == src)
                {
                    _wait.text = "Not available offline";
                }
                return;
            }
            if (Src != src || panel == null)
            {
                return;
            }
            _videoPath = path;
            GameObject host = new GameObject("Claude video preview") { hideFlags = HideFlags.HideAndDontSave };
            _video = host.AddComponent<VideoPlayer>();
            _video.playOnAwake = false;
            _video.isLooping = true;
            _video.source = VideoSource.Url;
            _video.url = path;
            // the frames read from the player (APIOnly): drawing into a render texture made only once prepared left the
            // player never prepared in edit mode
            _video.renderMode = VideoRenderMode.APIOnly;
            // its sound straight to the speakers; the track turned on by hand, a URL's player plays none otherwise
            _video.audioOutputMode = VideoSound.Supported ? VideoAudioOutputMode.None : VideoAudioOutputMode.Direct;
            if (!VideoSound.Supported)
            {
                _video.controlledAudioTrackCount = 1;
                _video.EnableAudioTrack(0, true);
            }
            ApplySound();
            OpenSoundtrack(path);
            _video.loopPointReached += p =>
            {
                if (p == _video)
                {
                    _soundtrack?.Play(0); // round again from the start
                }
            };
            _video.prepareCompleted += p =>
            {
                if (p != _video)
                {
                    return;
                }
                _image.image = p.texture;
                _wait.style.display = DisplayStyle.None;
                _soundtrack?.Play(p.time);
                if (!VideoSound.Supported && EditorUtility.audioMasterMute)
                {
                    // the Game view's Mute Audio silences every sound of the editor, this one too: shown muted, the sound
                    // button turns it off (else the video seems to have no sound at all)
                    _sound.Set(MediaIcon.Shape.Muted);
                    _sound.tooltip = "Unity's audio is muted (Game view > Mute Audio): click to turn the sound on";
                }
                p.Play();
            };
            _video.errorReceived += (p, message) =>
            {
                if (p == _video)
                {
                    _wait.text = "This video does not play here: ↗ opens it";
                }
            };
            _video.Prepare();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        // outside Play mode the player only advances when the editor runs its player loop
        private void Tick()
        {
            if (_video == null)
            {
                EditorApplication.update -= Tick;
                return;
            }
            // preparing too: outside Play mode, Prepare() never finished without the player loop ("Loading..."
            // forever)
            bool scrubbing = _scrubPump > 0 || (_scrub != null && !_scrub.isPrepared && _peek.style.display == DisplayStyle.Flex);
            if (scrubbing)
            {
                _scrubPump--;
                if (_scrub.texture != null && _peekFrame.image != _scrub.texture)
                {
                    _peekFrame.image = _scrub.texture;
                }
                _peekFrame.MarkDirtyRepaint();
            }
            if (_video.isPlaying || !_video.isPrepared || _redraw > 0 || scrubbing)
            {
                _redraw--;
                EditorApplication.QueuePlayerLoopUpdate();
                if (_video.texture != null && _image.image != _video.texture)
                {
                    _image.image = _video.texture;
                    _wait.style.display = DisplayStyle.None; // its frames are coming: whatever said "Loading..." is past
                }
                _image.MarkDirtyRepaint();
                ShowTime();
            }
        }

        /// <summary>The bar and "0:12 / 1:10" follow the video, except just after the person moved the bar</summary>
        private void ShowTime()
        {
            double length = _video.length;
            if (!_video.isPrepared || length <= 0)
            {
                return;
            }
            if (EditorApplication.timeSinceStartup - _seekedAt > 0.4)
            {
                _seek.SetValueWithoutNotify((float)(_video.time / length));
            }
            _time.text = Clock(_video.time);
            _length.text = Clock(length);
        }

        /// <summary>The pointer over the bar (0..1, or -1 when it left): the preview follows it, above the gray point</summary>
        private void Peek(float at)
        {
            if (at < 0f || _video == null || !_video.isPrepared || _video.length <= 0)
            {
                _peek.style.display = DisplayStyle.None;
                return;
            }
            double time = at * _video.length;
            _peekTime.text = Clock(time);
            _peek.style.display = DisplayStyle.Flex;
            // above the point, kept inside the view
            float width = _peek.resolvedStyle.width > 0 ? _peek.resolvedStyle.width : 83f;
            Vector2 point = _seek.ChangeCoordinatesTo(this, new Vector2(_seek.PointX(at), 0f));
            _peek.style.left = Mathf.Clamp(point.x - width / 2f, 6f, Mathf.Max(6f, layout.width - width - 6f));
            _peek.style.bottom = layout.height - _seekRow.layout.yMin + 4f;
            if (_scrub == null)
            {
                OpenScrub();
            }
            _scrubWant = time;
            ScrubNext();
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        internal void PeekForShot(float at)
        {
            _seek.HoverForShot(at);
            Peek(at);
        }
#endif

        private void OpenScrub()
        {
            GameObject host = new GameObject("Claude video hover preview") { hideFlags = HideFlags.HideAndDontSave };
            _scrub = host.AddComponent<VideoPlayer>();
            _scrub.playOnAwake = false;
            _scrub.source = VideoSource.Url;
            _scrub.url = _videoPath;
            _scrub.renderMode = VideoRenderMode.APIOnly;
            _scrub.audioOutputMode = VideoAudioOutputMode.None;
            _scrub.skipOnDrop = true;
            // a player that never played gives no picture: each jump plays it until its first frame, then pauses it there
            _scrub.sendFrameReadyEvents = true;
            _scrub.frameReady += (p, frame) =>
            {
                if (p != _scrub || !_scrubSeeking)
                {
                    return;
                }
                p.Pause();
                _peekFrame.image = p.texture;
                _peekFrame.MarkDirtyRepaint();
                _scrubSeeking = false;
                ScrubNext();
            };
            _scrub.prepareCompleted += p => ScrubNext();
            _scrub.Prepare();
            _scrubPump = 10;
        }

        /// <summary>One jump at a time: a pointer moving fast asks only for where it is when the last jump ended</summary>
        private void ScrubNext()
        {
            if (_scrub == null || !_scrub.isPrepared || _scrubSeeking || _scrubWant < 0)
            {
                return;
            }
            _scrubSeeking = true;
            _scrub.time = _scrubWant;
            _scrubWant = -1;
            _scrub.Play();
            _scrubPump = 30;
        }

        private static string Clock(double seconds)
        {
            int s = Mathf.Max(0, (int)seconds);
            return ($"{s / 60}:{s % 60:00}");
        }

        /// <summary>The bar moved by the person: the video jumps there, and shows that frame even when paused</summary>
        private void Seek(float at)
        {
            if (_video == null || !_video.isPrepared || _video.length <= 0)
            {
                return;
            }
            _seekedAt = EditorApplication.timeSinceStartup;
            _video.time = at * _video.length;
            if (_video.isPlaying)
            {
                _soundtrack?.Play(_video.time);
            }
            else
            {
                _soundtrack?.Seek(_video.time);
            }
            _redraw = 10;
            _time.text = Clock(_video.time);
        }

        /// <summary>A video shown: <paramref name="seconds"/> later or earlier in it; false for a picture</summary>
        private bool SkipBy(double seconds)
        {
            if (_video == null)
            {
                return (false);
            }
            if (_video.isPrepared && _video.length > 0)
            {
                double at = Math.Max(0, Math.Min(_video.length - 0.1, _video.time + seconds));
                _seek.SetValueWithoutNotify((float)(at / _video.length));
                Seek((float)(at / _video.length));
            }
            return (true);
        }

                private void TogglePlay()
        {
            if (_video == null || !_video.isPrepared)
            {
                return;
            }
            if (_video.isPlaying)
            {
                _video.Pause();
                _soundtrack?.Pause();
            }
            else
            {
                _video.Play();
                _soundtrack?.Play(_video.time);
            }
            _play.Set(_video.isPlaying ? MediaIcon.Shape.Pause : MediaIcon.Shape.Play);
            _redraw = 2;
        }

        private void ToggleSound()
        {
            if (!VideoSound.Supported && EditorUtility.audioMasterMute)
            {
                EditorUtility.audioMasterMute = false; // the editor's own mute was what kept it silent
                s_muted = false;
            }
            else
            {
                s_muted = !s_muted;
            }
            _sound.Set(s_muted ? MediaIcon.Shape.Muted : MediaIcon.Shape.Sound);
            _sound.tooltip = "Sound on or off";
            ApplySound();
        }

        private void ApplySound()
        {
            _soundtrack?.Volume(s_muted ? 0f : s_volume);
            if (_video == null)
            {
                return;
            }
            _video.SetDirectAudioMute(0, s_muted);
            _video.SetDirectAudioVolume(0, s_volume);
        }

        /// <summary>The soundtrack's player started beside the picture, then set where the picture is</summary>
        private async void OpenSoundtrack(string path)
        {
            _soundFor = path;
            VideoSound sound = await VideoSound.Open(path);
            if (sound == null)
            {
                return;
            }
            if (_video == null || _soundFor != path)
            {
                sound.Dispose(); // the viewer moved on meanwhile
                return;
            }
            _soundtrack = sound;
            ApplySound();
            if (_video.isPlaying)
            {
                _soundtrack.Play(_video.time);
            }
            else
            {
                _soundtrack.Seek(_video.time);
            }
        }

        private void StopVideo()
        {
            EditorApplication.update -= Tick;
            _soundtrack?.Dispose();
            _soundtrack = null;
            _soundFor = null;
            if (_video != null)
            {
                UnityEngine.Object.DestroyImmediate(_video.gameObject);
            }
            _video = null;
            if (_scrub != null)
            {
                UnityEngine.Object.DestroyImmediate(_scrub.gameObject);
            }
            _scrub = null;
            _scrubWant = -1;
            _scrubSeeking = false;
            _peekFrame.image = null;
            _peek.style.display = DisplayStyle.None;
            if (_frames != null)
            {
                _frames.Release();
                UnityEngine.Object.DestroyImmediate(_frames);
            }
            _frames = null;
            _play.Set(MediaIcon.Shape.Pause);
        }

        private void Close()
        {
            StopVideo();
            RemoveFromHierarchy();
        }

    }

    /// <summary>A thin bar with a round knob, drawn (Unity's slider does not take the YouTube look without its parts
    /// drifting apart): the played part in its colour, a click or a drag anywhere on it moves to that point</summary>
    public class SeekBar : VisualElement
    {
        private readonly Color _color;
        private float _value;
        private bool _dragging;
        private float _hover = -1f; // where the pointer is over the bar (0..1), -1: not over it
        public event Action<float> Moved;
        /// <summary>The pointer over the bar, 0..1; -1 when it leaves</summary>
        public event Action<float> Hovered;

        public SeekBar(Color color)
        {
            _color = color;
            AddToClassList("mv-bar-line");
            generateVisualContent += Draw;
            RegisterCallback<PointerDownEvent>(e =>
            {
                _dragging = true;
                this.CapturePointer(e.pointerId);
                MoveTo(e.localPosition.x);
                e.StopPropagation();
            });
            RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_dragging)
                {
                    MoveTo(e.localPosition.x);
                }
                if (Hovered != null)
                {
                    _hover = Mathf.Clamp01((e.localPosition.x - Knob) / Mathf.Max(1f, contentRect.width - 2f * Knob));
                    MarkDirtyRepaint();
                    Hovered(_hover);
                }
            });
            RegisterCallback<PointerLeaveEvent>(e =>
            {
                if (_hover >= 0f)
                {
                    _hover = -1f;
                    MarkDirtyRepaint();
                    Hovered?.Invoke(-1f);
                }
            });
            RegisterCallback<PointerUpEvent>(e =>
            {
                _dragging = false;
                this.ReleasePointer(e.pointerId);
                e.StopPropagation();
            });
            RegisterCallback<ClickEvent>(e => e.StopPropagation()); // a click on the bar is not a click on the video
        }

        public void SetValueWithoutNotify(float value)
        {
            value = Mathf.Clamp01(value);
            if (!Mathf.Approximately(value, _value))
            {
                _value = value;
                MarkDirtyRepaint();
            }
        }

        private void MoveTo(float x)
        {
            float r = Knob;
            SetValueWithoutNotify((x - r) / Mathf.Max(1f, contentRect.width - 2f * r));
            Moved?.Invoke(_value);
        }

        private float Knob { get { return (6f); } }

#if !UNITYESSENTIALS_CLAUDE_STORE
        internal void HoverForShot(float at)
        {
            _hover = at;
            MarkDirtyRepaint();
        }
#endif

        /// <summary>Where a value sits along the bar, in its own points</summary>
        public float PointX(float value)
        {
            return (Mathf.Lerp(Knob, contentRect.width - Knob, Mathf.Clamp01(value)));
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Rect r = contentRect;
            float y = r.center.y, left = Knob, right = r.width - Knob, at = Mathf.Lerp(left, right, _value);
            Painter2D p = ctx.painter2D;
            p.lineCap = LineCap.Round;
            p.lineWidth = 3f;
            p.strokeColor = new Color(1f, 1f, 1f, 0.3f);
            p.BeginPath();
            p.MoveTo(new Vector2(left, y));
            p.LineTo(new Vector2(right, y));
            p.Stroke();
            if (at > left)
            {
                p.strokeColor = _color;
                p.BeginPath();
                p.MoveTo(new Vector2(left, y));
                p.LineTo(new Vector2(at, y));
                p.Stroke();
            }
            if (_hover >= 0f && !_dragging)
            {
                // the gray point under the pointer, where a click would go
                p.fillColor = new Color(0.75f, 0.75f, 0.75f, 0.9f);
                p.BeginPath();
                p.Arc(new Vector2(Mathf.Lerp(left, right, _hover), y), Knob - 1f, 0f, 360f);
                p.Fill();
            }
            p.fillColor = _color;
            p.BeginPath();
            p.Arc(new Vector2(at, y), Knob, 0f, 360f);
            p.Fill();
        }
    }

    /// <summary>A white play, pause or sound icon drawn as shapes (the editor font has no such glyphs), a round hover
    /// behind it, as the dashboard player's buttons</summary>
    public class MediaIcon : VisualElement
    {
        public enum Shape { Play, Pause, Sound, Muted }
        private Shape _shape;

        public MediaIcon(Shape shape)
        {
            _shape = shape;
            AddToClassList("mv-icon");
            generateVisualContent += Draw;
        }

        public void Set(Shape shape)
        {
            if (_shape != shape)
            {
                _shape = shape;
                MarkDirtyRepaint();
            }
        }

        private void Draw(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            Vector2 c = contentRect.center;
            float s = Mathf.Min(contentRect.width, contentRect.height) * 0.22f;
            p.fillColor = Color.white;
            p.strokeColor = Color.white;
            p.lineWidth = s * 0.28f;
            p.lineCap = LineCap.Round;
            switch (_shape)
            {
                case Shape.Play:
                    p.BeginPath();
                    p.MoveTo(c + new Vector2(-s * 0.75f, -s));
                    p.LineTo(c + new Vector2(s, 0));
                    p.LineTo(c + new Vector2(-s * 0.75f, s));
                    p.ClosePath();
                    p.Fill();
                    break;
                case Shape.Pause:
                    foreach (float x in new[] { -s * 0.45f, s * 0.45f })
                    {
                        p.BeginPath();
                        p.MoveTo(c + new Vector2(x, -s * 0.9f));
                        p.LineTo(c + new Vector2(x, s * 0.9f));
                        p.Stroke();
                    }
                    break;
                default:
                    p.BeginPath(); // the speaker
                    p.MoveTo(c + new Vector2(-s, -s * 0.35f));
                    p.LineTo(c + new Vector2(-s * 0.5f, -s * 0.35f));
                    p.LineTo(c + new Vector2(0, -s * 0.85f));
                    p.LineTo(c + new Vector2(0, s * 0.85f));
                    p.LineTo(c + new Vector2(-s * 0.5f, s * 0.35f));
                    p.LineTo(c + new Vector2(-s, s * 0.35f));
                    p.ClosePath();
                    p.Fill();
                    p.BeginPath();
                    if (_shape == Shape.Sound)
                    {
                        p.Arc(c + new Vector2(s * 0.1f, 0), s * 0.6f, -50f, 50f);
                    }
                    else
                    {
                        p.MoveTo(c + new Vector2(s * 0.35f, -s * 0.4f));
                        p.LineTo(c + new Vector2(s * 1.05f, s * 0.4f));
                        p.MoveTo(c + new Vector2(s * 1.05f, -s * 0.4f));
                        p.LineTo(c + new Vector2(s * 0.35f, s * 0.4f));
                    }
                    p.Stroke();
                    break;
            }
        }
    }

    /// <summary>
    /// A sent file copied once into Library/UnityEssentials.Claude/media: a VideoPlayer reads a path, and the dashboard
    /// gives a file only with the session cookie, which a VideoPlayer cannot send
    /// </summary>
    internal static class MediaFiles
    {
        private static readonly string Folder = ClaudePaths.In("media");

        // the downloads under way, one per file: a preview, Show in Finder and Copy asked together share it (each starting
        // its own sent a dozen copies of an 86 MB video at once, none of them ever finishing)
        private static readonly Dictionary<string, System.Threading.Tasks.Task<string>> _downloading = new Dictionary<string, System.Threading.Tasks.Task<string>>();

        public static System.Threading.Tasks.Task<string> Local(string src)
        {
            lock (_downloading)
            {
                if (_downloading.TryGetValue(src, out System.Threading.Tasks.Task<string> running) && !running.IsCompleted)
                {
                    return (running);
                }
                System.Threading.Tasks.Task<string> task = Fetch(src);
                _downloading[src] = task;
                return (task);
            }
        }

        private static async System.Threading.Tasks.Task<string> Fetch(string src)
        {
            string own = DashboardClient.LocalPath(src);
            if (own != null && File.Exists(own))
            {
                return (own); // already on this computer: read where it is
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            string name = SentFile.Parse(src)?.name ?? Path.GetFileName(new Uri(new Uri(DashboardClient.BaseUrl), src).AbsolutePath);
#else
            string name = SentFile.Parse(src)?.name ?? Path.GetFileName(new Uri(new Uri("http://localhost"), src).AbsolutePath);
#endif
            string id = Hash128.Compute(src).ToString();
            string path = Path.GetFullPath(Path.Combine(Folder, id + Path.GetExtension(name)));
            if (File.Exists(path))
            {
                try
                {
                    File.SetLastWriteTimeUtc(path, DateTime.UtcNow); // seen now: CacheCleaner removes the longest unseen first
                }
                catch (Exception) { }
                return (path);
            }
            // written as it comes, off the main thread: a video of hundreds of MB is never held whole in memory
            Directory.CreateDirectory(Folder);
            await DashboardClient.DownloadTo(src, path);
            return (path);
        }
    }

    /// <summary>A file sent with a question: its address carries its name, type and size (dashboard shared/ask.ts fileOf)</summary>
    public class SentFile
    {
        public string name, type;
        public long size;

        public bool IsVideo { get { return (type.StartsWith("video/")); } }
        public bool IsPicture { get { return (type.StartsWith("image/")); } }

        public static SentFile Parse(string src)
        {
            if (string.IsNullOrEmpty(src) || !src.StartsWith("/api/upload/"))
            {
                return (null);
            }
            int q = src.IndexOf('?');
            if (q < 0)
            {
                return (null);
            }
            SentFile f = new SentFile { name = "file", type = "application/octet-stream" };
            foreach (string pair in src.Substring(q + 1).Split('&'))
            {
                int eq = pair.IndexOf('=');
                if (eq < 0)
                {
                    continue;
                }
                string key = pair.Substring(0, eq), value = Uri.UnescapeDataString(pair.Substring(eq + 1));
                if (key == "n")
                {
                    f.name = value;
                }
                else if (key == "t")
                {
                    f.type = value;
                }
                else if (key == "s")
                {
                    long.TryParse(value, out f.size);
                }
            }
            return (f);
        }

        /// <summary>"2.4 MB", as the dashboard's chips</summary>
        public string Weight { get { return (size >= 1_000_000 ? $"{size / 1e6:0.#} MB" : size >= 1000 ? $"{size / 1e3:0} KB" : $"{size} B"); } }
    }
}
