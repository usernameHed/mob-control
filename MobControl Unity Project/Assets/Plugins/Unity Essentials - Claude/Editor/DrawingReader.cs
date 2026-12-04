using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A drawing turned into what Claude needs to act on it ("you know it's a drawing, what it shows, and
    /// where to search in Unity"): for each mark, the app and the editor window under it, the scene objects inside it (Scene
    /// and Game views), the hierarchy rows, assets and console logs whose names it covers, the text macOS reads there, its
    /// colours, and a full-resolution close-up. Written as a Markdown note sent with the picture; its first mark's finding
    /// names the note, so the chat shows it without opening the file.
    /// </summary>
    internal static class DrawingReader
    {
        public class Result
        {
            public string Note;     // the Markdown file
            public string Summary;  // "Scene view: Cylinder"
        }

        private class Finding
        {
            public DrawingMarks.Mark Mark;
            public string Where = "";
            public string Short = "";
            public List<string> Lines = new List<string>();
            public RectInt Pixels;
            public string CloseUp;
        }

        private const int MAX_OBJECTS = 5;
        private const float CLOSE_UP_MARGIN = 48f;
        private const float CLOSE_UP_MIN = 240f;
        private const float DOCK_HEIGHT = 90f;
        private const float TEXT_REACH = 90f; // how far left and right of a mark its text is read, in points

        /// <param name="screen">the capture before the drawing (text is read on it, the marks would hide letters)</param>
        /// <param name="drawn">the same with the marks burned in: the picture sent</param>
        /// <param name="screenSize">the capture in points, as the editor and the window list count them</param>
        /// <param name="windows">the windows on screen when it was captured, front first</param>
        public static Result Read(string folder, string screen, string drawn, Vector2 screenSize, List<DrawingMarks.Stroke> strokes, List<ScreenReader.Window> windows)
        {
            Texture2D screenTexture = Pictures.LoadFile(screen), drawnTexture = Pictures.LoadFile(drawn);
            try
            {
                float scale = screenTexture.width / Mathf.Max(1f, screenSize.x); // pixels per point
                List<DrawingMarks.Mark> marks = DrawingMarks.Read(strokes);
                List<Finding> findings = marks.Select(m => new Finding { Mark = m, Pixels = ToPixels(m.Shows, scale, screenTexture) }).ToList();
                Color32[] pixels = screenTexture.GetPixels32();
                // read wider than the mark: a name the mark only half covers ("BallSettings" at an arrow's tip) is read whole
                List<List<ScreenReader.Line>> text = ScreenReader.Text(screen, findings.Select(f => Grow(f.Pixels, Mathf.RoundToInt(TEXT_REACH * scale), Mathf.RoundToInt(6 * scale), screenTexture)).ToList());
                for (int i = 0; i < findings.Count; i++)
                {
                    Finding f = findings[i];
                    List<ScreenReader.Line> lines = text[i].Select(l => InPoints(l, scale)).OrderBy(l => Vector2.Distance(l.Bounds.center, f.Mark.Focus)).ToList();
                    Describe(f, windows, lines);
                    if (lines.Count > 0)
                    {
                        f.Lines.Add("Text read there, nearest its centre first: " + string.Join(" | ", lines.Take(12).Select(l => Quote(l.text))) + ".");
                    }
                    f.Lines.Add("Colours there: " + Colours(pixels, screenTexture.width, screenTexture.height, f.Pixels) + ".");
                    f.CloseUp = Path.Combine(folder, $"mark-{i + 1}.png");
                    SaveCrop(drawnTexture, ToPixels(CloseUpArea(f.Mark.Shows, screenSize), scale, drawnTexture), f.CloseUp);
                }
                string summary = findings.Count == 0 ? "nothing drawn" : findings[0].Short + (findings.Count > 1 ? $" (+{findings.Count - 1})" : "");
                string note = Path.Combine(folder, $"Drawing {Path.GetFileName(folder)} - {Safe(summary)}.md");
                File.WriteAllText(note, Markdown(findings, screen, drawn, screenTexture, screenSize));
                return (new Result { Note = note, Summary = summary });
            }
            finally
            {
                if (screenTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(screenTexture);
                }
                if (drawnTexture != null)
                {
                    UnityEngine.Object.DestroyImmediate(drawnTexture);
                }
            }
        }

        private static string Markdown(List<Finding> findings, string screen, string drawn, Texture2D texture, Vector2 screenSize)
        {
            StringBuilder md = new StringBuilder();
            md.AppendLine("# The user's drawing on their screen");
            md.AppendLine();
            md.AppendLine("The picture sent just before this note is a capture of the user's whole screen with marks they drew on it to show you " +
                          "something: the coloured strokes are theirs, not part of the screen. Below, what each mark shows, read from the " +
                          "editor and from the screen when they drew. Positions are screen points, top-left origin.");
            md.AppendLine();
            md.AppendLine($"- Screen: {texture.width} x {texture.height} px ({screenSize.x:0} x {screenSize.y:0} pt), drawn {DateTime.Now:yyyy-MM-dd HH:mm}.");
            md.AppendLine($"- Full size on this computer, with the marks: `{drawn}`; without them: `{screen}`.");
            for (int i = 0; i < findings.Count; i++)
            {
                Finding f = findings[i];
                DrawingMarks.Mark m = f.Mark;
                md.AppendLine();
                md.AppendLine($"## Mark {i + 1}: {ColourName(m.Color)} {m.Shape.Substring(m.Shape.IndexOf(' ') + 1)}");
                md.AppendLine();
                md.AppendLine($"- Drawn at {Box(m.Drawn)}; it shows {Box(m.Shows)}, centre {m.Focus.x:0},{m.Focus.y:0}.");
                md.AppendLine($"- On: {f.Where}.");
                foreach (string line in f.Lines)
                {
                    md.AppendLine(line.StartsWith("  ") ? line : "- " + line); // a nested item stays nested
                }
                md.AppendLine($"- Close-up, full resolution, with the mark: `{f.CloseUp}`.");
            }
            if (findings.Count == 0)
            {
                md.AppendLine();
                md.AppendLine("No mark was read from the strokes.");
            }
            return (md.ToString());
        }

        // ---- What is under a mark ----

        private static void Describe(Finding f, List<ScreenReader.Window> windows, List<ScreenReader.Line> lines)
        {
            Vector2 at = f.Mark.Focus;
            ScreenReader.Window top = windows.FirstOrDefault(w => w.Bounds.Contains(at) && Seen(w, windows));
            bool unity = top == null ? EditorWindowAt(at) != null : top.pid == System.Diagnostics.Process.GetCurrentProcess().Id;
            if (!unity)
            {
                // with Stage Manager the Dock is one layer over the whole screen (Seen skips it): near the bottom, it is the Dock
                bool dock = top == null && windows.Any(w => w.owner == "Dock" && w.Bounds.Contains(at) && at.y > w.Bounds.yMax - DOCK_HEIGHT);
                string app = dock ? "the Dock (an app's icon)" : top == null ? "the desktop" : top.owner == "Window Server" && top.title == "Menubar" ? "the menu bar" : top.owner == "Dock" ? "the Dock" : top.owner;
                f.Where = $"outside Unity, {app}" + (top != null && !string.IsNullOrEmpty(top.title) && top.title != "Menubar" ? $" (window \"{top.title}\")" : "");
                f.Short = app + (lines.Count > 0 ? ": " + Trim(lines[0].text, 30) : "");
                return;
            }
            EditorWindow window = EditorWindowAt(at);
            if (window == null)
            {
                f.Where = "Unity, between its windows (a toolbar or a border)";
                f.Short = "Unity toolbar" + (lines.Count > 0 ? ": " + Trim(lines[0].text, 30) : "");
                return;
            }
            string kind = window.GetType().Name;
            f.Where = $"Unity, the {Friendly(kind)} window (tab \"{window.titleContent.text}\", type {window.GetType().FullName}, at {Box(OnScreen(window))})";
            f.Short = Friendly(kind);
            string found = null;
            if (window is SceneView scene)
            {
                found = Objects(f, SceneObjects(scene, f.Mark.Shows, at), "Scene view");
            }
            else if (kind == "GameView")
            {
                found = Objects(f, GameObjects(window, f.Mark.Shows, at), "Game view");
            }
            else if (kind == "SceneHierarchyWindow")
            {
                found = Rows(f, lines, HierarchyMatches);
            }
            else if (kind == "ProjectBrowser")
            {
                found = Rows(f, lines, AssetMatches);
            }
            else if (kind == "ConsoleWindow")
            {
                found = Rows(f, lines, LogMatches);
            }
            if (kind == "InspectorWindow")
            {
                UnityEngine.Object[] inspected = Selection.objects;
                if (inspected.Length > 0)
                {
                    f.Lines.Add("The Inspector shows: " + string.Join(", ", inspected.Take(3).Select(Describe)) + ".");
                    found = inspected[0].name;
                }
            }
            string picked = Picked(window, at);
            if (picked != null)
            {
                f.Lines.Add("Under its centre (UI Toolkit): " + picked + ".");
            }
            f.Short += ": " + (found ?? (lines.Count > 0 ? Trim(lines[0].text, 30) : window.titleContent.text));
        }

        /// <summary>
        /// A window one sees, not a layer over the whole screen (the Dock's, with Stage Manager on) nor Stage Manager's
        /// invisible overlays above its thumbnails (the app's own thumbnail window comes right after)
        /// </summary>
        private static bool Seen(ScreenReader.Window w, List<ScreenReader.Window> all)
        {
            ScreenReader.Window bar = all.FirstOrDefault(m => m.title == "Menubar");
            float screen = bar != null ? bar.w : float.MaxValue;
            return (w.w > 1 && w.h > 1 && w.owner != "WindowManager" && !(w.layer != 0 && w.w >= screen * 0.95f && w.h > 200));
        }

        /// <summary>The editor window whose visible tab is under the point; a floating one (smaller) before the main one, the
        /// focused one first when two fill the same place (docked tabs, when Unity's internals no longer say which shows)</summary>
        private static EditorWindow EditorWindowAt(Vector2 at)
        {
            return (Resources.FindObjectsOfTypeAll<EditorWindow>()
                .Where(w => !(w is ScreenDrawWindow) && IsShown(w) && OnScreen(w).Contains(at))
                .OrderBy(w => w.position.width * w.position.height)
                .ThenByDescending(w => w.hasFocus)
                .FirstOrDefault());
        }

        // Unity's internals read here (EditorWindow.m_Parent, its host's actualView and screenPosition, the Game view's
        // targetInView, ProjectWindowUtil.GetActiveFolderPath, LogEntries): any of them gone in a later Unity, the public
        // API is used instead (EditorWindow.position, hasFocus, docked) and the note says a little less, nothing breaks
        private const BindingFlags MEMBER = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        private static readonly FieldInfo s_parent = typeof(EditorWindow).GetField("m_Parent", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>A property of one of Unity's internal objects, or null when it is gone or fails</summary>
        private static object Internal(object target, string property)
        {
            try
            {
                return (target?.GetType().GetProperty(property, MEMBER)?.GetValue(target));
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>A docked window behind another tab is not on screen: its host shows another view. Unity's internals
        /// changed (no m_Parent): every open window counts, and EditorWindowAt takes the focused one of a dock first</summary>
        private static bool IsShown(EditorWindow w)
        {
            if (s_parent == null)
            {
                return (true);
            }
            object host = Host(w);
            if (host == null)
            {
                return (false); // not in any dock or floating host: not on screen
            }
            PropertyInfo actual;
            try
            {
                actual = host.GetType().GetProperty("actualView", MEMBER);
            }
            catch (Exception)
            {
                actual = null;
            }
            return (actual == null || Internal(host, "actualView") as EditorWindow == w);
        }

        private static object Host(EditorWindow w)
        {
            try
            {
                return (s_parent?.GetValue(w));
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>The dock's rectangle on screen (tabs included), or null when Unity does not say</summary>
        private static Rect? DockRect(EditorWindow w)
        {
            return (Internal(Host(w), "screenPosition") is Rect r ? r : (Rect?)null);
        }

        /// <summary>
        /// Where the window's content really is on screen. A docked window's position starts at its dock's top, tabs
        /// included, with the content's height (measured 2026-11-30: 26 points too high); the content fills the dock's bottom.
        /// Without the dock's rectangle: the window's own position.
        /// </summary>
        private static Rect OnScreen(EditorWindow w)
        {
            Rect p = w.position;
            return (DockRect(w) is Rect r && r.height >= p.height ? new Rect(p.x, r.yMax - p.height, p.width, p.height) : p);
        }

        private static string Friendly(string kind)
        {
            switch (kind)
            {
                case "SceneView": return ("Scene view");
                case "GameView": return ("Game view");
                case "SceneHierarchyWindow": return ("Hierarchy");
                case "ProjectBrowser": return ("Project");
                case "ConsoleWindow": return ("Console");
                case "InspectorWindow": return ("Inspector");
                default: return (kind.EndsWith("Window") && kind.Length > 6 ? kind.Substring(0, kind.Length - 6) : kind);
            }
        }

        // ---- Scene and Game views: the objects drawn inside the mark ----

        private class Hit
        {
            public GameObject Object;
            public float Inside;    // how much of the object's drawn box is inside the mark
            public float Distance;  // along the ray through the mark's centre, or infinity when it misses
        }

        private static List<Hit> SceneObjects(SceneView view, Rect shows, Vector2 at)
        {
            Camera camera = view.camera;
            float ppp = EditorGUIUtility.pixelsPerPoint;
            Rect win = OnScreen(view);
            // the camera's picture fills the view's bottom-right corner: the toolbar above it and, in Unity 6, the docked
            // tool strip on its left take the rest (measured 2026-11-30: 355 x 319 of a 398 x 345 view)
            Vector2 size = new Vector2(camera.pixelWidth / ppp, camera.pixelHeight / ppp);
            Rect area = new Rect(win.xMax - size.x, win.yMax - size.y, size.x, size.y);
            return (Hits(camera, area, shows, at, view.camera.cullingMask));
        }

        /// <summary>Every object of a type in the open scenes, in any order (the sort-mode overload is obsolete from Unity 6.6)</summary>
        private static T[] All<T>() where T : UnityEngine.Object
        {
#if UNITY_6000_6_OR_NEWER
            return (UnityEngine.Object.FindObjectsByType<T>());
#else
            return (UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None));
#endif
        }

        private static List<Hit> GameObjects(EditorWindow gameView, Rect shows, Vector2 at)
        {
            Camera camera = Camera.main ?? All<Camera>().Where(c => c.targetTexture == null && c.enabled).OrderByDescending(c => c.depth).FirstOrDefault();
            if (camera == null)
            {
                return (new List<Hit>());
            }
            return (Hits(camera, GameArea(gameView), shows, at, camera.cullingMask));
        }

        /// <summary>Where the game's picture sits in the Game view, in screen points: the view's own rectangle when Unity
        /// exposes it, else the game's aspect fitted under the view's toolbar</summary>
        private static Rect GameArea(EditorWindow gameView)
        {
            Rect win = OnScreen(gameView);
            if (Internal(gameView, "targetInView") is Rect inView && inView.width > 1f)
            {
                return (new Rect(win.x + inView.x, win.y + inView.y, inView.width, inView.height));
            }
            const float TOOLBAR = 21f;
            Rect content = new Rect(win.x, win.y + TOOLBAR, win.width, win.height - TOOLBAR);
            Vector2 game = Handles.GetMainGameViewSize();
            float k = Mathf.Min(content.width / Mathf.Max(1f, game.x), content.height / Mathf.Max(1f, game.y));
            Vector2 size = game * k;
            return (new Rect(content.center - size * 0.5f, size));
        }

        /// <summary>Each visible renderer's bounds projected through the camera into screen points, kept when the mark covers
        /// it; the ray through the mark's centre says which one it is on</summary>
        private static List<Hit> Hits(Camera camera, Rect area, Rect shows, Vector2 at, int mask)
        {
            List<Hit> hits = new List<Hit>();
            Vector2 viewport = new Vector2((at.x - area.x) / Mathf.Max(1f, area.width), 1f - (at.y - area.y) / Mathf.Max(1f, area.height));
            Ray ray = camera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            foreach (Renderer r in All<Renderer>())
            {
                GameObject go = r.gameObject;
                if (!r.enabled || !go.activeInHierarchy || (go.hideFlags & HideFlags.HideInHierarchy) != 0 || (mask & (1 << go.layer)) == 0 || SceneVisibilityManager.instance.IsHidden(go))
                {
                    continue;
                }
                if (!Projected(camera, area, r.bounds, out Rect drawn))
                {
                    continue;
                }
                Rect overlap = Rect.MinMaxRect(Mathf.Max(drawn.xMin, shows.xMin), Mathf.Max(drawn.yMin, shows.yMin), Mathf.Min(drawn.xMax, shows.xMax), Mathf.Min(drawn.yMax, shows.yMax));
                float inside = overlap.width > 0 && overlap.height > 0 ? overlap.width * overlap.height / Mathf.Max(1f, drawn.width * drawn.height) : 0f;
                float distance = r.bounds.IntersectRay(ray, out float d) ? d : float.PositiveInfinity;
                if (inside > 0.25f || !float.IsPositiveInfinity(distance))
                {
                    hits.Add(new Hit { Object = go, Inside = inside, Distance = distance });
                }
            }
            // on the ray first, nearest first (what the eye sees there), then the most enclosed
            return (hits.OrderBy(h => float.IsPositiveInfinity(h.Distance) ? 1 : 0).ThenBy(h => h.Distance).ThenByDescending(h => h.Inside).ToList());
        }

        private static bool Projected(Camera camera, Rect area, Bounds b, out Rect drawn)
        {
            drawn = default;
            bool any = false;
            Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 v = camera.WorldToViewportPoint(corner);
                if (v.z <= 0f)
                {
                    continue; // behind the camera
                }
                any = true;
                Vector2 p = new Vector2(area.x + v.x * area.width, area.y + (1f - v.y) * area.height);
                min = Vector2.Min(min, p);
                max = Vector2.Max(max, p);
            }
            if (!any)
            {
                return (false);
            }
            drawn = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            return (drawn.Overlaps(area));
        }

        private static string Objects(Finding f, List<Hit> hits, string view)
        {
            if (hits.Count == 0)
            {
                f.Lines.Add($"No object of the open scenes is drawn there in the {view} (empty space, a gizmo, or something drawn without a GameObject).");
                return (null);
            }
            f.Lines.Add($"Objects there in the {view}, the one under its centre first:");
            foreach (Hit h in hits.Take(MAX_OBJECTS))
            {
                string where = float.IsPositiveInfinity(h.Distance) ? $"{h.Inside:P0} of it inside the mark" : $"under the centre, {h.Distance:0.##} m from the camera";
                f.Lines.Add($"  - {Describe(h.Object)}; {where}.");
            }
            return (hits[0].Object.name);
        }

        // ---- Hierarchy, Project, Console: the rows whose words the mark covers ----

        /// <summary>A row's words matched to what they name: its short name for the summary, its description for Claude</summary>
        private class Match
        {
            public string Name, Text;
        }

        private static string Rows(Finding f, List<ScreenReader.Line> lines, Func<string, List<Match>> match)
        {
            string first = null; // the matched row nearest the mark's centre
            foreach (ScreenReader.Line line in lines.Take(6))
            {
                List<Match> matches = match(line.text);
                if (matches.Count == 0)
                {
                    continue;
                }
                f.Lines.Add($"Row {Quote(line.text)} at {Box(line.Bounds)} is:" + (matches.Count == 1 ? " " + matches[0].Text : "\n" + string.Join("\n", matches.Take(MAX_OBJECTS).Select(m => "  - " + m.Text))));
                first = first ?? matches[0].Name;
            }
            return (first ?? (lines.Count > 0 ? lines[0].text.Trim() : null));
        }

        /// <summary>The words read, and the same without a first word of one or two letters: a row's icon read as text</summary>
        private static IEnumerable<string> Readings(string text)
        {
            string trimmed = (text ?? "").Trim();
            yield return (trimmed);
            int space = trimmed.IndexOf(' ');
            if (space > 0 && space <= 2)
            {
                yield return (trimmed.Substring(space + 1).Trim());
            }
        }

        private static List<Match> HierarchyMatches(string text)
        {
            string wanted = Key(text);
            List<GameObject> all = new List<GameObject>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                if (scene.isLoaded)
                {
                    foreach (GameObject root in scene.GetRootGameObjects())
                    {
                        all.AddRange(root.GetComponentsInChildren<Transform>(true).Select(t => t.gameObject));
                    }
                }
            }
            List<GameObject> exact = all.Where(g => Key(g.name) == wanted).ToList();
            if (exact.Count == 0)
            {
                // the row's icon is read as a letter or two ("G Cylinder (1)"): the longest name inside the words wins, so
                // "Cylinder (1)" and not "Cylinder"
                List<GameObject> inside = all.Where(g => Key(g.name).Length >= 3 && wanted.Contains(Key(g.name))).ToList();
                int longest = inside.Count > 0 ? inside.Max(g => Key(g.name).Length) : 0;
                exact = inside.Where(g => Key(g.name).Length == longest).ToList();
            }
            return (exact.Select(g => new Match { Name = g.name, Text = Describe(g) }).ToList());
        }

        private static List<Match> AssetMatches(string text)
        {
            string open = ActiveFolder();
            foreach (string name in Readings(text).Where(n => Key(n).Length >= 2))
            {
                if (Key(name) == "assets" || Key(name) == "packages")
                {
                    return (new List<Match> { new Match { Name = name.Trim(), Text = $"the project's root folder `{name.Trim()}`" } });
                }
                // what the Project window's open folder holds first: the right-hand list shows that folder
                bool InOpen(string p) => open != null && Path.GetDirectoryName(p)?.Replace('\\', '/') == open;
                List<Match> found = AssetDatabase.FindAssets(name).Select(AssetDatabase.GUIDToAssetPath).Distinct()
                    .Where(p => Key(Path.GetFileNameWithoutExtension(p)) == Key(name))
                    .OrderBy(p => InOpen(p) ? 0 : 1)
                    .Select(p => new Match
                    {
                        Name = Path.GetFileName(p),
                        Text = $"`{p}` ({(AssetDatabase.IsValidFolder(p) ? "folder" : AssetDatabase.GetMainAssetTypeAtPath(p)?.Name)})" + (InOpen(p) ? ", in the folder the Project window shows" : ""),
                    }).ToList();
                if (found.Count > 0)
                {
                    return (found);
                }
            }
            return (new List<Match>());
        }

        /// <summary>The folder the Project window shows (ProjectWindowUtil's own, internal), or null</summary>
        private static string ActiveFolder()
        {
            try
            {
                MethodInfo get = typeof(ProjectWindowUtil).GetMethod("GetActiveFolderPath", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public, null, Type.EmptyTypes, null);
                return (get?.Invoke(null, null) as string);
            }
            catch (Exception)
            {
                return (null);
            }
        }

        /// <summary>The console's entries whose first line holds the words read (UnityEditor.LogEntries is internal)</summary>
        private static List<Match> LogMatches(string text)
        {
            // the console's own "[13:41:16] " before each message is not part of it
            string wanted = Key(System.Text.RegularExpressions.Regex.Replace(text, @"^\s*\[\d{1,2}:\d{2}:\d{2}\]", ""));
            List<Match> found = new List<Match>();
            Assembly editor = typeof(EditorWindow).Assembly;
            Type entries = editor.GetType("UnityEditor.LogEntries"), entryType = editor.GetType("UnityEditor.LogEntry");
            if (wanted.Length < 6 || entries == null || entryType == null)
            {
                return (found);
            }
            BindingFlags flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            MethodInfo start, get, end;
            FieldInfo message;
            try
            {
                start = entries.GetMethod("StartGettingEntries", flags, null, Type.EmptyTypes, null);
                end = entries.GetMethod("EndGettingEntries", flags, null, Type.EmptyTypes, null);
                get = entries.GetMethod("GetEntryInternal", flags, null, new[] { typeof(int), entryType }, null);
                message = entryType.GetField("message", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            }
            catch (Exception)
            {
                return (found);
            }
            if (start == null || end == null || get == null || message == null || start.ReturnType != typeof(int))
            {
                return (found); // Unity changed its internals: the text read stays
            }
            bool started = false;
            try
            {
                int count = (int)start.Invoke(null, null);
                started = true;
                object entry = Activator.CreateInstance(entryType);
                // the newest first; the same message logged again (each reload) said once, with how many times
                Dictionary<string, int> times = new Dictionary<string, int>();
                for (int i = count - 1; i >= 0; i--)
                {
                    get.Invoke(null, new object[] { i, entry });
                    string all = (message.GetValue(entry) as string ?? "").Trim();
                    if (Key(all.Split('\n')[0]).Contains(wanted))
                    {
                        times.TryGetValue(all, out int n);
                        times[all] = n + 1;
                    }
                }
                foreach (KeyValuePair<string, int> t in times.Take(3))
                {
                    string again = t.Value > 1 ? $" (logged {t.Value} times)" : "";
                    found.Add(new Match { Name = Trim(t.Key.Split('\n')[0], 40), Text = $"the console entry{again}:\n```\n" + Trim(t.Key, 1200) + "\n```" });
                }
            }
            catch (Exception)
            {
                // Unity changed its internals: the text read stays
            }
            finally
            {
                if (started)
                {
                    try
                    {
                        end.Invoke(null, null); // the console stays locked for its own reading until this
                    }
                    catch (Exception)
                    {
                        // nothing more to do
                    }
                }
            }
            return (found);
        }

        // ---- Any UI Toolkit window: the element under the mark ----

        private static string Picked(EditorWindow window, Vector2 at)
        {
            IPanel panel = window.rootVisualElement?.panel;
            if (panel == null)
            {
                return (null);
            }
            // the panel is the dock's, tabs included: picked from the dock's corner
            VisualElement element = panel.Pick(at - (DockRect(window) is Rect r ? r.position : window.position.position));
            if (element is IMGUIContainer)
            {
                return (null); // an IMGUI window: UI Toolkit knows nothing of what it draws
            }
            List<string> parts = new List<string>();
            if (element != null && !(element is TextElement) && element.Q<TextElement>() is TextElement inside && !string.IsNullOrWhiteSpace(inside.text))
            {
                parts.Add($"text {Quote(Trim(inside.text, 80))}"); // a button or a row: its own words
            }
            for (VisualElement e = element; e != null && parts.Count < 4; e = e.parent)
            {
                if (e is IBindable bindable && !string.IsNullOrEmpty(bindable.bindingPath))
                {
                    parts.Add($"field `{bindable.bindingPath}`");
                }
                else if (e is TextElement t && !string.IsNullOrWhiteSpace(t.text) && parts.Count == 0)
                {
                    parts.Add($"text {Quote(Trim(t.text, 80))}");
                }
                else if (e.GetType().Name == "EditorElement" || e.GetType().Name == "InspectorElement")
                {
                    parts.Add($"{e.GetType().Name} \"{e.name}\"");
                }
            }
            if (parts.Count == 0 && element != null)
            {
                parts.Add($"an element of type {element.GetType().Name}" + (string.IsNullOrEmpty(element.name) ? "" : $" named \"{element.name}\""));
            }
            return (parts.Count == 0 ? null : string.Join(", in ", parts));
        }

        // ---- Small helpers ----

        private static string Describe(UnityEngine.Object o)
        {
            if (!(o is GameObject go))
            {
                string path = AssetDatabase.GetAssetPath(o);
                return ($"`{o.name}` ({o.GetType().Name}{(path.Length > 0 ? ", " + path : "")})");
            }
            string hierarchy = go.name;
            for (Transform t = go.transform.parent; t != null; t = t.parent)
            {
                hierarchy = t.name + "/" + hierarchy;
            }
            IEnumerable<string> components = go.GetComponents<Component>().Where(c => c != null && !(c is Transform)).Select(c =>
                c is Renderer r && r.sharedMaterial != null ? $"{c.GetType().Name} (material {r.sharedMaterial.name})" : c.GetType().Name);
            Vector3 p = go.transform.position;
            return ($"`{hierarchy}` in scene {go.scene.name}: {string.Join(", ", components)}; position ({p.x:0.##}, {p.y:0.##}, {p.z:0.##})" +
                    (go.activeInHierarchy ? "" : ", inactive"));
        }

        /// <summary>The most common colours in the area, coarsely binned, with their share</summary>
        private static string Colours(Color32[] pixels, int width, int height, RectInt r)
        {
            if (r.width <= 0 || r.height <= 0)
            {
                return ("none");
            }
            Dictionary<int, int> bins = new Dictionary<int, int>();
            int step = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(r.width * r.height / 40000f))), total = 0;
            for (int y = r.y; y < r.yMax; y += step)
            {
                int row = (height - 1 - y) * width; // texture rows go up, screen rows down
                for (int x = r.x; x < r.xMax; x += step)
                {
                    Color32 c = pixels[row + x];
                    int key = (c.r >> 4) << 8 | (c.g >> 4) << 4 | (c.b >> 4);
                    bins.TryGetValue(key, out int n);
                    bins[key] = n + 1;
                    total++;
                }
            }
            return (string.Join(", ", bins.OrderByDescending(b => b.Value).Take(4).Select(b =>
                $"#{((b.Key >> 8) & 15) * 17:X2}{((b.Key >> 4) & 15) * 17:X2}{(b.Key & 15) * 17:X2} {b.Value * 100f / Mathf.Max(1, total):0}%")));
        }

        private static string ColourName(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (s < 0.2f)
            {
                return (v > 0.8f ? "white" : v < 0.2f ? "black" : "grey");
            }
            return (h < 0.05f || h > 0.93f ? "red" : h < 0.11f ? "orange" : h < 0.19f ? "yellow" : h < 0.45f ? "green" : h < 0.7f ? "blue" : "purple");
        }

        private static Rect CloseUpArea(Rect shows, Vector2 screen)
        {
            Rect r = DrawingMarks.Grow(shows, CLOSE_UP_MARGIN);
            Vector2 grow = new Vector2(Mathf.Max(0f, CLOSE_UP_MIN - r.width), Mathf.Max(0f, CLOSE_UP_MIN * 0.66f - r.height)) * 0.5f;
            r = Rect.MinMaxRect(r.xMin - grow.x, r.yMin - grow.y, r.xMax + grow.x, r.yMax + grow.y);
            return (Rect.MinMaxRect(Mathf.Max(0f, r.xMin), Mathf.Max(0f, r.yMin), Mathf.Min(screen.x, r.xMax), Mathf.Min(screen.y, r.yMax)));
        }

        private static RectInt ToPixels(Rect points, float scale, Texture2D texture)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt(points.xMin * scale), 0, texture.width), y0 = Mathf.Clamp(Mathf.FloorToInt(points.yMin * scale), 0, texture.height);
            int x1 = Mathf.Clamp(Mathf.CeilToInt(points.xMax * scale), 0, texture.width), y1 = Mathf.Clamp(Mathf.CeilToInt(points.yMax * scale), 0, texture.height);
            return (new RectInt(x0, y0, x1 - x0, y1 - y0));
        }

        private static RectInt Grow(RectInt r, int x, int y, Texture2D texture)
        {
            int x0 = Mathf.Max(0, r.x - x), y0 = Mathf.Max(0, r.y - y);
            return (new RectInt(x0, y0, Mathf.Min(texture.width, r.xMax + x) - x0, Mathf.Min(texture.height, r.yMax + y) - y0));
        }

        private static ScreenReader.Line InPoints(ScreenReader.Line l, float scale)
        {
            return (new ScreenReader.Line { text = l.text, confidence = l.confidence, x = l.x / scale, y = l.y / scale, w = l.w / scale, h = l.h / scale });
        }

        private static void SaveCrop(Texture2D texture, RectInt r, string path)
        {
            if (r.width <= 0 || r.height <= 0)
            {
                return;
            }
            Texture2D crop = new Texture2D(r.width, r.height, TextureFormat.RGBA32, false);
            crop.SetPixels(texture.GetPixels(r.x, texture.height - r.yMax, r.width, r.height));
            File.WriteAllBytes(path, crop.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(crop);
        }

        /// <summary>Lower case letters and digits only: what the screen's text and Unity's names share once read</summary>
        private static string Key(string s)
        {
            return (new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()));
        }

        private static string Box(Rect r)
        {
            return (string.Format(CultureInfo.InvariantCulture, "{0:0},{1:0} - {2:0},{3:0}", r.xMin, r.yMin, r.xMax, r.yMax));
        }

        private static string Quote(string s)
        {
            return ("\"" + s.Replace("\"", "'") + "\"");
        }

        private static string Trim(string s, int max)
        {
            s = (s ?? "").Trim();
            return (s.Length <= max ? s : s.Substring(0, max - 3) + "...");
        }

        /// <summary>The summary as a file name: the chat reads it back from the name, without opening the note</summary>
        private static string Safe(string s)
        {
            string kept = new string(s.Select(c => char.IsLetterOrDigit(c) || " ,()._+-".IndexOf(c) >= 0 ? c : c == ':' ? ',' : ' ').ToArray());
            return (Trim(System.Text.RegularExpressions.Regex.Replace(kept, " +", " "), 60));
        }
    }
}
