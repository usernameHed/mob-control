using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Drawing on a picture shown big in the viewer (MediaView), with the screen drawing's pen, colours and bar
    /// (ScreenDrawWindow). The strokes lie on the picture itself, so they follow its zoom and its moves, and are burned into a
    /// copy of it at its own size: the picture drawn on is never changed.
    /// </summary>
    internal class PictureDraw
    {
        public class Stroke
        {
            public Color Color;
            public float Width;                                // a part of the picture's width
            public List<Vector2> Points = new List<Vector2>(); // 0..1 across the picture, top-left origin
        }

        private readonly Image _image;
        private readonly Func<float> _zoom;
        private readonly Action _cancel;
        private readonly Action<List<Stroke>> _finish;
        private readonly VisualElement _canvas = new VisualElement();
        private readonly List<Stroke> _strokes = new List<Stroke>();
        private Stroke _current;
        private Color _color = ScreenDrawWindow.Colors[0];
        private bool _saving;

        /// <summary>The colours, Undo, Clear, Cancel and Done, for the viewer to show</summary>
        public VisualElement Bar { get; } = new VisualElement();

        /// <param name="zoom">the picture's zoom in the viewer: zoomed in, the pen draws finer in the picture</param>
        public PictureDraw(Image image, Func<float> zoom, Action cancel, Action<List<Stroke>> finish)
        {
            _image = image;
            _zoom = zoom;
            _cancel = cancel;
            _finish = finish;
            _canvas.AddToClassList("mv-draw-canvas");
            _canvas.style.cursor = ScreenDrawWindow.PenCursor(_color);
            _canvas.generateVisualContent += Paint;
            _canvas.RegisterCallback<PointerDownEvent>(OnDown);
            _canvas.RegisterCallback<PointerMoveEvent>(OnMove);
            _canvas.RegisterCallback<PointerUpEvent>(OnUp);
            _canvas.RegisterCallback<PointerCaptureOutEvent>(_ => _current = null);
            _image.Add(_canvas);
            _image.RegisterCallback<GeometryChangedEvent>(Place);
            Place(null);
            Bar.AddToClassList("mv-draw-bar");
            ScreenDrawWindow.AddButtons(Bar, Pick, Undo, Clear, cancel, Finish);
            // never focused by a click: Enter would press the last one again besides being Done
            Bar.Query<Button>().ForEach(b => b.focusable = false);
        }

        public void Remove()
        {
            _image.UnregisterCallback<GeometryChangedEvent>(Place);
            _canvas.RemoveFromHierarchy();
            Bar.RemoveFromHierarchy();
        }

        /// <summary>The save failed: the drawing can be finished again</summary>
        public void Retry()
        {
            _saving = false;
            Bar.SetEnabled(true);
        }

        /// <summary>As on the screen's drawing: Escape cancels, Enter is Done, Cmd/Ctrl+Z takes the last stroke back</summary>
        public void OnKey(KeyDownEvent e)
        {
            if (_saving)
            {
                return;
            }
            if (e.keyCode == KeyCode.Escape)
            {
                _cancel();
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Finish();
            }
            else if (e.keyCode == KeyCode.Z && e.actionKey)
            {
                Undo();
            }
        }

        // the canvas exactly over the picture, not over the empty sides the viewer leaves around it
        private void Place(GeometryChangedEvent e)
        {
            Vector2 room = _image.contentRect.size;
            if (_image.image == null || float.IsNaN(room.x) || room.x <= 0 || room.y <= 0)
            {
                return;
            }
            float fit = Mathf.Min(room.x / _image.image.width, room.y / _image.image.height);
            Vector2 size = new Vector2(_image.image.width, _image.image.height) * fit;
            _canvas.style.left = (room.x - size.x) * 0.5f;
            _canvas.style.top = (room.y - size.y) * 0.5f;
            _canvas.style.width = size.x;
            _canvas.style.height = size.y;
            _canvas.MarkDirtyRepaint();
        }

        private void Pick(Color color)
        {
            _color = color;
            _canvas.style.cursor = ScreenDrawWindow.PenCursor(color);
        }

        private void Undo()
        {
            if (_strokes.Count > 0)
            {
                _strokes.RemoveAt(_strokes.Count - 1);
                _current = null;
                _canvas.MarkDirtyRepaint();
            }
        }

        private void Clear()
        {
            _strokes.Clear();
            _current = null;
            _canvas.MarkDirtyRepaint();
        }

        private void Finish()
        {
            if (_saving)
            {
                return;
            }
            if (_strokes.Count == 0)
            {
                _cancel();
                return;
            }
            _saving = true;
            Bar.SetEnabled(false);
            _finish(new List<Stroke>(_strokes));
        }

        private void OnDown(PointerDownEvent e)
        {
            if (e.button != 0 || _saving)
            {
                return; // another button moves the zoomed picture (MediaView)
            }
            _canvas.CapturePointer(e.pointerId);
            _current = new Stroke { Color = _color, Width = ScreenDrawWindow.LINE_WIDTH / _zoom() / Mathf.Max(1f, _canvas.layout.width) };
            _current.Points.Add(Normalised(e.localPosition));
            _strokes.Add(_current);
            _canvas.MarkDirtyRepaint();
            e.StopPropagation();
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (_current == null)
            {
                return;
            }
            Vector2 p = Normalised(e.localPosition);
            Vector2 last = _current.Points[_current.Points.Count - 1];
            if (Vector2.Distance(Scaled(p), Scaled(last)) * _zoom() < ScreenDrawWindow.MIN_STEP)
            {
                return;
            }
            _current.Points.Add(p);
            _canvas.MarkDirtyRepaint();
        }

        private void OnUp(PointerUpEvent e)
        {
            if (e.button == 0 && _current != null)
            {
                _current = null;
                _canvas.ReleasePointer(e.pointerId);
            }
        }

        // a stroke going past the picture's edge follows the edge
        private Vector2 Normalised(Vector2 local)
        {
            Vector2 size = _canvas.layout.size;
            return (new Vector2(Mathf.Clamp01(local.x / Mathf.Max(1f, size.x)), Mathf.Clamp01(local.y / Mathf.Max(1f, size.y))));
        }

        private Vector2 Scaled(Vector2 normalised)
        {
            return (Vector2.Scale(normalised, _canvas.layout.size));
        }

        private void Paint(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            foreach (Stroke stroke in _strokes)
            {
                painter.lineWidth = stroke.Width * _canvas.layout.width;
                painter.strokeColor = stroke.Color;
                painter.BeginPath();
                painter.MoveTo(Scaled(stroke.Points[0]));
                if (stroke.Points.Count == 1)
                {
                    painter.LineTo(Scaled(stroke.Points[0]) + Vector2.right * 0.01f); // a click leaves a dot
                }
                for (int i = 1; i < stroke.Points.Count; i++)
                {
                    painter.LineTo(Scaled(stroke.Points[i]));
                }
                painter.Stroke();
            }
        }

        /// <summary>The strokes burned into a copy of the picture at its own size, kept with the screen's drawings; its path</summary>
        public static async Task<string> Save(string src, List<Stroke> strokes)
        {
            Texture2D picture = await Pictures.Whole(src);
            if (picture == null)
            {
                throw new IOException("the picture cannot be read");
            }
            try
            {
                int w = picture.width, h = picture.height;
                Color32[] pixels = picture.GetPixels32();
                foreach (Stroke stroke in strokes)
                {
                    List<Vector2> points = stroke.Points.ConvertAll(p => new Vector2(p.x * w, h - p.y * h));
                    ScreenDrawWindow.Burn(pixels, w, h, points, Mathf.Max(1f, stroke.Width * w * 0.5f), stroke.Color);
                }
                picture.SetPixels32(pixels);
                string folder = ClaudePaths.In("drawings/" + DateTime.Now.ToString("MMdd-HHmmss"));
                Directory.CreateDirectory(folder);
                string path = Path.GetFullPath(Path.Combine(folder, "picture.png"));
                File.WriteAllBytes(path, picture.EncodeToPNG());
                return (path);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>A circle in the middle of the picture, as a hand would draw it, then Done if asked (the screenshot hook)</summary>
        internal void CircleForShot(bool done)
        {
            Stroke stroke = new Stroke { Color = _color, Width = ScreenDrawWindow.LINE_WIDTH / Mathf.Max(1f, _canvas.layout.width) };
            for (int i = 0; i <= 48; i++)
            {
                float angle = i / 48f * Mathf.PI * 2.1f;
                stroke.Points.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.2f, 0.5f + Mathf.Sin(angle) * 0.2f));
            }
            _strokes.Add(stroke);
            _canvas.MarkDirtyRepaint();
            if (done)
            {
                Finish();
            }
        }
#endif
    }
}
