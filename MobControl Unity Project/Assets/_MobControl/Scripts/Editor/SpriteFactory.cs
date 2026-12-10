using System.IO;
using UnityEditor;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Draws the few UI pictures the kit does not have, as PNGs imported as sprites: the tutorial hand, its press ring,
    /// and a rounded rectangle (9-sliced) for buttons and pills. Shapes are signed distances rendered with a soft
    /// edge and an outline, so they stay crisp at any size.
    /// </summary>
    public static class SpriteFactory
    {
        private const string FOLDER = "Assets/_MobControl/UI/";

        [MenuItem("Mob Control/Bake/UI sprites (hand, ring, rounded rect)")]
        public static void BakeAll()
        {
            // Hand.png is the game's own hand, redrawn clean from its footage with a fal.ai edit (2026-12-10): not generated
            Ring();
            RoundedRect();
            Bolt();
            Swish();
            Speaker(false);
            Speaker(true);
            AssetDatabase.Refresh();
            Import(FOLDER + "Hand.png", Vector4.zero);
            Import(FOLDER + "Ring.png", Vector4.zero);
            Import(FOLDER + "RoundedRect.png", new Vector4(28f, 28f, 28f, 28f));
            Import(FOLDER + "Bolt.png", Vector4.zero);
            Import(FOLDER + "Swish.png", Vector4.zero);
            Import(FOLDER + "SoundOn.png", Vector4.zero);
            Import(FOLDER + "SoundOff.png", Vector4.zero);
            Debug.Log("[Sprites] Hand, Ring, RoundedRect written");
        }

        private static void Import(string path, Vector4 border)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return;
            }
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spriteBorder = border;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            // the hand is a 512 picture (redrawn from the game's): kept whole, the generated pieces are small
            importer.maxTextureSize = path.EndsWith("Hand.png") ? 512 : 256;
            importer.textureCompression = path.EndsWith("Hand.png") ? TextureImporterCompression.Uncompressed : importer.textureCompression;
            importer.SaveAndReimport();
        }

        /// <summary>A cartoon pointing hand, seen from the back: palm, index up, three folded fingers, thumb.</summary>
        private static void Ring()
        {
            int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x / (float)size - 0.5f;
                    float py = y / (float)size - 0.5f;
                    float r = Mathf.Sqrt(px * px + py * py);
                    float ring = Mathf.Abs(r - 0.4f) - 0.06f;
                    float a = Mathf.Clamp01(-ring / 0.02f);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Save(texture, pixels, FOLDER + "Ring.png");
        }

        /// <summary>The HUD's speaker, in the game's UI style (Ugo, 2026-12-10: the thin one read poorly): a chunky white
        /// speaker with round corners and two thick sound arcs with round ends, or a white cross beside it when the
        /// sound is off; a navy outline and a navy drop shadow, as the gate digits. Distance fields, 4x4 supersampled.</summary>
        private static void Speaker(bool off)
        {
            const int size = 128;
            const int samples = 4;
            const float outline = 0.03f;
            Color navy = new Color(0.07f, 0.11f, 0.33f);
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            float edgeSoft = 1.2f / (size * samples);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color sum = Color.clear;
                    for (int sy = 0; sy < samples; sy++)
                    {
                        for (int sx = 0; sx < samples; sx++)
                        {
                            float u = (x + (sx + 0.5f) / samples) / size - 0.5f;
                            float v = (y + (sy + 0.5f) / samples) / size - 0.5f;
                            float d = SpeakerGlyph(u, v, off);
                            float shadowD = SpeakerGlyph(u, v + 0.03f, off);
                            float fill = Mathf.Clamp01(0.5f - d / edgeSoft);
                            float edge = Mathf.Clamp01(0.5f - (d - outline) / edgeSoft);
                            float shadow = Mathf.Clamp01(0.5f - (shadowD - outline) / edgeSoft) * 0.55f;
                            // a faint warm-to-cool shade at the bottom of the white, as the game's digits
                            float low = Mathf.Clamp(-v - 0.05f, 0f, 0.3f);
                            Color white = new Color(1f - 0.35f * low, 1f - 0.2f * low, 1f);
                            Color rgb = edge > 0.001f ? Color.Lerp(navy, white, fill) : navy;
                            rgb.a = Mathf.Max(edge, shadow);
                            sum += rgb;
                        }
                    }
                    pixels[y * size + x] = sum / (samples * samples);
                }
            }
            Save(texture, pixels, FOLDER + (off ? "SoundOff.png" : "SoundOn.png"));
        }

        /// <summary>Signed distance to the speaker glyph (negative inside), in the icon's -0.5..0.5 square.</summary>
        private static float SpeakerGlyph(float u, float v, bool off)
        {
            // the waves stand clear of the cone: at phone size (about 30 px) the outlines of the first wave and the cone
            // ran together, then the two waves' did (Ugo, 2026-12-10): thinner waves, further apart, a thinner outline
            const float scale = 0.9f;
            u = u * scale + 0.04f;
            v *= scale;
            float body = RoundBox(u + 0.25f, v, 0.075f, 0.1f, 0.035f);
            // the cone: a trapezoid widening to the right, its corners rounded by an inset
            const float x0 = -0.2f;
            const float x1 = 0.03f;
            const float h0 = 0.1f;
            const float h1 = 0.25f;
            const float round = 0.035f;
            float slope = (h1 - h0) / (x1 - x0);
            float h = h0 + (h1 - h0) * Mathf.Clamp01((u - x0) / (x1 - x0)) - round;
            float side = (Mathf.Abs(v) - h) / Mathf.Sqrt(1f + slope * slope);
            float cone = Mathf.Max(Mathf.Max(side, x0 + round - u), u - (x1 - round)) - round;
            float d = Mathf.Min(body, cone);
            if (off)
            {
                const float cx = 0.26f;
                const float arm = 0.1f;
                float cross = Mathf.Min(Segment(u, v, cx - arm, -arm, cx + arm, arm), Segment(u, v, cx - arm, arm, cx + arm, -arm)) - 0.045f;
                d = Mathf.Min(d, cross);
            }
            else
            {
                d = Mathf.Min(d, Arc(u, v, 0.08f, 0.12f, 0.034f, 0.8f));
                d = Mathf.Min(d, Arc(u, v, 0.08f, 0.31f, 0.034f, 0.8f));
            }
            return (d / scale);
        }

        private static float RoundBox(float u, float v, float halfX, float halfY, float radius)
        {
            float qx = Mathf.Abs(u) - halfX + radius;
            float qy = Mathf.Abs(v) - halfY + radius;
            float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude;
            return (outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius);
        }

        private static float Segment(float u, float v, float ax, float ay, float bx, float by)
        {
            Vector2 p = new Vector2(u - ax, v - ay);
            Vector2 ab = new Vector2(bx - ax, by - ay);
            float t = Mathf.Clamp01(Vector2.Dot(p, ab) / ab.sqrMagnitude);
            return ((p - ab * t).magnitude);
        }

        /// <summary>A sound arc round (cx, 0) opening to the right, half-angle limit in radians, round ends.</summary>
        private static float Arc(float u, float v, float cx, float radius, float thickness, float limit)
        {
            float angle = Mathf.Atan2(v, u - cx);
            if (Mathf.Abs(angle) < limit)
            {
                return (Mathf.Abs(new Vector2(u - cx, v).magnitude - radius) - thickness);
            }
            Vector2 end = new Vector2(cx + radius * Mathf.Cos(limit), radius * Mathf.Sin(limit));
            float cap = Mathf.Min(new Vector2(u - end.x, v - end.y).magnitude, new Vector2(u - end.x, v + end.y).magnitude);
            return (cap - thickness);
        }

        /// <summary>The tutorial finger's motion streak: thick and solid at its head (right), thinning and fading to its
        /// tail (left), soft edges, as the game's lime swish.</summary>
        private static void Swish()
        {
            int w = 128;
            int h = 32;
            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float v = Mathf.Abs((y + 0.5f) / h - 0.5f) * 2f;
                    // half-thickness grows toward the head, which is rounded
                    float half = Mathf.Lerp(0.15f, 0.9f, u * u);
                    float head = u > 0.9f ? Mathf.Sqrt(Mathf.Max(0f, 1f - ((u - 0.9f) / 0.1f) * ((u - 0.9f) / 0.1f))) : 1f;
                    float edge = Mathf.Clamp01((half * head - v) / 0.12f);
                    pixels[y * w + x] = new Color(1f, 1f, 1f, edge * Mathf.Clamp01(u * 1.4f));
                }
            }
            Save(texture, pixels, FOLDER + "Swish.png");
        }

        /// <summary>A white rounded square, sliced at its corners so it stretches to any button or pill.</summary>
        private static void RoundedRect()
        {
            int size = 64;
            float radius = 24f;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = Mathf.Abs(x + 0.5f - size * 0.5f) - (size * 0.5f - radius);
                    float qy = Mathf.Abs(y + 0.5f - size * 0.5f) - (size * 0.5f - radius);
                    float outside = Mathf.Sqrt(Mathf.Max(qx, 0f) * Mathf.Max(qx, 0f) + Mathf.Max(qy, 0f) * Mathf.Max(qy, 0f));
                    float d = outside + Mathf.Min(Mathf.Max(qx, qy), 0f) - radius;
                    float a = Mathf.Clamp01(0.5f - d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Save(texture, pixels, FOLDER + "RoundedRect.png");
        }

        private static Color Shade(float d, float shadowDistance, Color fill, Color line, float outline, float soft)
        {
            float inside = Mathf.Clamp01(-d / soft + 0.5f);
            float edge = Mathf.Clamp01((outline - d) / soft + 0.5f);
            float shadow = Mathf.Clamp01((outline - shadowDistance) / (soft * 3f)) * 0.35f;
            Color colour = Color.Lerp(line, fill, inside);
            float alpha = Mathf.Max(edge, shadow);
            if (edge < 0.01f)
            {
                colour = new Color(0f, 0f, 0f, 1f);
            }
            return (new Color(colour.r, colour.g, colour.b, alpha));
        }

        /// <summary>The meter's lightning bolt: a white zigzag polygon, soft edged.</summary>
        private static void Bolt()
        {
            int size = 64;
            Vector2[] shape =
            {
                new Vector2(0.62f, 0.95f), new Vector2(0.26f, 0.46f), new Vector2(0.48f, 0.46f),
                new Vector2(0.36f, 0.05f), new Vector2(0.76f, 0.58f), new Vector2(0.53f, 0.58f)
            };
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Vector2 p = new Vector2((x + 0.5f) / size, (y + 0.5f) / size);
                    float d = PolygonDistance(p, shape);
                    float a = Mathf.Clamp01(0.5f - d * size);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Save(texture, pixels, FOLDER + "Bolt.png");
        }

        /// <summary>Signed distance to a polygon: negative inside.</summary>
        private static float PolygonDistance(Vector2 p, Vector2[] v)
        {
            float d = float.MaxValue;
            bool inside = false;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
            {
                Vector2 e = v[j] - v[i];
                Vector2 w = p - v[i];
                Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
                d = Mathf.Min(d, b.sqrMagnitude);
                if ((v[i].y > p.y) != (v[j].y > p.y) && p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x)
                {
                    inside = !inside;
                }
            }
            float distance = Mathf.Sqrt(d);
            return (inside ? -distance : distance);
        }

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float k = Mathf.Sqrt(dx * dx + dy * dy);
            return ((k - 1f) * Mathf.Min(rx, ry));
        }

        private static float Capsule(float x, float y, float ax, float ay, float bx, float by, float radius)
        {
            float px = x - ax;
            float py = y - ay;
            float bax = bx - ax;
            float bay = by - ay;
            float h = Mathf.Clamp01((px * bax + py * bay) / (bax * bax + bay * bay));
            float dx = px - bax * h;
            float dy = py - bay * h;
            return (Mathf.Sqrt(dx * dx + dy * dy) - radius);
        }

        private static void Save(Texture2D texture, Color[] pixels, string path)
        {
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }
    }
}
