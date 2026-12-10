using System.IO;
using UnityEditor;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// The game's cannon and tower as they look in its footage, built from simple shapes (PartsMesh). Voodoo's kit only
    /// has other skins (a bell-mouthed cannon, a boxy tower). Sizes in metres, before the scene places them.
    /// </summary>
    public static class GameModels
    {
        public const string FOLDER = "Assets/_MobControl/Art/Models/Game/";
        private const string TEXTURES = "Assets/_MobControl/Art/Textures/";

        // cannon palette cells
        private const int C_BODY = 0, C_BAND = 1, C_DARK = 2, C_TYRE = 3, C_HUB = 4, C_HOLE = 5, C_CHASSIS = 6, C_TIP = 7;
        // tower palette cells
        private const int T_WALL = 0, T_RED = 1, T_DARK = 2, T_GREY = 3, T_HOLE = 4, T_REDLIGHT = 5, T_TRIM = 6;

        /// <summary>The cannon's body (one mesh), its four wheels (one mesh, axle along z, centred on its hub), palettes.</summary>
        public static void BuildCannon(out Mesh body, out Mesh wheel, out Texture2D blue, out Texture2D gold)
        {
            Directory.CreateDirectory(FOLDER);
            PartsMesh parts = new PartsMesh();
            // chassis: a dark slab between the wheels, two axle blocks
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.5f, 0f), Vector3.zero, new Vector3(1.05f, 0.36f, 1.2f)), C_CHASSIS);
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.5f, side * 0.5f), Vector3.zero, new Vector3(1.3f, 0.22f, 0.3f)), C_BODY);
            }
            // the barrel as the game's: one fat blue bullet standing nearly upright, tilted a little up the lane, a
            // lighter band round its shoulder and a dark ring above it, a dark mouth at the top
            Vector3 tilt = new Vector3(30f, 0f, 0f);
            Quaternion q = Quaternion.Euler(tilt);
            Vector3 breech = new Vector3(0f, 0.72f, -0.05f);
            Vector3 barrelAt = breech + q * new Vector3(0f, 0.55f, 0f);
            parts.Add(PrimitiveType.Capsule, PartsMesh.At(barrelAt, tilt, new Vector3(1.0f, 0.78f, 1.0f)), C_BODY);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(breech + q * new Vector3(0f, 0.86f, 0f), tilt, new Vector3(1.02f, 0.09f, 1.02f)), C_BAND);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(breech + q * new Vector3(0f, 0.98f, 0f), tilt, new Vector3(0.98f, 0.025f, 0.98f)), C_DARK);
            Vector3 mouth = breech + q * new Vector3(0f, 1.3f, 0f);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(mouth, tilt, new Vector3(0.46f, 0.02f, 0.46f)), C_HOLE);
            // the antenna on its right side
            Vector3 antennaBase = breech + new Vector3(0.46f, 0.25f, -0.25f);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(antennaBase + new Vector3(0f, 0.3f, 0f), new Vector3(-12f, 0f, -14f), new Vector3(0.06f, 0.32f, 0.06f)), C_DARK);
            parts.Add(PrimitiveType.Sphere, PartsMesh.At(antennaBase + new Vector3(0.14f, 0.62f, 0.12f), Vector3.zero, Vector3.one * 0.11f), C_TIP);
            body = SceneryMeshes.SaveCopy(parts.ToMesh("Game_Cannon"));

            // a wheel: a fat tyre with a round tread, a recessed blue-grey hub and a centre cap
            PartsMesh tyre = new PartsMesh();
            Vector3 axle = new Vector3(90f, 0f, 0f);
            tyre.Add(PrimitiveType.Cylinder, PartsMesh.At(Vector3.zero, axle, new Vector3(0.98f, 0.2f, 0.98f)), C_TYRE);
            for (int face = -1; face <= 1; face += 2)
            {
                tyre.Add(PrimitiveType.Sphere, PartsMesh.At(new Vector3(0f, 0f, face * 0.15f), Vector3.zero, new Vector3(0.98f, 0.98f, 0.24f)), C_TYRE);
                // the hub stands proud of the tyre's rounded side, so it shows
                tyre.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 0f, face * 0.27f), axle, new Vector3(0.58f, 0.03f, 0.58f)), C_HUB);
                tyre.Add(PrimitiveType.Sphere, PartsMesh.At(new Vector3(0f, 0f, face * 0.3f), Vector3.zero, new Vector3(0.26f, 0.26f, 0.08f)), C_BAND);
            }
            wheel = SceneryMeshes.SaveCopy(tyre.ToMesh("Game_CannonWheel"));

            Color[] colours =
            {
                new Color(0.16f, 0.52f, 1f), new Color(0.55f, 0.8f, 1f), new Color(0.12f, 0.14f, 0.2f), new Color(0.2f, 0.21f, 0.26f),
                new Color(0.55f, 0.68f, 0.85f), new Color(0.05f, 0.08f, 0.2f), new Color(0.08f, 0.24f, 0.62f), new Color(0.2f, 0.22f, 0.3f),
            };
            blue = SavePalette(PartsMesh.Palette(colours), "Palette_Cannon.png");
            Color[] golden = (Color[])colours.Clone();
            golden[C_BODY] = new Color(1f, 0.72f, 0.12f);
            golden[C_BAND] = new Color(1f, 0.9f, 0.45f);
            golden[C_CHASSIS] = new Color(0.82f, 0.5f, 0.06f);
            golden[C_HUB] = new Color(0.95f, 0.78f, 0.35f);
            gold = SavePalette(PartsMesh.Palette(golden), "Palette_CannonGold.png");
        }

        /// <summary>The enemy tower as the game's footage shows it: a red ground floor with a glowing doorway in a pale frame,
        /// a black sign (the HP) over a grey plate with a red emblem, pale corner posts, a red collar under a grey box
        /// with two square "binocular" eyes, a grey drum, a red dome, two antennas at the back.</summary>
        public static void BuildTower(out Mesh tower, out Mesh turret, out Texture2D palette)
        {
            Directory.CreateDirectory(FOLDER);
            PartsMesh parts = new PartsMesh();
            // body: red all round, pale posts frame the door and the plate at its front corners
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 1.0f, 0f), Vector3.zero, new Vector3(2.0f, 2.0f, 2.0f)), T_RED);
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 0.96f, 0.65f, -0.96f), Vector3.zero, new Vector3(0.22f, 1.3f, 0.22f)), T_WALL);
            }
            // doorway: a pale frame round a dark red glow (the game's door lights up from inside)
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.38f, -1.03f), Vector3.zero, new Vector3(1.5f, 0.76f, 0.06f)), T_WALL);
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.33f, -1.07f), Vector3.zero, new Vector3(1.16f, 0.66f, 0.06f)), T_HOLE);
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.12f, -1.08f), Vector3.zero, new Vector3(1.0f, 0.2f, 0.06f)), T_REDLIGHT);
            // the grey plate with its red emblem (three shells), then the black sign the HUD writes the HP on
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 1.0f, -1.03f), Vector3.zero, new Vector3(1.7f, 0.42f, 0.06f)), T_GREY);
            for (int i = -1; i <= 1; i++)
            {
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(i * 0.15f, 1.0f, -1.08f), new Vector3(0f, 0f, -20f), new Vector3(0.12f, 0.26f, 0.06f)), T_RED);
            }
            // the sign as the game's: nearly the body's width, tall enough for big white numbers (Tower.SIGN_*)
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 1.6f, -1.04f), Vector3.zero, new Vector3(1.78f, 0.6f, 0.08f)), T_DARK);
            // the red collar, standing out under the eyes as in the game
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 2.12f, -0.1f), Vector3.zero, new Vector3(2.2f, 0.13f, 2.2f)), T_RED);
            // the turret (its own mesh: it turns to fire at blue soldiers near the tower), the game's gun pod: an
            // eight-sided drum with a bevelled top, two square barrels sticking out of a dark panel at its front, red
            // ear pads on its sides, the dome and the antennas
            PartsMesh body = parts;
            parts = new PartsMesh();
            Mesh drum = Prism(8, 1.0f, 1.0f, 0.86f);
            Mesh bevel = Prism(8, 1.0f, 0.84f, 0.16f);
            parts.Add(drum, PartsMesh.At(new Vector3(0f, 2.22f, 0.1f), Vector3.zero, Vector3.one), T_TRIM);
            parts.Add(bevel, PartsMesh.At(new Vector3(0f, 3.08f, 0.1f), Vector3.zero, Vector3.one), T_GREY);
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 2.62f, -0.78f), Vector3.zero, new Vector3(1.5f, 0.72f, 0.3f)), T_DARK);
            for (int side = -1; side <= 1; side += 2)
            {
                // a square tube: pale walls round a dark bore, long enough to read from the steep camera
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 0.37f, 2.6f, -1.12f), Vector3.zero, new Vector3(0.6f, 0.56f, 0.7f)), T_WALL);
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 0.37f, 2.6f, -1.46f), Vector3.zero, new Vector3(0.38f, 0.34f, 0.04f)), T_DARK);
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 1.02f, 2.7f, 0.1f), Vector3.zero, new Vector3(0.12f, 0.42f, 0.4f)), T_RED);
            }
            // dark trim, red dome with a lighter top
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 3.25f, 0.1f), Vector3.zero, new Vector3(1.54f, 0.03f, 1.54f)), T_DARK);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 3.38f, 0.1f), Vector3.zero, new Vector3(1.5f, 0.12f, 1.5f)), T_RED);
            parts.Add(PrimitiveType.Sphere, PartsMesh.At(new Vector3(0f, 3.5f, 0.1f), Vector3.zero, new Vector3(1.5f, 0.38f, 1.5f)), T_RED);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 3.68f, 0.1f), Vector3.zero, new Vector3(0.92f, 0.02f, 0.92f)), T_REDLIGHT);
            // antennas at the back corners
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(side * 0.86f, 3.6f, 0.62f), Vector3.zero, new Vector3(0.08f, 0.75f, 0.08f)), T_DARK);
            }
            tower = SceneryMeshes.SaveCopy(body.ToMesh("Game_Tower"));
            turret = SceneryMeshes.SaveCopy(parts.ToMesh("Game_TowerTurret"));
            // measured on the game's footage: red #e13245, pale lilac metal #c9b9c0, near-black trim; T_HOLE is the door's glow
            Color[] colours =
            {
                new Color(0.86f, 0.8f, 0.82f), new Color(1f, 0.21f, 0.28f), new Color(0.12f, 0.1f, 0.13f), new Color(0.66f, 0.6f, 0.65f),
                new Color(0.6f, 0.08f, 0.14f), new Color(1f, 0.42f, 0.46f), new Color(0.42f, 0.38f, 0.43f), Color.white,
            };
            palette = SavePalette(PartsMesh.Palette(colours), "Palette_Tower.png");
        }

        /// <summary>A flat-sided prism along y, from y 0 to `height`: `sides` faces, `bottom` and `top` its apothems (a
        /// smaller top makes a bevel), a flat face toward -z, a top cap. The game's gun pod is faceted, not round.</summary>
        private static Mesh Prism(int sides, float bottom, float top, float height)
        {
            System.Collections.Generic.List<Vector3> vertices = new System.Collections.Generic.List<Vector3>();
            System.Collections.Generic.List<int> triangles = new System.Collections.Generic.List<int>();
            float step = Mathf.PI * 2f / sides;
            float corner = 1f / Mathf.Cos(step * 0.5f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = -Mathf.PI * 0.5f - step * 0.5f + i * step;
                float a1 = a0 + step;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * corner;
                Vector3 d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * corner;
                int first = vertices.Count;
                vertices.Add(d0 * bottom);
                vertices.Add(d1 * bottom);
                vertices.Add(d1 * top + Vector3.up * height);
                vertices.Add(d0 * top + Vector3.up * height);
                triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 1);
                triangles.Add(first); triangles.Add(first + 3); triangles.Add(first + 2);
            }
            int centre = vertices.Count;
            vertices.Add(Vector3.up * height);
            for (int i = 0; i < sides; i++)
            {
                float a0 = -Mathf.PI * 0.5f - step * 0.5f + i * step;
                float a1 = a0 + step;
                int first = vertices.Count;
                vertices.Add(new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * corner * top + Vector3.up * height);
                vertices.Add(new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * corner * top + Vector3.up * height);
                triangles.Add(centre); triangles.Add(first + 1); triangles.Add(first);
            }
            // split vertices, so flat normals per face
            Vector3[] flat = new Vector3[triangles.Count];
            int[] indices = new int[triangles.Count];
            for (int i = 0; i < triangles.Count; i++)
            {
                flat[i] = vertices[triangles[i]];
                indices[i] = i;
            }
            Mesh mesh = new Mesh();
            mesh.vertices = flat;
            mesh.triangles = indices;
            mesh.RecalculateNormals();
            return (mesh);
        }

        private static Texture2D SavePalette(Texture2D texture, string name)
        {
            string path = TEXTURES + name;
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path);
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.filterMode = FilterMode.Point;
                importer.mipmapEnabled = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.npotScale = TextureImporterNPOTScale.None;
                // Luna exports every RGB24 texture as a JPEG: on an 8x1 palette its chroma subsampling blends the cells
                // (the tower's red came out dusty mauve). RGBA32 is exported as a lossless PNG.
                TextureImporterPlatformSettings web = importer.GetPlatformTextureSettings("WebGL");
                web.overridden = true;
                web.format = TextureImporterFormat.RGBA32;
                importer.SetPlatformTextureSettings(web);
                importer.SaveAndReimport();
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }
    }
}
