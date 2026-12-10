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
        private static readonly Color LEAF = new Color(0.64f, 0.84f, 0.26f);
        private static readonly Color CROWN = new Color(0.45f, 0.30f, 0.18f);
        private static readonly Color ROCK_TAN = new Color(0.88f, 0.74f, 0.53f);
        private static readonly Color ROCK_PURPLE = new Color(0.66f, 0.58f, 0.82f);
        private static readonly Color ROCK_BLUE = new Color(0.55f, 0.62f, 0.78f);
        private static readonly Color CLAY = new Color(0.86f, 0.50f, 0.33f);
        private const float BANK_HEIGHT = 1.0f;
        private static readonly Color RAIL = new Color(0.78f, 0.88f, 0.96f);
        private static readonly Color SHADOW = new Color(0.35f, 0.25f, 0.12f, 0.5f);
        private static readonly Color[] PEBBLES =
        {
            new Color(0.99f, 0.58f, 0.26f), new Color(0.99f, 0.48f, 0.62f), new Color(1f, 1f, 1f), new Color(0.56f, 0.82f, 1f)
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
        private static Mesh s_pebble;

        public static void Build(float laneHalfWidth, float towerZ, Transform cannon)
        {
            s_batches = new Dictionary<string, Batch>();
            s_cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            s_sphere = PrimitiveMesh(PrimitiveType.Sphere);
            s_quad = SceneryMeshes.Save(QuadMesh());
            s_leaf = SceneryMeshes.Save(SceneryMeshes.Leaf(2.3f, 1.15f));
            s_rocks = new[] { SceneryMeshes.Save(SceneryMeshes.Rock(1, 2)), SceneryMeshes.Save(SceneryMeshes.Rock(2, 2)), SceneryMeshes.Save(SceneryMeshes.Rock(3, 2)) };
            s_pebble = SceneryMeshes.Save(SceneryMeshes.Rock(9, 1));

            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            Shader overlay = Shader.Find("MobControl/Overlay");
            GameObject root = new GameObject("Scenery");

            Ground(root.transform, lit, overlay);
            Rails(laneHalfWidth, towerZ);
            Islands();
            Random.InitState(2026);
            Palms();
            Rocks();
            Pots();
            Pebbles(laneHalfWidth);
            // the tower's own soft shadow, a little toward the camera as the sun is behind it
            Shadow(new Vector3(-0.6f, 0f, towerZ + 0.5f), 5.2f, 4.2f);

            if (cannon != null)
            {
                // the cannon's soft shadow rides with it
                GameObject under = new GameObject("Soft Shadow");
                under.transform.SetParent(cannon, false);
                under.transform.localPosition = new Vector3(0f, 0.02f, 0f);
                under.transform.localScale = new Vector3(3.2f, 1f, 3.2f);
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
            sea.transform.position = new Vector3(0f, -0.08f, 22f);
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

            // a soft pale aqua foam on the water side only (the game shows no white line on its sand), and a fainter
            // wave line a little offshore
            Material foam = OverlayMaterial("Foam", overlay, null, new Color(0.88f, 1f, 0.96f, 1f));
            for (int side = -1; side <= 1; side += 2)
            {
                Add("Foam", foam, SceneryMeshes.Save(SceneryMeshes.ShoreBand("Foam" + (side < 0 ? "L" : "R"), side, -40f, 112f, 1f, 0.15f, 0.95f, 0f, 0.5f, 0f)), Matrix4x4.Translate(new Vector3(0f, 0.015f, 0f)));
                Add("Foam", foam, SceneryMeshes.Save(SceneryMeshes.ShoreBand("Wave" + (side < 0 ? "L" : "R"), side, -40f, 112f, 1f, 1.35f, 2.0f, 0f, 0.25f, 0f)), Matrix4x4.Translate(new Vector3(0f, 0.015f, 0f)));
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
                { -1f, -4.6f, -0.2f, 0.35f, 0.8f }, { 1f, -5.2f, -0.2f, 0.30f, 0.8f }, { -1f, 5.5f, 0.1f, 0.3f, 0.72f }, { 1f, 21f, -0.8f, 0.25f, 1.0f },
                { -1f, 28.7f, 0.3f, 0.2f, 1.1f }, { 1f, 29.5f, 0.2f, 0.2f, 1.05f }, { -1f, 38f, 0.8f, 0.15f, 1.2f }, { 1f, 40f, 0.6f, 0.15f, 1.15f },
                { 1f, 1.5f, 0.3f, 0.3f, 0.7f }, { -1f, 19f, 0.6f, 0.2f, 0.8f },
                // the drive in from behind, and the next level (GameSceneBuilder.NEXT_LEVEL_Z ahead)
                { -1f, -14f, -0.2f, 0.3f, 0.85f }, { 1f, -11f, -0.1f, 0.3f, 0.8f }, { -1f, 35.6f, -0.2f, 0.35f, 0.8f },
                { 1f, 35f, -0.2f, 0.3f, 0.8f }, { -1f, 45.5f, 0.1f, 0.3f, 0.72f }, { 1f, 61f, -0.8f, 0.25f, 1.0f },
                { -1f, 59f, 0.6f, 0.2f, 0.8f }, { 1f, 41.5f, 0.3f, 0.3f, 0.7f }
            };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                float z = spots[i, 1];
                float x = spots[i, 0] * (SceneryMeshes.Shore(z, spots[i, 0]) + spots[i, 2]);
                float lean = spots[i, 3] * (x < 0f ? 1f : -1f);
                float size = spots[i, 4];
                Vector3 at = new Vector3(x, 0f, z);
                Vector3 top = at;
                float radius = 0.19f * size;
                int segments = 6;
                for (int s = 0; s < segments; s++)
                {
                    float height = 0.46f * size;
                    Vector3 next = top + new Vector3(lean * height * 0.45f, height, 0f);
                    Vector3 middle = (top + next) * 0.5f;
                    Quaternion tilt = Quaternion.FromToRotation(Vector3.up, next - top);
                    float r = radius * (1f - s * 0.07f);
                    // a Unity cylinder is 2 units tall: half the height as its y scale
                    Add(s % 2 == 0 ? "Trunk" : "TrunkRing", s % 2 == 0 ? trunk : ring, s_cylinder, Matrix4x4.TRS(middle, tilt, new Vector3(r * 2f, height * 0.56f, r * 2f)));
                    top = next;
                }
                Add("Crown", crown, s_sphere, Matrix4x4.TRS(top, Quaternion.identity, Vector3.one * radius * 2.4f));
                int leaves = 7;
                float turn0 = Random.Range(0f, 360f);
                for (int l = 0; l < leaves; l++)
                {
                    float turn = turn0 + l * 360f / leaves + Random.Range(-8f, 8f);
                    float droop = Random.Range(-4f, 14f);
                    Quaternion rotation = Quaternion.Euler(0f, turn, 0f) * Quaternion.Euler(0f, 0f, -droop);
                    float scale = size * Random.Range(0.92f, 1.08f);
                    Add("Leaf", leaf, s_leaf, Matrix4x4.TRS(top + Vector3.up * 0.05f, rotation, Vector3.one * scale));
                }
                Shadow(at + new Vector3(lean * 0.3f - 0.3f, 0f, 0.1f), 1.4f * size, 1.1f * size);
            }
        }

        /// <summary>The game's grassy banks in the top corners, beside the tower: a sandy cliff, a green top.</summary>
        private static void Islands()
        {
            // the game's: blocky tan cliffs about a metre high (measured #b59f7d sides, #c7b794 top), rocks, pots and a
            // palm on each; no grass
            Material cliff = PlainMaterial("IslandCliff", new Color(0.84f, 0.72f, 0.54f));
            Mesh[] cliffs = { SceneryMeshes.Save(SceneryMeshes.Cliff(7, 1)), SceneryMeshes.Save(SceneryMeshes.Cliff(8, 2)) };
            // (x, z, width, depth, turn)
            // the screen edge is about x 6.3 at the tower's depth: the cliffs straddle the shore so they show
            float[,] spots = { { -6.5f, 21f, 4.6f, 7f, 15f }, { 6.8f, 22f, 4.6f, 6.5f, -12f }, { -7.2f, 27.5f, 4.5f, 5.5f, 0f }, { 7.4f, 28.5f, 4.5f, 5.5f, 0f } };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                Vector3 at = new Vector3(spots[i, 0], 0f, spots[i, 1]);
                Quaternion turn = Quaternion.Euler(0f, spots[i, 4], 0f);
                Add("IslandCliff", cliff, cliffs[i % cliffs.Length], Matrix4x4.TRS(at - Vector3.up * 0.05f, turn, new Vector3(spots[i, 2], BANK_HEIGHT + 0.05f, spots[i, 3])));
                Shadow(at + new Vector3(-0.9f, 0f, 0.4f), spots[i, 2] * 1.4f, spots[i, 3] * 1.3f);
            }
        }

        private static void Rocks()
        {
            Material tan = PlainMaterial("RockTan", ROCK_TAN);
            Material purple = PlainMaterial("RockPurple", ROCK_PURPLE);
            Material blue = PlainMaterial("RockBlue", ROCK_BLUE);
            // (x, z, size, purple)
            float[,] spots =
            {
                { -6.4f, 22.6f, 1.1f, 2f }, { -7.4f, 24.2f, 0.8f, 2f }, { -7.0f, 26.6f, 1.2f, 0f }, { 7.0f, 24f, 0.8f, 1f }, { 7.8f, 25.3f, 0.6f, 1f },
                { 6.8f, 20.5f, 0.9f, 0f }, { 7.6f, 27.6f, 0.6f, 2f }, { -7.5f, 33f, 1.4f, 0f }, { 7.6f, 33f, 1.2f, 0f },
                { -8f, 42f, 1.6f, 0f }, { 8.2f, 45f, 1.5f, 0f }, { -6.2f, 29.5f, 0.6f, 1f }, { 6.6f, 30.5f, 0.7f, 2f }
            };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                Vector3 at = new Vector3(spots[i, 0], 0f, spots[i, 1]);
                float size = spots[i, 2];
                Mesh mesh = s_rocks[i % s_rocks.Length];
                Quaternion turn = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                int kind = (int)spots[i, 3];
                string batch = kind == 0 ? "RockTan" : kind == 1 ? "RockPurple" : "RockBlue";
                Material material = kind == 0 ? tan : kind == 1 ? purple : blue;
                Add(batch, material, mesh, Matrix4x4.TRS(at + Vector3.up * (size * 0.22f + OnBank(at)), turn, new Vector3(size, size * 0.8f, size * 0.9f)));
                Shadow(at + new Vector3(-0.25f * size, 0f, 0.08f * size), size * 2.4f, size * 2.1f);
            }
        }

        /// <summary>The height of the grassy bank under a point (0 off the banks).</summary>
        private static float OnBank(Vector3 at)
        {
            return (Mathf.Abs(at.x) > 5.0f && at.z > 18f && at.z < 31f ? BANK_HEIGHT : 0f);
        }

        private static void Pots()
        {
            Material clay = PlainMaterial("Clay", CLAY);
            float[,] spots = { { -6.9f, 21.4f, 0.55f }, { -7.6f, 22.5f, 0.45f }, { -6.3f, 22.4f, 0.4f }, { 7.2f, 27.0f, 0.5f }, { 8.0f, 28.0f, 0.4f } };
            for (int i = 0; i < spots.GetLength(0); i++)
            {
                Vector3 at = new Vector3(spots[i, 0], 0f, spots[i, 1]);
                float size = spots[i, 2];
                at.y = OnBank(at);
                Add("Clay", clay, s_sphere, Matrix4x4.TRS(at + Vector3.up * size * 0.5f, Quaternion.identity, new Vector3(size, size * 0.95f, size)));
                Add("Clay", clay, s_cylinder, Matrix4x4.TRS(at + Vector3.up * size * 0.98f, Quaternion.identity, new Vector3(size * 0.62f, size * 0.05f, size * 0.62f)));
                Shadow(at + new Vector3(-0.2f * size, 0f, 0.05f * size), size * 2.3f, size * 2f);
            }
        }

        /// <summary>Little coloured stones on the sand, denser near the shore, a few on the lane's edges.</summary>
        private static void Pebbles(float laneHalfWidth)
        {
            Material[] materials = new Material[PEBBLES.Length];
            for (int i = 0; i < PEBBLES.Length; i++)
            {
                materials[i] = PlainMaterial("Pebble" + i, PEBBLES[i]);
            }
            for (int i = 0; i < 46; i++)
            {
                float z = Random.Range(-7f, 46f);
                float side = Random.value < 0.5f ? -1f : 1f;
                float shore = SceneryMeshes.Shore(z, side);
                // two thirds beside the lane, one third on its edges
                float x = i % 3 == 0 ? Random.Range(laneHalfWidth - 1.3f, laneHalfWidth - 0.2f) : Random.Range(laneHalfWidth + 0.3f, shore - 0.4f);
                float size = Random.Range(0.1f, 0.2f);
                int colour = Random.Range(0, PEBBLES.Length);
                Add("Pebble" + colour, materials[colour], s_pebble, Matrix4x4.TRS(new Vector3(side * x, 0f, z), Quaternion.Euler(0f, Random.Range(0f, 360f), 0f), new Vector3(size, size * 0.55f, size * 0.85f)));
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
