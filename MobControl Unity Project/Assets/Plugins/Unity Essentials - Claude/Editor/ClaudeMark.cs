using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Claude's mark as the dashboard draws it (src/components/Ask.tsx ClaudeMark): twelve rays around a centre, in
    /// Claude's orange. Turns slowly while Claude works, the dashboard's "working" state.
    /// </summary>
    public class ClaudeMark : VisualElement
    {
        public static readonly Color Orange = new Color32(0xd9, 0x77, 0x57, 0xff);
        private IVisualElementScheduledItem _spin;

        public ClaudeMark(float size = 16f)
        {
            style.width = size;
            style.height = size;
            style.flexShrink = 0;
            generateVisualContent -= Draw;
            generateVisualContent += Draw;
        }

        public bool Spinning
        {
            set
            {
                // ten steps a second, not sixty: each step repaints the window, and a whole editor window redrawn at 60 Hz
                // while Claude answers made the Scene view lag; at ten it still reads as turning
                // the angle comes from the clock and is set at once: a mark made again on each read (the tabs) showed 0
                // until its first step, so when reads came faster than 100 ms it never turned
                if (value && _spin == null)
                {
                    Turn();
                    _spin = schedule.Execute(Turn).Every(100);
                }
                if (!value && _spin != null)
                {
                    _spin.Pause();
                    _spin = null;
                    style.rotate = new Rotate(0);
                }
            }
        }

        private void Turn()
        {
            style.rotate = new Rotate(new Angle(Mathf.Floor(Time.realtimeSinceStartup * 10f) * 15f % 360f));
        }

        private static void Draw(MeshGenerationContext ctx)
        {
            Rect r = ctx.visualElement.contentRect;
            Vector2 c = r.center;
            float outer = Mathf.Min(r.width, r.height) * 0.5f, inner = outer * 0.22f;
            Painter2D p = ctx.painter2D;
            p.strokeColor = Orange;
            p.lineWidth = Mathf.Max(1.2f, outer * 0.2f);
            p.lineCap = LineCap.Round;
            for (int i = 0; i < 12; i++)
            {
                // alternate long and short rays, as the mark's hand-drawn look
                float a = i * Mathf.PI / 6f, len = i % 2 == 0 ? outer : outer * 0.78f;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                p.BeginPath();
                p.MoveTo(c + dir * inner);
                p.LineTo(c + dir * (len - p.lineWidth * 0.5f));
                p.Stroke();
            }
        }

        /// <summary>The same mark as a small texture, for the toolbar button and the window's tab; turned by <paramref name="degrees"/></summary>
        public static Texture2D Icon(int size = 32, float degrees = 0f)
        {
            float turn = degrees * Mathf.Deg2Rad;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            Color32[] px = new Color32[size * size];
            float half = size * 0.5f, outer = half - 1f, inner = outer * 0.22f, width = size * 0.07f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 v = new Vector2(x + 0.5f - half, y + 0.5f - half);
                    float best = float.MaxValue;
                    for (int i = 0; i < 12; i++)
                    {
                        float a = i * Mathf.PI / 6f + turn, len = i % 2 == 0 ? outer : outer * 0.78f;
                        Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                        float t = Mathf.Clamp(Vector2.Dot(v, dir), inner, len - width);
                        best = Mathf.Min(best, (v - dir * t).magnitude);
                    }
                    float alpha = Mathf.Clamp01(width - best + 0.5f); // one pixel of soft edge
                    px[y * size + x] = new Color(Orange.r, Orange.g, Orange.b, alpha);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return (tex);
        }
    }
}
