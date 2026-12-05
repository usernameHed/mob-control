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
            // the barrel as the game's: a long round tube tilted up the lane, a big rounded breech over the rear axle,
            // a lighter band two thirds up and a thin dark ring above it, a dark mouth
            Vector3 tilt = new Vector3(49f, 0f, 0f);
            Quaternion q = Quaternion.Euler(tilt);
            Vector3 breech = new Vector3(0f, 0.95f, -0.15f);
            parts.Add(PrimitiveType.Sphere, PartsMesh.At(breech, Vector3.zero, new Vector3(0.98f, 0.98f, 0.98f)), C_BODY);
            Vector3 barrelAt = breech + q * new Vector3(0f, 0.62f, 0f);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(barrelAt, tilt, new Vector3(0.84f, 0.58f, 0.84f)), C_BODY);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(breech + q * new Vector3(0f, 0.8f, 0f), tilt, new Vector3(0.9f, 0.1f, 0.9f)), C_BAND);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(breech + q * new Vector3(0f, 0.94f, 0f), tilt, new Vector3(0.86f, 0.03f, 0.86f)), C_DARK);
            Vector3 mouth = breech + q * new Vector3(0f, 1.14f, 0f);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(mouth, tilt, new Vector3(0.6f, 0.02f, 0.6f)), C_HOLE);
            // the antenna on its right side
            Vector3 antennaBase = breech + new Vector3(0.42f, 0.1f, -0.2f);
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

        /// <summary>The enemy tower: a pale base with a red skirt, a round turret, a red dome, two square barrels toward
        /// the camera (-z), two antennas at the back.</summary>
        public static void BuildTower(out Mesh tower, out Texture2D palette)
        {
            Directory.CreateDirectory(FOLDER);
            PartsMesh parts = new PartsMesh();
            // two storeys as in the game: a red ground floor with a dark doorway, a pale floor above it (the HP plate's
            // place), red panels on its sides
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.45f, 0f), Vector3.zero, new Vector3(2.45f, 0.9f, 2.25f)), T_RED);
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.4f, -1.11f), Vector3.zero, new Vector3(1.1f, 0.7f, 0.06f)), T_DARK);
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 0.8f, -1.14f), Vector3.zero, new Vector3(1.3f, 0.1f, 0.06f)), T_REDLIGHT);
            parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(0f, 1.45f, 0f), Vector3.zero, new Vector3(2.3f, 1.1f, 2.1f)), T_WALL);
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 1.16f, 1.45f, -0.2f), Vector3.zero, new Vector3(0.08f, 0.7f, 1.0f)), T_RED);
            }
            // turret: a thick red ring, the pale drum held by red brackets on its sides, a red dome with a lighter top
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 2.2f, 0f), Vector3.zero, new Vector3(2.2f, 0.2f, 2.2f)), T_RED);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 2.72f, 0f), Vector3.zero, new Vector3(2.05f, 0.46f, 2.05f)), T_GREY);
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 1.04f, 2.7f, -0.15f), Vector3.zero, new Vector3(0.22f, 0.7f, 0.75f)), T_RED);
            }
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 3.2f, 0f), Vector3.zero, new Vector3(1.75f, 0.06f, 1.75f)), T_TRIM);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 3.36f, 0f), Vector3.zero, new Vector3(1.7f, 0.14f, 1.7f)), T_RED);
            parts.Add(PrimitiveType.Sphere, PartsMesh.At(new Vector3(0f, 3.48f, 0f), Vector3.zero, new Vector3(1.7f, 0.4f, 1.7f)), T_RED);
            parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(0f, 3.67f, 0f), Vector3.zero, new Vector3(1.1f, 0.02f, 1.1f)), T_REDLIGHT);
            // two chunky pale barrels toward the lane: a recessed grey face, not a black hole (the game's read as blocks)
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 0.4f, 2.68f, -1.1f), Vector3.zero, new Vector3(0.74f, 0.64f, 0.85f)), T_WALL);
                parts.Add(PrimitiveType.Cube, PartsMesh.At(new Vector3(side * 0.4f, 2.68f, -1.52f), Vector3.zero, new Vector3(0.5f, 0.42f, 0.04f)), T_TRIM);
            }
            // antennas at the back corners
            for (int side = -1; side <= 1; side += 2)
            {
                parts.Add(PrimitiveType.Cylinder, PartsMesh.At(new Vector3(side * 0.98f, 3.6f, 0.45f), Vector3.zero, new Vector3(0.08f, 0.75f, 0.08f)), T_DARK);
            }
            tower = SceneryMeshes.SaveCopy(parts.ToMesh("Game_Tower"));
            Color[] colours =
            {
                new Color(0.86f, 0.8f, 0.82f), new Color(0.93f, 0.2f, 0.27f), new Color(0.18f, 0.16f, 0.2f), new Color(0.74f, 0.68f, 0.72f),
                new Color(0.12f, 0.1f, 0.14f), new Color(1f, 0.42f, 0.46f), new Color(0.55f, 0.5f, 0.55f), Color.white,
            };
            palette = SavePalette(PartsMesh.Palette(colours), "Palette_Tower.png");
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
                importer.SaveAndReimport();
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(path));
        }
    }
}
