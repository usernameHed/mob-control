using System.IO;
using UnityEditor;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Draws the scenery's few textures, which the kit does not have: tileable sand with soft dune streaks, tileable
    /// water with light ripples, and a soft round shadow. Everything is sums of sines with whole-number frequencies
    /// across the tile, so the pictures tile with no seam; small files (256 px, PNG) for the 5 MB budget.
    /// </summary>
    public static class TextureFactory
    {
        public const string FOLDER = "Assets/_MobControl/Art/Textures/";

        private static readonly Color SAND = new Color(0.99f, 0.82f, 0.45f);
        private static readonly Color SAND_SHADE = new Color(0.93f, 0.68f, 0.33f);
        private static readonly Color SAND_RIDGE = new Color(1f, 0.90f, 0.60f);
        private static readonly Color WATER = new Color(0.68f, 0.92f, 0.88f);
        private static readonly Color WATER_LIGHT = new Color(0.88f, 1f, 0.98f);

        [MenuItem("Mob Control/Bake/Scenery textures (sand, water, shadow)")]
        public static void BakeAll()
        {
            Directory.CreateDirectory(FOLDER);
            Sand();
            Water();
            SoftShadow();
            CannonGold();
            TowerGame();
            GatePad();
            SoftRect();
            BeachShade();
            Stone();
            ChargeRing();
            AssetDatabase.Refresh();
            Import(FOLDER + "Sand.png", TextureWrapMode.Repeat, true);
            Import(FOLDER + "Water.png", TextureWrapMode.Repeat, true);
            Import(FOLDER + "SoftShadow.png", TextureWrapMode.Clamp, false);
            Import(FOLDER + "Cannon_Gold.png", TextureWrapMode.Clamp, true);
            Import(FOLDER + "GatePad.png", TextureWrapMode.Clamp, false);
            Import(FOLDER + "Tower_Game.png", TextureWrapMode.Clamp, true);
            TextureImporter tower = AssetImporter.GetAtPath(FOLDER + "Tower_Game.png") as TextureImporter;
            if (tower != null)
            {
                tower.maxTextureSize = 512;
                tower.SaveAndReimport();
            }
            Import(FOLDER + "SoftRect.png", TextureWrapMode.Clamp, false);
            Import(FOLDER + "BeachShade.png", TextureWrapMode.Clamp, false);
            Import(FOLDER + "Stone.png", TextureWrapMode.Repeat, true);
            Import(FOLDER + "ChargeRing.png", TextureWrapMode.Clamp, false);
            TextureImporter gold = AssetImporter.GetAtPath(FOLDER + "Cannon_Gold.png") as TextureImporter;
            if (gold != null)
            {
                gold.maxTextureSize = 512;
                gold.SaveAndReimport();
            }
            Debug.Log("[Textures] Sand, Water, SoftShadow written");
        }

        private static void Import(string path, TextureWrapMode wrap, bool mipmaps)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return;
            }
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = wrap;
            importer.mipmapEnabled = mipmaps;
            importer.alphaIsTransparency = !mipmaps;
            importer.maxTextureSize = 256;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        /// <summary>The shader smoothstep: 0 below edge0, 1 above edge1. Unity's Mathf.SmoothStep(from, to, t) is not this:
        /// it eases from `from` to `to`, so a fade written with it never reaches 0 (the decals were hard boxes).</summary>
        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return (t * t * (3f - 2f * t));
        }

        /// <summary>Tileable noise: sines along a few whole-number directions, in -1..1.</summary>
        private static float Noise(float u, float v, int seed)
        {
            float n = 0f;
            n += Mathf.Sin((u * 2f + v * 1f) * 6.2832f + seed * 1.3f);
            n += 0.7f * Mathf.Sin((u * -1f + v * 3f) * 6.2832f + seed * 2.1f);
            n += 0.5f * Mathf.Sin((u * 3f + v * -2f) * 6.2832f + seed * 0.7f);
            n += 0.35f * Mathf.Sin((u * 5f + v * 4f) * 6.2832f + seed * 3.9f);
            return (n / 2.55f);
        }

        /// <summary>Warm sand: broad soft shading and thin lighter dune ridges, as the game's beach.</summary>
        private static void Sand()
        {
            int size = 256;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    // dunes run across the lane: the noise is stretched along u, so the streaks are long and soft
                    // whole-number frequencies only, so the picture tiles with no seam
                    float broad = Noise(u, v, 1);
                    float fine = Noise(u * 2f, v, 5);
                    // wind ripples as in the game: a darker trough just below each bright crest, in long wavy bands
                    float wave = Mathf.Sin((v * 3f + fine * 0.22f + broad * 0.35f) * 6.2832f);
                    // soft wide dunes: a gentle gradient up to each crest, a quicker fall behind it
                    float trough = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(-wave * 0.9f));
                    float crest = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(wave * 1.2f - 0.35f));
                    Color colour = Color.Lerp(SAND, SAND_SHADE, Mathf.Clamp01(0.15f - broad * 0.2f + trough * 0.42f));
                    colour = Color.Lerp(colour, SAND_RIDGE, crest * 0.4f);
                    colour.a = 1f;
                    pixels[y * size + x] = colour;
                }
            }
            Save(size, pixels, FOLDER + "Sand.png");
        }

        /// <summary>Turquoise water with soft light ripples.</summary>
        private static void Water()
        {
            int size = 256;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float broad = Noise(u, v, 11);
                    float fine = Noise(u * 3f, v * 2f, 17);
                    float ripple = Mathf.Clamp01(1f - Mathf.Abs(fine + broad * 0.6f) * 4f);
                    ripple = ripple * ripple;
                    Color colour = Color.Lerp(WATER, WATER_LIGHT, ripple * 0.7f + Mathf.Clamp01(broad) * 0.15f);
                    colour.a = 1f;
                    pixels[y * size + x] = colour;
                }
            }
            Save(size, pixels, FOLDER + "Water.png");
        }

        /// <summary>A soft dark disc, white with alpha: the contact shadow under the cannon, tower, rocks and trunks.</summary>
        private static void SoftShadow()
        {
            int size = 128;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float a = 1f - Smooth(0.45f, 1f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Save(size, pixels, FOLDER + "SoftShadow.png");
        }

        /// <summary>The ring on the sand under the charged cannon, as the game's: a thin saturated gold ring with a soft
        /// paler fill inside it, fading to nothing at the centre (the cannon's own shadow sits there).</summary>
        private static void ChargeRing()
        {
            int size = 128;
            Color ring = new Color(1f, 0.76f, 0.05f);
            Color fill = new Color(1f, 0.95f, 0.6f);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size - 0.5f;
                    float dy = (y + 0.5f) / size - 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy) * 2f;
                    float onRing = 1f - Smooth(0.025f, 0.075f, Mathf.Abs(r - 0.84f));
                    float inside = (1f - Smooth(0.55f, 0.84f, r)) * 0.55f;
                    Color colour = Color.Lerp(fill, ring, onRing);
                    colour.a = Mathf.Max(inside, onRing);
                    pixels[y * size + x] = colour;
                }
            }
            Save(size, pixels, FOLDER + "ChargeRing.png");
        }

        /// <summary>
        /// The cannon as it looks charged in the game: every coloured pixel of its blue texture turned gold (hue moved,
        /// a little brighter), the black tyres and greys kept. Read from the PNG file itself, so the import settings
        /// of the blue texture do not matter.
        /// </summary>
        private static void CannonGold()
        {
            string source = FOLDER + "Cannon_Diffuse.png";
            if (!File.Exists(source))
            {
                return;
            }
            Texture2D blue = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            blue.LoadImage(File.ReadAllBytes(source));
            Color[] pixels = blue.GetPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                float h;
                float s;
                float v;
                Color.RGBToHSV(c, out h, out s, out v);
                // the tyres are near black with a blue cast: dark pixels stay as they are
                if (s > 0.25f && v > 0.35f)
                {
                    // blue (0.55-0.65) to the game's orange gold; the lighter the pixel, the more yellow
                    float hue = Mathf.Lerp(0.085f, 0.125f, v);
                    Color gold = Color.HSVToRGB(hue, Mathf.Clamp01(s * 1.05f), Mathf.Clamp01(v * 1.05f + 0.03f));
                    gold.a = c.a;
                    // the game's charged cannon keeps a white band: the light strip of the texture (the band's
                    // texels, x 294-406 and below row 288 of 512 from the top) goes cream instead of gold
                    int px = i % blue.width * 512 / blue.width;
                    int py = 511 - i / blue.width * 512 / blue.height;
                    if (px >= 294 && px <= 406 && py >= 288 && c.r > 0.14f)
                    {
                        gold = Color.Lerp(gold, new Color(1f, 0.98f, 0.925f, c.a), 0.8f);
                    }
                    pixels[i] = gold;
                }
            }
            int size = blue.width;
            Object.DestroyImmediate(blue);
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(FOLDER + "Cannon_Gold.png", texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        /// <summary>
        /// The tower as the game paints it: the kit's tower is all red; the game's is a pale pinkish grey with red
        /// trims. Large red areas are moved toward that grey, the darks and greys kept.
        /// </summary>
        private static void TowerGame()
        {
            string source = FOLDER + "Tower_Diffuse.png";
            if (!File.Exists(source))
            {
                return;
            }
            Texture2D red = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            red.LoadImage(File.ReadAllBytes(source));
            Color[] pixels = red.GetPixels();
            Color body = new Color(0.86f, 0.80f, 0.82f);
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pixels[i];
                float h;
                float s;
                float v;
                Color.RGBToHSV(c, out h, out s, out v);
                bool isRed = (h < 0.05f || h > 0.94f) && s > 0.45f && v > 0.5f;
                if (isRed)
                {
                    Color grey = body * Mathf.Lerp(0.85f, 1.05f, v);
                    grey.a = c.a;
                    pixels[i] = Color.Lerp(c, grey, 0.72f);
                }
            }
            int size = red.width;
            Object.DestroyImmediate(red);
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(FOLDER + "Tower_Game.png", texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        /// <summary>
        /// The gate pad as in the game: a navy frame with its two back corners cut, a glowing blue panel lighter
        /// toward the front, a thin pale inner edge. Drawn on one flat quad; the HUD prints the value over it.
        /// </summary>
        private static void GatePad()
        {
            int w = 256;
            int h = 96;
            Color navy = new Color(0.07f, 0.16f, 0.44f, 1f);
            Color edge = new Color(0.80f, 0.95f, 1f, 1f);
            Color back = new Color(0.10f, 0.58f, 1f, 1f);   // the game's panel measures #3cafff mid, #6bc3f0 lit
            Color front = new Color(0.30f, 0.78f, 1f, 1f);
            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float v = (y + 0.5f) / h;
                    // the frame: a rounded rectangle, its back corners cut on a slant (v 1 is the far edge)
                    float dx = Mathf.Max(0f, Mathf.Abs(u - 0.5f) - 0.5f + 0.03f);
                    float dy = Mathf.Max(0f, Mathf.Abs(v - 0.5f) - 0.5f + 0.06f);
                    float outside = Mathf.Sqrt(dx * dx + dy * dy) - 0.02f;
                    float corner = (Mathf.Abs(u - 0.5f) * 0.375f + v) - 1.10f;
                    outside = Mathf.Max(outside, corner);
                    float alpha = Mathf.Clamp01(0.5f - outside * w * 0.5f);
                    // the panel inside the frame
                    float px = Mathf.Abs(u - 0.5f) - (0.5f - 0.045f);
                    float py = Mathf.Abs(v - 0.5f) - (0.5f - 0.16f);
                    float inner = Mathf.Max(px * (w / (float)h), py);
                    Color colour = navy;
                    if (inner < 0f)
                    {
                        Color panel = Color.Lerp(front, back, Mathf.SmoothStep(0f, 1f, v));
                        // a light sheen band in the front third
                        float sheen = Mathf.Clamp01(1f - Mathf.Abs(v - 0.3f) * 6f) * 0.25f;
                        panel = Color.Lerp(panel, Color.white, sheen);
                        float rim = Mathf.Clamp01(1f + inner * 40f);
                        colour = Color.Lerp(panel, edge, rim);
                    }
                    colour.a = alpha;
                    pixels[y * w + x] = colour;
                }
            }
            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(FOLDER + "GatePad.png", texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        /// <summary>The beams' mottled stone: near-white with soft darker blotches and a few specks, tileable; the
        /// material's colour gives the tan, the Toy shader samples it in world space so a long beam does not stretch it.</summary>
        private static void Stone()
        {
            int size = 128;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float v = (y + 0.5f) / size;
                    float blotch = Noise(u, v, 11) * 0.5f + Noise(u * 2f, v * 2f, 12) * 0.3f;
                    float speck = Mathf.Clamp01((Noise(u * 4f, v * 4f, 13) - 1.3f) * 2f);
                    float tone = 1f - 0.07f * Mathf.Clamp01(blotch * 0.5f + 0.5f) - 0.16f * speck;
                    pixels[y * size + x] = new Color(tone, tone * 0.99f, tone * 0.97f, 1f);
                }
            }
            Save(size, pixels, FOLDER + "Stone.png");
        }

        /// <summary>A soft-edged rounded rectangle: the ambient shade under beams, pipe and pads.</summary>
        private static void SoftRect()
        {
            int size = 128;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / size - 0.5f) * 2f;
                    float v = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                    float dx = Mathf.Max(0f, u - 0.35f);
                    float dy = Mathf.Max(0f, v - 0.35f);
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    // a wide falloff: the shade must not read as a box on the sand
                    float a = 1f - Smooth(0f, 0.65f, d);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Save(size, pixels, FOLDER + "SoftRect.png");
        }

        /// <summary>Across the beach: clear in the middle, a warm shade toward both shores, as the game's sand.</summary>
        private static void BeachShade()
        {
            int w = 64;
            int h = 4;
            Color[] pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs((x + 0.5f) / w - 0.5f) * 2f;
                    float a = Smooth(0.55f, 1f, u) * 0.30f;
                    pixels[y * w + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(FOLDER + "BeachShade.png", texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }

        private static void Save(int size, Color[] pixels, string path)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
        }
    }
}
