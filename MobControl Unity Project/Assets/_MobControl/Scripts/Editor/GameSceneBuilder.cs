using System.Collections.Generic;
using System.IO;
using MobControl.Gameplay;
using MobControl.Playable;
using MobControl.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Builds the whole playable scene from code, so it can be rebuilt after any change and tested in a copy of the
    /// project: the island lane, the decor, the cannon on its rail, the tower, the gate pads, the crowd and burst
    /// renderers, the HUD, the sounds and the Game that runs them. Numbers come from Ugo's recording of the game
    /// (see _Claude/brief/reference): a steep camera, a 10 m sand lane on turquoise water, the tower 20 m up.
    /// Batch: -executeMethod MobControl.EditorTools.GameSceneBuilder.Build
    /// </summary>
    public static class GameSceneBuilder
    {
        private const string ROOT = "Assets/_MobControl";
        private const string SCENE = ROOT + "/Scenes/Playable.unity";
        private const string MATERIALS = ROOT + "/Art/Materials/";

        public const float LANE_HALF_WIDTH = 5f;
        public const float TOWER_Z = 20f;
        private const float LANE_START = -8f;
        private const float LANE_END = 52f;

        private static readonly Color SAND = new Color(0.98f, 0.84f, 0.50f);
        private static readonly Color SAND_EDGE = new Color(0.90f, 0.74f, 0.48f);
        private static readonly Color WATER = new Color(0.46f, 0.90f, 0.86f);
        private static readonly Color PAD_TOP = new Color(0.22f, 0.6f, 1f);
        private static readonly Color PAD_RIM = new Color(0.78f, 0.93f, 1f);
        private static readonly Color PAD_BASE = new Color(0.08f, 0.2f, 0.5f);
        private static readonly Color RAIL = new Color(0.62f, 0.82f, 0.96f);
        private static readonly Color TRUNK = new Color(0.58f, 0.40f, 0.26f);
        private static readonly Color LEAF = new Color(0.36f, 0.76f, 0.32f);
        private static readonly Color ROCK = new Color(0.62f, 0.56f, 0.72f);
        private static readonly Color INK = new Color(0.13f, 0.11f, 0.20f);

        [MenuItem("Mob Control/Setup/Build playable scene")]
        public static void Build()
        {
            if (AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Hand.png") == null)
            {
                SpriteFactory.BakeAll();
            }
            EnsureSprite(ROOT + "/UI/MOC_Logo.png");
            if (AssetDatabase.LoadAssetAtPath<SoldierMeshData>(ROOT + "/Art/Models/Soldier_Rest.asset") == null)
            {
                SoldierBaker.BakeRest();
            }
            // the game's numbers and banners are set in a very heavy face: the kit's Arial Black is the closest
            Font font = AssetDatabase.LoadAssetAtPath<Font>(ROOT + "/UI/ArialBlack.ttf");
            if (font == null)
            {
                font = AssetDatabase.LoadAssetAtPath<Font>(ROOT + "/UI/Outfit-VariableFont.ttf");
            }

            Scene_();
            Camera camera = BuildCameraAndLight();
            BuildGround();
            BuildDecor();
            Cannon cannon = BuildCannon(camera);
            Tower tower = BuildTower();
            Gate[] gates = BuildGates();
            CrowdGpuRenderer blue = BuildCrowd("Crowd Blue", "Crowd_Blue", new Color(0.2f, 0.55f, 1f), false, 512);
            CrowdGpuRenderer red = BuildCrowd("Crowd Red", "Crowd_Red", new Color(0.95f, 0.22f, 0.3f), true, 256);
            PuffRenderer puffs = BuildPuffs();
            GameAudio audio = BuildAudio();
            FpsCounter fps;
            Hud hud = BuildHud(camera, gates.Length, font, out fps);

            GameObject gameObject = new GameObject("Game");
            Game game = gameObject.AddComponent<Game>();
            SerializedObject serialized = new SerializedObject(game);
            serialized.FindProperty("_camera").objectReferenceValue = camera;
            serialized.FindProperty("_blue").objectReferenceValue = blue;
            serialized.FindProperty("_red").objectReferenceValue = red;
            serialized.FindProperty("_puffs").objectReferenceValue = puffs;
            serialized.FindProperty("_cannon").objectReferenceValue = cannon;
            serialized.FindProperty("_tower").objectReferenceValue = tower;
            SerializedProperty gateList = serialized.FindProperty("_gates");
            gateList.arraySize = gates.Length;
            for (int i = 0; i < gates.Length; i++)
            {
                gateList.GetArrayElementAtIndex(i).objectReferenceValue = gates[i];
            }
            serialized.FindProperty("_hud").objectReferenceValue = hud;
            serialized.FindProperty("_audio").objectReferenceValue = audio;
            serialized.FindProperty("_fps").objectReferenceValue = fps;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            GameObject quality = new GameObject("Render Quality");
            RenderQuality renderQuality = quality.AddComponent<RenderQuality>();
            SerializedObject serializedQuality = new SerializedObject(renderQuality);
            serializedQuality.FindProperty("_sun").objectReferenceValue = Object.FindFirstObjectByType<Light>();
            serializedQuality.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), SCENE);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SCENE, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Scene] Playable scene built");
        }

        /// <summary>A picture imported as one sprite (a multi-sprite with no slices loads as nothing).</summary>
        private static void EnsureSprite(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.SaveAndReimport();
            }
        }

        private static void Scene_()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.50f, 0.55f, 0.66f);
            RenderSettings.fog = false;
            UniversalRenderPipelineAsset pipeline = GraphicsSettings.defaultRenderPipeline as UniversalRenderPipelineAsset;
            if (pipeline != null)
            {
                // the camera sits ~50 m from the lane: the sun's shadow must reach that far (one cascade)
                pipeline.shadowDistance = 85f;
                EditorUtility.SetDirty(pipeline);
            }
        }

        private static Camera BuildCameraAndLight()
        {
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = WATER;
            // solved against the recording: the cannon at 78% of the screen's height, the tower at 22%
            camera.fieldOfView = 30f;
            camera.nearClipPlane = 5f;
            camera.farClipPlane = 130f;
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 41.5f, -22.5f), Quaternion.Euler(53f, 0f, 0f));
            cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;

            GameObject sunObject = new GameObject("Sun");
            Light sun = sunObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.05f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.5f;
            sunObject.transform.rotation = Quaternion.Euler(52f, -34f, 0f);
            return (camera);
        }

        private static void BuildGround()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            Material sand = Material("Sand", lit, SAND);
            Material edge = Material("SandEdge", lit, SAND_EDGE);
            Material water = Material("Water", lit, WATER);

            GameObject sea = Flat("Water", PrimitiveType.Plane, water, new Vector3(0f, -0.4f, 22f), new Vector3(40f, 1f, 40f));
            sea.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

            float length = LANE_END - LANE_START;
            float middle = (LANE_START + LANE_END) * 0.5f;
            // the lane's low cliff: a darker, slightly wider sand slab just under it
            Flat("Lane Edge", PrimitiveType.Cube, edge, new Vector3(0f, -0.26f, middle), new Vector3(LANE_HALF_WIDTH * 2f + 0.7f, 0.5f, length));
            Flat("Lane", PrimitiveType.Plane, sand, new Vector3(0f, 0f, middle), new Vector3(LANE_HALF_WIDTH * 0.2f, 1f, length * 0.1f));
        }

        /// <summary>Little islands with palms, rocks and bushes along both shores, as in the game's beach levels.</summary>
        private static void BuildDecor()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            Material sand = Material("Sand", lit, SAND);
            Material trunk = Material("Trunk", lit, TRUNK);
            Material leaf = Material("Leaf", lit, LEAF);
            Material rock = Material("Rock", lit, ROCK);
            GameObject root = new GameObject("Decor");
            Random.InitState(7);
            float[] rows = { -3f, 3.5f, 10f, 16.5f, 23f, 30f };
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < rows.Length; i++)
                {
                    float z = rows[i] + Random.Range(-1f, 1f) + (side > 0 ? 3f : 0f);
                    float x = side * (LANE_HALF_WIDTH + 2.4f + Random.Range(0f, 1.2f));
                    Vector3 at = new Vector3(x, 0f, z);
                    GameObject island = Flat("Island", PrimitiveType.Cylinder, sand, at + new Vector3(0f, -0.3f, 0f), new Vector3(2.6f, 0.18f, 2.2f));
                    island.transform.SetParent(root.transform, true);
                    Palm(root.transform, at + new Vector3(Random.Range(-0.4f, 0.4f), 0f, Random.Range(-0.4f, 0.4f)), trunk, leaf, Random.Range(0f, 360f));
                    if ((i + side) % 2 == 0)
                    {
                        GameObject stone = Flat("Rock", PrimitiveType.Sphere, rock, at + new Vector3(-side * 1.1f, 0.1f, 0.8f), new Vector3(0.9f, 0.55f, 0.8f));
                        stone.transform.SetParent(root.transform, true);
                    }
                    else
                    {
                        GameObject bush = Flat("Bush", PrimitiveType.Sphere, leaf, at + new Vector3(-side * 0.9f, 0.05f, -0.8f), new Vector3(0.7f, 0.45f, 0.7f));
                        bush.transform.SetParent(root.transform, true);
                    }
                }
            }
            SetStatic(root);
        }

        private static void Palm(Transform parent, Vector3 at, Material trunk, Material leaf, float turn)
        {
            GameObject palm = new GameObject("Palm");
            palm.transform.SetParent(parent, true);
            palm.transform.position = at;
            palm.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            GameObject stem = Flat("Trunk", PrimitiveType.Capsule, trunk, at + new Vector3(0.15f, 1.1f, 0f), new Vector3(0.24f, 1.15f, 0.24f));
            stem.transform.rotation = Quaternion.Euler(0f, 0f, -8f);
            stem.transform.SetParent(palm.transform, true);
            Vector3 top = at + new Vector3(0.3f, 2.25f, 0f);
            for (int f = 0; f < 4; f++)
            {
                GameObject frond = Flat("Frond", PrimitiveType.Sphere, leaf, top, new Vector3(1.9f, 0.28f, 0.55f));
                frond.transform.rotation = Quaternion.Euler(0f, f * 90f + 45f, 0f) * Quaternion.Euler(0f, 0f, -18f);
                frond.transform.position = top + frond.transform.right * 0.7f;
                frond.transform.SetParent(palm.transform, true);
            }
        }

        private static Cannon BuildCannon(Camera camera)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            Material rail = Material("Rail", lit, RAIL);
            GameObject bar = Flat("Rail", PrimitiveType.Cylinder, rail, new Vector3(0f, 0.12f, 0f), new Vector3(0.14f, LANE_HALF_WIDTH - 0.1f, 0.14f));
            bar.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
            SetStatic(bar);

            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ROOT + "/Art/Models/Cannon_Classic.fbx");
            GameObject cannon = (GameObject)PrefabUtility.InstantiatePrefab(model);
            cannon.name = "Cannon";
            cannon.transform.position = Vector3.zero;
            cannon.transform.localScale = Vector3.one * 0.85f;
            Material cannonMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Cannon.mat");
            List<Renderer> body = new List<Renderer>();
            foreach (Renderer renderer in cannon.GetComponentsInChildren<Renderer>())
            {
                // the kit's flat quad for a shadow picture that is not in the kit
                if (renderer.name == "ShadowPlane")
                {
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                renderer.sharedMaterial = cannonMaterial;
                body.Add(renderer);
            }
            Cannon component = cannon.AddComponent<Cannon>();
            SerializedObject serialized = new SerializedObject(component);
            serialized.FindProperty("_camera").objectReferenceValue = camera;
            SerializedProperty list = serialized.FindProperty("_body");
            list.arraySize = body.Count;
            for (int i = 0; i < body.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = body[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (component);
        }

        private static Tower BuildTower()
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ROOT + "/Art/Models/Tower_Standard_MESH.fbx");
            GameObject tower = (GameObject)PrefabUtility.InstantiatePrefab(model);
            tower.name = "Enemy Tower";
            tower.transform.position = new Vector3(0f, 0f, TOWER_Z + 0.6f);
            tower.transform.localScale = Vector3.one * 1.6f;
            Material towerMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Tower.mat");
            Renderer[] renderers = tower.GetComponentsInChildren<Renderer>();
            for (int i = 0; i < renderers.Length; i++)
            {
                renderers[i].sharedMaterial = towerMaterial;
            }
            Tower component = tower.AddComponent<Tower>();
            SerializedObject serialized = new SerializedObject(component);
            SerializedProperty list = serialized.FindProperty("_body");
            list.arraySize = renderers.Length;
            for (int i = 0; i < renderers.Length; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (component);
        }

        /// <summary>Three pads: a choice near the cannon (x2 left, x3 right), a sliding x2 half way up.</summary>
        private static Material s_padBase;

        private static Gate[] BuildGates()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            Material top = Material("PadTop", lit, PAD_TOP);
            Material rim = Material("PadRim", lit, PAD_RIM);
            s_padBase = Material("PadBase", lit, PAD_BASE);
            Gate[] gates = new Gate[3];
            gates[0] = Pad("Gate x2", new Vector3(-2.35f, 0f, 6f), 2, 0f, top, rim);
            gates[1] = Pad("Gate x3", new Vector3(2.35f, 0f, 6f), 3, 0f, top, rim);
            gates[2] = Pad("Gate x2 sliding", new Vector3(0f, 0f, 12.5f), 2, 2.9f, top, rim);
            return (gates);
        }

        private static Gate Pad(string name, Vector3 at, int multiply, float amplitude, Material top, Material rim)
        {
            GameObject root = new GameObject(name);
            root.transform.position = at;
            GameObject under = Flat("Base", PrimitiveType.Cube, s_padBase, at + new Vector3(0f, 0.05f, 0f), new Vector3(2.95f, 0.1f, 1.75f));
            under.transform.SetParent(root.transform, true);
            GameObject frame = Flat("Rim", PrimitiveType.Cube, rim, at + new Vector3(0f, 0.12f, 0f), new Vector3(2.8f, 0.14f, 1.6f));
            frame.transform.SetParent(root.transform, true);
            GameObject face = Flat("Top", PrimitiveType.Cube, top, at + new Vector3(0f, 0.21f, 0f), new Vector3(2.55f, 0.1f, 1.36f));
            face.transform.SetParent(root.transform, true);
            Gate gate = root.AddComponent<Gate>();
            gate.Multiply = multiply;
            gate.HalfWidth = 1.3f;
            gate.MoveAmplitude = amplitude;
            gate.MoveSpeed = 0.2f;
            SerializedObject serialized = new SerializedObject(gate);
            serialized.FindProperty("_top").objectReferenceValue = face.GetComponent<Renderer>();
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (gate);
        }

        private static CrowdGpuRenderer BuildCrowd(string name, string materialName, Color colour, bool facingCamera, int capacity)
        {
            Material material = Material(materialName, Shader.Find("MobControl/Crowd"), colour);
            material.SetColor("_ShadowColor", SAND * 0.72f);
            GameObject root = new GameObject(name);
            CrowdGpuRenderer renderer = root.AddComponent<CrowdGpuRenderer>();
            SerializedObject serialized = new SerializedObject(renderer);
            serialized.FindProperty("_soldier").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SoldierMeshData>(ROOT + "/Art/Models/Soldier_Rest.asset");
            serialized.FindProperty("_material").objectReferenceValue = material;
            serialized.FindProperty("_facingCamera").boolValue = facingCamera;
            serialized.FindProperty("_capacity").intValue = capacity;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (renderer);
        }

        private static PuffRenderer BuildPuffs()
        {
            Material material = Material("Puff", Shader.Find("MobControl/Puff"), Color.white);
            GameObject root = new GameObject("Bursts");
            PuffRenderer renderer = root.AddComponent<PuffRenderer>();
            SerializedObject serialized = new SerializedObject(renderer);
            serialized.FindProperty("_material").objectReferenceValue = material;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (renderer);
        }

        private static GameAudio BuildAudio()
        {
            GameObject root = new GameObject("Audio");
            AudioSource music = root.AddComponent<AudioSource>();
            music.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ROOT + "/Audio/Music_Bossfight_Loop.wav");
            music.loop = true;
            music.playOnAwake = true;
            music.volume = 0.35f;
            AudioSource sfx = root.AddComponent<AudioSource>();
            sfx.playOnAwake = false;
            GameAudio audio = root.AddComponent<GameAudio>();
            SerializedObject serialized = new SerializedObject(audio);
            serialized.FindProperty("_music").objectReferenceValue = music;
            serialized.FindProperty("_sfx").objectReferenceValue = sfx;
            serialized.FindProperty("_shot").objectReferenceValue = Clip("MOC_Game_Cannon_Default_01_01.wav");
            serialized.FindProperty("_gate").objectReferenceValue = Clip("GatePass.mp3");
            serialized.FindProperty("_multiply").objectReferenceValue = Clip("Multiply.mp3");
            serialized.FindProperty("_smash").objectReferenceValue = Clip("MOC_Enemy_Attack_Smash_01.wav");
            SerializedProperty pops = serialized.FindProperty("_pops");
            string[] names = { "MOC_Bubble-001.wav", "MOC_Bubble-004.wav", "MOC_Bubble-007.wav", "MOC_Bubble-010.wav" };
            pops.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                pops.GetArrayElementAtIndex(i).objectReferenceValue = Clip(names[i]);
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (audio);
        }

        private static AudioClip Clip(string file)
        {
            return (AssetDatabase.LoadAssetAtPath<AudioClip>(ROOT + "/Audio/" + file));
        }

        #region HUD

        private static Hud BuildHud(Camera camera, int gateCount, Font font, out FpsCounter fps)
        {
            GameObject root = new GameObject("HUD", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();
            RectTransform canvasRect = root.GetComponent<RectTransform>();
            Sprite rounded = AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/RoundedRect.png");
            Sprite hand = AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Hand.png");
            Sprite ring = AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Ring.png");
            Sprite logo = AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/MOC_Logo.png");

            Hud hud = root.AddComponent<Hud>();
            SerializedObject serialized = new SerializedObject(hud);
            serialized.FindProperty("_camera").objectReferenceValue = camera;
            serialized.FindProperty("_canvas").objectReferenceValue = canvasRect;

            // gate labels, projected over the pads
            SerializedProperty labels = serialized.FindProperty("_gateLabels");
            SerializedProperty plates = serialized.FindProperty("_gatePlates");
            labels.arraySize = gateCount;
            plates.arraySize = gateCount;
            for (int i = 0; i < gateCount; i++)
            {
                // a navy plate with the value, as the game's gate signs
                Image plate = Panel(canvasRect, "Gate sign " + i, rounded, new Color(0.08f, 0.17f, 0.42f, 0.96f), Vector2.zero, new Vector2(128f, 54f));
                Projected(plate.rectTransform);
                Image edge = Panel(plate.rectTransform, "Edge", rounded, new Color(0.55f, 0.82f, 1f, 1f), Vector2.zero, new Vector2(138f, 64f));
                edge.transform.SetAsFirstSibling();
                Text label = Label(plate.rectTransform, "Text", font, 42, Color.white, "x2", new Vector2(0f, 2f), new Vector2(128f, 54f));
                label.GetComponent<Outline>().effectDistance = new Vector2(2f, -2f);
                labels.GetArrayElementAtIndex(i).objectReferenceValue = label;
                plates.GetArrayElementAtIndex(i).objectReferenceValue = plate.rectTransform;
            }

            // the tower's hit points in a dark pill
            Image pill = Panel(canvasRect, "Tower HP", rounded, new Color(0.13f, 0.11f, 0.18f, 0.92f), Vector2.zero, new Vector2(170f, 62f));
            Projected(pill.rectTransform);
            Text hp = Label(pill.rectTransform, "Text", font, 46, Color.white, "350", Vector2.zero, new Vector2(170f, 62f));
            hp.GetComponent<Outline>().enabled = false;
            serialized.FindProperty("_towerPill").objectReferenceValue = pill.rectTransform;
            serialized.FindProperty("_towerLabel").objectReferenceValue = hp;

            // the champion meter beside the cannon
            Image meter = Panel(canvasRect, "Meter", rounded, new Color(0.10f, 0.09f, 0.16f, 0.85f), Vector2.zero, new Vector2(54f, 200f));
            Projected(meter.rectTransform);
            Image fill = Panel(meter.rectTransform, "Fill", rounded, new Color(0.35f, 0.75f, 1f), new Vector2(0f, 8f), new Vector2(36f, 184f));
            fill.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            fill.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            fill.rectTransform.pivot = new Vector2(0.5f, 0f);
            Text release = Label(canvasRect, "Release", font, 40, new Color(1f, 0.85f, 0.2f), "RELEASE!", Vector2.zero, new Vector2(300f, 60f));
            release.rectTransform.SetParent(meter.rectTransform, false);
            release.rectTransform.anchoredPosition = new Vector2(0f, 140f);
            CanvasGroup releaseGroup = release.gameObject.AddComponent<CanvasGroup>();
            serialized.FindProperty("_meter").objectReferenceValue = meter.rectTransform;
            serialized.FindProperty("_meterFill").objectReferenceValue = fill.rectTransform;
            serialized.FindProperty("_meterFillImage").objectReferenceValue = fill;
            serialized.FindProperty("_release").objectReferenceValue = releaseGroup;

            // the tutorial: a hand pressing and sliding on the cannon, "HOLD & DRAG"
            GameObject tutorial = new GameObject("Tutorial", typeof(RectTransform));
            tutorial.transform.SetParent(canvasRect, false);
            Stretch(tutorial.GetComponent<RectTransform>());
            CanvasGroup tutorialGroup = tutorial.AddComponent<CanvasGroup>();
            tutorialGroup.blocksRaycasts = false;
            Image ringImage = Panel(tutorial.GetComponent<RectTransform>(), "Ring", ring, Color.white, Vector2.zero, new Vector2(170f, 170f));
            Projected(ringImage.rectTransform);
            Image handImage = Panel(tutorial.GetComponent<RectTransform>(), "Hand", hand, Color.white, Vector2.zero, new Vector2(260f, 260f));
            handImage.preserveAspect = true;
            Projected(handImage.rectTransform);
            Text hint = Label(tutorial.GetComponent<RectTransform>(), "Hint", font, 78, Color.white, "HOLD & DRAG", new Vector2(0f, 190f), new Vector2(900f, 110f));
            hint.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            hint.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            serialized.FindProperty("_tutorial").objectReferenceValue = tutorialGroup;
            serialized.FindProperty("_hand").objectReferenceValue = handImage.rectTransform;
            serialized.FindProperty("_ring").objectReferenceValue = ringImage.rectTransform;
            serialized.FindProperty("_ringImage").objectReferenceValue = ringImage;

            // the banner, centre screen
            Text banner = Label(canvasRect, "Banner", font, 120, Color.white, "VICTORY!", new Vector2(0f, 120f), new Vector2(1000f, 160f));
            CanvasGroup bannerGroup = banner.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.blocksRaycasts = false;
            serialized.FindProperty("_banner").objectReferenceValue = banner;
            serialized.FindProperty("_bannerGroup").objectReferenceValue = bannerGroup;

            // the end card
            GameObject end = new GameObject("End Card", typeof(RectTransform));
            end.transform.SetParent(canvasRect, false);
            Stretch(end.GetComponent<RectTransform>());
            CanvasGroup endGroup = end.AddComponent<CanvasGroup>();
            Image dim = end.AddComponent<Image>();
            dim.color = new Color(0.04f, 0.05f, 0.12f, 0.78f);
            Image logoImage = Panel(end.GetComponent<RectTransform>(), "Logo", logo, Color.white, new Vector2(0f, 380f), new Vector2(760f, 420f));
            logoImage.preserveAspect = true;
            Text title = Label(end.GetComponent<RectTransform>(), "Title", font, 100, new Color(1f, 0.9f, 0.3f), "VICTORY!", new Vector2(0f, 20f), new Vector2(1000f, 140f));
            Image button = Panel(end.GetComponent<RectTransform>(), "Play Now", rounded, new Color(0.22f, 0.80f, 0.36f), new Vector2(0f, -220f), new Vector2(600f, 160f));
            Text buttonText = Label(button.rectTransform, "Text", font, 70, Color.white, "PLAY NOW", Vector2.zero, new Vector2(600f, 160f));
            buttonText.GetComponent<Outline>().effectDistance = new Vector2(2f, -2f);
            Text tap = Label(end.GetComponent<RectTransform>(), "Tap", font, 38, new Color(1f, 1f, 1f, 0.8f), "Tap anywhere to play", new Vector2(0f, -360f), new Vector2(800f, 60f));
            tap.GetComponent<Outline>().enabled = false;
            serialized.FindProperty("_endCard").objectReferenceValue = endGroup;
            serialized.FindProperty("_endTitle").objectReferenceValue = title;
            serialized.FindProperty("_endButton").objectReferenceValue = button.rectTransform;

            // the logo, small, top left: the brand from the first frame
            Image brand = Panel(canvasRect, "Brand", logo, Color.white, new Vector2(150f, -90f), new Vector2(240f, 130f));
            brand.preserveAspect = true;
            brand.rectTransform.anchorMin = new Vector2(0f, 1f);
            brand.rectTransform.anchorMax = new Vector2(0f, 1f);

            // development: frame rate, top right
            GameObject fpsRoot = new GameObject("FPS", typeof(RectTransform));
            fpsRoot.transform.SetParent(canvasRect, false);
            RectTransform fpsRect = fpsRoot.GetComponent<RectTransform>();
            fpsRect.anchorMin = new Vector2(1f, 1f);
            fpsRect.anchorMax = new Vector2(1f, 1f);
            fpsRect.pivot = new Vector2(1f, 1f);
            fpsRect.anchoredPosition = new Vector2(-24f, -40f);
            fpsRect.sizeDelta = new Vector2(600f, 200f);
            Font small = AssetDatabase.LoadAssetAtPath<Font>(ROOT + "/UI/Outfit-VariableFont.ttf");
            Text fpsText = Corner(fpsRect, small, "FPS", 0f);
            Text worstText = Corner(fpsRect, small, "worst", -44f);
            Text infoText = Corner(fpsRect, small, "soldiers", -88f);
            infoText.rectTransform.sizeDelta = new Vector2(600f, 90f);
            fps = fpsRoot.AddComponent<FpsCounter>();
            SerializedObject serializedFps = new SerializedObject(fps);
            serializedFps.FindProperty("_fpsLabel").objectReferenceValue = fpsText;
            serializedFps.FindProperty("_worstLabel").objectReferenceValue = worstText;
            serializedFps.FindProperty("_infoLabel").objectReferenceValue = infoText;
            serializedFps.ApplyModifiedPropertiesWithoutUndo();
            serialized.FindProperty("_fpsRoot").objectReferenceValue = fpsRoot;

            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (hud);
        }

        private static Text Corner(RectTransform parent, Font font, string text, float y)
        {
            Text label = Label(parent, text, font, 34, new Color(1f, 1f, 1f, 0.9f), text, new Vector2(0f, y), new Vector2(600f, 44f));
            label.alignment = TextAnchor.UpperRight;
            label.rectTransform.anchorMin = new Vector2(1f, 1f);
            label.rectTransform.anchorMax = new Vector2(1f, 1f);
            label.rectTransform.pivot = new Vector2(1f, 1f);
            label.GetComponent<Outline>().effectDistance = new Vector2(1.5f, -1.5f);
            return (label);
        }

        private static Text Label(RectTransform parent, string name, Font font, int size, Color colour, string text, Vector2 at, Vector2 box)
        {
            GameObject labelObject = new GameObject(name, typeof(RectTransform));
            labelObject.transform.SetParent(parent, false);
            RectTransform rect = labelObject.GetComponent<RectTransform>();
            rect.anchoredPosition = at;
            rect.sizeDelta = box;
            Text label = labelObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = size;
            label.fontStyle = FontStyle.Bold;
            label.color = colour;
            label.text = text;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            Outline outline = labelObject.AddComponent<Outline>();
            outline.effectColor = INK;
            outline.effectDistance = new Vector2(3f, -3f);
            return (label);
        }

        private static Image Panel(RectTransform parent, string name, Sprite sprite, Color colour, Vector2 at, Vector2 box)
        {
            GameObject panel = new GameObject(name, typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            RectTransform rect = panel.GetComponent<RectTransform>();
            rect.anchoredPosition = at;
            rect.sizeDelta = box;
            Image image = panel.AddComponent<Image>();
            image.sprite = sprite;
            image.color = colour;
            image.type = sprite != null && sprite.border.x > 0f ? Image.Type.Sliced : Image.Type.Simple;
            image.raycastTarget = false;
            return (image);
        }

        /// <summary>Anchored at the canvas' bottom-left corner: the HUD sets its position from a projected point.</summary>
        private static void Projected(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        #endregion

        private static GameObject Flat(string name, PrimitiveType type, Material material, Vector3 at, Vector3 scale)
        {
            GameObject primitive = GameObject.CreatePrimitive(type);
            primitive.name = name;
            primitive.transform.position = at;
            primitive.transform.localScale = scale;
            primitive.GetComponent<Renderer>().sharedMaterial = material;
            // no physics in the playable: nothing to collide with
            Object.DestroyImmediate(primitive.GetComponent<Collider>());
            return (primitive);
        }

        private static void SetStatic(GameObject root)
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>())
            {
                child.gameObject.isStatic = true;
            }
        }

        private static Material Material(string name, Shader shader, Color colour)
        {
            string path = MATERIALS + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", colour);
            if (material.HasProperty("_Smoothness"))
            {
                material.SetFloat("_Smoothness", 0.12f);
            }
            EditorUtility.SetDirty(material);
            return (material);
        }
    }
}
