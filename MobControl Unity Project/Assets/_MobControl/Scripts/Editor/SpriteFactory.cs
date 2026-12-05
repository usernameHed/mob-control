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
            Hand();
            Ring();
            RoundedRect();
            Bolt();
            Swish();
            AssetDatabase.Refresh();
            Import(FOLDER + "Hand.png", Vector4.zero);
            Import(FOLDER + "Ring.png", Vector4.zero);
            Import(FOLDER + "RoundedRect.png", new Vector4(28f, 28f, 28f, 28f));
            Import(FOLDER + "Bolt.png", Vector4.zero);
            Import(FOLDER + "Swish.png", Vector4.zero);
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
            importer.maxTextureSize = 256;
            importer.SaveAndReimport();
        }

        /// <summary>A cartoon pointing hand, seen from the back: palm, index up, three folded fingers, thumb.</summary>
        private static void Hand()
        {
            int size = 256;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[size * size];
            Color fill = Color.white;
            Color line = new Color(0.16f, 0.13f, 0.22f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // 0..1 coordinates, y up
                    float px = x / (float)size;
                    float py = y / (float)size;
                    float d = HandDistance(px, py);
                    float shadow = HandDistance(px + 0.035f, py + 0.045f);
                    pixels[y * size + x] = Shade(d, shadow, fill, line, 0.028f, 0.012f);
                }
            }
            Save(texture, pixels, FOLDER + "Hand.png");
        }

        private static float HandDistance(float x, float y)
        {
            float d = Ellipse(x, y, 0.5f, 0.36f, 0.19f, 0.17f);                 // palm
            d = Mathf.Min(d, Capsule(x, y, 0.42f, 0.45f, 0.42f, 0.84f, 0.075f)); // index finger, pointing up
            d = Mathf.Min(d, Capsule(x, y, 0.56f, 0.44f, 0.60f, 0.56f, 0.07f));  // folded fingers
            d = Mathf.Min(d, Capsule(x, y, 0.65f, 0.40f, 0.68f, 0.50f, 0.065f));
            d = Mathf.Min(d, Capsule(x, y, 0.72f, 0.34f, 0.74f, 0.42f, 0.06f));
            d = Mathf.Min(d, Capsule(x, y, 0.34f, 0.40f, 0.26f, 0.50f, 0.07f));  // thumb
            d = Mathf.Min(d, Capsule(x, y, 0.5f, 0.22f, 0.5f, 0.14f, 0.13f));   // wrist
            return (d);
        }

        /// <summary>A soft white ring: the finger's press.</summary>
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
