using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using MobControl.Rendering;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Builds the crowd's soldier. Voodoo's kit has the Normie run cycle (a Mixamo skeleton) but no mesh, so the body is
    /// made here from a few low-poly tubes laid along the bones, posed at evenly spaced times of the clip. The result is
    /// a handful of static meshes, one per frame: the crowd renderer copies them, so no skinning runs at play time
    /// (hundreds of SkinnedMeshRenderers would sink a low-end phone, and Luna has no GPU skinning instancing anyway).
    /// Batch (graphics needed for the preview): -executeMethod MobControl.EditorTools.SoldierBaker.Run
    /// </summary>
    public static class SoldierBaker
    {
        private const string CLIP_MODEL = "Assets/_MobControl/Art/Models/Normie_Run_01.fbx";
        private const string OUTPUT = "Assets/_MobControl/Art/Models/Soldier_Run.asset";
        private const string REST_MODEL = "Assets/_MobControl/Art/Models/Normie_Idle.fbx";
        private const string REST_OUTPUT = "Assets/_MobControl/Art/Models/Soldier_Rest.asset";
        private const string BRUTE_OUTPUT = "Assets/_MobControl/Art/Models/Champion_Rest.asset";
        private const string PREVIEW = "Logs/soldier_preview.png";

        private const int FRAMES = 8;
        // Height of a soldier in metres; the cannon is 2.3 m tall, units in the game reach about half of it.
        private const float HEIGHT = 1.1f;
        // Mob Control's units are chubby: thick limbs, a big round head, no neck, no hands.
        private const float LIMB_RADIUS = 0.1f;
        private const float BODY_RADIUS = 0.24f;
        private const float HEAD_RADIUS = 0.31f;
        // The cat head, in metres, as seen from the game's camera: half width, half height (ears not counted), half
        // depth along the view, and how far the ear tips stand above the round outline. The camera's pitch (53 degrees)
        // gives the view axis the head is built around.
        private const float HEAD_WIDTH = 0.26f;
        private const float HEAD_HEIGHT = 0.205f;
        private const float HEAD_DEPTH = 0.23f;
        private const float EAR_HEIGHT = 0.12f;
        private const float VIEW_PITCH = 53f;
        // Six sides on the limbs, nine on the body: round from the game's camera without a faceted outline.
        private const int LIMB_SIDES = 6;
        private const int BODY_SIDES = 9;

        [MenuItem("Mob Control/Bake/Soldier run frames")]
        public static void Run()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(CLIP_MODEL);
            AnimationClip clip = LoadClip(CLIP_MODEL);
            if (model == null || clip == null)
            {
                Debug.LogError("[Soldier] Missing " + CLIP_MODEL + " or its clip");
                return;
            }

            Vector3[][] poses = SamplePoses(model, clip, FRAMES);
            Mesh[] meshes = BuildMeshes(poses);
            SaveMeshes(meshes);
            BakeRest();
            WritePreview(meshes);
            Debug.Log("[Soldier] " + FRAMES + " frames, " + meshes[0].vertexCount + " vertices, "
                + (meshes[0].triangles.Length / 3) + " triangles each, clip " + clip.length.ToString("F2") + " s");
        }

        /// <summary>
        /// The soldier for the GPU crowd: one standing pose (the idle clip's first frame) whose arms and legs carry,
        /// per vertex, the joint they swing around and which way (uv0.x: +1 or -1, uv1: the joint's height and depth).
        /// The crowd shader swings them with a sine, so the run is animated on the graphics chip, not in JavaScript.
        /// </summary>
        [MenuItem("Mob Control/Bake/Soldier rest pose (GPU crowd)")]
        public static void BakeRest()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(REST_MODEL);
            AnimationClip clip = LoadClip(REST_MODEL);
            if (model == null || clip == null)
            {
                Debug.LogError("[Soldier] Missing " + REST_MODEL + " or its clip");
                return;
            }
            Vector3[][] pose = SamplePoses(model, clip, 1);
            Vector3[] p = Normalise(pose[0], ScaleOf(pose[0]), FloorOf(pose));
            MeshBuilder builder = new MeshBuilder();
            AddBody(builder, p, true);
            // the shadow under the soldier: an opaque dark disc on the sand (tag 2: the shader neither swings nor lights it)
            builder.Disc(new Vector3(0f, 0.02f, 0.02f), 0.27f, 12);
            builder.Tag(2f, Vector3.zero);
            Mesh mesh = builder.ToMesh();
            mesh.name = "Soldier_Rest";

            // plain arrays, not a Mesh asset: Luna's mesh pipeline would merge close vertices and lose the tags
            SoldierMeshData data = AssetDatabase.LoadAssetAtPath<SoldierMeshData>(REST_OUTPUT);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<SoldierMeshData>();
                AssetDatabase.CreateAsset(data, REST_OUTPUT);
            }
            data.Vertices = mesh.vertices;
            data.Normals = mesh.normals;
            data.Swing = mesh.uv;
            data.Joint = mesh.uv2;
            data.Triangles = mesh.triangles;
            data.Ao = BakeAo(mesh);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log("[Soldier] Rest pose: " + mesh.vertexCount + " vertices, " + (mesh.triangles.Length / 3) + " triangles");
        }

        /// <summary>
        /// The champion, as the game's: not a big soldier but a brute. A boxy torso, a small pink head, big forearms
        /// ending in cube fists, thick legs, blue cuffs and belt. Arms and legs swing like the soldier's (the crowd
        /// shader); the blue parts carry the Accent flag 1, the head 0.5.
        /// </summary>
        [MenuItem("Mob Control/Bake/Champion rest pose (GPU crowd)")]
        public static void BakeBrute()
        {
            MeshBuilder builder = new MeshBuilder();
            // The game's brute seen from its high camera: a boxy torso, thick legs, big square forearms raised in front
            // ending in cube fists, blue cuffs at wrists and ankles and a blue belt, a small pink head. Rounded boxes
            // (Blob), not spheres: the round version read as a starfish of sausages.
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 hip = new Vector3(side * 0.2f, 0.46f, 0f);
                builder.Blob(new Vector3(side * 0.21f, 0.3f, 0.01f), new Vector3(0.18f, 0.2f, 0.18f), 0.6f);
                builder.Blob(new Vector3(side * 0.22f, 0.07f, 0.06f), new Vector3(0.18f, 0.09f, 0.21f), 0.55f);
                int cuff = builder.Count;
                builder.Blob(new Vector3(side * 0.215f, 0.16f, 0.02f), new Vector3(0.195f, 0.055f, 0.195f), 0.5f);
                builder.Accent(cuff, 1f);
                builder.Tag(side, hip);
            }
            // the torso: broad shoulders over a narrower waist, the belt round the waist
            builder.Blob(new Vector3(0f, 0.86f, 0.04f), new Vector3(0.44f, 0.3f, 0.3f), 0.68f);
            builder.Blob(new Vector3(0f, 0.56f, 0.01f), new Vector3(0.34f, 0.17f, 0.25f), 0.62f);
            int belt = builder.Count;
            builder.Blob(new Vector3(0f, 0.5f, 0.01f), new Vector3(0.36f, 0.07f, 0.27f), 0.55f);
            builder.Accent(belt, 1f);
            // a small head sunk between the shoulders, pink as the game's
            int head = builder.Count;
            builder.Blob(new Vector3(0f, 1.16f, 0.04f), new Vector3(0.15f, 0.13f, 0.14f), 0.85f);
            builder.Accent(head, 0.5f);
            builder.Tag(0f, Vector3.zero);
            // arms: as the game's brute, reaching forward up the lane: a short upper arm out to the side, a long thick
            // forearm ahead of the body, a blue cuff behind a big square fist
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 shoulder = new Vector3(side * 0.46f, 0.98f, 0f);
                Vector3 elbow = new Vector3(side * 0.7f, 0.92f, 0.2f);
                Vector3 wrist = new Vector3(side * 0.82f, 1.12f, 0.55f);
                // one tube through the elbow: two separate ones left a gap at the bend
                builder.Tube(new[] { shoulder, elbow, wrist }, 0.155f, 10);
                Vector3 along = (wrist - elbow).normalized;
                int cuff = builder.Count;
                builder.Tube(new[] { wrist - along * 0.05f, wrist + along * 0.05f }, 0.185f, 10, 0.1f);
                builder.Accent(cuff, 1f);
                builder.Blob(wrist + along * 0.17f, new Vector3(0.18f, 0.17f, 0.17f), 0.62f);
                builder.Tag(-side * 1.2f, shoulder);
            }
            builder.Disc(new Vector3(0f, 0.02f, 0.02f), 0.55f, 24);
            builder.Tag(2f, Vector3.zero);
            Mesh mesh = builder.ToMesh();
            mesh.name = "Champion_Rest";
            // champions are drawn 16 per batch (GameSceneBuilder) with 16-bit indices: 4095 vertices at most; smooth
            // and round as the game's (Ugo, 2026-12-10: the low-poly brute looked faceted)
            if (mesh.vertexCount > 4095)
            {
                Debug.LogError("[Soldier] Champion has " + mesh.vertexCount + " vertices: over 4095, a batch of 16 would overflow its indices");
            }
            SoldierMeshData data = AssetDatabase.LoadAssetAtPath<SoldierMeshData>(BRUTE_OUTPUT);
            if (data == null)
            {
                data = ScriptableObject.CreateInstance<SoldierMeshData>();
                AssetDatabase.CreateAsset(data, BRUTE_OUTPUT);
            }
            data.Vertices = mesh.vertices;
            data.Normals = mesh.normals;
            data.Swing = mesh.uv;
            data.Joint = mesh.uv2;
            data.Triangles = mesh.triangles;
            data.Ao = BakeAo(mesh);
            data.Accent = builder.AccentArray();
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log("[Soldier] Champion: " + mesh.vertexCount + " vertices, " + (mesh.triangles.Length / 3) + " triangles");
        }

        /// <summary>The soldier's own occlusion: arms against the body, the neck under the head, legs near the sand.</summary>
        private static float[] BakeAo(Mesh mesh)
        {
            Vector3[] vertices = mesh.vertices;
            Vector2[] tags = mesh.uv;
            int[] triangles = mesh.triangles;
            System.Collections.Generic.List<Vector3> body = new System.Collections.Generic.List<Vector3>();
            for (int t = 0; t < triangles.Length; t += 3)
            {
                // the shadow disc on the sand is not part of the body
                if (IsDisc(tags[triangles[t]].x))
                {
                    continue;
                }
                body.Add(vertices[triangles[t]]);
                body.Add(vertices[triangles[t + 1]]);
                body.Add(vertices[triangles[t + 2]]);
            }
            float[] ao = AoBaker.Bake(vertices, mesh.normals, body, 0.35f, 0f, true);
            for (int v = 0; v < ao.Length; v++)
            {
                if (IsDisc(tags[v].x))
                {
                    ao[v] = 1f;
                }
            }
            return (ao);
        }

        // tag 2 is the shadow disc, 3 the head (see Crowd.shader)
        private static bool IsDisc(float tag)
        {
            return (tag > 1.5f && tag < 2.5f);
        }

        private static Vector3[][] SamplePoses(GameObject model, AnimationClip clip, int count)
        {
            GameObject rig = Object.Instantiate(model);
            Dictionary<string, Transform> bones = new Dictionary<string, Transform>();
            foreach (Transform bone in rig.GetComponentsInChildren<Transform>())
            {
                // "mixamorig:LeftArm" -> "LeftArm"
                string name = bone.name;
                int colon = name.LastIndexOf(':');
                bones[colon >= 0 ? name.Substring(colon + 1) : name] = bone;
            }

            Vector3[][] poses = new Vector3[count][];
            AnimationMode.StartAnimationMode();
            for (int f = 0; f < count; f++)
            {
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(rig, clip, clip.length * f / count);
                AnimationMode.EndSampling();
                poses[f] = ReadJoints(bones);
            }
            AnimationMode.StopAnimationMode();
            Object.DestroyImmediate(rig);
            return (poses);
        }

        private static AnimationClip LoadClip(string path)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                AnimationClip clip = asset as AnimationClip;
                if (clip != null && !clip.name.StartsWith("__preview__"))
                {
                    return (clip);
                }
            }
            return (null);
        }

        // The joints the body is made of, in a fixed order (see Joint).
        private static readonly string[] JOINT_BONES =
        {
            "Hips", "Spine2", "Neck", "Head", "HeadTop_End",
            "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand",
            "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot",
        };

        private enum Joint
        {
            Hips, Chest, Neck, Head, HeadTop,
            LShoulder, LElbow, LHand, RShoulder, RElbow, RHand,
            LHip, LKnee, LFoot, RHip, RKnee, RFoot,
        }

        private static Vector3[] ReadJoints(Dictionary<string, Transform> bones)
        {
            Vector3[] joints = new Vector3[JOINT_BONES.Length];
            for (int i = 0; i < joints.Length; i++)
            {
                Transform bone;
                joints[i] = bones.TryGetValue(JOINT_BONES[i], out bone) ? bone.position : Vector3.zero;
            }
            return (joints);
        }

        private static Mesh[] BuildMeshes(Vector3[][] poses)
        {
            // One scale and one floor for every frame, so the run keeps its bounce.
            float scale = ScaleOf(poses[0]);
            float floor = FloorOf(poses);
            Mesh[] meshes = new Mesh[poses.Length];
            for (int f = 0; f < poses.Length; f++)
            {
                MeshBuilder builder = new MeshBuilder();
                AddBody(builder, Normalise(poses[f], scale, floor), false);
                Mesh mesh = builder.ToMesh();
                mesh.name = "Soldier_Run_" + f;
                meshes[f] = mesh;
            }
            return (meshes);
        }

        private static float ScaleOf(Vector3[] pose)
        {
            float height = pose[(int)Joint.HeadTop].y - Mathf.Min(pose[(int)Joint.LFoot].y, pose[(int)Joint.RFoot].y);
            return (HEIGHT / Mathf.Max(height, 0.0001f));
        }

        private static float FloorOf(Vector3[][] poses)
        {
            float floor = float.MaxValue;
            for (int f = 0; f < poses.Length; f++)
            {
                floor = Mathf.Min(floor, Mathf.Min(poses[f][(int)Joint.LFoot].y, poses[f][(int)Joint.RFoot].y));
            }
            return (floor);
        }

        /// <summary>Metres, feet on the ground, hips over the origin: the hips' drift is removed (the crowd moves the
        /// unit, the clip must run on the spot).</summary>
        private static Vector3[] Normalise(Vector3[] pose, float scale, float floor)
        {
            Vector3 hips = pose[(int)Joint.Hips];
            Vector3[] p = new Vector3[pose.Length];
            for (int i = 0; i < p.Length; i++)
            {
                Vector3 j = pose[i];
                // the foot joint is the ankle: lift by the limb's radius so feet touch the ground
                p[i] = new Vector3(j.x - hips.x, j.y - floor, j.z - hips.z) * scale + Vector3.up * LIMB_RADIUS;
            }
            return (p);
        }

        private static void AddBody(MeshBuilder builder, Vector3[] p, bool tagSwing)
        {
            // No neck: the head sits on the body along the neck's direction, as in the game.
            Vector3 neckDirection = (p[(int)Joint.Head] - p[(int)Joint.Neck]).normalized;
            Vector3 head = p[(int)Joint.Neck] + neckDirection * HEAD_RADIUS * 0.85f;
            // The body starts a little above the hips so its round end does not swallow the thighs.
            Vector3 bodyBottom = Vector3.Lerp(p[(int)Joint.Hips], p[(int)Joint.Neck], 0.2f);
            // the game's body is narrow under its big head (about 0.6 of the head's width from behind)
            builder.Tube(new[] { bodyBottom, p[(int)Joint.Neck] }, BODY_RADIUS * 0.7f, BODY_SIDES);
            builder.Tag(0f, Vector3.zero);
            // The game's head and ears are ONE cat-head silhouette seen from its high camera (a dome with cones on top
            // read as horns, five tries). So the head is built around the camera's view axis: its outline across the
            // view is the cat head drawn in 2D, its depth along the view a rounded bulge. Tag 3: the crowd shader
            // never flips it for the team that faces the camera, so both teams show the same outline.
            builder.CatHead(head, HEAD_WIDTH, HEAD_HEIGHT, HEAD_DEPTH, EAR_HEIGHT, VIEW_PITCH);
            builder.Tag(3f, new Vector3(0f, head.y, head.z));
            builder.Tag(0f, Vector3.zero);
            // Each arm swings with the opposite leg, as in a run. The game's arms are thin and held straight out from
            // the body, a little below the horizontal, so from its high camera they poke out on both sides under the
            // head (thick arms angled down read as flaps). Their swing is 1.4x a leg's (the shader takes the size of
            // the tag as the amplitude).
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 shoulder = p[side < 0 ? (int)Joint.RShoulder : (int)Joint.LShoulder];
                shoulder.y = Mathf.Min(shoulder.y, head.y - HEAD_RADIUS * 0.6f);
                shoulder.x = Mathf.Sign(shoulder.x == 0f ? side : shoulder.x) * BODY_RADIUS * 0.55f;
                Vector3 outward = new Vector3(Mathf.Sign(shoulder.x) * Mathf.Cos(18f * Mathf.Deg2Rad), -Mathf.Sin(18f * Mathf.Deg2Rad), 0.1f).normalized;
                Vector3 elbow = shoulder + outward * 0.15f;
                Vector3 hand = shoulder + outward * 0.29f;
                builder.Tube(new[] { shoulder, elbow, hand }, LIMB_RADIUS * 0.7f, LIMB_SIDES);
                builder.Tag(side > 0 ? 1.4f : -1.4f, shoulder);
            }
            builder.Tube(new[] { p[(int)Joint.LHip], p[(int)Joint.LKnee], p[(int)Joint.LFoot] }, LIMB_RADIUS * 0.9f, LIMB_SIDES);
            builder.Tag(-1f, p[(int)Joint.LHip]);
            builder.Tube(new[] { p[(int)Joint.RHip], p[(int)Joint.RKnee], p[(int)Joint.RFoot] }, LIMB_RADIUS * 0.9f, LIMB_SIDES);
            builder.Tag(1f, p[(int)Joint.RHip]);
            if (!tagSwing)
            {
                builder.ClearTags();
            }
        }

        private static void SaveMeshes(Mesh[] meshes)
        {
            // One asset holding every frame, so the renderer references a single file.
            SoldierFrames frames = AssetDatabase.LoadAssetAtPath<SoldierFrames>(OUTPUT);
            if (frames != null)
            {
                foreach (Object sub in AssetDatabase.LoadAllAssetRepresentationsAtPath(OUTPUT))
                {
                    Object.DestroyImmediate(sub, true);
                }
            }
            else
            {
                frames = ScriptableObject.CreateInstance<SoldierFrames>();
                AssetDatabase.CreateAsset(frames, OUTPUT);
            }
            for (int i = 0; i < meshes.Length; i++)
            {
                AssetDatabase.AddObjectToAsset(meshes[i], frames);
            }
            frames.Frames = meshes;
            EditorUtility.SetDirty(frames);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Every frame side by side and a small crowd, from the game's camera angle, to judge the look.</summary>
        private static void WritePreview(Mesh[] meshes)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }
            EditorSettings.asyncShaderCompilation = false;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Material blue = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
            blue.SetColor("_BaseColor", new Color(0.15f, 0.42f, 1f));
            Material red = new Material(blue);
            red.SetColor("_BaseColor", new Color(1f, 0.25f, 0.25f));
            Material ground = new Material(blue);
            ground.SetColor("_BaseColor", new Color(0.62f, 0.66f, 0.74f));

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            floor.GetComponent<Renderer>().sharedMaterial = ground;
            floor.transform.localScale = new Vector3(3f, 1f, 3f);

            for (int i = 0; i < meshes.Length; i++)
            {
                Place(meshes[i], blue, new Vector3((i - (meshes.Length - 1) * 0.5f) * 0.9f, 0f, 3.5f), false);
            }
            // a small blue mob running up and a red one running down, frames mixed like the crowd will do
            for (int i = 0; i < 40; i++)
            {
                float x = (i % 8 - 3.5f) * 0.55f + (i / 8 % 2) * 0.25f;
                float z = -1.2f - (i / 8) * 0.6f;
                Place(meshes[(i * 3) % meshes.Length], blue, new Vector3(x - 1.8f, 0f, z), false);
                Place(meshes[(i * 5) % meshes.Length], red, new Vector3(x + 2.6f, 0f, z + 1.5f), true);
            }

            GameObject sunObject = new GameObject("Sun");
            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.intensity = 0.9f;
            sunObject.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.36f, 0.45f);

            Camera camera = new GameObject("Camera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.78f, 0.98f);
            camera.fieldOfView = 40f;
            camera.transform.SetPositionAndRotation(new Vector3(0f, 6.5f, -9f), Quaternion.Euler(32f, 0f, 0f));

            Directory.CreateDirectory("Logs");
            Shoot(camera, PREVIEW);
            // the run cycle seen from the side: the frame row, left to right is first to last frame
            foreach (MeshRenderer unit in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (unit.name.StartsWith("Soldier_Run"))
                {
                    Object.DestroyImmediate(unit.gameObject);
                }
            }
            camera.fieldOfView = 30f;
            camera.transform.rotation = Quaternion.identity;
            for (int i = 0; i < meshes.Length; i++)
            {
                Place(meshes[i], blue, new Vector3((i - (meshes.Length - 1) * 0.5f) * 0.9f, 0f, 3.5f), false).transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            }
            camera.transform.position = new Vector3(0f, 0.6f, -6f);
            Shoot(camera, PREVIEW.Replace(".png", "_side.png"));
        }

        private static void Shoot(Camera camera, string path)
        {
            RenderTexture target = new RenderTexture(1200, 800, 24);
            camera.targetTexture = target;
            camera.Render();
            camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            RenderTexture.active = null;
            camera.targetTexture = null;
            File.WriteAllBytes(path, image.EncodeToPNG());
        }

        private static GameObject Place(Mesh mesh, Material material, Vector3 position, bool facingCamera)
        {
            GameObject unit = new GameObject(mesh.name);
            unit.AddComponent<MeshFilter>().sharedMesh = mesh;
            unit.AddComponent<MeshRenderer>().sharedMaterial = material;
            unit.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, facingCamera ? 180f : 0f, 0f));
            return (unit);
        }

        /// <summary>Low-poly tubes and spheres into one vertex and index list.</summary>
        private sealed class MeshBuilder
        {
            private readonly List<Vector3> _vertices = new List<Vector3>();
            private readonly List<int> _triangles = new List<int>();
            private readonly List<Vector2> _swing = new List<Vector2>();
            private readonly List<Vector2> _pivot = new List<Vector2>();
            // normals set by hand (the cat head), kept over the recalculated ones
            private readonly Dictionary<int, Vector3> _normals = new Dictionary<int, Vector3>();
            private readonly List<int> _accentFrom = new List<int>();
            private readonly List<int> _accentTo = new List<int>();
            // 1 the champion's blue, 0.5 its pink head (Crowd.shader reads the vertex colour's blue channel)
            private readonly List<float> _accentValue = new List<float>();

            public int Count { get { return (_vertices.Count); } }

            /// <summary>Every vertex added since `from` is drawn in the accent colour.</summary>
            public void Accent(int from, float value)
            {
                _accentFrom.Add(from);
                _accentTo.Add(_vertices.Count);
                _accentValue.Add(value);
            }

            public float[] AccentArray()
            {
                float[] accent = new float[_vertices.Count];
                for (int r = 0; r < _accentFrom.Count; r++)
                {
                    for (int v = _accentFrom[r]; v < _accentTo[r]; v++)
                    {
                        accent[v] = _accentValue[r];
                    }
                }
                return (accent);
            }

            /// <summary>Marks every vertex added since the last tag: its swing direction and the joint it turns
            /// around (height and depth only: limbs swing forward and back, around the side axis).</summary>
            public void Tag(float direction, Vector3 joint)
            {
                while (_swing.Count < _vertices.Count)
                {
                    _swing.Add(new Vector2(direction, 0f));
                    _pivot.Add(new Vector2(joint.y, joint.z));
                }
            }

            public void ClearTags()
            {
                _swing.Clear();
                _pivot.Clear();
            }

            /// <summary>A tube through the points (one ring per point, shared at the joints so elbows and knees bend
            /// without a gap), closed by a single tip vertex at each end.</summary>
            public void Tube(Vector3[] points, float radius, int sides)
            {
                Tube(points, radius, sides, 1f);
            }

            /// <summary>capLength: how far each end's tip stands out, in radii (a band round a limb wants flat ends).</summary>
            public void Tube(Vector3[] points, float radius, int sides, float capLength)
            {
                int first = _vertices.Count;
                Vector3 axis = (points[points.Length - 1] - points[0]).normalized;
                Vector3 side = Vector3.Cross(axis, Vector3.forward);
                if (side.sqrMagnitude < 0.01f)
                {
                    side = Vector3.Cross(axis, Vector3.right);
                }
                for (int p = 0; p < points.Length; p++)
                {
                    // each ring faces the average direction of the segments around it
                    Vector3 before = p > 0 ? points[p] - points[p - 1] : points[1] - points[0];
                    Vector3 after = p < points.Length - 1 ? points[p + 1] - points[p] : before;
                    Vector3 direction = (before.normalized + after.normalized).normalized;
                    Vector3 u = Vector3.Cross(direction, side).normalized;
                    Vector3 v = Vector3.Cross(direction, u).normalized;
                    for (int s = 0; s < sides; s++)
                    {
                        float angle = s * Mathf.PI * 2f / sides;
                        _vertices.Add(points[p] + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius);
                    }
                }
                for (int p = 0; p < points.Length - 1; p++)
                {
                    for (int s = 0; s < sides; s++)
                    {
                        int a = first + p * sides + s;
                        int b = first + p * sides + (s + 1) % sides;
                        int c = a + sides;
                        int d = b + sides;
                        AddTriangle(a, c, b);
                        AddTriangle(b, c, d);
                    }
                }
                Vector3 startDirection = (points[0] - points[1]).normalized;
                Vector3 endDirection = (points[points.Length - 1] - points[points.Length - 2]).normalized;
                Cap(first, sides, points[0] + startDirection * radius * capLength, true);
                Cap(first + (points.Length - 1) * sides, sides, points[points.Length - 1] + endDirection * radius * capLength, false);
            }

            /// <summary>A cone from a round base to a point (an ear): a ring and its tip, the base closed.</summary>
            public void Cone(Vector3 baseCentre, Vector3 tip, float radius, int sides)
            {
                int first = _vertices.Count;
                Vector3 axis = (tip - baseCentre).normalized;
                Vector3 u = Vector3.Cross(axis, Vector3.forward).normalized;
                if (u.sqrMagnitude < 0.01f)
                {
                    u = Vector3.Cross(axis, Vector3.right).normalized;
                }
                Vector3 v = Vector3.Cross(axis, u).normalized;
                for (int s = 0; s < sides; s++)
                {
                    float angle = s * Mathf.PI * 2f / sides;
                    _vertices.Add(baseCentre + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius);
                }
                int tipIndex = _vertices.Count;
                _vertices.Add(tip);
                int centreIndex = _vertices.Count;
                _vertices.Add(baseCentre);
                for (int s = 0; s < sides; s++)
                {
                    int a = first + s;
                    int b = first + (s + 1) % sides;
                    AddTriangle(a, tipIndex, b);
                    AddTriangle(a, b, centreIndex);
                }
            }

            /// <summary>
            /// A cat head built around the camera's view axis (pitch in degrees, the camera looking down the lane): a
            /// sphere whose poles face toward and away from the camera, its outline across the view stretched to the
            /// cat's: a rounded box with two broad triangular ears rising from its top corners. Seen from the game's
            /// camera, head and ears are one silhouette; the face toward the camera bulges round for the shading.
            /// </summary>
            public void CatHead(Vector3 centre, float halfWidth, float halfHeight, float halfDepth, float earHeight, float pitch)
            {
                float radians = pitch * Mathf.Deg2Rad;
                Vector3 right = Vector3.right;
                Vector3 up = new Vector3(0f, Mathf.Cos(radians), Mathf.Sin(radians));
                Vector3 toCamera = new Vector3(0f, Mathf.Sin(radians), -Mathf.Cos(radians));
                // around the outline (0 is the screen's up, clockwise): dense over the ears, sparse round the chin the
                // body hides
                float[] half = { 0f, 9f, 17f, 24f, 29f, 33f, 37f, 43f, 52f, 63f, 76f, 92f, 110f, 130f, 155f };
                List<float> around = new List<float>();
                for (int i = 0; i < half.Length; i++)
                {
                    around.Add(half[i]);
                }
                around.Add(180f);
                for (int i = half.Length - 1; i > 0; i--)
                {
                    around.Add(360f - half[i]);
                }
                // from the camera's pole to the far one; 90 is the outline itself; the far half is never seen
                float[] rings = { 30f, 60f, 90f, 125f, 155f };
                int first = _vertices.Count;
                _vertices.Add(centre + toCamera * halfDepth);
                _normals[first] = toCamera;
                for (int r = 0; r < rings.Length; r++)
                {
                    float polar = rings[r] * Mathf.Deg2Rad;
                    for (int a = 0; a < around.Count; a++)
                    {
                        Vector2 outline = CatOutline(around[a], halfWidth, halfHeight, earHeight);
                        _vertices.Add(centre + (right * outline.x + up * outline.y) * Mathf.Sin(polar) + toCamera * (Mathf.Cos(polar) * halfDepth));
                        // shaded as the round head under the ears: the ears carry on the head's own light, as the game's,
                        // and the outline's corners leave no creases running to the middle
                        float t = around[a] * Mathf.Deg2Rad;
                        Vector3 normal = right * (Mathf.Sin(polar) * Mathf.Sin(t) / halfWidth) + up * (Mathf.Sin(polar) * Mathf.Cos(t) / halfHeight) + toCamera * (Mathf.Cos(polar) / halfDepth);
                        _normals[_vertices.Count - 1] = normal.normalized;
                    }
                }
                int far = _vertices.Count;
                _vertices.Add(centre - toCamera * halfDepth);
                _normals[far] = -toCamera;
                int count = around.Count;
                for (int a = 0; a < count; a++)
                {
                    int next = (a + 1) % count;
                    AddTriangle(first, first + 1 + a, first + 1 + next);
                    for (int r = 0; r < rings.Length - 1; r++)
                    {
                        int i0 = first + 1 + r * count + a;
                        int i1 = first + 1 + r * count + next;
                        AddTriangle(i0, i0 + count, i1);
                        AddTriangle(i1, i0 + count, i1 + count);
                    }
                    int last = first + 1 + (rings.Length - 1) * count;
                    AddTriangle(far, last + next, last + a);
                }
            }

            /// <summary>A point of the cat's outline at an angle (degrees from up, clockwise): a slightly square round
            /// head, plus an ear on each top corner whose flanks fall straight to a broad base and whose tip is just
            /// rounded.</summary>
            private static Vector2 CatOutline(float degrees, float halfWidth, float halfHeight, float earHeight)
            {
                float t = degrees * Mathf.Deg2Rad;
                float sx = Mathf.Sin(t);
                float sy = Mathf.Cos(t);
                // superellipse, exponent 2.6: rounder than a box, fuller in the corners than an ellipse
                float n = 2.6f;
                float r = Mathf.Pow(Mathf.Pow(Mathf.Abs(sx) / halfWidth, n) + Mathf.Pow(Mathf.Abs(sy) / halfHeight, n), -1f / n);
                // the ear: a triangle in angle, centred 33 degrees off the top, its base 2 x 28 degrees wide
                float fromTip = Mathf.Abs(Mathf.Abs(Mathf.DeltaAngle(0f, degrees)) - EAR_ANGLE);
                float ear = Mathf.Clamp01(1f - Mathf.Sqrt(fromTip * fromTip + 25f) / EAR_HALF_BASE);
                r += earHeight * ear;
                return (new Vector2(sx * r, sy * r));
            }

            private const float EAR_ANGLE = 33f;
            private const float EAR_HALF_BASE = 28f;

            /// <summary>A flat disc facing up (a fan around its centre).</summary>
            public void Disc(Vector3 centre, float radius, int sides)
            {
                int centreIndex = _vertices.Count;
                _vertices.Add(centre);
                for (int s = 0; s < sides; s++)
                {
                    float angle = s * Mathf.PI * 2f / sides;
                    _vertices.Add(centre + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius));
                }
                for (int s = 0; s < sides; s++)
                {
                    AddTriangle(centreIndex, centreIndex + 1 + (s + 1) % sides, centreIndex + 1 + s);
                }
            }

            /// <summary>A rounded box: a sphere pushed toward a cube (squareness 1 is the sphere, lower is boxier), then
            /// stretched to the given half sizes. Shared vertices, so the normals stay smooth: a toy's soft edges.</summary>
            public void Blob(Vector3 centre, Vector3 radii, float squareness)
            {
                int first = _vertices.Count;
                Sphere(Vector3.zero, 1f, 12, 8);
                for (int v = first; v < _vertices.Count; v++)
                {
                    Vector3 d = _vertices[v];
                    Vector3 boxy = new Vector3(Mathf.Sign(d.x) * Mathf.Pow(Mathf.Abs(d.x), squareness), Mathf.Sign(d.y) * Mathf.Pow(Mathf.Abs(d.y), squareness), Mathf.Sign(d.z) * Mathf.Pow(Mathf.Abs(d.z), squareness));
                    _vertices[v] = centre + Vector3.Scale(boxy, radii);
                }
            }

            /// <summary>A sphere stretched to the given radii along x, y and z.</summary>
            public void Ellipsoid(Vector3 centre, Vector3 radii, int sides, int rings)
            {
                int first = _vertices.Count;
                Sphere(centre, 1f, sides, rings);
                for (int v = first; v < _vertices.Count; v++)
                {
                    _vertices[v] = centre + Vector3.Scale(_vertices[v] - centre, radii);
                }
            }

            public void Sphere(Vector3 centre, float radius, int sides, int rings)
            {
                int top = _vertices.Count;
                _vertices.Add(centre + Vector3.up * radius);
                for (int r = 1; r < rings; r++)
                {
                    float polar = Mathf.PI * r / rings;
                    for (int s = 0; s < sides; s++)
                    {
                        float angle = s * Mathf.PI * 2f / sides;
                        _vertices.Add(centre + new Vector3(Mathf.Sin(polar) * Mathf.Cos(angle), Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(angle)) * radius);
                    }
                }
                int bottom = _vertices.Count;
                _vertices.Add(centre + Vector3.down * radius);
                for (int s = 0; s < sides; s++)
                {
                    int next = (s + 1) % sides;
                    AddTriangle(top, top + 1 + next, top + 1 + s);
                    for (int r = 0; r < rings - 2; r++)
                    {
                        int a = top + 1 + r * sides + s;
                        int b = top + 1 + r * sides + next;
                        AddTriangle(a, b, a + sides);
                        AddTriangle(b, b + sides, a + sides);
                    }
                    int last = top + 1 + (rings - 2) * sides;
                    AddTriangle(bottom, last + s, last + next);
                }
            }

            private void Cap(int ring, int sides, Vector3 tip, bool start)
            {
                int tipIndex = _vertices.Count;
                _vertices.Add(tip);
                for (int s = 0; s < sides; s++)
                {
                    int a = ring + s;
                    int b = ring + (s + 1) % sides;
                    if (start)
                    {
                        AddTriangle(tipIndex, a, b);
                    }
                    else
                    {
                        AddTriangle(tipIndex, b, a);
                    }
                }
            }

            private void AddTriangle(int a, int b, int c)
            {
                _triangles.Add(a);
                _triangles.Add(b);
                _triangles.Add(c);
            }

            public Mesh ToMesh()
            {
                Mesh mesh = new Mesh();
                mesh.SetVertices(_vertices);
                mesh.SetTriangles(_triangles, 0);
                if (_swing.Count == _vertices.Count)
                {
                    mesh.SetUVs(0, _swing);
                    mesh.SetUVs(1, _pivot);
                }
                mesh.RecalculateNormals();
                if (_normals.Count > 0)
                {
                    Vector3[] normals = mesh.normals;
                    foreach (KeyValuePair<int, Vector3> pair in _normals)
                    {
                        normals[pair.Key] = pair.Value;
                    }
                    mesh.normals = normals;
                }
                mesh.RecalculateBounds();
                return (mesh);
            }
        }
    }
}
