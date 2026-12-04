using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The strokes of a drawing read as marks, each with the part of the screen it shows: a loop shows what is inside it,
    /// an arrow what is at its tip, a line under words those words, a dot or a cross what is under it. A short stroke at a
    /// line's end is its arrowhead, not a mark of its own. Pure geometry in screen points, so it is tested without a screen.
    /// </summary>
    internal static class DrawingMarks
    {
        public enum Kind
        {
            LOOP = 0,
            ARROW = 1,
            UNDERLINE = 2,
            DOT = 3,
            STROKE = 4,
        }

        public class Stroke
        {
            public Color Color;
            public List<Vector2> Points = new List<Vector2>(); // screen points, top-left origin
        }

        public class Mark
        {
            public Kind Kind;
            public string Shape;   // as a person would say it: "a circle", "a star", "an arrow pointing down-left"
            public Color Color;
            public Rect Drawn;     // the strokes' own bounds
            public Rect Shows;     // the part of the screen it points at
            public Vector2 Focus;  // the single point it shows best (a loop's centre, an arrow's tip)
        }

        private const float DOT_SIZE = 14f;       // smaller than this: a click, not a shape
        private const float ARROW_REACH = 40f;    // an arrow shows what lies this far past its tip
        private const int RESAMPLED = 64;

        public static List<Mark> Read(List<Stroke> strokes)
        {
            List<Stroke> usable = strokes.Where(s => s.Points.Count > 0).ToList();
            List<Mark> marks = new List<Mark>();
            HashSet<Stroke> heads = new HashSet<Stroke>();
            foreach (Stroke line in usable.Where(IsStraight))
            {
                foreach (Stroke other in usable)
                {
                    if (other != line && !heads.Contains(other) && IsHeadOf(other, line, out bool atStart))
                    {
                        heads.Add(other);
                        if (atStart)
                        {
                            line.Points.Reverse(); // the head marks the tip, wherever the line was started
                        }
                    }
                }
            }
            foreach (Stroke stroke in usable)
            {
                if (!heads.Contains(stroke))
                {
                    marks.Add(Classify(stroke, usable.Any(h => heads.Contains(h) && IsHeadOf(h, stroke, out _))));
                }
            }
            return (marks);
        }

        private static Mark Classify(Stroke stroke, bool hasHead)
        {
            Rect drawn = Bounds(stroke.Points);
            float size = Mathf.Max(drawn.width, drawn.height);
            Mark mark = new Mark { Color = stroke.Color, Drawn = drawn, Focus = drawn.center };
            if (size < DOT_SIZE)
            {
                mark.Kind = Kind.DOT;
                mark.Shape = "a dot";
                mark.Shows = Around(drawn.center, 30f);
                return (mark);
            }
            Vector2 first = stroke.Points[0], last = stroke.Points[stroke.Points.Count - 1];
            if (IsStraight(stroke))
            {
                Vector2 direction = (last - first).normalized;
                bool flat = Mathf.Abs(direction.y) < 0.2f;
                if (flat && !hasHead)
                {
                    // a line under words: the words just above it
                    mark.Kind = Kind.UNDERLINE;
                    mark.Shape = "a line under something";
                    mark.Shows = Rect.MinMaxRect(drawn.xMin, drawn.yMin - 26f, drawn.xMax, drawn.yMax + 2f);
                    mark.Focus = new Vector2(drawn.center.x, drawn.yMin - 10f);
                    return (mark);
                }
                mark.Kind = Kind.ARROW;
                mark.Shape = $"an arrow pointing {Direction(direction)}";
                mark.Focus = last + direction * ARROW_REACH * 0.5f;
                mark.Shows = Around(last + direction * ARROW_REACH * 0.5f, ARROW_REACH);
                return (mark);
            }
            if (IsClosed(stroke, size))
            {
                mark.Kind = Kind.LOOP;
                mark.Shape = LoopName(stroke, drawn);
                mark.Shows = drawn;
                return (mark);
            }
            mark.Kind = Kind.STROKE;
            mark.Shape = "a free stroke";
            mark.Shows = Grow(drawn, 16f);
            return (mark);
        }

        /// <summary>A star has many sharp turns; a rectangle hugs its own bounds; any other loop is called a circle (a flat
        /// oval around a row turns sharply at its ends, but it is no rectangle)</summary>
        private static string LoopName(Stroke stroke, Rect drawn)
        {
            if (Corners(stroke) >= 8)
            {
                return ("a star");
            }
            float margin = Mathf.Max(drawn.width, drawn.height) * 0.1f;
            int nearEdge = stroke.Points.Count(p => Mathf.Min(Mathf.Min(p.x - drawn.xMin, drawn.xMax - p.x), Mathf.Min(p.y - drawn.yMin, drawn.yMax - p.y)) < margin);
            return (nearEdge > stroke.Points.Count * 0.9f && drawn.width > DOT_SIZE * 3f && drawn.height > DOT_SIZE * 3f ? "a rectangle" : "a circle");
        }

        public static bool IsStraight(Stroke stroke)
        {
            List<Vector2> p = stroke.Points;
            Vector2 a = p[0], b = p[p.Count - 1];
            float chord = Vector2.Distance(a, b);
            if (chord < DOT_SIZE * 2f)
            {
                return (false);
            }
            float worst = p.Max(q => DistanceToSegment(q, a, b));
            return (worst < chord * 0.12f && Length(p) < chord * 1.25f);
        }

        /// <summary>A stroke much shorter than the line, drawn at one of its ends: an arrowhead</summary>
        private static bool IsHeadOf(Stroke head, Stroke line, out bool atStart)
        {
            atStart = false;
            if (!IsStraight(line))
            {
                return (false);
            }
            Vector2 a = line.Points[0], b = line.Points[line.Points.Count - 1];
            float length = Vector2.Distance(a, b);
            Rect box = Bounds(head.Points);
            if (Mathf.Max(box.width, box.height) > length * 0.6f)
            {
                return (false);
            }
            float reach = length * 0.25f + 12f;
            float toStart = Vector2.Distance(box.center, a), toEnd = Vector2.Distance(box.center, b);
            atStart = toStart < toEnd;
            return (Mathf.Min(toStart, toEnd) < reach);
        }

        private static bool IsClosed(Stroke stroke, float size)
        {
            List<Vector2> p = stroke.Points;
            if (Vector2.Distance(p[0], p[p.Count - 1]) < size * 0.3f)
            {
                return (true);
            }
            // drawn past its start (the usual hand-drawn circle): its end comes back near some early point
            int early = Mathf.Max(1, p.Count / 5);
            for (int i = 0; i < early; i++)
            {
                if (Vector2.Distance(p[i], p[p.Count - 1]) < size * 0.15f || Vector2.Distance(p[p.Count - 1 - i], p[0]) < size * 0.15f)
                {
                    return (true);
                }
            }
            return (false);
        }

        /// <summary>Sharp turns along the loop, on an evenly resampled copy so a slow hand does not count double</summary>
        private static int Corners(Stroke stroke)
        {
            List<Vector2> p = Resample(stroke.Points, RESAMPLED);
            int n = p.Count, span = 3, corners = 0;
            float[] turn = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 before = p[i] - p[(i - span + n) % n], after = p[(i + span) % n] - p[i];
                turn[i] = before.sqrMagnitude > 0f && after.sqrMagnitude > 0f ? Vector2.Angle(before, after) : 0f;
            }
            for (int i = 0; i < n; i++)
            {
                bool peak = turn[i] > 55f && turn[i] >= turn[(i - 1 + n) % n] && turn[i] > turn[(i + 1) % n];
                corners += peak ? 1 : 0;
            }
            return (corners);
        }

        private static List<Vector2> Resample(List<Vector2> points, int count)
        {
            float step = Length(points) / count;
            List<Vector2> result = new List<Vector2> { points[0] };
            float carried = 0f;
            for (int i = 1; i < points.Count && step > 0f; i++)
            {
                Vector2 from = points[i - 1], to = points[i];
                float segment = Vector2.Distance(from, to);
                while (carried + segment >= step && result.Count < count)
                {
                    float t = (step - carried) / segment;
                    from = Vector2.Lerp(from, to, t);
                    result.Add(from);
                    segment = Vector2.Distance(from, to);
                    carried = 0f;
                }
                carried += segment;
            }
            return (result);
        }

        private static string Direction(Vector2 d)
        {
            string vertical = d.y > 0.38f ? "down" : d.y < -0.38f ? "up" : "";
            string horizontal = d.x > 0.38f ? "right" : d.x < -0.38f ? "left" : "";
            return (vertical.Length > 0 && horizontal.Length > 0 ? vertical + "-" + horizontal : vertical + horizontal);
        }

        public static Rect Bounds(List<Vector2> points)
        {
            Vector2 min = points[0], max = points[0];
            foreach (Vector2 q in points)
            {
                min = Vector2.Min(min, q);
                max = Vector2.Max(max, q);
            }
            return (Rect.MinMaxRect(min.x, min.y, max.x, max.y));
        }

        private static float Length(List<Vector2> points)
        {
            float length = 0f;
            for (int i = 1; i < points.Count; i++)
            {
                length += Vector2.Distance(points[i - 1], points[i]);
            }
            return (length);
        }

        private static float DistanceToSegment(Vector2 q, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
            return (Vector2.Distance(q, a + ab * t));
        }

        private static Rect Around(Vector2 centre, float half)
        {
            return (new Rect(centre.x - half, centre.y - half, half * 2f, half * 2f));
        }

        public static Rect Grow(Rect r, float by)
        {
            return (Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by));
        }
    }
}
