using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// "Record an editor window": the editor windows the person can see (each dock area's open tab, and the floating
    /// windows), written for the capture app (Mac) or the recorder's PowerShell (Windows) while it waits for a click on
    /// one, kept fresh as they move. One line per window, "x y w h title" separated by tabs, the floating ones first and
    /// the smaller first (the one in front under the mouse): screen points from the main screen's top left on a Mac (as
    /// Unity's main window is given), pixels on Windows. Nothing runs once the window is chosen.
    /// </summary>
    internal static class EditorPanes
    {
        private const double EVERY = 0.3; // seconds between two looks (cheap: a list of a few dozen windows)
        private static readonly FieldInfo ParentField = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);

        private static string s_file;
        private static Func<bool> s_while;
        private static double s_next;
        private static string s_written;

        /// <summary>Writes the list now and again while `keepWhile` is true</summary>
        public static void Begin(string file, Func<bool> keepWhile)
        {
            s_file = file;
            s_while = keepWhile;
            s_written = null;
            Write();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        public static void End()
        {
            EditorApplication.update -= Tick;
            s_file = null;
            s_while = null;
        }

        private static void Tick()
        {
            if (s_file == null || s_while == null || !s_while())
            {
                End();
                return;
            }
            if (EditorApplication.timeSinceStartup < s_next)
            {
                return;
            }
            Write();
        }

        private static void Write()
        {
            s_next = EditorApplication.timeSinceStartup + EVERY;
            float scale = WindowsShell.IsWindows ? EditorGUIUtility.pixelsPerPoint : 1f;
            StringBuilder text = new StringBuilder();
            foreach (EditorWindow w in Visible())
            {
                Rect r = w.position;
                string title = (w.titleContent?.text ?? w.GetType().Name).Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
                text.Append(Mathf.RoundToInt(r.x * scale)).Append('\t').Append(Mathf.RoundToInt(r.y * scale)).Append('\t')
                    .Append(Mathf.RoundToInt(r.width * scale)).Append('\t').Append(Mathf.RoundToInt(r.height * scale)).Append('\t')
                    .Append(title).Append('\n');
            }
            string list = text.ToString();
            if (list == s_written)
            {
                return;
            }
            try
            {
                // whole or not at all: the reader never sees half a list
                string part = s_file + ".part";
                File.WriteAllText(part, list, new UTF8Encoding(false));
                if (File.Exists(s_file))
                {
                    File.Delete(s_file);
                }
                File.Move(part, s_file);
                s_written = list;
            }
            catch (Exception)
            {
                // read at that moment: written again on the next look
            }
        }

        /// <summary>The windows shown: the open tab of each dock area (its view is that window), the floating ones; when
        /// Unity's inside is not readable, the focused and the undocked ones</summary>
        private static IEnumerable<EditorWindow> Visible()
        {
            List<EditorWindow> shown = new List<EditorWindow>();
            foreach (EditorWindow w in Resources.FindObjectsOfTypeAll<EditorWindow>())
            {
                if (w == null || w.position.width < 40 || w.position.height < 40 || !Shown(w))
                {
                    continue;
                }
                shown.Add(w);
            }
            return (shown.OrderBy(w => w.docked ? 1 : 0).ThenBy(w => w.position.width * w.position.height));
        }

        private static bool Shown(EditorWindow w)
        {
            try
            {
                object parent = ParentField?.GetValue(w);
                if (parent == null)
                {
                    return (false); // not on screen (closed, or a hidden utility)
                }
                PropertyInfo view = parent.GetType().GetProperty("actualView", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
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
