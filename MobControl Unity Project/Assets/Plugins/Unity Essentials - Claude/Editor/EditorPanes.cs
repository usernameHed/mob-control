using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// "Record an editor window": the editor windows the person can see (each dock area's open tab, and the floating
    /// windows) and every dock area's tab headers, written for the capture app (Mac) or the recorder's PowerShell (Windows)
    /// while it waits for a click, kept fresh as they move. One line per entry, tab separated:
    /// "kind x y w h tx ty tw th id title": kind "pane" (a window shown at x y w h) or "tab" (a tab header at tx ty tw th,
    /// its window to be shown at x y w h, the dock area's place); the tabs first, then the floating windows, the smaller
    /// first (the one in front under the mouse). Screen points from the main screen's top left on a Mac (as Unity's main
    /// window is given), pixels on Windows. A tab clicked comes back as its id in "&lt;clip&gt;.picked": that window is brought to
    /// the front and, once drawn, its place written in "&lt;clip&gt;.area" ("x y w h"). Nothing runs once filming starts.
    /// </summary>
    internal static class EditorPanes
    {
        private const double EVERY = 0.3; // seconds between two looks (cheap: a list of a few dozen windows)
        private const float TAB_HEIGHT = 24f; // DockArea.kTabHeight, when its tab area is not readable
        private const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly FieldInfo ParentField = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);

        private static string s_file;
        private static Func<bool> s_while;
        private static double s_next;
        private static string s_written;
        private static readonly Dictionary<string, EditorWindow> s_ids = new Dictionary<string, EditorWindow>();
        private static EditorWindow s_showing; // a tab picked: brought to the front, its place written once drawn
        private static int s_waitFrames;
        private static double s_showAt;

        /// <summary>Writes the list now and again while `keepWhile` is true</summary>
        public static void Begin(string file, Func<bool> keepWhile)
        {
            s_file = file;
            s_while = keepWhile;
            s_written = null;
            s_showing = null;
            Write();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void End()
        {
            EditorApplication.update -= Tick;
            s_file = null;
            s_while = null;
            s_showing = null;
            s_ids.Clear();
        }

        private static string Base { get { return (s_file.Substring(0, s_file.Length - ".panes".Length)); } }

        private static void Tick()
        {
            if (s_file == null || s_while == null || !s_while())
            {
                End();
                return;
            }
            string picked = Base + ".picked";
            if (s_showing == null && File.Exists(picked))
            {
                Show(picked);
            }
            if (s_showing != null)
            {
                // two editor updates and a tenth of a second: the dock area has drawn the tab brought forward
                if (--s_waitFrames <= 0 && EditorApplication.timeSinceStartup >= s_showAt)
                {
                    WriteAtomic(Base + ".area", Place(s_showing));
                    s_showing = null;
                }
                return;
            }
            if (EditorApplication.timeSinceStartup >= s_next)
            {
                Write();
            }
        }

        /// <summary>The tab's window brought to the front of its dock area</summary>
        private static void Show(string picked)
        {
            string id;
            try
            {
                id = File.ReadAllText(picked).Trim();
                File.Delete(picked);
            }
            catch (Exception)
            {
                return; // still being written: the next update
            }
            if (!s_ids.TryGetValue(id, out EditorWindow w) || w == null)
            {
                return; // closed meanwhile: the app records the place it had
            }
            try
            {
                w.Focus(); // a docked window's tab comes to the front
                w.Repaint();
            }
            catch (Exception)
            {
            }
            s_showing = w;
            s_waitFrames = 2;
            s_showAt = EditorApplication.timeSinceStartup + 0.1;
        }

        private static string Place(EditorWindow w)
        {
            Rect r = w.position;
            float scale = Scale;
            return (Int(r.x * scale) + " " + Int(r.y * scale) + " " + Int(r.width * scale) + " " + Int(r.height * scale));
        }

        private static float Scale { get { return (WindowsShell.IsWindows ? EditorGUIUtility.pixelsPerPoint : 1f); } }

        private static string Int(float v)
        {
            return (Mathf.RoundToInt(v).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        private struct Entry
        {
            public bool Tab;
            public Rect Rect;
            public Rect Header;
            public EditorWindow Window;
            public bool Floating;
        }

        private static void Write()
        {
            s_next = EditorApplication.timeSinceStartup + EVERY;
            float scale = Scale;
            List<Entry> entries = Entries();
            s_ids.Clear();
            StringBuilder text = new StringBuilder();
            foreach (Entry e in entries.OrderBy(e => e.Tab ? 0 : 1).ThenBy(e => e.Floating ? 0 : 1).ThenBy(e => e.Rect.width * e.Rect.height))
            {
                string id = RuntimeHelpers.GetHashCode(e.Window).ToString(System.Globalization.CultureInfo.InvariantCulture);
                s_ids[id] = e.Window;
                string title = (e.Window.titleContent?.text ?? e.Window.GetType().Name).Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
                text.Append(e.Tab ? "tab" : "pane");
                foreach (float v in new[] { e.Rect.x, e.Rect.y, e.Rect.width, e.Rect.height, e.Header.x, e.Header.y, e.Header.width, e.Header.height })
                {
                    text.Append('\t').Append(Int(v * scale));
                }
                text.Append('\t').Append(id).Append('\t').Append(title).Append('\n');
            }
            string list = text.ToString();
            if (list != s_written && WriteAtomic(s_file, list))
            {
                s_written = list;
            }
        }

        /// <summary>Whole or not at all: the reader never sees half a file</summary>
        private static bool WriteAtomic(string file, string text)
        {
            try
            {
                string part = file + ".part";
                File.WriteAllText(part, text, new UTF8Encoding(false));
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
                File.Move(part, file);
                return (true);
            }
            catch (Exception)
            {
                return (false); // read at that moment: written again on the next look
            }
        }

        /// <summary>Each dock area: its shown window and all its tab headers; the other windows shown (floating ones, or
        /// all of them when Unity's inside is not readable)</summary>
        private static List<Entry> Entries()
        {
            List<Entry> entries = new List<Entry>();
            HashSet<object> areas = new HashSet<object>();
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (w == null)
                {
                    continue;
                }
                object parent = null;
                try
                {
                    parent = ParentField?.GetValue(w);
                }
                catch (Exception)
                {
                }
                if (parent != null && areas.Contains(parent))
                {
                    continue;
                }
                if (parent != null && DockArea(parent, entries))
                {
                    areas.Add(parent);
                    continue;
                }
                if (w.position.width >= 40 && w.position.height >= 40 && Shown(w, parent))
                {
                    entries.Add(new Entry { Rect = w.position, Window = w, Floating = !w.docked });
                }
            }
            return (entries);
        }

        /// <summary>A dock area's shown window and its tabs; false when `parent` is not one (or not readable)</summary>
        private static bool DockArea(object parent, List<Entry> entries)
        {
            try
            {
                Type type = parent.GetType();
                if (!(type.GetField("m_Panes", ALL)?.GetValue(parent) is List<EditorWindow> list) || list.Count == 0)
                {
                    return (false);
                }
                int selected = Mathf.Clamp(type.GetField("m_Selected", ALL)?.GetValue(parent) is int i ? i : 0, 0, list.Count - 1);
                EditorWindow shown = list[selected];
                if (shown == null || shown.position.width < 40 || shown.position.height < 40)
                {
                    return (true); // a dock area off screen: nothing to offer
                }
                Rect content = shown.position;
                bool floating = !shown.docked;
                entries.Add(new Entry { Rect = content, Window = shown, Floating = floating });
                Rect[] headers = Headers(parent, type, list, content);
                for (int k = 0; k < list.Count; k++)
                {
                    if (list[k] != null && headers[k].width > 0)
                    {
                        entries.Add(new Entry { Tab = true, Rect = content, Header = headers[k], Window = list[k], Floating = floating });
                    }
                }
                return (true);
            }
            catch (Exception)
            {
                return (false);
            }
        }

        /// <summary>The tab headers on the screen, from the dock area's own layout (its tab area, each tab's x and width);
        /// estimated from the titles when Unity's inside changed</summary>
        private static Rect[] Headers(object parent, Type type, List<EditorWindow> list, Rect content)
        {
            Rect[] headers = new Rect[list.Count];
            try
            {
                Rect view = (Rect)type.GetProperty("screenPosition", ALL).GetValue(parent);
                Rect area = (Rect)type.GetField("m_TabAreaRect", ALL).GetValue(parent);
                float scroll = type.GetField("m_ScrollOffset", ALL)?.GetValue(parent) is float f ? f : 0f;
                MethodInfo xOf = type.GetMethod("CalculateTabXPosition", ALL, null, new[] { typeof(int) }, null);
                MethodInfo widthOf = type.GetMethod("GetTabWidth", ALL, null, new[] { typeof(GUIStyle), typeof(int) }, null);
                GUIStyle style = type.GetNestedType("Styles", ALL)?.GetField("dragTab", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(null) as GUIStyle;
                if (xOf != null && widthOf != null && style != null && area.height > 0)
                {
                    for (int k = 0; k < list.Count; k++)
                    {
                        float x = (float)xOf.Invoke(parent, new object[] { k }) - scroll;
                        float w = (float)widthOf.Invoke(parent, new object[] { style, k });
                        // a tab scrolled out of the strip is not offered (it cannot be clicked there either)
                        if (x + w > area.xMin && x < area.xMax)
                        {
                            float left = Mathf.Max(x, area.xMin), right = Mathf.Min(x + w, area.xMax);
                            headers[k] = new Rect(view.x + left, view.y + area.y, right - left, Mathf.Min(area.height, TAB_HEIGHT));
                        }
                    }
                    return (headers);
                }
            }
            catch (Exception)
            {
                // estimated below
            }
            float at = content.x + 2;
            for (int k = 0; k < list.Count; k++)
            {
                string title = list[k] != null ? list[k].titleContent?.text ?? "" : "";
                float w = 36 + 7.5f * title.Length; // an icon, the title, the margins
                headers[k] = new Rect(at, content.y - TAB_HEIGHT, w, TAB_HEIGHT - 2);
                at += w;
            }
            return (headers);
        }

        private static bool Shown(EditorWindow w, object parent)
        {
            try
            {
                if (parent == null)
                {
                    return (false); // not on screen (closed, or a hidden utility)
                }
                PropertyInfo view = parent.GetType().GetProperty("actualView", ALL);
                if (view != null)
                {
                    return (ReferenceEquals(view.GetValue(parent), w));
                }
            }
            catch (Exception)
            {
                // Unity's inside changed: the plain guess below
            }
            return (w.hasFocus || !w.docked);
        }
    }
}
