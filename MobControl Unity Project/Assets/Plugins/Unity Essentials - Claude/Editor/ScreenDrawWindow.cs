using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// "Draw on the screen" (to show Claude where one means): the screen is captured, shown full size in a borderless
    /// window, and the user draws on it with the mouse. Enter (or Done) saves the result as a PNG and hands it to the chat
    /// box as a picture, with a note of what each mark shows (DrawingReader); Esc cancels. A window over a capture, not a
    /// transparent layer over the real screen: Unity cannot make a window click-through, and the capture is what Claude
    /// receives anyway. The capture goes through the "Unity Essentials Capture" app on macOS (MacCapture: Screen Recording
    /// is asked once, in that app's name) and through PowerShell on Windows; other platforms have no capture.
    /// </summary>
    internal class ScreenDrawWindow : EditorWindow
    {
        private const float LINE_WIDTH = 5f;   // in points, as seen while drawing
        private const float MIN_STEP = 2f;     // a point closer than this to the last one adds nothing
        private const float BAR_ABOVE_BOTTOM = 80f; // its first place: low on the screen, just clear of the Dock
        private const float BAR_SCALE = 1.15f; // a little bigger than the editor's buttons (2, then 1.5, were too big)
        private const string BAR_PREF = "UnityEssentials.Claude.DrawBar"; // where the user dragged it last, in screen points

        private static readonly Color[] Colors =
        {
            new Color(1f, 0.15f, 0.15f), new Color(1f, 0.85f, 0.1f), new Color(0.2f, 0.85f, 0.3f), Color.white,
        };

        private class Stroke
        {
            public Color Color;
            public List<Vector2> Points = new List<Vector2>(); // 0..1 across the window, so any size draws the same
        }

        private static readonly string Folder = ClaudePaths.Root;

        private Texture2D _capture;
        private string _capturePath;
        private List<ScreenReader.Window> _windows; // on screen when captured, front first: which app each mark is on
        private Action<string, string> _done;
        private readonly List<Stroke> _strokes = new List<Stroke>();
        private Stroke _current;
        private Color _color = Colors[0];
        private VisualElement _canvas;
        private Image _picture;
        private Vector2 _captureSize; // the capture in points: the screen's size as the editor counts it
        private Rect _cancelArea;     // the chat's draw button on the screen: a click on its picture cancels, as a toggle
        private VisualElement _bar;
        private Vector2? _barScreen;  // the bar's top-left on the screen once placed or dragged; null: its first place
        private Vector2 _barGrab;     // where in the bar the drag took it
        private bool _barDragging;

        /// <summary>Captures the screen and opens the drawing window; <paramref name="done"/> gets the saved PNG's path and
        /// the note of what the drawing shows (null when it could not be read)</summary>
        public static void Begin(Action<string, string> done, Rect cancelArea)
        {
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, "draw-capture.png");
            File.Delete(path);
            try
            {
#if UNITY_EDITOR_OSX
                MacCapture.Run(10000, "-x", "-t", "png", path); // by the capture app: macOS asks it once, not each Unity
#else
                ProcessStartInfo run = CaptureCommand(path);
                if (run == null)
                {
                    return;
                }
                using (Process p = Process.Start(run))
                {
                    if (!p.WaitForExit(10000))
                    {
                        p.Kill();
                    }
                }
#endif
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Claude] The screen could not be captured (" + e.Message + ").");
                return;
            }
            if (!File.Exists(path))
            {
                UnityEngine.Debug.LogWarning(Application.platform == RuntimePlatform.OSXEditor
                    ? "[Claude] The screen could not be captured: on macOS allow \"Unity Essentials Capture\" in System Settings > Privacy & Security > Screen Recording."
                    : "[Claude] The screen could not be captured (PowerShell did not save it).");
                return;
            }
            Open(path, done, cancelArea);
        }

        /// <summary>The drawing window over a capture already made</summary>
        public static ScreenDrawWindow Open(string path, Action<string, string> done, Rect cancelArea)
        {
            WindowsOcr.Start(path); // Windows: the capture's text is read while the person draws (nothing elsewhere)
            Texture2D capture = Pictures.LoadFile(path);
            if (capture == null)
            {
                return (null);
            }
            ScreenDrawWindow window = CreateInstance<ScreenDrawWindow>();
            window.hideFlags = HideFlags.DontSave;
            window._capture = capture;
            window._capturePath = path;
            window._windows = ScreenReader.Windows(); // before this window covers the screen
            window._done = done;
            window._cancelArea = cancelArea;
            float scale = Mathf.Max(1f, EditorGUIUtility.pixelsPerPoint);
            window._captureSize = new Vector2(capture.width / scale, capture.height / scale);
            window.ShowPopup();
            window.position = new Rect(0, 0, window._captureSize.x, window._captureSize.y);
            window.Focus(); // Esc and Enter must reach it at once, without a click first
            return (window);
        }

#if !UNITYESSENTIALS_CLAUDE_STORE
        /// <summary>A circle drawn as a hand would, a little at a time (the store video's driver), then Done</summary>
        public void DemoCircle(Vector2 centreOnScreen, float radius, float seconds)
        {
            Stroke stroke = new Stroke { Color = _color };
            Vector2 first = centreOnScreen + new Vector2(0f, -radius * 0.92f);
            stroke.Points.Add(new Vector2(first.x / _captureSize.x, first.y / _captureSize.y)); // never a stroke without a point
            _strokes.Add(stroke);
            double start = EditorApplication.timeSinceStartup;
            EditorApplication.CallbackFunction step = null;
            step = () =>
            {
                float t = Mathf.Clamp01((float)((EditorApplication.timeSinceStartup - start) / seconds));
                // a little more than a full turn, the end overlapping the start as a drawn circle does
                float angle = t * Mathf.PI * 2.15f - Mathf.PI * 0.5f;
                Vector2 point = centreOnScreen + new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * 0.92f);
                stroke.Points.Add(new Vector2(point.x / _captureSize.x, point.y / _captureSize.y));
                _canvas?.MarkDirtyRepaint();
                if (t >= 1f)
                {
                    EditorApplication.update -= step;
                    EditorApplication.delayCall += () => EditorApplication.delayCall += Finish;
                }
            };
            EditorApplication.update += step;
        }
#endif

        /// <summary>
        /// The OS's own capture outside macOS (there it is MacCapture), run before the window exists so the window is not in
        /// it. Windows: PowerShell copying the primary screen, made DPI aware first or a scaled display is captured at its
        /// smaller, scaled size. Elsewhere: none (null).
        /// </summary>
        private static ProcessStartInfo CaptureCommand(string path)
        {
#if UNITY_EDITOR_WIN
            string script = Path.Combine(Folder, "draw-capture.ps1");
            File.WriteAllText(script,
                "Add-Type -AssemblyName System.Windows.Forms,System.Drawing\n" +
                "Add-Type -MemberDefinition '[DllImport(\"user32.dll\")] public static extern bool SetProcessDPIAware();' -Name Dpi -Namespace Win32\n" +
                "[Win32.Dpi]::SetProcessDPIAware() | Out-Null\n" +
                "$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds\n" +
                "$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height\n" +
                "$g = [System.Drawing.Graphics]::FromImage($bmp)\n" +
                "$g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size)\n" +
                "$bmp.Save(" + WindowsShell.PsQuote(path) + ", [System.Drawing.Imaging.ImageFormat]::Png)\n");
            return (new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = false, CreateNoWindow = true });
#else
            UnityEngine.Debug.LogWarning("[Claude] Screen capture is not supported on this platform.");
            return (null);
#endif
        }

        private void CreateGUI()
        {
            if (_capture == null)
            {
                Close(); // a window restored after a recompile has lost its capture
                return;
            }
            VisualElement root = rootVisualElement;
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(OnKey);

            // the OS keeps a window below the menu bar: wherever the editor puts this one, the capture is drawn at its own
            // size and shifted back by the window's position, so each of its pixels sits exactly over the real screen's
            _picture = new Image { image = _capture, scaleMode = ScaleMode.StretchToFill };
            _picture.style.position = Position.Absolute;
            root.Add(_picture);
            AlignPicture();
            root.schedule.Execute(AlignPicture).Every(50);

            _canvas = new VisualElement();
            _canvas.style.position = Position.Absolute;
            _canvas.style.left = 0;
            _canvas.style.top = 0;
            _canvas.style.right = 0;
            _canvas.style.bottom = 0;
            _canvas.generateVisualContent += Paint;
            _canvas.RegisterCallback<PointerDownEvent>(OnDown);
            _canvas.RegisterCallback<PointerMoveEvent>(OnMove);
            _canvas.RegisterCallback<PointerUpEvent>(OnUp);
            root.Add(_canvas);

            root.Add(_bar = Toolbar());
            AlignPicture();
            root.schedule.Execute(() => root.Focus());
        }

        private void AlignPicture()
        {
            Vector2 origin = position.position;
            _picture.style.left = -origin.x;
            _picture.style.top = -origin.y;
            _picture.style.width = _captureSize.x;
            _picture.style.height = _captureSize.y;
            _canvas?.MarkDirtyRepaint();
            PlaceBar();
        }

        /// <summary>
        /// The bar where it was dragged last (its first place: low and centred), always whole on the screen: a place saved
        /// on a bigger screen, or dragged past an edge, is brought back inside, below the menu bar
        /// </summary>
        private void PlaceBar()
        {
            if (_bar == null || float.IsNaN(_bar.layout.width) || _bar.layout.width <= 0)
            {
                return; // not laid out yet: its size is needed to keep it inside
            }
            Vector2 origin = position.position;
            Vector2 size = _bar.layout.size;
            if (_barScreen == null)
            {
                string[] saved = EditorPrefs.GetString(BAR_PREF, "").Split(',');
                _barScreen = saved.Length == 2 && float.TryParse(saved[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)
                    && float.TryParse(saved[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y)
                    ? new Vector2(x, y)
                    : new Vector2((_captureSize.x - size.x) * 0.5f, _captureSize.y - BAR_ABOVE_BOTTOM - size.y);
            }
            Vector2 screen = _barScreen.Value;
            screen.x = Mathf.Clamp(screen.x, 0f, Mathf.Max(0f, _captureSize.x - size.x));
            screen.y = Mathf.Clamp(screen.y, origin.y, Mathf.Max(origin.y, _captureSize.y - size.y));
            _barScreen = screen;
            _bar.style.left = screen.x - origin.x;
            _bar.style.top = screen.y - origin.y;
        }

        private void SaveBarPlace()
        {
            if (_barScreen is Vector2 at)
            {
                EditorPrefs.SetString(BAR_PREF, at.x.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," + at.y.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        // dragged by its grip or its background; its buttons keep their clicks
        private void OnBarDown(PointerDownEvent e)
        {
            VisualElement target = e.target as VisualElement;
            if (e.button != 0 || target == null || target is Button)
            {
                return;
            }
            _barDragging = true;
            _barGrab = (Vector2)e.position - _bar.layout.position;
            _bar.CapturePointer(e.pointerId);
            e.StopPropagation();
        }

        private void OnBarMove(PointerMoveEvent e)
        {
            if (!_barDragging)
            {
                return;
            }
            _barScreen = (Vector2)e.position - _barGrab + position.position;
            PlaceBar();
        }

        private void OnBarUp(PointerUpEvent e)
        {
            if (!_barDragging)
            {
                return;
            }
            _barDragging = false;
            _bar.ReleasePointer(e.pointerId);
            SaveBarPlace();
        }

        private VisualElement Toolbar()
        {
            VisualElement bar = new VisualElement();
            bar.style.position = Position.Absolute;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.paddingLeft = bar.style.paddingRight = 10 * BAR_SCALE;
            bar.style.paddingTop = bar.style.paddingBottom = 6 * BAR_SCALE;
            bar.style.backgroundColor = new Color(0.1f, 0.1f, 0.1f, 0.92f);
            bar.style.borderTopLeftRadius = bar.style.borderTopRightRadius = bar.style.borderBottomLeftRadius = bar.style.borderBottomRightRadius = 12 * BAR_SCALE;

            bar.RegisterCallback<PointerDownEvent>(OnBarDown);
            bar.RegisterCallback<PointerMoveEvent>(OnBarMove);
            bar.RegisterCallback<PointerUpEvent>(OnBarUp);
            bar.RegisterCallback<GeometryChangedEvent>(_ => PlaceBar()); // its size known: placed, kept inside the screen
            bar.Add(Grip());

            foreach (Color color in Colors)
            {
                Color picked = color;
                Button dot = new Button(() => _color = picked);
                dot.style.width = dot.style.height = 22 * BAR_SCALE;
                float round = 11 * BAR_SCALE;
                dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = round;
                dot.style.backgroundColor = picked;
                dot.style.marginRight = 6 * BAR_SCALE;
                bar.Add(dot);
            }
            bar.Add(BarButton("Undo", Undo));
            bar.Add(BarButton("Clear", () => { _strokes.Clear(); _canvas.MarkDirtyRepaint(); }));
            bar.Add(BarButton("Cancel", Close));
            Button done = BarButton("Done", Finish);
            done.style.backgroundColor = new Color(0.85f, 0.45f, 0.25f);
            bar.Add(done);
            return (bar);
        }

        /// <summary>Six dots, two columns of three: where to take the bar (drawn, not a glyph the editor's font may lack)</summary>
        private static VisualElement Grip()
        {
            VisualElement grip = new VisualElement { tooltip = "Drag to move the bar (it stays where you leave it)" };
            grip.style.flexDirection = FlexDirection.Row;
            grip.style.marginRight = 8 * BAR_SCALE;
            for (int column = 0; column < 2; column++)
            {
                VisualElement dots = new VisualElement { pickingMode = PickingMode.Ignore };
                dots.style.marginRight = column == 0 ? 3 * BAR_SCALE : 0;
                for (int row = 0; row < 3; row++)
                {
                    VisualElement dot = new VisualElement { pickingMode = PickingMode.Ignore };
                    dot.style.width = dot.style.height = 3 * BAR_SCALE;
                    dot.style.marginTop = dot.style.marginBottom = 1.5f * BAR_SCALE;
                    float round = 1.5f * BAR_SCALE;
                    dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = round;
                    dot.style.backgroundColor = new Color(0.6f, 0.6f, 0.6f);
                    dots.Add(dot);
                }
                grip.Add(dots);
            }
            return (grip);
        }

        private static Button BarButton(string text, Action click)
        {
            Button button = new Button(click) { text = text };
            button.style.marginLeft = 6 * BAR_SCALE;
            button.style.fontSize = 12 * BAR_SCALE;
            button.style.paddingLeft = button.style.paddingRight = 8 * BAR_SCALE;
            button.style.paddingTop = button.style.paddingBottom = 3 * BAR_SCALE;
            return (button);
        }

        private void OnKey(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Escape)
            {
                Close();
            }
            else if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Finish();
            }
            else if (e.keyCode == KeyCode.Z && e.actionKey)
            {
                Undo();
            }
            else
            {
                return;
            }
            e.StopPropagation();
        }

        private void OnDown(PointerDownEvent e)
        {
            if (_cancelArea.Contains((Vector2)e.localPosition + position.position))
            {
                Close(); // the draw button pressed again
                return;
            }
            _canvas.CapturePointer(e.pointerId);
            _current = new Stroke { Color = _color };
            _current.Points.Add(Normalised(e.localPosition));
            _strokes.Add(_current);
            _canvas.MarkDirtyRepaint();
        }

        private void OnMove(PointerMoveEvent e)
        {
            if (_current == null)
            {
                return;
            }
            Vector2 p = Normalised(e.localPosition);
            Vector2 last = _current.Points[_current.Points.Count - 1];
            if (Vector2.Distance(Scaled(p), Scaled(last)) < MIN_STEP)
            {
                return;
            }
            _current.Points.Add(p);
            _canvas.MarkDirtyRepaint();
        }

        private void OnUp(PointerUpEvent e)
        {
            _canvas.ReleasePointer(e.pointerId);
            _current = null;
        }

        private void Undo()
        {
            if (_strokes.Count > 0)
            {
                _strokes.RemoveAt(_strokes.Count - 1);
                _canvas.MarkDirtyRepaint();
            }
        }

        // strokes are kept as 0..1 across the whole capture (the screen), not across the window, which may be a little
        // smaller than the screen (the menu bar): what is drawn lands on the same pixels of the saved picture
        private Vector2 Normalised(Vector2 local)
        {
            Vector2 screen = local + position.position;
            return (new Vector2(screen.x / Mathf.Max(1f, _captureSize.x), screen.y / Mathf.Max(1f, _captureSize.y)));
        }

        private Vector2 Scaled(Vector2 normalised)
        {
            return (new Vector2(normalised.x * _captureSize.x, normalised.y * _captureSize.y) - position.position);
        }

        private void Paint(MeshGenerationContext context)
        {
            Painter2D painter = context.painter2D;
            painter.lineWidth = LINE_WIDTH;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            foreach (Stroke stroke in _strokes)
            {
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

        /// <summary>The strokes burned into the capture and read (DrawingReader), both handed to the chat</summary>
        private void Finish()
        {
            if (_strokes.Count == 0)
            {
                Close();
                return;
            }
            List<DrawingMarks.Stroke> strokes = new List<DrawingMarks.Stroke>();
            foreach (Stroke stroke in _strokes)
            {
                DrawingMarks.Stroke inPoints = new DrawingMarks.Stroke { Color = stroke.Color };
                foreach (Vector2 p in stroke.Points)
                {
                    inPoints.Points.Add(new Vector2(p.x * _captureSize.x, p.y * _captureSize.y));
                }
                strokes.Add(inPoints);
            }
            Action<string, string> done = _done;
            string capture = _capturePath;
            Vector2 size = _captureSize;
            List<ScreenReader.Window> windows = _windows;
            Close();
            Saved saved = Save(capture, size, strokes, windows);
            done?.Invoke(saved.Picture, saved.Note);
        }

        public struct Saved
        {
            public string Picture, Note, Summary;
        }

        /// <summary>
        /// A drawing kept in its own folder of Library/UnityEssentials.Claude/drawings: the screen as captured, the same with
        /// the strokes (the picture sent), the note of what they show and its close-ups.
        /// </summary>
        /// <param name="strokes">in screen points, top-left origin</param>
        public static Saved Save(string capture, Vector2 captureSize, List<DrawingMarks.Stroke> strokes, List<ScreenReader.Window> windows)
        {
            string folder = Path.GetFullPath(Path.Combine(Folder, "drawings", DateTime.Now.ToString("MMdd-HHmmss")));
            Directory.CreateDirectory(folder);
            string screen = Path.GetFullPath(Path.Combine(folder, "screen.png")), drawn = Path.GetFullPath(Path.Combine(folder, "drawn.png"));
            File.Copy(capture, screen, true);
            Texture2D picture = Pictures.LoadFile(screen);
            int w = picture.width, h = picture.height;
            Color32[] pixels = picture.GetPixels32();
            float scale = w / Mathf.Max(1f, captureSize.x);
            float radius = LINE_WIDTH * 0.5f * scale;
            foreach (DrawingMarks.Stroke stroke in strokes)
            {
                Color32 color = stroke.Color;
                Vector2 previous = Pixel(stroke.Points[0], scale, h);
                Stamp(pixels, w, h, previous, radius, color);
                for (int i = 1; i < stroke.Points.Count; i++)
                {
                    Vector2 next = Pixel(stroke.Points[i], scale, h);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(previous, next)));
                    for (int s = 1; s <= steps; s++)
                    {
                        Stamp(pixels, w, h, Vector2.Lerp(previous, next, s / (float)steps), radius, color);
                    }
                    previous = next;
                }
            }
            picture.SetPixels32(pixels);
            File.WriteAllBytes(drawn, picture.EncodeToPNG());
            DestroyImmediate(picture);
            try
            {
                DrawingReader.Result read = DrawingReader.Read(folder, screen, drawn, captureSize, strokes, windows ?? new List<ScreenReader.Window>());
                return (new Saved { Picture = drawn, Note = read.Note, Summary = read.Summary });
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning($"[Claude] The drawing was not read, it goes as a plain picture: {e.Message}");
                return (new Saved { Picture = drawn });
            }
        }

        /// <summary>A screen point turned into the texture's pixel, its rows counted from the bottom</summary>
        private static Vector2 Pixel(Vector2 point, float scale, int h)
        {
            return (new Vector2(point.x * scale, h - point.y * scale));
        }

        private static void Stamp(Color32[] pixels, int w, int h, Vector2 centre, float radius, Color32 color)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(centre.x - radius)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(centre.x + radius));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(centre.y - radius)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(centre.y + radius));
            float squared = radius * radius;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x - centre.x, dy = y - centre.y;
                    if (dx * dx + dy * dy <= squared)
                    {
                        pixels[y * w + x] = color;
                    }
                }
            }
        }

        private void OnDestroy()
        {
            if (_capture != null)
            {
                DestroyImmediate(_capture);
            }
        }
    }
}
