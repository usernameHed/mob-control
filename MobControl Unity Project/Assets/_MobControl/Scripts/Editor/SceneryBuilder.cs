using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MobControl.EditorTools
{
    /// <summary>
    /// The beach level of the game: a sandy lane widening toward the tower, turquoise water with foam lapping the
    /// shore, palms, boulders, clay pots and coloured pebbles along both sides, soft shadows under everything, and the
    /// two grey track lines across the lane. Every piece that shares a material is combined into one mesh at build
    /// time (world space), so the whole scenery is about fifteen draw calls whatever the device.
    /// </summary>
    public static class SceneryBuilder
    {
        private const string TEXTURES = TextureFactory.FOLDER;

        private static readonly Color TRUNK = new Color(0.78f, 0.58f, 0.35f);
        private static readonly Color TRUNK_RING = new Color(0.56f, 0.37f, 0.21f);
        // the leaves' greens are in their vertices (SceneryMeshes.Leaf)
        private static readonly Color LEAF = Color.white;
        private static readonly Color CROWN = new Color(0.45f, 0.30f, 0.18f);
        // the game's rocks: craggy dusky purple boulders (measured #6c546c lit, #543c54 shaded) under lumps of green moss
        // (#b4e454 lit, #9cb43c shaded)
        private static readonly Color ROCK_PURPLE = new Color(0.52f, 0.40f, 0.60f);
        private static readonly Color MOSS = new Color(0.60f, 0.84f, 0.28f);
        // the game's tube corals in the corners: fat fingers of orange (#cc6c3c lit), lilac (#a8aae3) and pink
        // (#e36a86), each with a dark hole in its top
        private static readonly Color CORAL_ORANGE = new Color(0.94f, 0.50f, 0.26f);
        private static readonly Color CORAL_LILAC = new Color(0.70f, 0.70f, 0.94f);
        private static readonly Color CORAL_PINK = new Color(0.92f, 0.42f, 0.54f);
        private static readonly Color CORAL_MOUTH = new Color(0.30f, 0.13f, 0.17f);
        private const float BANK_HEIGHT = 1.0f;
        // the sea sits below the sand: the beach's edge is a raised bank sloping down to it, as the game's
        private const float WATER_Y = -0.32f;
        private static readonly Color RAIL = new Color(0.78f, 0.88f, 0.96f);
        // the soft patch under a prop's foot: the sun's realtime shadow draws the cast part, this is the game's ambient
        // darkening right under it (deeper discs hid the cast shadows, 2026-12-10)
        private static readonly Color SHADOW = new Color(0.3f, 0.17f, 0.06f, 0.6f);
        // the game's scatter: little petals of red, yellow, purple and pink on the sand
        private static readonly Color[] PEBBLES =
        {
            new Color(0.88f, 0.33f, 0.23f), new Color(0.98f, 0.78f, 0.15f), new Color(0.50f, 0.36f, 0.68f), new Color(0.96f, 0.45f, 0.62f)
        };

        /// <summary>One list of pieces per material, combined into one mesh at the end.</summary>
        private sealed class Batch
        {
            public readonly Material Material;
            public readonly List<CombineInstance> Pieces = new List<CombineInstance>();
            public Batch(Material material) { Material = material; }
        }

        private static Dictionary<string, Batch> s_batches;
        private static Mesh s_cylinder;
        private static Mesh s_sphere;
        private static Mesh s_quad;
        private static Mesh s_leaf;
        private static Mesh[] s_rocks;
        private static Mesh[] s_boulders;
        private static Mesh[] s_corals;
        private static Mesh s_coralMouth;
        private static Mesh s_pebble;

        public static void Build(float laneHalfWidth, float towerZ, Transform cannon)
        {
            s_batches = new Dictionary<string, Batch>();
            s_cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            s_sphere = PrimitiveMesh(PrimitiveType.Sphere);
            s_quad = SceneryMeshes.Save(QuadMesh());
            s_leaf = SceneryMeshes.Save(SceneryMeshes.Leaf(2.4f, 1.9f));
            s_rocks = new[] { SceneryMeshes.Save(SceneryMeshes.Rock(1, 2)), SceneryMeshes.Save(SceneryMeshes.Rock(2, 2)), SceneryMeshes.Save(SceneryMeshes.Rock(3, 2)) };
            s_pebble = SceneryMeshes.Save(SceneryMeshes.Rock(9, 1));
            // the game's boulders are angular: one subdivision and deeper bumps, so each facet reads
            s_boulders = new[] { SceneryMeshes.Save(SceneryMeshes.Rock(11, 1, 0.34f)), SceneryMeshes.Save(SceneryMeshes.Rock(12, 1, 0.34f)), SceneryMeshes.Save(SceneryMeshes.Rock(13, 1, 0.34f)) };
            s_corals = new[] { SceneryMeshes.Save(SceneryMeshes.CoralTube(8, 1)), SceneryMeshes.Save(SceneryMeshes.CoralTube(8, 2)), SceneryMeshes.Save(SceneryMeshes.CoralTube(8, 3)) };
            s_coralMouth = SceneryMeshes.Save(SceneryMeshes.CoralMouth(8));

            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            Shader overlay = Shader.Find("MobControl/Overlay");
            GameObject root = new GameObject("Scenery");

            Ground(root.transform, lit, overlay);
            Rails(laneHalfWidth, towerZ);
            Islands();
            Random.InitState(2026);
            Palms();
            Rocks();
            Corals();
            Pebbles(laneHalfWidth);
            // the darkening under the tower's foot: its long cast shadow to the left is the sun's
            Shadow(new Vector3(-0.3f, 0f, towerZ + 0.5f), 3.4f, 2.9f);

            if (cannon != null)
            {
                // the cannon's soft shadow rides with it
                GameObject under = new GameObject("Soft Shadow");
                under.transform.SetParent(cannon, false);
                under.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                // the game's cannon sits on a soft square patch ~1.3x its footprint; its cast shadow is the sun's
                under.transform.localScale = new Vector3(2.6f, 1f, 2.6f);
                under.AddComponent<MeshFilter>().sharedMesh = s_quad;
                MeshRenderer underRenderer = under.AddComponent<MeshRenderer>();
                underRenderer.sharedMaterial = OverlayMaterial("Shadow", overlay, "SoftShadow.png", SHADOW);
                underRenderer.shadowCastingMode = ShadowCastingMode.Off;
                underRenderer.receiveShadows = false;
            }

            foreach (KeyValuePair<string, Batch> pair in s_batches)
            {
                Mesh combined = new Mesh();
                combined.name = "Scenery_" + pair.Key;
                combined.indexFormat = IndexFormat.UInt32;
                combined.CombineMeshes(pair.Value.Pieces.ToArray(), true, true);
                combined.RecalculateBounds();
                combined = SceneryMeshes.Save(combined);
                GameObject piece = new GameObject(pair.Key);
                piece.transform.SetParent(root.transform, false);
                piece.AddComponent<MeshFilter>().sharedMesh = combined;
                MeshRenderer renderer = piece.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = pair.Value.Material;
                bool decal = pair.Value.Material.shader == overlay;
                renderer.shadowCastingMode = decal || pair.Key.StartsWith("Pebble") ? ShadowCastingMode.Off : ShadowCastingMode.On;
                renderer.receiveShadows = !decal;
            }
            foreach (Transform child in root.GetComponentsInChildren<Transform>())
            {
                child.gameObject.isStatic = true;
            }
            AssetDatabase.SaveAssets();
        }

        private static void Ground(Transform root, Shader lit, Shader overlay)
        {
            // lifted in green and blue: the rosy ambient (GameSceneBuilder) would dull its cyan
            Material water = TexturedMaterial("Water", lit, "Water.png", new Color(1f, 1.14f, 1.16f));
            water.mainTextureScale = new Vector2(16f, 16f);
            water.SetFloat("_Smoothness", 0.45f);
            GameObject sea = GameObject.CreatePrimitive(PrimitiveType.Plane);
            sea.name = "Water";
            sea.transform.SetParent(root, false);
            sea.transform.position = new Vector3(0f, WATER_Y, 36f);
            sea.transform.localScale = new Vector3(20f, 1f, 20f);
            Object.DestroyImmediate(sea.GetComponent<Collider>());
            MeshRenderer seaRenderer = sea.GetComponent<MeshRenderer>();
            seaRenderer.sharedMaterial = water;
            seaRenderer.shadowCastingMode = ShadowCastingMode.Off;
            MobControl.Playable.WaterFlow flow = sea.AddComponent<MobControl.Playable.WaterFlow>();
            SerializedObject flowObject = new SerializedObject(flow);
            flowObject.FindProperty("_water").objectReferenceValue = seaRenderer;
            flowObject.ApplyModifiedPropertiesWithoutUndo();

            // measured on the game's frame: its sand renders #fed976; under our warm sun the plain texture came out
            // #f0ba5f (orange), so the material lifts green and blue to land on the game's yellow (#fbdd80 in close-ups)
            Material sand = TexturedMaterial("Beach", lit, "Sand.png", new Color(1.04f, 1.2f, 1.32f));
            sand.SetFloat("_Smoothness", 0.08f);
            GameObject beach = new GameObject("Beach");
            beach.transform.SetParent(root, false);
            beach.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(SceneryMeshes.Beach(-40f, 112f, 1.5f));
            MeshRenderer beachRenderer = beach.AddComponent<MeshRenderer>();
            beachRenderer.sharedMaterial = sand;
            beachRenderer.shadowCastingMode = ShadowCastingMode.Off;

            // the sand darkens toward both shores (one long decal), then a warm orange slope at its edge: the game's lane
            // reads as a raised strip of sand, its edges shaded orange down to the water
            Material shade = OverlayMaterial("BeachShade", overlay, "BeachShade.png", new Color(0.55f, 0.36f, 0.16f, 1f));
            Add("BeachShade", shade, s_quad, Matrix4x4.TRS(new Vector3(0f, 0.012f, 36f), Quaternion.identity, new Vector3(15.5f, 1f, 152f)));
            Material wet = OverlayMaterial("WetSand", overlay, null, new Color(0.8f, 0.42f, 0.16f, 1f));
            for (int side = -1; side <= 1; side += 2)
            {
                Add("WetSand", wet, SceneryMeshes.Save(SceneryMeshes.ShoreBand("Wet" + (side < 0 ? "L" : "R"), side, -40f, 112f, 1f, -1.1f, 0.2f, 0f, 0.42f, 0.62f)), Matrix4x4.Translate(new Vector3(0f, 0.013f, 0f)));
            }

            // the game's edge, seen from above: the sand bank slopes down in a deeper orange, a band of white foam lies
            // on the water at its foot, then the shallows are mint green, paling out to the open sea (one overlay mesh)
            Material shore = OverlayMaterial("Foam", overlay, null, Color.white);
            float[] offsets = { -0.12f, 0.16f, 0.17f, 0.42f, 0.66f, 0.7f, 1.6f, 4.0f };
            float[] heights = { 0f, WATER_Y + 0.02f, WATER_Y + 0.02f, WATER_Y + 0.02f, WATER_Y + 0.02f, WATER_Y + 0.01f, WATER_Y + 0.01f, WATER_Y + 0.01f };
            Color[] colours =
            {
                new Color(0.93f, 0.60f, 0.30f, 1f), new Color(0.80f, 0.47f, 0.22f, 1f),
                new Color(0.93f, 0.99f, 0.98f, 0.95f), new Color(0.93f, 0.99f, 0.98f, 0.9f), new Color(0.90f, 0.99f, 0.97f, 0f),
                new Color(0.42f, 0.80f, 0.62f, 0.55f), new Color(0.45f, 0.82f, 0.66f, 0.4f), new Color(0.6f, 0.88f, 0.8f, 0f)
            };
            for (int side = -1; side <= 1; side += 2)
            {
                Add("Foam", shore, SceneryMeshes.Save(SceneryMeshes.ShoreStrip("Shore" + (side < 0 ? "L" : "R"), side, -40f, 112f, 1f, offsets, heights, colours)), Matrix4x4.identity);
            }
        }

        /// <summary>The grey lines across the lane: the cannon's track, and the enemies' line below the tower.</summary>
        private static void Rails(float laneHalfWidth, float towerZ)
        {
            Material rail = PlainMaterial("Rail", RAIL);
            // the cannon's rail: a pale blue round bar, as the game's
            float half = laneHalfWidth - 0.2f;
            Matrix4x4 near = Matrix4x4.TRS(new Vector3(0f, 0.13f, 0f), Quaternion.Euler(0f, 0f, 90f), new Vector3(0.26f, half, 0.26f));
            Add("Rail", rail, s_sphere, Matrix4x4.TRS(new Vector3(-half, 0.13f, 0f), Quaternion.identity, Vector3.one * 0.26f));
            Add("Rail", rail, s_sphere, Matrix4x4.TRS(new Vector3(half, 0.13f, 0f), Quaternion.identity, Vector3.one * 0.26f));
            Matrix4x4 far = Matrix4x4.TRS(new Vector3(0f, 0.015f, towerZ + 8.8f), Quaternion.identity, new Vector3(laneHalfWidth * 2f - 0.3f, 0.03f, 0.14f));
            Add("Rail", rail, s_cylinder, near);
            // the next level's rail, where the cannon stops after its drive (GameSceneBuilder.NEXT_LEVEL_Z)
            float next = GameSceneBuilder.NEXT_LEVEL_Z;
            Add("Rail", rail, s_cylinder, Matrix4x4.Translate(new Vector3(0f, 0f, next)) * near);
            Add("Rail", rail, s_sphere, Matrix4x4.TRS(new Vector3(-half, 0.13f, next), Quaternion.identity, Vector3.one * 0.26f));
            Add("Rail", rail, s_sphere, Matrix4x4.TRS(new Vector3(half, 0.13f, next), Quaternion.identity, Vector3.one * 0.26f));
            Add("Rail", rail, PrimitiveMesh(PrimitiveType.Cube), far);
        }

        private static void Palms()
        {
            Material trunk = PlainMaterial("Trunk", TRUNK);
            Material ring = PlainMaterial("TrunkRing", TRUNK_RING);
            Material leaf = MaterialAsset("Leaf", Shader.Find("MobControl/Foliage"));
            leaf.SetColor("_BaseColor", LEAF);
            Material crown = PlainMaterial("Crown", CROWN);
            // (side, z, metres past the shore line, lean toward the lane, size): the near ones frame the cannon, the far ones the tower
            float[,] spots =
            {
                { -1f, -4.6f, -0.2f, 0.35f, 0.8f }, { 1f, -5.2f, -0.2f, 0.30f, 0.8f }, { -1f, 5.5f, 0.1f, 0.3f, 0.72f }, { 1f, 24.8f, 2.0f, 0.25f, 1.0f },
                { -1f, 28.7f, 0.3f, 0.2f, 1.1f }, { 1f, 29.5f, 0.2f, 0.2f, 1.05f }, { -1f, 38f, 0.8f, 0.15f, 1.2f }, { 1f, 40f, 0.6f, 0.15f, 1.15f },
                { 1f, 1.5f, 0.3f, 0.3f, 0.7f }, { -1f, 11f, 0.6f, 0.2f, 0.8f },
                // the drive in from behind, and the next level (GameSceneBuilder.NEXT_LEVEL_Z ahead)
                { -1f, -14f, -0.2f, 0.3f, 0.85f }, { 1f, -11f, -0.1f, 0.3f, 0.8f }, { -1f, 35.6f, -0.2f, 0.35f, 0.8f },
                { 1f, 35f, -0.2f, 0.3f, 0.8f }, { -1f, 45.5f, 0.1f, 0.3f, 0.72f }, { 1f, 64.8f, 2.0f, 0.25f, 1.0f },
                { -1f, 51f, 0.6f, 0.2f, 0.8f }, { 1f, 41.5f, 0.3f, 0.3f, 0.7f },
                { -1f, 68.7f, 0.3f, 0.2f, 1.1f }, { 1f, 69.5f, 0.2f, 0.2f, 1.05f },
                { -1f, -24f, 0.2f, 0.3f, 0.9f }, { 1f, -21f, 0.1f, 0.3f, 0.85f }, { -1f, -33f, 0.1f, 0.3f, 0.85f }, { 1f, -31f, 0.3f, 0.3f, 0.9f },
                // on the banks in the top corners, behind the rocks and corals, as the game's packed corners (level 1, then level 2)
                { -1f, 31.5f, 1.4f, 0.25f, 0.85f }, { 1f, 25.5f, 1.6f, 0.25f, 0.9f },
                { -1f, 71.5f, 1.4f, 0.25f, 0.85f }, { 1f, 65.5f, 1.6f, 0.25f, 0.9f }
            };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                float z = spots[i, 1];
                float x = spots[i, 0] * (SceneryMeshes.Shore(z, spots[i, 0]) + spots[i, 2]);
                float lean = spots[i, 3] * (x < 0f ? 1f : -1f);
                float size = spots[i, 4];
                Vector3 at = new Vector3(x, 0f, z);
                at.y = GroundY(at);
                // a trunk standing in the water starts at the water, so it does not float
                Vector3 top = at;
                float radius = 0.19f * size;
                int segments = 6;
                for (int s = 0; s < segments; s++)
                {
                    float height = 0.48f * size;
                    // the game's trunks curve: they lean more the higher they go
                    Vector3 next = top + new Vector3(lean * height * (0.2f + s * 0.12f), height, 0f);
                    Vector3 middle = (top + next) * 0.5f;
                    Quaternion tilt = Quaternion.FromToRotation(Vector3.up, next - top);
                    float r = radius * (1f - s * 0.07f);
                    // a Unity cylinder is 2 units tall: half the height as its y scale
                    Add(s % 2 == 0 ? "Trunk" : "TrunkRing", s % 2 == 0 ? trunk : ring, s_cylinder, Matrix4x4.TRS(middle, tilt, new Vector3(r * 2f, height * 0.56f, r * 2f)));
                    top = next;
                }
                // a low lump, hidden under the fronds: a full sphere per palm cost ~1 MB of the playable
                Add("Crown", crown, s_pebble, Matrix4x4.TRS(top, Quaternion.identity, Vector3.one * radius * 2.4f));
                // two rings of broad fronds: a lower drooping one and a shorter upper one, a full rounded canopy
                int leaves = 9;
                float turn0 = Random.Range(0f, 360f);
                for (int l = 0; l < leaves; l++)
                {
                    bool upper = l >= 6;
                    float turn = turn0 + (upper ? (l - 6) * 120f + 60f : l * 60f) + Random.Range(-10f, 10f);
                    float droop = upper ? Random.Range(-18f, -6f) : Random.Range(6f, 20f);
                    Quaternion rotation = Quaternion.Euler(0f, turn, 0f) * Quaternion.Euler(0f, 0f, -droop);
                    float scale = size * (upper ? 0.72f : 1f) * Random.Range(0.92f, 1.08f);
                    Add("Leaf", leaf, s_leaf, Matrix4x4.TRS(top + Vector3.up * (upper ? 0.12f : 0.05f), rotation, Vector3.one * scale));
                }
                Shadow(at + new Vector3(lean * 0.3f - 0.3f, 0f, 0.1f), 1.4f * size, 1.1f * size);
            }
        }

        /// <summary>The raised banks in the top corners, beside the tower (level 1 and level 2).</summary>
        private static void Islands()
        {
            // the game's: blocky tan cliffs about a metre high (measured #b59f7d sides, #c7b794 top) carrying purple
            // mossy rocks, tube corals and palms
            Material cliff = PlainMaterial("IslandCliff", new Color(0.84f, 0.72f, 0.54f));
            Mesh[] cliffs = { SceneryMeshes.Save(SceneryMeshes.Cliff(7, 1)), SceneryMeshes.Save(SceneryMeshes.Cliff(8, 2)) };
            // (x, z, width, depth, turn)
            // the screen edge is about x 6.3 at the tower's depth: the cliffs straddle the shore so they show
            float[,] spots = { { -6.5f, 21f, 4.6f, 7f, 15f }, { 6.8f, 22f, 4.6f, 6.5f, -12f }, { -7.2f, 27.5f, 4.5f, 5.5f, 0f }, { 7.4f, 28.5f, 4.5f, 5.5f, 0f } };
            for (int level = 0; level < 2; level++)
            {
                float shift = level * GameSceneBuilder.NEXT_LEVEL_Z;
                for (int i = 0; i < spots.GetLength(0); i++)
                {
                    Vector3 at = new Vector3(spots[i, 0], 0f, spots[i, 1] + shift);
                    Quaternion turn = Quaternion.Euler(0f, spots[i, 4], 0f);
                    // its foot in the sea, below the water line
                    float foot = WATER_Y - 0.05f;
                    Add("IslandCliff", cliff, cliffs[i % cliffs.Length], Matrix4x4.TRS(new Vector3(at.x, foot, at.z), turn, new Vector3(spots[i, 2], BANK_HEIGHT - foot, spots[i, 3])));
                    Shadow(at + new Vector3(-0.9f, 0f, 0.4f), spots[i, 2] * 1.4f, spots[i, 3] * 1.3f);
                }
            }
        }

        /// <summary>
        /// The game's boulders: craggy dusky-purple blocks with big lumps of moss on top, in the top corners and
        /// one pile beside the cannon's line (the recording's lower right).
        /// </summary>
        private static void Rocks()
        {
            Material purple = PlainMaterial("RockPurple", ROCK_PURPLE);
            Material moss = PlainMaterial("Moss", MOSS);
            // (x, z, size, moss 0..1); the first `banked` repeat on level 2
            float[,] spots =
            {
                { -7.4f, 21.6f, 1.8f, 1f }, { -5.9f, 28.4f, 1.0f, 0.6f }, { 6.3f, 22.9f, 2.0f, 1f }, { 7.8f, 27.6f, 1.1f, 0f },
                { 8.0f, 21.4f, 1.1f, 0.5f }, { -8.0f, 24.8f, 1.0f, 0f }, { -6.4f, 30.2f, 0.8f, 0.4f }, { 6.8f, 30.6f, 0.9f, 0.4f },
                { 5.9f, -0.6f, 1.6f, 0.7f }, { 7.0f, 1.4f, 1.3f, 0f }, { 6.7f, -2.6f, 1.3f, 0f },
                { -7.5f, 33f, 1.3f, 0.6f }, { 7.6f, 33.5f, 1.1f, 0.4f }, { -8f, 42f, 1.6f, 1f }, { 8.2f, 45f, 1.5f, 0.6f }
            };
            const int banked = 11;
            for (int level = 0; level < 2; level++)
            {
                int count = level == 0 ? spots.GetLength(0) : banked;
                for (int i = 0; i < count; i++)
                {
                    Vector3 at = new Vector3(spots[i, 0], 0f, spots[i, 1] + level * GameSceneBuilder.NEXT_LEVEL_Z);
                    at.y = GroundY(at);
                    float size = spots[i, 2];
                    Quaternion turn = Quaternion.Euler(Random.Range(-8f, 8f), Random.Range(0f, 360f), Random.Range(-8f, 8f));
                    // the boulder's flat bottom (its y -0.25) sits just under the ground
                    Add("RockPurple", purple, s_boulders[i % s_boulders.Length], Matrix4x4.TRS(at + Vector3.up * (size * 0.2f), turn, new Vector3(size, size * 0.85f, size * 0.9f)));
                    // moss: a few rounded lumps over the top, as the game's green-capped rocks, spilling over one side
                    float mossy = spots[i, 3];
                    if (mossy > 0f)
                    {
                        int lumps = mossy > 0.8f ? 3 : 2;
                        float spill = Random.Range(0f, 360f);
                        for (int l = 0; l < lumps; l++)
                        {
                            Vector3 side = Quaternion.Euler(0f, spill + l * 110f, 0f) * Vector3.forward * (size * (l == 0 ? 0.05f : 0.3f));
                            float lump = size * (l == 0 ? 0.78f : 0.5f) * mossy;
                            Quaternion lumpTurn = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                            float top = size * 0.2f + size * 0.85f * (l == 0 ? 0.72f : 0.55f);
                            Add("Moss", moss, s_rocks[(i + l) % s_rocks.Length], Matrix4x4.TRS(at + side + Vector3.up * top, lumpTurn, new Vector3(lump, lump * 0.55f, lump * 0.9f)));
                        }
                    }
                    Shadow(at + new Vector3(-0.25f * size, 0f, 0.08f * size), size * 2.4f, size * 2.1f);
                }
            }
        }

        /// <summary>The ground's height under a point: the bank's top on the corner banks, the sea past the shore, else the sand.</summary>
        private static float GroundY(Vector3 at)
        {
            float z = at.z;
            bool level2 = z > 50f;
            float local = level2 ? z - GameSceneBuilder.NEXT_LEVEL_Z : z;
            if (Mathf.Abs(at.x) > 5.0f && local > 18f && local < 31f)
            {
                return (BANK_HEIGHT);
            }
            float side = at.x < 0f ? -1f : 1f;
            return (Mathf.Abs(at.x) > SceneryMeshes.Shore(z, side) + 0.5f ? WATER_Y : 0f);
        }

        /// <summary>
        /// The game's tube corals: clusters of three to five fat fingers splayed out from one foot, orange, lilac or
        /// pink, each with a dark hole in its top, on the lane side of the corner banks.
        /// </summary>
        private static void Corals()
        {
            Material[] tints = { PlainMaterial("CoralOrange", CORAL_ORANGE), PlainMaterial("CoralLilac", CORAL_LILAC), PlainMaterial("CoralPink", CORAL_PINK) };
            string[] names = { "CoralOrange", "CoralLilac", "CoralPink" };
            Material mouth = PlainMaterial("CoralMouth", CORAL_MOUTH);
            // a hole does not shine
            mouth.SetFloat("_Gloss", 0f);
            // (x, z, size, tint 0 orange / 1 lilac / 2 pink, fingers): measured on the game's level (its lower-left
            // orange pile at the front block's lane corner, lilac further up, lilac and pink on the right)
            float[,] spots =
            {
                { -6.6f, 19.6f, 1.8f, 0f, 5f }, { -5.7f, 22.6f, 1.6f, 1f, 4f },
                { 6.0f, 20.4f, 1.6f, 1f, 4f }, { 6.5f, 19.0f, 1.4f, 2f, 4f }, { 7.2f, 29.4f, 1.1f, 1f, 3f }
            };
            for (int level = 0; level < 2; level++)
            {
                for (int i = 0; i < spots.GetLength(0); i++)
                {
                    Vector3 centre = new Vector3(spots[i, 0], 0f, spots[i, 1] + level * GameSceneBuilder.NEXT_LEVEL_Z);
                    centre.y = GroundY(centre);
                    float size = spots[i, 2];
                    int tint = (int)spots[i, 3];
                    int fingers = (int)spots[i, 4];
                    float first = Random.Range(0f, 360f);
                    for (int t = 0; t < fingers; t++)
                    {
                        // one tall finger in the middle, the others round it, leaning away
                        bool middle = t == 0;
                        float angle = first + (t - 1) * 360f / Mathf.Max(1, fingers - 1) + Random.Range(-20f, 20f);
                        Vector3 out_ = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                        float height = size * (middle ? Random.Range(0.8f, 0.9f) : Random.Range(0.5f, 0.75f));
                        float r = height * 0.27f;
                        Vector3 foot = centre + out_ * (middle ? 0f : size * 0.26f) - Vector3.up * 0.06f;
                        Quaternion tilt = Quaternion.AngleAxis(middle ? Random.Range(-8f, 8f) : Random.Range(20f, 36f), Vector3.Cross(Vector3.up, out_));
                        Add(names[tint], tints[tint], s_corals[(i + t) % s_corals.Length], Matrix4x4.TRS(foot, tilt, new Vector3(r, height, r)));
                        // the hole: a dark disc a touch above the lip so it never flickers through it
                        Add("CoralMouth", mouth, s_coralMouth, Matrix4x4.TRS(foot + tilt * Vector3.up * (height + 0.012f), tilt, new Vector3(r * 0.56f, 1f, r * 0.56f)));
                    }
                    Shadow(centre + new Vector3(-0.2f * size, 0f, 0.05f * size), size * 1.7f, size * 1.5f);
                }
            }
        }

        /// <summary>Little coloured petals on the sand, denser near the shore, a few on the lane's edges.</summary>
        private static void Pebbles(float laneHalfWidth)
        {
            Material[] materials = new Material[PEBBLES.Length];
            for (int i = 0; i < PEBBLES.Length; i++)
            {
                materials[i] = PlainMaterial("Pebble" + i, PEBBLES[i]);
            }
            for (int i = 0; i < 80; i++)
            {
                float z = Random.Range(-35f, 85f);
                float side = Random.value < 0.5f ? -1f : 1f;
                float shore = SceneryMeshes.Shore(z, side);
                // two thirds beside the lane, one third on its edges
                float x = i % 3 == 0 ? Random.Range(laneHalfWidth - 1.3f, laneHalfWidth - 0.2f) : Random.Range(laneHalfWidth + 0.3f, shore - 0.4f);
                float size = Random.Range(0.12f, 0.22f);
                int colour = Random.Range(0, PEBBLES.Length);
                // flat, as petals lying on the sand
                Add("Pebble" + colour, materials[colour], s_pebble, Matrix4x4.TRS(new Vector3(side * x, 0f, z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), new Vector3(size, size * 0.3f, size * 0.85f)));
            }
        }

        private static void Shadow(Vector3 at, float width, float depth)
        {
            Material shadow = OverlayMaterial("Shadow", Shader.Find("MobControl/Overlay"), "SoftShadow.png", SHADOW);
            Add("Shadow", shadow, s_quad, Matrix4x4.TRS(at + Vector3.up * 0.01f, Quaternion.identity, new Vector3(width, 1f, depth)));
        }

        private static void Add(string batch, Material material, Mesh mesh, Matrix4x4 transform)
        {
            Batch list;
            if (!s_batches.TryGetValue(batch, out list))
            {
                list = new Batch(material);
                s_batches.Add(batch, list);
            }
            CombineInstance instance = new CombineInstance();
            instance.mesh = mesh;
            instance.transform = transform;
            list.Pieces.Add(instance);
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            GameObject temporary = GameObject.CreatePrimitive(type);
            Mesh mesh = temporary.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temporary);
            return (mesh);
        }

        /// <summary>A flat decal on the ground made outside the scenery's batches (the shade under a wall or pad).</summary>
        /// <summary>
        /// The game's fake occlusion round an object standing on the sand: a soft wide shade and a tight dark band
        /// hugging its foot (two decals, the same cheap overlay).
        /// </summary>
        public static void ContactShade(Transform parent, string name, Vector3 at, float width, float depth, float turn)
        {
            // kept light and narrow: the sun's realtime shadow lies next to these, and a wide deep decal over it hid it
            // (2026-12-10: the beams' and pads' cast shadows were invisible under 0.9 m decals at alpha 0.5 and 0.85)
            Decal(parent, name, "SoftRect.png", new Color(0.5f, 0.27f, 0.09f, 0.3f), at, width + 0.5f, depth + 0.5f, turn);
            Decal(parent, name + " contact", "SoftRect.png", new Color(0.34f, 0.17f, 0.05f, 0.6f), at, width + 0.14f, depth + 0.14f, turn);
        }

        public static GameObject Decal(Transform parent, string name, string texture, Color colour, Vector3 at, float width, float depth, float turn)
        {
            GameObject decal = new GameObject(name);
            decal.transform.SetParent(parent, false);
            decal.transform.position = at + Vector3.up * 0.011f;
            decal.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            decal.transform.localScale = new Vector3(width, 1f, depth);
            decal.AddComponent<MeshFilter>().sharedMesh = GroundQuad();
            MeshRenderer renderer = decal.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = OverlayMaterial(name.Replace(" ", ""), Shader.Find("MobControl/Overlay"), texture, colour);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return (decal);
        }

        /// <summary>The saved ground quad, for decals made outside the scenery (the cannon's glow).</summary>
        public static Mesh GroundQuad()
        {
            return (SceneryMeshes.Save(QuadMesh()));
        }

        /// <summary>A unit quad on the ground (x and z from -0.5 to 0.5), facing up, with white vertex colours (the
        /// overlay shader multiplies by them; Unity's own quad has none).</summary>
        private static Mesh QuadMesh()
        {
            Mesh mesh = new Mesh();
            mesh.name = "GroundQuad";
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            return (mesh);
        }

        private static Material PlainMaterial(string name, Color colour)
        {
            // the toy look with baked occlusion (GameSceneBuilder.BakeOcclusion bakes the meshes after)
            Material material = MaterialAsset(name, Shader.Find("MobControl/Toy"));
            material.SetColor("_BaseColor", colour);
            return (material);
        }

        private static Material TexturedMaterial(string name, Shader shader, string texture, Color colour)
        {
            Material material = MaterialAsset(name, shader);
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", 0.2f);
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURES + texture));
            material.SetColor("_BaseColor", colour);
            return (material);
        }

        private static Material OverlayMaterial(string name, Shader overlay, string texture, Color colour)
        {
            Material material = MaterialAsset(name, overlay);
            material.SetColor("_BaseColor", colour);
            material.SetTexture("_MainTex", texture == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(TEXTURES + texture));
            return (material);
        }

        private static Material MaterialAsset(string name, Shader shader)
        {
            string path = "Assets/_MobControl/Art/Materials/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            EditorUtility.SetDirty(material);
            return (material);
        }
    }
}
