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

        private static readonly Color SAND = new Color(0.97f, 0.85f, 0.53f);
        private static readonly Color SAND_SHADE = new Color(0.92f, 0.78f, 0.47f);
        private static readonly Color SAND_RIDGE = new Color(1f, 0.92f, 0.66f);
        private static readonly Color WATER = new Color(0.42f, 0.86f, 0.81f);
        private static readonly Color WATER_LIGHT = new Color(0.64f, 0.96f, 0.93f);

        [MenuItem("Mob Control/Bake/Scenery textures (sand, water, shadow)")]
        public static void BakeAll()
        {
            Directory.CreateDirectory(FOLDER);
            Sand();
            Water();
            SoftShadow();
            CannonGold();
            AssetDatabase.Refresh();
            Import(FOLDER + "Sand.png", TextureWrapMode.Repeat, true);
            Import(FOLDER + "Water.png", TextureWrapMode.Repeat, true);
            Import(FOLDER + "SoftShadow.png", TextureWrapMode.Clamp, false);
            Import(FOLDER + "Cannon_Gold.png", TextureWrapMode.Clamp, true);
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
                    float broad = Noise(u, v * 0.5f, 1);
                    float fine = Noise(u * 1.5f, v * 0.5f, 5);
                    Color colour = Color.Lerp(SAND, SAND_SHADE, Mathf.Clamp01(0.5f - broad * 0.4f));
                    // ridges: soft bright bands where a wavy field crosses zero
                    float ridge = Mathf.Clamp01(1f - Mathf.Abs(fine + broad * 0.5f) * 2.2f);
                    ridge = ridge * ridge;
                    colour = Color.Lerp(colour, SAND_RIDGE, ridge * 0.28f);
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
                    Color colour = Color.Lerp(WATER, WATER_LIGHT, ripple * 0.5f + Mathf.Clamp01(broad) * 0.12f);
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
                    float a = 1f - Mathf.SmoothStep(0.45f, 1f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            Save(size, pixels, FOLDER + "SoftShadow.png");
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
