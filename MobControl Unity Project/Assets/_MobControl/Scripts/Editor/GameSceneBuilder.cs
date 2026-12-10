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
        public const float TOWER_Z = 20.0f;
        // the next level, ahead on the lane: the cannon drives there after a win (Game.Drive), the ad ends on it
        public const float NEXT_LEVEL_Z = 40f;

        private static readonly Color SAND = new Color(0.98f, 0.84f, 0.50f);
        private static readonly Color WATER = new Color(0.46f, 0.90f, 0.86f);
        private static readonly Color PAD_TOP = new Color(0.36f, 0.70f, 1f);
        private static readonly Color PAD_RIM = new Color(0.70f, 0.92f, 1f);
        private static readonly Color PAD_BASE = new Color(0.08f, 0.17f, 0.45f);
        private static readonly Color INK = new Color(0.13f, 0.11f, 0.20f);
        private static readonly Color BEAM = new Color(0.8f, 0.7f, 0.58f);
        private static readonly Color PIPE = new Color(0.40f, 0.94f, 0.19f);   // the game's pipe measures #59dd28 mid, #8dfe41 lit
        private static readonly Color PIPE_END = new Color(0.17f, 0.19f, 0.23f);   // the bore: grey-blue where the sun reaches its floor, black deeper in

        [MenuItem("Mob Control/Setup/Build playable scene")]
        public static void Build()
        {
            // Ugo's hand edits of the last scene (moves, turns, sizes) are kept and put back after the rebuild
            SceneTweaks.Capture(SCENE);
            if (AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Hand.png") == null || AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Swish.png") == null || AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/SoundOff.png") == null)
            {
                SpriteFactory.BakeAll();
            }
            EnsureSprite(ROOT + "/UI/MOC_Logo.png");
            EnsureTexture(ROOT + "/Art/Textures/GateBarrier.png");
            // the baked occlusion reads the kit's meshes
            EnsureReadable(ROOT + "/Art/Models/Cannon_Classic.fbx");
            EnsureReadable(ROOT + "/Art/Models/Tower_Standard_MESH.fbx");
            SoldierBaker.BakeRest();
            SoldierBaker.BakeBrute();
            // the game's numbers and banners are set in a very heavy face: the kit's Arial Black is the closest
            Font font = AssetDatabase.LoadAssetAtPath<Font>(ROOT + "/UI/ArialBlack.ttf");
            if (font == null)
            {
                font = AssetDatabase.LoadAssetAtPath<Font>(ROOT + "/UI/Outfit-VariableFont.ttf");
            }

            System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
            TextureFactory.BakeAll();
            Debug.Log("[Time] textures " + clock.Elapsed.TotalSeconds.ToString("F1")); clock.Restart();

            Scene_();
            Camera camera = BuildCameraAndLight();
            Cannon cannon = BuildCannon(camera);
            SceneryBuilder.Build(LANE_HALF_WIDTH, TOWER_Z, cannon.transform);
            Debug.Log("[Time] scenery " + clock.Elapsed.TotalSeconds.ToString("F1")); clock.Restart();
            Tower tower = BuildTower();
            Gate[] gates = BuildGates();
            Obstacle[] obstacles = BuildWalls();
            // after the walls: it reuses their beam material
            Gate[] nextGates = BuildNextLevel(tower);
            AttractionPoint[] points = BuildPoints();
            Transform teamWalls = BuildTeamWalls();
            CrowdGpuRenderer blue = BuildCrowd("Crowd Blue", "Crowd_Blue", new Color(0.2f, 0.55f, 1f), false, 512);
            CrowdGpuRenderer red = BuildCrowd("Crowd Red", "Crowd_Red", new Color(0.95f, 0.22f, 0.3f), true, 256);
            Material blueMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Crowd_Blue.mat");
            blueMaterial.SetFloat("_ShotLift", 1.1f);
            EditorUtility.SetDirty(blueMaterial);
            // the champions: one batch, a heavier swing of their big arms
            CrowdGpuRenderer champions = BuildCrowd("Crowd Champions", "Crowd_Champion", new Color(1f, 0.78f, 0.15f), false, 32, "Champion_Rest.asset");
            SerializedObject championBatches = new SerializedObject(champions);
            championBatches.FindProperty("_batchSize").intValue = 16;
            championBatches.ApplyModifiedPropertiesWithoutUndo();
            Material championMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Crowd_Champion.mat");
            championMaterial.SetFloat("_Swing", 0.95f);
            championMaterial.SetFloat("_Bob", 0.07f);
            // the red giant: the same brute, in red, bands a deep red (Ugo, 2026-12-10)
            CrowdGpuRenderer redChampions = BuildCrowd("Crowd Red Champions", "Crowd_RedChampion", new Color(0.95f, 0.22f, 0.3f), true, 16, "Champion_Rest.asset");
            SerializedObject redChampionBatches = new SerializedObject(redChampions);
            redChampionBatches.FindProperty("_batchSize").intValue = 16;
            redChampionBatches.ApplyModifiedPropertiesWithoutUndo();
            Material redChampionMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Crowd_RedChampion.mat");
            redChampionMaterial.SetFloat("_Swing", 0.95f);
            redChampionMaterial.SetFloat("_Bob", 0.07f);
            redChampionMaterial.SetColor("_AccentColor", new Color(0.45f, 0.05f, 0.1f));
            redChampionMaterial.SetColor("_AccentShade", new Color(0.22f, 0.02f, 0.05f));
            EditorUtility.SetDirty(redChampionMaterial);
            EditorUtility.SetDirty(championMaterial);
            PuffRenderer puffs = BuildPuffs();
            BuildTyreTracks(cannon);
            GameAudio audio = BuildAudio();
            FpsCounter fps;
            Hud hud = BuildHud(camera, gates.Length + nextGates.Length, font, out fps);

            GameObject gameObject = new GameObject("Game");
            Game game = gameObject.AddComponent<Game>();
            SerializedObject serialized = new SerializedObject(game);
            serialized.FindProperty("_camera").objectReferenceValue = camera;
            serialized.FindProperty("_blue").objectReferenceValue = blue;
            serialized.FindProperty("_red").objectReferenceValue = red;
            serialized.FindProperty("_champions").objectReferenceValue = champions;
            serialized.FindProperty("_redChampions").objectReferenceValue = redChampions;
            serialized.FindProperty("_puffs").objectReferenceValue = puffs;
            serialized.FindProperty("_cannon").objectReferenceValue = cannon;
            serialized.FindProperty("_tower").objectReferenceValue = tower;
            SerializedProperty nextList = serialized.FindProperty("_nextGates");
            nextList.arraySize = nextGates.Length;
            for (int i = 0; i < nextGates.Length; i++)
            {
                nextList.GetArrayElementAtIndex(i).objectReferenceValue = nextGates[i];
            }
            serialized.FindProperty("_nextLevelZ").floatValue = NEXT_LEVEL_Z;
            // what pops away after the win: each gate, and each piece of the walls (beams, pipe, shades) round its own pivot
            List<Transform> parts = new List<Transform>();
            foreach (Gate gate in gates)
            {
                parts.Add(gate.transform);
            }
            foreach (Transform piece in GameObject.Find("Walls").transform)
            {
                parts.Add(piece);
            }
            SerializedProperty partList = serialized.FindProperty("_levelParts");
            partList.arraySize = parts.Count;
            for (int i = 0; i < parts.Count; i++)
            {
                partList.GetArrayElementAtIndex(i).objectReferenceValue = parts[i];
            }
            SerializedProperty gateList = serialized.FindProperty("_gates");
            gateList.arraySize = gates.Length;
            for (int i = 0; i < gates.Length; i++)
            {
                gateList.GetArrayElementAtIndex(i).objectReferenceValue = gates[i];
            }
            SerializedProperty obstacleList = serialized.FindProperty("_obstacles");
            obstacleList.arraySize = obstacles.Length;
            for (int i = 0; i < obstacles.Length; i++)
            {
                obstacleList.GetArrayElementAtIndex(i).objectReferenceValue = obstacles[i];
            }
            SerializedProperty pointList = serialized.FindProperty("_points");
            pointList.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                pointList.GetArrayElementAtIndex(i).objectReferenceValue = points[i];
            }
            serialized.FindProperty("_teamWalls").objectReferenceValue = teamWalls;
            serialized.FindProperty("_hud").objectReferenceValue = hud;
            serialized.FindProperty("_audio").objectReferenceValue = audio;
            serialized.FindProperty("_fps").objectReferenceValue = fps;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            GameObject quality = new GameObject("Render Quality");
            RenderQuality renderQuality = quality.AddComponent<RenderQuality>();
            SerializedObject serializedQuality = new SerializedObject(renderQuality);
            serializedQuality.FindProperty("_sun").objectReferenceValue = Object.FindFirstObjectByType<Light>();
            serializedQuality.ApplyModifiedPropertiesWithoutUndo();

            Debug.Log("[Time] rest of scene " + clock.Elapsed.TotalSeconds.ToString("F1")); clock.Restart();
            BakeOcclusion(cannon, tower);
            Debug.Log("[Time] occlusion " + clock.Elapsed.TotalSeconds.ToString("F1")); clock.Restart();
            Organise(cannon, tower, gates, nextGates);
            SceneTweaks.ApplyAndRecord(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), SCENE);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SCENE, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[Scene] Playable scene built");
        }

        /// <summary>
        /// The game's baked light: every prop drawn with the Toy shader gets its ambient occlusion baked into a copy of
        /// its mesh (AoBaker), each group against itself, its neighbours and the sand.
        /// </summary>
        private static void BakeOcclusion(Cannon cannon, Tower tower)
        {
            Shader toy = Shader.Find("MobControl/Toy");
            // a short reach: its parts overlap (band on barrel), a long one would shade the barrel from inside
            AoBaker.BakeHierarchy(cannon.transform, toy, 0.25f, 0f, "AO_Cannon");
            AoBaker.BakeHierarchy(tower.transform, toy, 1.2f, 0f, "AO_Tower");
            GameObject walls = GameObject.Find("Walls");
            if (walls != null)
            {
                AoBaker.BakeHierarchy(walls.transform, toy, 1.0f, 0f, "AO_Walls");
            }
            GameObject scenery = GameObject.Find("Scenery");
            if (scenery != null)
            {
                AoBaker.BakeHierarchy(scenery.transform, toy, 1.0f, 0f, "AO_Scenery");
            }
            foreach (Gate gate in Object.FindObjectsByType<Gate>(FindObjectsSortMode.None))
            {
                AoBaker.BakeHierarchy(gate.transform, toy, 0.5f, 0f, "AO_" + gate.name.Replace(" ", "_"));
            }
        }

        private static void EnsureReadable(string path)
        {
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer != null && !importer.isReadable)
            {
                importer.isReadable = true;
                importer.SaveAndReimport();
            }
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
                // the screen's sand spans 45 to 68 m from the camera. URP fades shadows out over the last `cascadeBorder`
                // of the distance: 62 m with the default 0.2 faded everything past 56 m (the tower, the far palms) and
                // 85 m spread the one 2048 map too thin (pixelated, Ugo 2026-12-10). 76 m with a 0.1 border: the fade
                // starts at 68 m, past the top of the screen, and a texel stays ~4 cm on the sand
                pipeline.shadowDistance = 76f;
                pipeline.cascadeBorder = 0.1f;
                pipeline.mainLightShadowmapResolution = 2048;
                EditorUtility.SetDirty(pipeline);
            }
            // Luna's engine takes the sun's shadow distance, cascades and map size from Unity's quality levels, not
            // from the URP asset (its script1.js: qualitySettings.shadowDistance): the WebGL default level said 40 m,
            // which ends before the lane begins (45 m from the camera), so the phone showed no cast shadow at all
            int level = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.count; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
                QualitySettings.shadowResolution = UnityEngine.ShadowResolution.VeryHigh;
                QualitySettings.shadowCascades = 1;
                QualitySettings.shadowDistance = 76f;
            }
            QualitySettings.SetQualityLevel(level, false);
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
            sun.color = new Color(1f, 0.95f, 0.86f);
            sun.intensity = 1.15f;
            // hard: the game's shadows have crisp edges, and URP's soft kernel smeared them over ~0.2 m of sand
            sun.shadows = LightShadows.Hard;
            // measured on the game's sand (2026-12-10): a cast shadow keeps 61% of the green, 67% of the blue; with our
            // rosy ambient that is a strength of 0.8 (1.0 gave 49% and 59%)
            sun.shadowStrength = 0.8f;
            // measured on the game's gates, beams and tower: shadows ~1.45 m long per metre of height (sun 34 degrees
            // up), falling to the left and 14 degrees up the lane
            sunObject.transform.rotation = Quaternion.Euler(34f, -76f, 0f);
            // a warm rosy fill: the game's shadows on the sand are a rosy brown (#c68b5b, measured), not grey
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.72f, 0.42f, 0.46f);
            return (camera);
        }

        private static Cannon BuildCannon(Camera camera)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ROOT + "/Art/Models/Cannon_Classic.fbx");
            GameObject cannon = (GameObject)PrefabUtility.InstantiatePrefab(model);
            cannon.name = "Cannon";
            cannon.transform.position = Vector3.zero;
            // the game's cannon fills a third of the lane's width (Ugo, 2026-12-05: the kit's model, polished, over our own)
            cannon.transform.localScale = Vector3.one * CANNON_SCALE;
            Material cannonMaterial = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Cannon.mat");
            // the toy look with baked occlusion (its texture and colour keep their names: _BaseMap, _BaseColor)
            cannonMaterial.shader = Shader.Find("MobControl/Toy");
            cannonMaterial.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/Art/Textures/Cannon_Diffuse.png"));
            // a deeper blue than the texture alone, with a strong shine and a navy shaded side, as the game's cannon
            cannonMaterial.SetColor("_BaseColor", new Color(0.72f, 0.8f, 1f));
            // the game's glossy plastic: a broad highlight, a hard white shine, a light rim, a clear blue shaded side
            cannonMaterial.SetFloat("_Gloss", 1f);
            cannonMaterial.SetFloat("_Shine", 1f);
            cannonMaterial.SetFloat("_Fresnel", 0.2f);
            // the game's shaded side is a deep navy blue, and the split between lit and shaded is crisp
            cannonMaterial.SetColor("_ShadeColor", new Color(0.17f, 0.26f, 0.86f));
            cannonMaterial.SetFloat("_Split", 1f);
            // the level's light comes from the right (Ugo, 2026-12-10): the breech's big highlight sits upper right
            cannonMaterial.SetVector("_KeyDir", new Vector4(0.55f, 0.6f, -0.58f, 0f));
            cannonMaterial.SetFloat("_Contact", 0.25f);
            EditorUtility.SetDirty(cannonMaterial);
            List<Renderer> body = new List<Renderer>();
            Transform[] wheels = new Transform[0];
            Transform barrel = null;
            foreach (Renderer renderer in cannon.GetComponentsInChildren<Renderer>())
            {
                // the kit's flat quad for a shadow picture that is not in the kit: the scenery adds its own
                if (renderer.name == "ShadowPlane")
                {
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                if (renderer.name.Contains("Wheels"))
                {
                    // the four wheels are one mesh, turned the way the kit's cannon drives (forward): split them,
                    // turn each a quarter round its hub so they roll along the rail, and let the cannon spin them
                    wheels = SplitWheels(cannon.transform, renderer, cannonMaterial, body);
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                if (renderer.name == "3D_CannonSimple_MESH.001")
                {
                    StraightenBarrel(cannon.transform, renderer);
                    barrel = renderer.transform;
                }
                renderer.sharedMaterial = cannonMaterial;
                body.Add(renderer);
            }
            // the hull (chassis and wheels) on its own pivot: it turns along the lane to drive, the barrel stays put
            GameObject hull = new GameObject("Hull");
            hull.transform.SetParent(cannon.transform, false);
            foreach (Transform wheel in wheels)
            {
                wheel.SetParent(hull.transform, true);
            }
            foreach (Renderer part in body)
            {
                if (part.name == "3D_CannonSimple_MESH")
                {
                    part.transform.SetParent(hull.transform, true);
                }
            }
            Cannon component = cannon.AddComponent<Cannon>();
            // the gold ring on the sand under the charged cannon, shown by the cannon when charged: the game draws a thin
            // saturated gold ring with a paler fill (a plain gold disc vanished into the sand, which is nearly that colour)
            Material glowMaterial = Material("ChargeGlow", Shader.Find("MobControl/Overlay"), Color.white);
            glowMaterial.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/Art/Textures/ChargeRing.png"));
            GameObject glow = new GameObject("Charge Glow");
            glow.transform.SetParent(cannon.transform, false);
            glow.transform.localPosition = new Vector3(0f, 0.03f, 0f);
            glow.transform.localScale = new Vector3(3.6f, 1f, 3.6f);
            glow.AddComponent<MeshFilter>().sharedMesh = SceneryBuilder.GroundQuad();
            MeshRenderer glowRenderer = glow.AddComponent<MeshRenderer>();
            glowRenderer.sharedMaterial = glowMaterial;
            glowRenderer.shadowCastingMode = ShadowCastingMode.Off;
            glowRenderer.receiveShadows = false;
            // the gold streaks shooting out round the charged cannon (ChargeSparks builds its mesh at start)
            Material sparkMaterial = Material("ChargeSparks", Shader.Find("MobControl/ChargeFx"), new Color(1f, 0.8f, 0.05f, 1f));
            GameObject sparks = new GameObject("Charge Sparks");
            sparks.transform.SetParent(cannon.transform, false);
            sparks.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            MeshRenderer sparkRenderer = sparks.AddComponent<MeshRenderer>();
            sparkRenderer.sharedMaterial = sparkMaterial;
            sparkRenderer.shadowCastingMode = ShadowCastingMode.Off;
            sparkRenderer.receiveShadows = false;
            MobControl.Rendering.ChargeSparks sparkComponent = sparks.AddComponent<MobControl.Rendering.ChargeSparks>();
            // the mouth's glow at the barrel's mouth (its axis height, the muzzle's depth), on the cannon's axes
            SerializedObject sparkSerialized = new SerializedObject(sparkComponent);
            sparkSerialized.FindProperty("_muzzle").vector3Value = new Vector3(0f, BARREL_AXIS_Y, Cannon.MUZZLE_Z / CANNON_SCALE + (barrel != null ? barrel.localPosition.z : 0f));
            sparkSerialized.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject serialized = new SerializedObject(component);
            serialized.FindProperty("_sparks").objectReferenceValue = sparkComponent;
            serialized.FindProperty("_camera").objectReferenceValue = camera;
            serialized.FindProperty("_goldTexture").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/Art/Textures/Cannon_Gold.png");
            serialized.FindProperty("_glow").objectReferenceValue = glowRenderer;
            serialized.FindProperty("_hull").objectReferenceValue = hull.transform;
            serialized.FindProperty("_barrel").objectReferenceValue = barrel;
            SerializedProperty wheelList = serialized.FindProperty("_wheels");
            wheelList.arraySize = wheels.Length;
            for (int i = 0; i < wheels.Length; i++)
            {
                wheelList.GetArrayElementAtIndex(i).objectReferenceValue = wheels[i];
            }
            SerializedProperty list = serialized.FindProperty("_body");
            list.arraySize = body.Count;
            for (int i = 0; i < body.Count; i++)
            {
                list.GetArrayElementAtIndex(i).objectReferenceValue = body[i];
            }
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (component);
        }

        /// <summary>
        /// The kit's barrel flares into a bell at its mouth; the game's is a straight, shorter tube with a thin lip on a
        /// fatter round breech, raised a little. The barrel lies along the cannon's z (axis at y 1.31): the breech and
        /// band grow, past the band every ring is pulled in to the tube's radius (the mouth rings alike, so the lip
        /// stays a lip), the tube is shortened, then the whole barrel tilts up round its trunnions.
        /// </summary>
        private static void StraightenBarrel(Transform cannon, Renderer renderer)
        {
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = Object.Instantiate(filter.sharedMesh);
            mesh.name = "CannonBarrel_Straight";
            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            Transform part = renderer.transform;
            Vector3 pivot = new Vector3(0f, BARREL_AXIS_Y, -0.1f);
            Quaternion tilt = Quaternion.Euler(-BARREL_TILT, 0f, 0f);
            for (int v = 0; v < vertices.Length; v++)
            {
                Vector3 p = cannon.InverseTransformPoint(part.TransformPoint(vertices[v]));
                Vector3 n = cannon.InverseTransformDirection(part.TransformDirection(normals[v]));
                Vector2 radial = new Vector2(p.x, p.y - BARREL_AXIS_Y);
                float r = Mathf.Max(0.0001f, radial.magnitude);
                float scale;
                float z = p.z;
                if (p.z < 0.32f)
                {
                    // the ball grows more than the band, so it bulges past it as the game's
                    scale = Mathf.Lerp(BAND_GROW, BREECH_GROW, Mathf.Clamp01((-0.3f - p.z) / 0.3f));
                    // the shoulder past the band keeps its size, so it does not swell into a vase
                    scale = Mathf.Lerp(scale, 1f, Mathf.Clamp01((p.z - 0.15f) / 0.17f));
                    // the game's band is a narrow ring where the breech meets the tube
                    z = p.z * BAND_LENGTH;
                    if (p.z < -0.3f)
                    {
                        // the round back grows in length too, so it stays round
                        z = -0.3f * BAND_LENGTH + (p.z + 0.3f) * BREECH_GROW * BREECH_LENGTH;
                    }
                }
                else
                {
                    z = 0.32f * BAND_LENGTH + (p.z - 0.32f) * TUBE_LENGTH;
                    if (p.z > 0.95f)
                    {
                        // the mouth: outer lip 0.73 -> 0.41, the bore 0.49 -> 0.27
                        scale = MOUTH_SHRINK;
                    }
                    else
                    {
                        // fades in over the first rings so the band's edge keeps its shape
                        float t = Mathf.Clamp01((p.z - 0.32f) / 0.2f);
                        scale = Mathf.Lerp(r, Mathf.Min(r, TUBE_RADIUS + Mathf.Max(0f, p.z - 0.84f) * 0.3f), t) / r;
                        Vector3 outward = new Vector3(radial.x / r, radial.y / r, 0f);
                        n = outward * (Vector3.Dot(n, outward) >= 0f ? 1f : -1f);
                    }
                }
                p = pivot + tilt * (new Vector3(radial.x * scale, BARREL_AXIS_Y + radial.y * scale, z) - pivot);
                p.y -= BARREL_DROP;
                // and forward: the egg sat behind the wheels' centre (Ugo, 2026-12-10)
                p.z += BARREL_FORWARD;
                vertices[v] = part.InverseTransformPoint(cannon.TransformPoint(p));
                normals[v] = part.InverseTransformDirection(cannon.TransformDirection(tilt * n)).normalized;
            }
            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            filter.sharedMesh = SceneryMeshes.SaveCopy(mesh);
        }

        // the barrel against the game's (audit 3): its axis height in the kit's model, the breech's growth, the tube's
        // radius, the mouth's shrink, the tube's length kept, the raise in degrees
        private const float BARREL_AXIS_Y = 1.31f;
        private const float BREECH_GROW = 1.48f;
        private const float BAND_GROW = 1.3f;
        private const float TUBE_RADIUS = 0.45f;
        private const float MOUTH_SHRINK = 0.68f;
        private const float TUBE_LENGTH = 0.72f;
        private const float BAND_LENGTH = 0.7f;
        private const float BARREL_TILT = 4f;
        // the game's breech is a long egg sitting low between the rear wheels: stretched back; raised a touch, it read
        // as sunk into the chassis (Ugo, 2026-12-10)
        private const float BREECH_LENGTH = 1.3f;
        private const float BARREL_DROP = -0.04f;
        // 0.16 from the match against the game, plus the 0.4 Ugo moved the barrel to in the scene (2026-12-10)
        private const float BARREL_FORWARD = 0.56f;

        /// <summary>
        /// One wheel mesh per corner, in the cannon's own space, centred on its hub and turned a quarter round the
        /// vertical: children of the cannon that it can spin around their axle (local z).
        /// </summary>
        private static Transform[] SplitWheels(Transform cannon, Renderer source, Material material, List<Renderer> body)
        {
            Mesh mesh = source.GetComponent<MeshFilter>().sharedMesh;
            Vector3[] vertices = mesh.vertices;
            Vector2[] uvs = mesh.uv;
            int[] triangles = mesh.triangles;
            Vector3[] local = new Vector3[vertices.Length];
            for (int v = 0; v < vertices.Length; v++)
            {
                local[v] = cannon.InverseTransformPoint(source.transform.TransformPoint(vertices[v]));
            }
            Transform[] wheels = new Transform[4];
            for (int w = 0; w < 4; w++)
            {
                float sx = (w & 1) == 0 ? -1f : 1f;
                float sz = (w & 2) == 0 ? -1f : 1f;
                // the triangles whose first corner is in this quarter
                List<int> picked = new List<int>();
                Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 max = -min;
                for (int t = 0; t < triangles.Length; t += 3)
                {
                    Vector3 a = local[triangles[t]];
                    if (Mathf.Sign(a.x) != sx || Mathf.Sign(a.z) != sz)
                    {
                        continue;
                    }
                    for (int k = 0; k < 3; k++)
                    {
                        picked.Add(triangles[t + k]);
                        min = Vector3.Min(min, local[triangles[t + k]]);
                        max = Vector3.Max(max, local[triangles[t + k]]);
                    }
                }
                Vector3 original = (min + max) * 0.5f;
                Vector3 hub = original;
                // the game's wheels are fatter and nearly touch front to back: grown, the hub lifted so the tyre
                // still stands on the sand, and pulled in toward the middle
                hub = new Vector3(hub.x, hub.y * WHEEL_GROW, hub.z - sz * WHEEL_PULL_IN);
                Vector3 grow = new Vector3(WHEEL_GROW, WHEEL_GROW, WHEEL_WIDEN);
                // both rear hubs face the camera, as the game's: the left wheels turn the other way
                Quaternion quarter = Quaternion.Euler(0f, sx > 0f ? 90f : -90f, 0f);
                List<Vector3> wheelVertices = new List<Vector3>();
                List<Vector2> wheelUvs = new List<Vector2>();
                List<int> wheelTriangles = new List<int>();
                for (int k = 0; k < picked.Count; k++)
                {
                    wheelVertices.Add(Vector3.Scale(quarter * (local[picked[k]] - original), grow));
                    wheelUvs.Add(uvs.Length > 0 ? uvs[picked[k]] : Vector2.zero);
                    wheelTriangles.Add(k);
                }
                Mesh wheelMesh = new Mesh();
                wheelMesh.name = "CannonWheel" + w;
                wheelMesh.SetVertices(wheelVertices);
                wheelMesh.SetUVs(0, wheelUvs);
                wheelMesh.SetTriangles(wheelTriangles, 0);
                wheelMesh.RecalculateNormals();
                wheelMesh.RecalculateBounds();
                GameObject wheel = new GameObject("Wheel " + (sz > 0f ? "front " : "back ") + (sx > 0f ? "right" : "left"));
                wheel.transform.SetParent(cannon, false);
                wheel.transform.localPosition = hub;
                wheel.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(wheelMesh);
                MeshRenderer renderer = wheel.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                body.Add(renderer);
                wheels[w] = wheel.transform;
            }
            return (wheels);
        }

        // the wheels against the game's (audit 3): diameter, tyre width (along the axle), metres pulled toward the middle
        private const float WHEEL_GROW = 1.22f;
        private const float WHEEL_WIDEN = 1.45f;
        // negative: pushed apart front to back, as the game's wheels sit at the corners (Ugo, 2026-12-10)
        private const float WHEEL_PULL_IN = -0.12f;

        // the new models' sizes on the lane, matched against the game's frame
        // the camera's pitch (ReferenceLayout): billboards face it with this
        private const float CAMERA_PITCH = 53f;
        private const float CANNON_SCALE = 1.05f;
        // narrower than tall: the game's tower is a slim stack on its frame
        private static readonly Vector3 TOWER_SCALE = new Vector3(0.8f, 0.95f, 0.85f);

        private static Renderer ModelPart(Transform parent, string name, Mesh mesh, Material material, Vector3 at)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            return (renderer);
        }

        private static Tower BuildTower()
        {
            // the game's tower as its footage shows it (GameModels): a red ground floor, a pale floor, a drum with two barrels, a red dome
            Mesh towerMesh;
            Texture2D towerPalette;
            Mesh turretMesh;
            GameModels.BuildTower(out towerMesh, out turretMesh, out towerPalette);
            GameObject tower = new GameObject("Enemy Tower");
            tower.transform.position = new Vector3(0f, 0f, TOWER_Z + 0.6f);
            tower.transform.localScale = TOWER_SCALE;
            // the game's tower sits in a dark ring of fake occlusion on the sand
            SceneryBuilder.ContactShade(tower.transform, "Tower shade", tower.transform.position + new Vector3(-0.1f, 0f, 0.05f), 1.7f, 1.8f, 0f);
            // a touch over white: the game's tower red is brighter (#fb364b on its lit faces) than the shading leaves ours
            Material towerMaterial = Material("Tower", Shader.Find("MobControl/Toy"), new Color(1.12f, 1.12f, 1.12f));
            towerMaterial.SetTexture("_BaseMap", towerPalette);
            towerMaterial.SetFloat("_Gloss", 0.35f);
            EditorUtility.SetDirty(towerMaterial);
            Renderer[] renderers = { ModelPart(tower.transform, "Body", towerMesh, towerMaterial, Vector3.zero), ModelPart(tower.transform, "Turret", turretMesh, towerMaterial, Vector3.zero) };
            Tower component = tower.AddComponent<Tower>();
            SerializedObject serialized = new SerializedObject(component);
            serialized.FindProperty("_turret").objectReferenceValue = renderers[1].transform;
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

        /// <summary>
        /// The level's walls, measured on the game's recording: on the right two tan beams with a green pipe between
        /// them, on the left a beam with a short one across its top and a slanted one toward the shore. Soldiers walk
        /// around them (Obstacle), the slanted beam being a row of small boxes.
        /// </summary>
        private static Obstacle[] BuildWalls()
        {
            Shader lit = Shader.Find("MobControl/Toy");
            Material wood = Material("Beam", lit, BEAM);
            wood.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/Art/Textures/Stone.png"));
            wood.SetFloat("_WorldUv", 1f);
            wood.mainTextureScale = new Vector2(0.45f, 0.45f);
            // the game's beams: a soft shine along their lit top edge, darker near the sand (a fake occlusion)
            wood.SetFloat("_Gloss", 0.45f);
            wood.SetFloat("_Shine", 0.3f);
            wood.SetFloat("_Contact", 0.75f);
            wood.SetFloat("_ContactHeight", 0.45f);
            EditorUtility.SetDirty(wood);
            Material pipe = PipeMaterial(lit);
            Material pipeInside = PipeInsideMaterial(lit);
            GameObject root = new GameObject("Walls");
            List<Obstacle> obstacles = new List<Obstacle>();

            // every beam one width, as the game's (Ugo, 2026-12-10: ours varied)
            obstacles.Add(Beam(root.transform, wood, new Vector3(2.25f, 0f, 10.1f), BEAM_WIDTH, 7.4f, 0f));
            obstacles.Add(Beam(root.transform, wood, new Vector3(4.95f, 0f, 10.3f), BEAM_WIDTH, 7f, 0f));
            // the left beam runs from the slanted one's top end to the turned one's end: the L and the slant meet it
            obstacles.Add(Beam(root.transform, wood, new Vector3(-2.8f, 0f, 10.6f), BEAM_WIDTH, 8.0f, 0f));
            // the short beam across the top of the left one is turned: its footprint is a row of boxes along it
            Obstacle turned = Beam(root.transform, wood, new Vector3(-4.12f, 0f, 15.19f), 2.9f, BEAM_WIDTH, 24f);
            Object.DestroyImmediate(turned);
            AlongBeam(root.transform, obstacles, new Vector3(-4.12f, 0f, 15.19f), 2.9f, 24f);
            // the slanted beam: one renderer, five boxes under it for the crowd
            Vector3 from = new Vector3(-6.2f, 0f, 3.8f);
            Vector3 to = new Vector3(-2.8f, 0f, 6.6f);
            Vector3 middle = (from + to) * 0.5f;
            float length = Vector3.Distance(from, to);
            float angle = -Mathf.Atan2(to.z - from.z, to.x - from.x) * Mathf.Rad2Deg;
            GameObject slanted = Flat("Beam slanted", PrimitiveType.Cube, wood, middle + new Vector3(0f, 0.3f, 0f), new Vector3(length, 0.6f, BEAM_WIDTH));
            Bevel(slanted, 0.6f, length, BEAM_WIDTH);
            slanted.transform.rotation = Quaternion.Euler(0f, angle, 0f);
            slanted.transform.SetParent(root.transform, true);
            SceneryBuilder.ContactShade(root.transform, "Beam shade", middle + new Vector3(-0.08f, 0f, 0.03f), length, BEAM_WIDTH, angle);
            for (int k = 0; k < 5; k++)
            {
                Vector3 at = Vector3.Lerp(from, to, (k + 0.5f) / 5f);
                GameObject box = new GameObject("Slanted box " + k);
                box.transform.SetParent(root.transform, true);
                box.transform.position = at;
                Obstacle piece = box.AddComponent<Obstacle>();
                piece.HalfWidth = 0.55f;
                piece.HalfDepth = 0.55f;
                obstacles.Add(piece);
            }

            // the pipe lies along the lane between the two right beams, open at both ends
            // it rests on the sand: its collars (radius 0.8) must not sink into it
            // an open tube (no caps: the mouths show its dark inside), along its local y like a cylinder primitive, so
            // Obstacle.Pulse can swell its local x and z across it
            const float PIPE_RADIUS = 0.6f;
            const float PIPE_LENGTH = 7.4f;
            Vector3 pipeCentre = new Vector3(3.6f, 0.72f, 10.2f);
            GameObject tube = new GameObject("Pipe");
            tube.transform.SetPositionAndRotation(pipeCentre, Quaternion.Euler(90f, 0f, 0f));
            tube.transform.SetParent(root.transform, true);
            List<Vector3> straight = new List<Vector3> { new Vector3(0f, -PIPE_LENGTH * 0.5f, 0f), new Vector3(0f, PIPE_LENGTH * 0.5f, 0f) };
            tube.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(SweptTube("Pipe", straight, PIPE_RADIUS, 20));
            tube.AddComponent<MeshRenderer>().sharedMaterial = pipe;
            List<Transform> mouth = new List<Transform>();
            for (int end = -1; end <= 1; end += 2)
            {
                // the game's mouth: a thick rounded collar, wider than the tube, round a deep dark opening
                Vector3 at = pipeCentre + new Vector3(0f, 0f, end * PIPE_LENGTH * 0.5f);
                GameObject collar = PipeMouth(root.transform, end < 0 ? "Pipe mouth" : "Pipe exit", at, Vector3.forward * end, PIPE_RADIUS, pipe, pipeInside);
                if (end < 0)
                {
                    // the near mouth gulps each soldier going in (Obstacle.Gulp)
                    mouth.Add(collar.transform);
                }
            }
            SceneryBuilder.ContactShade(root.transform, "Pipe shade", new Vector3(3.5f, 0f, 10.2f), 1.3f, 7.6f, 0f);
            // the pipe is a passage: soldiers going its way run through it and come out the other end
            Obstacle tubeBox = tube.AddComponent<Obstacle>();
            // the whole corridor between its two beams: in through the mouth, or round it, never stuck beside it
            tubeBox.HalfWidth = 0.82f;
            tubeBox.HalfDepth = 3.7f;
            tubeBox.Tunnel = true;
            tubeBox.Mouth = mouth.ToArray();
            obstacles.Add(tubeBox);
            SetStatic(root);
            return (obstacles.ToArray());
        }

        /// <summary>Boxes along a turned beam (its long side at `turn` degrees from x), for the crowd.</summary>
        private static void AlongBeam(Transform parent, List<Obstacle> obstacles, Vector3 centre, float length, float turn)
        {
            Vector3 along = Quaternion.Euler(0f, turn, 0f) * Vector3.right;
            int count = Mathf.CeilToInt(length / 0.8f);
            for (int k = 0; k < count; k++)
            {
                Vector3 at = centre + along * ((k + 0.5f) / count - 0.5f) * length;
                GameObject box = new GameObject("Beam box " + k);
                box.transform.SetParent(parent, true);
                box.transform.position = at;
                Obstacle piece = box.AddComponent<Obstacle>();
                piece.HalfWidth = 0.48f;
                piece.HalfDepth = 0.48f;
                obstacles.Add(piece);
            }
        }

        /// <summary>
        /// The level's attraction zones (AttractionPoint, edit them in the scene): blues toward the pipe's mouth from the
        /// right of the cannon, then onto the tower (Ugo removed the x10 one, 2026-12-04); reds (their own points, Ugo
        /// 2026-12-05) away from the pipe's far end and down the open middle corridor, where nothing can wedge them.
        /// </summary>
        private static AttractionPoint[] BuildPoints()
        {
            GameObject root = new GameObject("Attraction Points");
            AttractionPoint[] points =
            {
                Point(root.transform, "To the pipe", new Vector3(3.6f, 0f, 6.0f), 2f, 1.6f, AttractionPoint.BLUE),
                Point(root.transform, "Onto the tower", new Vector3(0f, 0f, TOWER_Z), 7f, 1.2f, AttractionPoint.BLUE),
                // the pipe's corridor is a dead end for a red coming from the tower: its far mouth is walled in on both
                // sides by the beams; this point turns them off it toward the middle before they reach it
                Point(root.transform, "Reds past the pipe", new Vector3(-0.01f, 0f, 15.6f), 3f, 2.6f, AttractionPoint.RED),
                Point(root.transform, "Reds down the middle", new Vector3(-0.3f, 0f, 10.5f), 3.54f, 1.4f, AttractionPoint.RED),
            };
            return (points);
        }

        /// <summary>Walls for one team (TeamWall), placed by hand in the scene then copied here so a rebuild keeps them.</summary>
        private static Transform BuildTeamWalls()
        {
            GameObject root = new GameObject("Team walls");
            // across the top of the pipe's corridor, slanted down to the left: a red coming from the tower slides off it
            // toward the middle instead of going down to the pipe's exit, where they got stuck (Ugo, 2026-12-10)
            TeamWall(root.transform, "Reds off the pipe exit", new Vector3(3.5f, 0f, 14.7f), -25f, new Vector3(2.8f, 1f, 0.4f), AttractionPoint.RED);
            return (root.transform);
        }

        private static void TeamWall(Transform parent, string name, Vector3 at, float turn, Vector3 size, int teams)
        {
            GameObject wall = new GameObject(name);
            wall.transform.SetParent(parent, false);
            wall.transform.position = at;
            wall.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            wall.transform.localScale = size;
            wall.AddComponent<TeamWall>().Teams = teams;
        }

        private static AttractionPoint Point(Transform parent, string name, Vector3 at, float radius, float strength, int teams)
        {
            GameObject point = new GameObject(name);
            point.transform.SetParent(parent, false);
            point.transform.position = at;
            AttractionPoint component = point.AddComponent<AttractionPoint>();
            component.Radius = radius;
            component.Strength = strength;
            component.Teams = teams;
            return (component);
        }

        private static Obstacle Beam(Transform parent, Material wood, Vector3 at, float width, float depth, float turn)
        {
            GameObject beam = Flat("Beam", PrimitiveType.Cube, wood, at + new Vector3(0f, 0.3f, 0f), new Vector3(width, 0.6f, depth));
            Bevel(beam, 0.6f, width, depth);
            beam.transform.rotation = Quaternion.Euler(0f, turn, 0f);
            beam.transform.SetParent(parent, true);
            SceneryBuilder.ContactShade(parent, "Beam shade", at + new Vector3(-0.08f, 0f, 0.03f), width, depth, turn);
            Obstacle obstacle = beam.AddComponent<Obstacle>();
            obstacle.HalfWidth = width * 0.5f;
            obstacle.HalfDepth = depth * 0.5f;
            return (obstacle);
        }

        /// <summary>
        /// Level 2, NEXT_LEVEL_Z ahead, laid out as the game's own second level. Nothing plays there: the cannon arrives,
        /// the hand shows how to play it and a tap opens the store.
        /// </summary>
        private static Gate[] BuildNextLevel(Tower firstTower)
        {
            // the game's second level (Ugo's recording, 79 s), measured through our camera (the game's): two x2 stacked on
            // the left, an x3 low on the right, an x12 behind a red "50" block, a beam along each edge, a green pipe
            // rising from the middle, looping right and back up to the tower
            float z0 = NEXT_LEVEL_Z;
            GameObject root = new GameObject("Next Level");
            Shader lit = Shader.Find("MobControl/Toy");
            Material top = Material("PadTop", lit, PAD_TOP);
            Material rim = Material("PadRim", lit, PAD_RIM);
            // the game's frame at 79 s mapped through our camera: the x2 pair in one column at x -2.65, the x3, the
            // block and the x12 in one column at x 2.65, the beams parallel along the lane's edges
            const float LEFT_COLUMN = -2.65f;
            const float RIGHT_COLUMN = 2.65f;
            Gate[] gates =
            {
                // the x3 sits just right of the lane's centre, not in the right column (the game's frame at 81 s: its
                // centre is 24 px right of the screen's middle at 390 px wide)
                Pad("Next Gate x3", new Vector3(0.78f, 0f, z0 + 4.2f), 3, 1.6f, top, rim),
                Pad("Next Gate x2 low", new Vector3(LEFT_COLUMN, 0f, z0 + 6.6f), 2, 1.6f, top, rim),
                Pad("Next Gate x2 high", new Vector3(LEFT_COLUMN, 0f, z0 + 8.5f), 2, 1.6f, top, rim),
                Pad("Next Gate x12", new Vector3(RIGHT_COLUMN, 0f, z0 + 9.3f), 12, 1.6f, top, rim),
            };
            foreach (Gate gate in gates)
            {
                gate.transform.SetParent(root.transform, true);
            }

            Material wood = AssetDatabase.LoadAssetAtPath<Material>(MATERIALS + "Beam.mat");
            // the game's beams run from z 5.6 to 19.1 past the rail, 7 px further apart on screen than at x 4.6
            Beam(root.transform, wood, new Vector3(-4.75f, 0f, z0 + 12.35f), BEAM_WIDTH, 13.5f, 0f);
            Beam(root.transform, wood, new Vector3(4.75f, 0f, z0 + 12.35f), BEAM_WIDTH, 13.5f, 0f);

            // the red block guarding the x12: a red crate with its hit points on its face, the x12 right behind it
            Material red = Material("NextBlock", lit, new Color(0.93f, 0.2f, 0.27f));
            GameObject block = Flat("Next Block", PrimitiveType.Cube, red, new Vector3(RIGHT_COLUMN, 0.8f, z0 + 7.6f), new Vector3(3.0f, 1.6f, 1.5f));
            Bevel(block, 1.6f, 3.0f, 1.5f);
            block.transform.SetParent(root.transform, true);
            SceneryBuilder.ContactShade(root.transform, "Block shade", new Vector3(RIGHT_COLUMN - 0.05f, 0f, z0 + 7.65f), 3.0f, 1.5f, 0f);
            Texture2D fifty = AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/UI/BlockLabel_50.png");
            if (fifty != null)
            {
                GameObject label = new GameObject("Block number");
                label.transform.SetParent(root.transform, false);
                // the game's "50" sits in the middle of the face (its frame at 82 s): a little above the block's centre
                label.transform.position = new Vector3(RIGHT_COLUMN, 0.95f, z0 + 6.8f);
                // on the block's front face
                label.transform.rotation = Quaternion.identity;
                // taller than its picture: the camera sees the upright face foreshortened
                label.transform.localScale = new Vector3(2.0f, 1.5f, 1f);
                label.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(SceneryMeshes.Sheet());
                MeshRenderer labelRenderer = label.AddComponent<MeshRenderer>();
                Material labelMaterial = Material("BlockNumber_50", Shader.Find("MobControl/Overlay"), Color.white);
                labelMaterial.SetTexture("_MainTex", fifty);
                labelMaterial.renderQueue = 3010;
                labelRenderer.sharedMaterial = labelMaterial;
                labelRenderer.shadowCastingMode = ShadowCastingMode.Off;
            }

            // the pipe, the game's path in 3D (its frames at 78-100 s, mapped through our camera, which is the game's):
            // a mouth on the sand at the bottom middle facing the camera, a short run on the sand, a steep climb away up
            // the lane to an apex 5 m up, then one bend over into a diagonal drop to the right and toward the camera,
            // landing on the sand beside the right beam; a bend onto the lane, back up it on the ground (that leg hides
            // behind the drop on screen, narrower because it is farther), a turn left, and the far mouth tipped up
            // toward the camera. Fitted by projection: every centre line lands within ~10 px (of 390) of the game's.
            Material pipe = PipeMaterial(lit);
            Material pipeInside = PipeInsideMaterial(lit);
            // the game's tube measures 34 px wide on screen at the leg (390 px wide frame): 1.12 m
            const float RADIUS = 0.56f;
            const float REST = 0.66f;   // the tube's centre when it lies on the sand
            TubePath route = new TubePath(new Vector3(0f, REST, z0 + 6.3f), Vector3.forward);
            route.Straight(1.6f, 4);
            route.Turn(new Vector3(0.02f, 0.8f, 0.6f), 1.6f, 8);
            route.Straight(4.6f, 6);
            route.Turn(new Vector3(0.35f, -1f, -0.3f), 1.5f, 14);
            // down to the sand, where it bends onto the lane: the straight is as long as that takes
            route.StraightDownTo(REST, Vector3.forward, 1.0f, 8);
            route.Turn(Vector3.forward, 1.0f, 12);
            route.Straight(5.4f, 6);
            route.Turn(Vector3.left, 1.0f, 10);
            route.Straight(1.1f, 2);
            // the far mouth tips up toward the camera: the game shows its whole ring
            route.Turn(new Vector3(0f, 0.6f, -0.8f), 0.9f, 8);
            route.Straight(0.3f, 2);
            List<Vector3> path = route.Points;
            GameObject loop = new GameObject("Level 2 pipe");
            loop.transform.SetParent(root.transform, false);
            loop.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(SweptTube("LoopPipe", path, RADIUS, 16));
            loop.AddComponent<MeshRenderer>().sharedMaterial = pipe;
            // a collar at each end, facing along the path out of the tube
            PipeMouth(root.transform, "Pipe mouth", path[0], (path[0] - path[1]).normalized, RADIUS, pipe, pipeInside);
            PipeMouth(root.transform, "Pipe exit", path[path.Count - 1], (path[path.Count - 1] - path[path.Count - 2]).normalized, RADIUS, pipe, pipeInside);
            // the arch's soft shadow on the sand, thrown to its right as the game's (sun from the upper left)
            SceneryBuilder.Decal(root.transform, "Pipe shade", "SoftRect.png", new Color(0.62f, 0.34f, 0.12f, 0.5f), new Vector3(2.4f, 0f, z0 + 12f), 4.4f, 9f, 0f);

            // the next tower: the first one's look, nothing more (no hit points, nothing fires); up on the left as the
            // game's, clear of the pipe's far mouth
            GameObject tower = Object.Instantiate(firstTower.gameObject);
            tower.name = "Next Tower";
            Object.DestroyImmediate(tower.GetComponent<Tower>());
            tower.transform.position = new Vector3(-2.6f, firstTower.transform.position.y, z0 + 23.5f);
            tower.transform.SetParent(root.transform, true);
            SetStatic(loop);
            return (gates);
        }

        /// <summary>
        /// A tube's centre line drawn like a plumber bends pipe: straights and round bends of a set radius, each bend
        /// turning the heading toward a new one in the plane of both. No kinks, no twist: every bend is a true arc.
        /// </summary>
        private sealed class TubePath
        {
            public readonly List<Vector3> Points = new List<Vector3>();
            private Vector3 _at;
            private Vector3 _heading;

            public TubePath(Vector3 start, Vector3 heading)
            {
                _at = start;
                _heading = heading.normalized;
                Points.Add(start);
            }

            public void Straight(float length, int steps)
            {
                for (int s = 1; s <= steps; s++)
                {
                    Points.Add(_at + _heading * (length * s / steps));
                }
                _at = Points[Points.Count - 1];
            }

            public void Turn(Vector3 heading, float radius, int steps)
            {
                Vector3 to = heading.normalized;
                float cos = Mathf.Clamp(Vector3.Dot(_heading, to), -1f, 1f);
                float angle = Mathf.Acos(cos);
                // the bend's inward axis: the part of the new heading square to the old one
                Vector3 inward = (to - _heading * cos).normalized;
                Vector3 from = _at;
                for (int s = 1; s <= steps; s++)
                {
                    float t = angle * s / steps;
                    Points.Add(from + inward * (radius * (1f - Mathf.Cos(t))) + _heading * (radius * Mathf.Sin(t)));
                }
                _at = Points[Points.Count - 1];
                _heading = to;
            }

            /// <summary>
            /// Goes straight, descending, exactly as far as needed so that the bend onto `nextHeading` (radius `radius`,
            /// to be called next) ends at `height`.
            /// </summary>
            public void StraightDownTo(float height, Vector3 nextHeading, float radius, int steps)
            {
                Vector3 to = nextHeading.normalized;
                float cos = Mathf.Clamp(Vector3.Dot(_heading, to), -1f, 1f);
                float angle = Mathf.Acos(cos);
                Vector3 inward = (to - _heading * cos).normalized;
                float bendDrop = inward.y * radius * (1f - Mathf.Cos(angle)) + _heading.y * radius * Mathf.Sin(angle);
                float length = (height - _at.y - bendDrop) / _heading.y;
                if (length < 0.1f)
                {
                    Debug.LogWarning("[Builder] pipe path: no room to descend to " + height + " (needs " + length + ")");
                    length = 0.1f;
                }
                Straight(length, steps);
            }
        }

        /// <summary>
        /// The pipe's mouth as the game's: a thick collar with rounded edges, wider than the tube, round a deep opening
        /// whose inside darkens toward a black back. `outward` is the way the opening faces. The mesh runs along its
        /// local y like a cylinder primitive, so Obstacle.Gulp can squeeze its local x and z.
        /// </summary>
        private static GameObject PipeMouth(Transform parent, string name, Vector3 at, Vector3 outward, float radius, Material pipe, Material inside)
        {
            const int SIDES = 24;
            float outer = radius * 1.33f;
            float hole = radius * 0.8f;
            float front = radius * 0.22f;
            float back = -radius * 0.5f;
            float corner = radius * 0.13f;
            // the collar's cross-section (r, y) with its normal, round the loop, corners as quarter arcs
            List<Vector4> profile = new List<Vector4>();
            Arc(profile, hole + corner, front - corner, corner, 180f, 90f);
            Arc(profile, outer - corner, front - corner, corner, 90f, 0f);
            Arc(profile, outer - corner, back + corner, corner, 0f, -90f);
            Arc(profile, hole + corner, back + corner, corner, -90f, -180f);
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Color> colours = new List<Color>();
            List<int> collar = new List<int>();
            List<int> dark = new List<int>();
            Revolve(profile, SIDES, 1f, vertices, normals, colours, collar, false);
            // the inside: the tube's bore from the collar's rounded inner edge to a black back, a little way in; the
            // occlusion (vertex colour r, read by the Toy shader) fades it to black, its floor keeps a touch of light
            List<Vector4> bore = new List<Vector4>
            {
                new Vector4(hole, front - corner, 1f, 0f), new Vector4(hole, back, 0.55f, 0f),
                new Vector4(hole, back - radius * 0.9f, 0.14f, 0f), new Vector4(hole * 0.98f, back - radius * 2.2f, 0f, 0f),
                new Vector4(0f, back - radius * 2.2f, 0f, 0f),
            };
            Revolve(bore, SIDES, -1f, vertices, normals, colours, dark, true);
            Mesh mesh = new Mesh();
            mesh.name = "PipeMouth";
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colours);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(collar, 0);
            mesh.SetTriangles(dark, 1);
            mesh.RecalculateBounds();
            GameObject mouth = new GameObject(name);
            mouth.transform.SetParent(parent, false);
            mouth.transform.SetPositionAndRotation(at, Quaternion.FromToRotation(Vector3.up, outward));
            // one asset for every mouth of that radius, updated in place so the earlier mouths keep it
            mesh.name = "PipeMouth_" + Mathf.RoundToInt(radius * 100f);
            mouth.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.SaveFull(mesh);
            MeshRenderer renderer = mouth.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new Material[] { pipe, inside };
            return (mouth);
        }

        /// <summary>Quarter arc of a profile: (r, y, nr, ny) points round (cr, cy), from one angle to the other.</summary>
        private static void Arc(List<Vector4> profile, float cr, float cy, float radius, float fromDegrees, float toDegrees)
        {
            const int STEPS = 4;
            for (int s = 0; s <= STEPS; s++)
            {
                float a = Mathf.Lerp(fromDegrees, toDegrees, s / (float)STEPS) * Mathf.Deg2Rad;
                Vector2 n = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                profile.Add(new Vector4(cr + n.x * radius, cy + n.y * radius, n.x, n.y));
            }
        }

        /// <summary>
        /// Turns a profile (r, y, nr, ny) round the y axis into a surface. `facing` 1 keeps the profile's normal, -1
        /// flips it (a bore seen from inside). With `shaded`, the profile's z is the occlusion (vertex colour r).
        /// </summary>
        private static void Revolve(List<Vector4> profile, int sides, float facing, List<Vector3> vertices, List<Vector3> normals, List<Color> colours, List<int> triangles, bool shaded)
        {
            int first = vertices.Count;
            for (int p = 0; p < profile.Count; p++)
            {
                Vector4 point = profile[p];
                Vector2 n = shaded ? ProfileNormal(profile, p) : new Vector2(point.z, point.w);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    vertices.Add(radial * point.x + Vector3.up * point.y);
                    normals.Add((radial * n.x + Vector3.up * n.y).normalized * facing);
                    float ao = shaded ? point.z : 1f;
                    colours.Add(new Color(ao, ao, ao, 1f).linear);
                }
            }
            int ring = sides + 1;
            for (int p = 0; p < profile.Count - 1; p++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int a0 = first + p * ring + s;
                    int b0 = a0 + ring;
                    // wound to face the way the normal points, whichever way the profile runs
                    Vector3 geometric = Vector3.Cross(vertices[b0] - vertices[a0], vertices[b0 + 1] - vertices[a0]);
                    bool flip = Vector3.Dot(geometric, normals[a0] + normals[b0] + normals[b0 + 1]) < 0f;
                    Quad(triangles, a0, b0, b0 + 1, a0 + 1, flip);
                }
            }
        }

        private static void Quad(List<int> triangles, int a, int b, int c, int d, bool flip)
        {
            if (flip)
            {
                triangles.Add(a); triangles.Add(c); triangles.Add(b);
                triangles.Add(a); triangles.Add(d); triangles.Add(c);
                return;
            }
            triangles.Add(a); triangles.Add(b); triangles.Add(c);
            triangles.Add(a); triangles.Add(c); triangles.Add(d);
        }

        /// <summary>The outward normal of a profile at a point: square to the line through its neighbours.</summary>
        private static Vector2 ProfileNormal(List<Vector4> profile, int p)
        {
            Vector4 before = profile[Mathf.Max(p - 1, 0)];
            Vector4 after = profile[Mathf.Min(p + 1, profile.Count - 1)];
            Vector2 along = new Vector2(after.x - before.x, after.y - before.y).normalized;
            // the profile runs downward along the bore: the outward normal is to its right (away from the axis)
            return (new Vector2(-along.y, along.x));
        }

        /// <summary>
        /// A round tube along a path (rings facing along it), open at both ends: they get collars (PipeMouth). The
        /// rings' frame is carried along the path (parallel transport), so a bend in any direction keeps the tube
        /// smooth and untwisted.
        /// </summary>
        private static Mesh SweptTube(string name, List<Vector3> path, float radius, int sides)
        {
            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<int> triangles = new List<int>();
            Vector3 side = Vector3.right;
            for (int p = 0; p < path.Count; p++)
            {
                Vector3 forward = (path[Mathf.Min(p + 1, path.Count - 1)] - path[Mathf.Max(p - 1, 0)]).normalized;
                if (p == 0)
                {
                    // the first ring's sideways axis: the lane's, or anything square to the path when it runs along x
                    side = Mathf.Abs(forward.x) < 0.9f ? Vector3.right : Vector3.up;
                }
                side = Vector3.ProjectOnPlane(side, forward).normalized;
                Vector3 up = Vector3.Cross(forward, side);
                for (int s = 0; s < sides; s++)
                {
                    float a = s * Mathf.PI * 2f / sides;
                    Vector3 n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    vertices.Add(path[p] + n * radius);
                    normals.Add(n);
                }
                if (p > 0)
                {
                    int a0 = (p - 1) * sides;
                    int b0 = p * sides;
                    for (int s = 0; s < sides; s++)
                    {
                        int s1 = (s + 1) % sides;
                        // wound to face outward whichever way the frame turned out (a path along y flips its handedness)
                        Vector3 geometric = Vector3.Cross(vertices[b0 + s] - vertices[a0 + s], vertices[b0 + s1] - vertices[a0 + s]);
                        bool flip = Vector3.Dot(geometric, normals[a0 + s] + normals[b0 + s] + normals[b0 + s1]) < 0f;
                        Quad(triangles, a0 + s, b0 + s, b0 + s1, a0 + s1, flip);
                    }
                }
            }
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            // the Toy shader reads its baked shading from vertex colours: none would draw it black
            Color[] colours = new Color[vertices.Count];
            for (int c = 0; c < colours.Length; c++)
            {
                colours[c] = Color.white;
            }
            mesh.colors = colours;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return (mesh);
        }

        private static Gate[] BuildGates()
        {
            Shader lit = Shader.Find("MobControl/Toy");
            Material top = Material("PadTop", lit, PAD_TOP);
            Material rim = Material("PadRim", lit, PAD_RIM);
            s_padBase = Material("PadBase", lit, PAD_BASE);
            // the game's beach level: x3 then x2 stacked on the left of the cannon, x10 at the top right past the beams
            Gate[] gates = new Gate[3];
            // placed by mapping the game's frame through our camera (2026-12-05): centres and widths within a few percent
            gates[0] = Pad("Gate x3", new Vector3(-0.35f, 0f, 3.6f), 3, 1.6f, top, rim);
            gates[1] = Pad("Gate x2", new Vector3(-0.35f, 0f, 6.3f), 2, 1.6f, top, rim);
            // wide enough that nobody out of the pipe can miss it on the way to the tower (the pipe's exit is at z 13.9).
            // Screen position measured on the game's frames 53-66 s (box x 249-335, y 251-277 in 390 px phone space):
            // z 15.2 sat 6.5 px too high and 10% too wide (2026-12-10)
            gates[2] = Pad("Gate x10", new Vector3(3.45f, 0f, 14.95f), 10, 1.55f, top, rim);
            return (gates);
        }

        private static Gate Pad(string name, Vector3 at, int multiply, float halfWidth, Material top, Material rim)
        {
            GameObject root = new GameObject(name);
            root.transform.position = at;
            // the game's gate is its own picture, cut from the footage (GateBarrier.png): our camera is the game's, so a
            // quad facing it shows the gate with the right perspective baked in. Width in metres from the game's
            // frame: 3.3 m of screen for the x2 and x3 (halfWidth is the gameplay width, a little less than the picture)
            // widened 16.5% on 2026-12-10 to the game's measured x2 and x3 (366 px vs our 314 at the same height), the
            // picture itself redrawn wider (GateBarrier.png, 1815 x 599 design) so the hooks keep their proportions
            // the x10 reads smaller than the x2/x3 in the game (86 px wide vs 110 on its frames, measured 2026-12-10)
            float width = (halfWidth * 2f + 0.3f) * (multiply == 10 ? 0.9f : 1.025f);
            // the game's own gate (GateBarrier.png, redrawn clean from its footage): 1815 x 599 before the power-of-two stretch;
            // the far x10 is narrower but as tall in proportion as the game draws it (86 x 30 px against 110 x 40 for the
            // x2, measured 2026-12-10), so its picture is stretched a sixth taller
            float height = width * 599f / (multiply == 10 ? 1558f : 1815f);
            Quaternion facing = Quaternion.Euler(CAMERA_PITCH, 0f, 0f);
            SceneryBuilder.ContactShade(root.transform, "Pad shade", at + new Vector3(-0.05f, 0f, 0.12f), width, 0.35f, 0f);
            GameObject sheet = new GameObject("Top");
            sheet.transform.SetParent(root.transform, false);
            // its foot on the sand at the gate's line, the picture rising toward the camera's up
            sheet.transform.position = at + facing * new Vector3(0f, height * 0.5f, 0f);
            sheet.transform.rotation = facing;
            sheet.transform.localScale = new Vector3(width, height, 1f);
            sheet.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(SceneryMeshes.Sheet());
            MeshRenderer sheetRenderer = sheet.AddComponent<MeshRenderer>();
            Material fence = new Material(Shader.Find("MobControl/Fence"));
            fence.name = "GateFence";
            fence.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/Art/Textures/GateBarrier.png"));
            AssetDatabase.CreateAsset(fence, MATERIALS + name.Replace(" ", "_") + ".mat");
            sheetRenderer.sharedMaterial = fence;
            // the sheet is what casts the gate's shadow in the game (Fence.shader's caster pass, cut by the picture)
            sheetRenderer.shadowCastingMode = ShadowCastingMode.On;
            sheetRenderer.receiveShadows = false;
            // the number is printed on the gate, as in the game: soldiers passing in front of it hide part of it (a
            // HUD label was drawn over them). Over the fence (queue after it), facing the camera like the picture.
            MeshRenderer numberRenderer = null;
            Texture2D numberPicture = AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/UI/GateLabel_x" + multiply + ".png");
            if (numberPicture != null)
            {
                GameObject number = new GameObject("Number");
                number.transform.SetParent(root.transform, false);
                // the game's numbers are small on the panel: Ugo's choice (2026-12-10), the earlier labels at their
                // earlier size, kept when the gates were widened (half of the old 0.88 x2/x3 width, 1.02 for the x10)
                float numberWidth = (halfWidth * 2f + 0.3f) * (multiply == 10 ? 0.51f : 0.44f);
                // centred a little high on the panel: the game's number never touches the white foot line
                number.transform.position = at + facing * new Vector3(0f, height * 0.5f, -0.18f);
                // lying back on the panel, as the game's print: foreshortened, not a sign facing the camera
                number.transform.rotation = facing * Quaternion.Euler(22f, 0f, 0f);
                number.transform.localScale = new Vector3(numberWidth, numberWidth * 0.5f, 1f);
                number.AddComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(SceneryMeshes.Sheet());
                numberRenderer = number.AddComponent<MeshRenderer>();
                Material numberMaterial = Material("GateNumber_x" + multiply, Shader.Find("MobControl/Overlay"), Color.white);
                numberMaterial.SetTexture("_MainTex", numberPicture);
                numberMaterial.renderQueue = 3010;
                EditorUtility.SetDirty(numberMaterial);
                numberRenderer.sharedMaterial = numberMaterial;
                numberRenderer.shadowCastingMode = ShadowCastingMode.Off;
                numberRenderer.receiveShadows = false;
            }
            Gate gate = root.AddComponent<Gate>();
            gate.Multiply = multiply;
            gate.HalfWidth = halfWidth;
            gate.MoveAmplitude = 0f;
            gate.MoveSpeed = 0.2f;
            SerializedObject serialized = new SerializedObject(gate);
            serialized.FindProperty("_top").objectReferenceValue = sheetRenderer;
            serialized.FindProperty("_topColor").colorValue = Color.white;
            serialized.FindProperty("_number").objectReferenceValue = numberRenderer;
            serialized.FindProperty("_numberLabel").stringValue = "x" + multiply;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (gate);
        }

        /// <summary>"Hold to Shoot" baked with its outline (UI/HoldToShoot.png), imported as a sprite.</summary>
        private static Sprite HintSprite()
        {
            return (UiPicture("HoldToShoot.png"));
        }

        /// <summary>A baked picture in UI/ (text with its outline), imported as an uncompressed sprite.</summary>
        private static Sprite UiPicture(string file)
        {
            string path = ROOT + "/UI/" + file;
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                // a new texture defaults to Multiple: then the file holds no main Sprite and the Image stays white
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.maxTextureSize = 1024;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            return (AssetDatabase.LoadAssetAtPath<Sprite>(path));
        }

        /// <summary>A picture used on a quad: clamped, no mipmaps, full size, its alpha kept.</summary>
        private static void EnsureTexture(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                return;
            }
            importer.textureType = TextureImporterType.Default;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = true;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static GameObject Part(Transform parent, string name, Mesh mesh, Material material, Vector3 at, Quaternion turn, Vector3 scale)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(parent, false);
            part.transform.position = at;
            part.transform.rotation = turn;
            part.transform.localScale = scale;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return (part);
        }

        private static CrowdGpuRenderer BuildCrowd(string name, string materialName, Color colour, bool facingCamera, int capacity)
        {
            return (BuildCrowd(name, materialName, colour, facingCamera, capacity, "Soldier_Rest.asset"));
        }

        private static CrowdGpuRenderer BuildCrowd(string name, string materialName, Color colour, bool facingCamera, int capacity, string body)
        {
            Material material = Material(materialName, Shader.Find("MobControl/Crowd"), colour);
            // a soft warm patch, lighter than the sun's cast shadows (the game's soldiers), not a grey one
            material.SetColor("_ShadowColor", new Color(0.88f, 0.64f, 0.36f));
            GameObject root = new GameObject(name);
            CrowdGpuRenderer renderer = root.AddComponent<CrowdGpuRenderer>();
            SerializedObject serialized = new SerializedObject(renderer);
            serialized.FindProperty("_soldier").objectReferenceValue = AssetDatabase.LoadAssetAtPath<SoldierMeshData>(ROOT + "/Art/Models/" + body);
            serialized.FindProperty("_material").objectReferenceValue = material;
            serialized.FindProperty("_facingCamera").boolValue = facingCamera;
            serialized.FindProperty("_capacity").intValue = capacity;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (renderer);
        }

        /// <summary>The cannon's tyre tracks: pale tread strips (TyreTread.png, repeated along them) on the sand.</summary>
        private static void BuildTyreTracks(Cannon cannon)
        {
            string path = ROOT + "/Art/Textures/TyreTread.png";
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                // it repeats along the strip
                importer.wrapModeU = TextureWrapMode.Clamp;
                importer.wrapModeV = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
            Material material = Material("TyreTracks", Shader.Find("MobControl/Overlay"), Color.white);
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(path));
            EditorUtility.SetDirty(material);
            GameObject tracks = new GameObject("Tyre Tracks");
            tracks.AddComponent<MeshFilter>();
            MeshRenderer renderer = tracks.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            TyreTracks component = tracks.AddComponent<TyreTracks>();
            SerializedObject serialized = new SerializedObject(component);
            serialized.FindProperty("_cannon").objectReferenceValue = cannon;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>The game's pipe: bright lime, a strong shine on its lit side, a darker green on the other.</summary>
        private static Material PipeMaterial(Shader lit)
        {
            Material pipe = Material("Pipe", lit, PIPE);
            // strong contrast across it, as the game's: a saturated lime down its lit side (#85fe3f, never white: the
            // game's pipe is matte, no hard shine), a deep green on the other
            pipe.SetFloat("_Gloss", 0.3f);
            pipe.SetFloat("_Shine", 0f);
            pipe.SetFloat("_Fresnel", 0.12f);
            pipe.SetColor("_ShadeColor", new Color(0.18f, 0.36f, 0.22f));
            EditorUtility.SetDirty(pipe);
            return (pipe);
        }

        /// <summary>
        /// The pipe's bore behind each mouth: a dark grey-blue that the sun still shades (its floor a touch lighter than
        /// its ceiling, as the game's), going black with the baked occlusion toward the back. No shine, no rim.
        /// </summary>
        private static Material PipeInsideMaterial(Shader lit)
        {
            Material inside = Material("PipeInside", lit, PIPE_END);
            inside.SetFloat("_Gloss", 0f);
            inside.SetFloat("_Shine", 0f);
            inside.SetFloat("_Fresnel", 0f);
            inside.SetFloat("_Contact", 0f);
            inside.SetColor("_ShadeColor", new Color(0.3f, 0.32f, 0.4f));
            EditorUtility.SetDirty(inside);
            return (inside);
        }

        private static PuffRenderer BuildPuffs()
        {
            Material material = Material("Puff", Shader.Find("MobControl/Puff"), Color.white);
            // the cartoon clouds (Tankistador's Smoke Cloud sheet, 25 KB) for the wheel smoke
            material.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/Art/Textures/SmokeCloud.png"));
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
            // the pass sound cut to its hit, highs softened (Ugo, 2026-12-10: softer, more instant)
            serialized.FindProperty("_gate").objectReferenceValue = Clip("GatePass_Soft.wav");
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
            SerializedProperty pictures = serialized.FindProperty("_gatePictures");
            labels.arraySize = gateCount;
            plates.arraySize = gateCount;
            pictures.arraySize = gateCount;
            string[] baked = { "x2", "x3", "x10" };
            SerializedProperty labelSprites = serialized.FindProperty("_labelSprites");
            SerializedProperty labelNames = serialized.FindProperty("_labelNames");
            labelSprites.arraySize = baked.Length;
            labelNames.arraySize = baked.Length;
            for (int k = 0; k < baked.Length; k++)
            {
                labelSprites.GetArrayElementAtIndex(k).objectReferenceValue = UiPicture("GateLabel_" + baked[k] + ".png");
                labelNames.GetArrayElementAtIndex(k).stringValue = baked[k];
            }
            for (int i = 0; i < gateCount; i++)
            {
                // the value printed on the pad itself, as in the game
                Image plate = Panel(canvasRect, "Gate sign " + i, rounded, new Color(0f, 0f, 0f, 0f), Vector2.zero, new Vector2(128f, 54f));
                Projected(plate.rectTransform);
                Text label = Label(plate.rectTransform, "Text", font, 64, Color.white, "x2", new Vector2(0f, 2f), new Vector2(240f, 90f));
                // the game's numbers wear a thick dark navy outline: two outlines, one each way, make it even all round
                label.GetComponent<Outline>().effectColor = new Color(0.06f, 0.05f, 0.22f, 1f);
                label.GetComponent<Outline>().effectDistance = new Vector2(5f, -5f);
                Outline second = label.gameObject.AddComponent<Outline>();
                second.effectColor = new Color(0.06f, 0.05f, 0.22f, 1f);
                second.effectDistance = new Vector2(-5f, 5f);
                // stored 512 x 256: the box keeps that 2:1, every number at the same scale
                Image picture = Panel(plate.rectTransform, "Picture", null, Color.white, new Vector2(0f, 4f), new Vector2(184f, 92f));
                picture.raycastTarget = false;
                pictures.GetArrayElementAtIndex(i).objectReferenceValue = picture;
                labels.GetArrayElementAtIndex(i).objectReferenceValue = label;
                plates.GetArrayElementAtIndex(i).objectReferenceValue = plate.rectTransform;
            }

            // the tower's hit points, printed on its model's black sign (the Image draws nothing: the sign is 3D);
            // the HUD scales it to the sign's size on screen (Hud.TOWER_SIGN_LAYOUT)
            Image pill = Panel(canvasRect, "Tower HP", null, Color.black, Vector2.zero, new Vector2(150f, 54f));
            pill.enabled = false;
            Projected(pill.rectTransform);
            // a little smaller than the sign: the digits must not touch its edges (Ugo, 2026-12-10)
            Text hp = Label(pill.rectTransform, "Text", font, 33, Color.white, "3.0K", new Vector2(0f, 1f), new Vector2(150f, 54f));
            hp.GetComponent<Outline>().enabled = false;
            serialized.FindProperty("_towerPill").objectReferenceValue = pill.rectTransform;
            serialized.FindProperty("_towerLabel").objectReferenceValue = hp;

            // the champion meter beside the cannon
            // the champion meter beside the cannon: a white capsule, dark inside, a lightning bolt over the fill
            Image meter = Panel(canvasRect, "Meter", rounded, Color.white, Vector2.zero, new Vector2(66f, 214f));
            Projected(meter.rectTransform);
            // the game's capsule wears a dark outer line round its white rim: it reads on pale sand
            Image meterEdge = Panel(meter.rectTransform, "Edge", rounded, new Color(0.10f, 0.08f, 0.18f, 1f), Vector2.zero, new Vector2(76f, 224f));
            meterEdge.transform.SetAsFirstSibling();
            Image meterRim = Panel(meter.rectTransform, "Rim", rounded, Color.white, Vector2.zero, new Vector2(66f, 214f));
            meterRim.transform.SetSiblingIndex(1);
            meter.color = new Color(1f, 1f, 1f, 0f);
            Image inside = Panel(meter.rectTransform, "Inside", rounded, new Color(0.17f, 0.18f, 0.23f, 1f), Vector2.zero, new Vector2(48f, 196f));
            Image fill = Panel(meter.rectTransform, "Fill", rounded, new Color(0.35f, 0.75f, 1f), new Vector2(0f, 12f), new Vector2(40f, 190f));
            fill.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            fill.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            fill.rectTransform.pivot = new Vector2(0.5f, 0f);
            Image bolt = Panel(meter.rectTransform, "Bolt", AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Bolt.png"), new Color(0.14f, 0.12f, 0.22f, 0.9f), new Vector2(0f, -10f), new Vector2(46f, 46f));
            bolt.raycastTarget = false;
            inside.raycastTarget = false;
            // "RELEASE!" baked in the game's gold with its navy outline, over the cannon (stored 512 x 128)
            Image release = Panel(canvasRect, "Release", UiPicture("Hud_Release.png"), Color.white, Vector2.zero, new Vector2(340f, 85f));
            Projected(release.rectTransform);
            CanvasGroup releaseGroup = release.gameObject.AddComponent<CanvasGroup>();
            releaseGroup.blocksRaycasts = false;
            // no Dr. Normie bubble on the first charge: "RELEASE!" every time reads better (Ugo, 2026-12-10)
            serialized.FindProperty("_meterBolt").objectReferenceValue = bolt;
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
            // the game's lime swish behind the sliding fingertip
            Image swishImage = Panel(tutorial.GetComponent<RectTransform>(), "Swish", AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/Swish.png"), new Color(0.72f, 1f, 0.3f, 0.9f), Vector2.zero, new Vector2(220f, 52f));
            swishImage.raycastTarget = false;
            Projected(swishImage.rectTransform);
            swishImage.rectTransform.pivot = new Vector2(1f, 0.5f);
            // the game's hand, redrawn clean from its footage (fal.ai edit, 2026-12-10): its box is the sprite's own shape,
            // its pivot the fingertip (top left of the glove)
            Image handImage = Panel(tutorial.GetComponent<RectTransform>(), "Hand", hand, Color.white, Vector2.zero, new Vector2(212f, 308f));
            // the box keeps the glove's shape (0.689): the picture is stored square, Luna rounds textures to powers of two
            handImage.preserveAspect = false;
            Projected(handImage.rectTransform);
            handImage.rectTransform.pivot = new Vector2(0.207f, 0.98f);
            // the game's own line, on a pale band across the screen under the cannon
            Image band = Panel(tutorial.GetComponent<RectTransform>(), "Band", null, new Color(0.88f, 0.95f, 0.70f, 0.78f), new Vector2(0f, 250f), new Vector2(1400f, 150f));
            band.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            band.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            band.raycastTarget = false;
            // a picture, not a Text: Luna drops UGUI's Outline and Shadow, and the game's line has a thick navy outline
            Image hint = Panel(tutorial.GetComponent<RectTransform>(), "Hint", HintSprite(), Color.white, new Vector2(0f, 252f), new Vector2(700f, 146f));
            hint.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            hint.rectTransform.anchorMax = new Vector2(0.5f, 0f);
            // stored 1024 x 256 for Luna's power-of-two rounding: the box (4.79:1) is the line's real shape
            hint.preserveAspect = false;
            hint.raycastTarget = false;
            // the glove presses over the band, as the game's
            handImage.transform.SetAsLastSibling();
            serialized.FindProperty("_tutorial").objectReferenceValue = tutorialGroup;
            // the last screen after a win: the game's logo over the next level, the tutorial hand under it
            Image nextLogo = Panel(canvasRect, "Next level logo", logo, Color.white, new Vector2(0f, 800f), new Vector2(700f, 375f));
            nextLogo.preserveAspect = true;
            nextLogo.raycastTarget = false;
            nextLogo.gameObject.SetActive(false);
            serialized.FindProperty("_nextLogo").objectReferenceValue = nextLogo.rectTransform;
            serialized.FindProperty("_hand").objectReferenceValue = handImage.rectTransform;
            serialized.FindProperty("_ring").objectReferenceValue = ringImage.rectTransform;
            serialized.FindProperty("_ringImage").objectReferenceValue = ringImage;
            serialized.FindProperty("_swish").objectReferenceValue = swishImage;

            // the banner: the game's "BATTLE SUCCESSFUL" ribbon across the screen, its title baked with the outline
            string[] titleTexts = { "VICTORY!", "SO CLOSE!", "BATTLE FAILED" };
            string[] titleFiles = { "Hud_TitleVictory.png", "Hud_TitleSoClose.png", "Hud_TitleFailed.png" };
            string[] ribbonFiles = { "Hud_RibbonBlue.png", "Hud_RibbonRed.png", "Hud_RibbonRed.png" };
            SerializedProperty titleNames = serialized.FindProperty("_titleNames");
            SerializedProperty titleSprites = serialized.FindProperty("_titleSprites");
            SerializedProperty titleRibbons = serialized.FindProperty("_titleRibbons");
            titleNames.arraySize = titleTexts.Length;
            titleSprites.arraySize = titleTexts.Length;
            titleRibbons.arraySize = titleTexts.Length;
            for (int k = 0; k < titleTexts.Length; k++)
            {
                titleNames.GetArrayElementAtIndex(k).stringValue = titleTexts[k];
                titleSprites.GetArrayElementAtIndex(k).objectReferenceValue = UiPicture(titleFiles[k]);
                titleRibbons.GetArrayElementAtIndex(k).objectReferenceValue = UiPicture(ribbonFiles[k]);
            }
            GameObject bannerRoot = new GameObject("Banner", typeof(RectTransform));
            bannerRoot.transform.SetParent(canvasRect, false);
            RectTransform bannerRect = bannerRoot.GetComponent<RectTransform>();
            // a little above the middle, as the game's (it sits over the field, not on the cannon)
            bannerRect.anchoredPosition = new Vector2(0f, 120f);
            bannerRect.sizeDelta = new Vector2(1200f, 200f);
            // wider than any phone: the band runs off both edges (stored 512 x 128, stretched)
            Image ribbon = Panel(bannerRect, "Ribbon", UiPicture("Hud_RibbonBlue.png"), Color.white, Vector2.zero, new Vector2(1800f, 190f));
            // stored 1024 x 256: the box keeps that 4:1
            Image bannerPicture = Panel(bannerRect, "Title", UiPicture("Hud_TitleVictory.png"), Color.white, new Vector2(0f, 4f), new Vector2(760f, 190f));
            serialized.FindProperty("_bannerRibbon").objectReferenceValue = ribbon;
            serialized.FindProperty("_bannerPicture").objectReferenceValue = bannerPicture;
            Text banner = Label(bannerRect, "Text", font, 110, Color.white, "VICTORY!", Vector2.zero, new Vector2(1200f, 200f));
            // a thick dark outline and a drop, as the game's titles
            Outline bannerOutline = banner.GetComponent<Outline>();
            bannerOutline.effectColor = new Color(0.22f, 0.10f, 0.30f, 1f);
            bannerOutline.effectDistance = new Vector2(7f, -7f);
            Shadow bannerShadow = banner.gameObject.AddComponent<Shadow>();
            bannerShadow.effectColor = new Color(0.22f, 0.10f, 0.30f, 1f);
            bannerShadow.effectDistance = new Vector2(0f, -14f);
            CanvasGroup bannerGroup = bannerRoot.AddComponent<CanvasGroup>();
            bannerGroup.blocksRaycasts = false;
            serialized.FindProperty("_banner").objectReferenceValue = banner;
            serialized.FindProperty("_bannerGroup").objectReferenceValue = bannerGroup;

            // the end card
            GameObject end = new GameObject("End Card", typeof(RectTransform));
            end.transform.SetParent(canvasRect, false);
            Stretch(end.GetComponent<RectTransform>());
            CanvasGroup endGroup = end.AddComponent<CanvasGroup>();
            Image dim = end.AddComponent<Image>();
            dim.color = new Color(0.04f, 0.05f, 0.12f, 0.86f);
            Image logoImage = Panel(end.GetComponent<RectTransform>(), "Logo", logo, Color.white, new Vector2(0f, 380f), new Vector2(760f, 420f));
            logoImage.preserveAspect = true;
            Text title = Label(end.GetComponent<RectTransform>(), "Title", font, 110, new Color(1f, 0.86f, 0.22f), "VICTORY!", new Vector2(0f, 20f), new Vector2(1000f, 150f));
            title.GetComponent<Outline>().effectColor = new Color(0.30f, 0.12f, 0.02f, 1f);
            title.GetComponent<Outline>().effectDistance = new Vector2(5f, -5f);
            Image titlePicture = Panel(end.GetComponent<RectTransform>(), "Title picture", UiPicture("Hud_TitleSoClose.png"), Color.white, new Vector2(0f, 20f), new Vector2(840f, 210f));
            serialized.FindProperty("_endTitlePicture").objectReferenceValue = titlePicture;
            // the game's NEXT button: lime face, a deep green lip, a navy outline round both, dark green words (no
            // outline needed: dark on lime reads, and Luna would drop it anyway)
            Image buttonEdge = Panel(end.GetComponent<RectTransform>(), "Play Now edge", rounded, new Color(0.10f, 0.08f, 0.22f), new Vector2(0f, -230f), new Vector2(652f, 194f));
            buttonEdge.raycastTarget = false;
            Image buttonBase = Panel(end.GetComponent<RectTransform>(), "Play Now base", rounded, new Color(0f, 0.60f, 0.01f), new Vector2(0f, -234f), new Vector2(640f, 170f));
            buttonBase.raycastTarget = false;
            Image button = Panel(end.GetComponent<RectTransform>(), "Play Now", rounded, new Color(0.53f, 0.84f, 0f), new Vector2(0f, -220f), new Vector2(640f, 162f));
            Text buttonText = Label(button.rectTransform, "Text", font, 76, new Color(0.06f, 0.22f, 0f), "PLAY NOW", new Vector2(0f, 4f), new Vector2(640f, 170f));
            buttonText.GetComponent<Outline>().enabled = false;
            Text tap = Label(end.GetComponent<RectTransform>(), "Tap", font, 38, new Color(1f, 1f, 1f, 0.8f), "Tap anywhere to play", new Vector2(0f, -360f), new Vector2(800f, 60f));
            tap.GetComponent<Outline>().enabled = false;
            serialized.FindProperty("_endCard").objectReferenceValue = endGroup;
            serialized.FindProperty("_endTitle").objectReferenceValue = title;
            // one group for the outline, the lip and the face: the pulse scales the whole button (the lip stayed still)
            GameObject buttonGroup = new GameObject("Play Now group", typeof(RectTransform));
            RectTransform groupRect = buttonGroup.GetComponent<RectTransform>();
            groupRect.SetParent(end.GetComponent<RectTransform>(), false);
            groupRect.anchoredPosition = new Vector2(0f, -226f);
            groupRect.sizeDelta = Vector2.zero;
            buttonEdge.rectTransform.SetParent(groupRect, true);
            buttonBase.rectTransform.SetParent(groupRect, true);
            button.rectTransform.SetParent(groupRect, true);
            serialized.FindProperty("_endButton").objectReferenceValue = groupRect;

            // the logo, small, top left: the brand from the first frame
            Image brand = Panel(canvasRect, "Brand", logo, Color.white, new Vector2(150f, -90f), new Vector2(240f, 130f));
            brand.preserveAspect = true;
            brand.rectTransform.anchorMin = new Vector2(0f, 1f);
            brand.rectTransform.anchorMax = new Vector2(0f, 1f);
            serialized.FindProperty("_brand").objectReferenceValue = brand.gameObject;

            // the speaker, top right: sound off and on (browsers start playables with sound, phones in public want it off)
            Sprite soundOn = AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/SoundOn.png");
            Sprite soundOff = AssetDatabase.LoadAssetAtPath<Sprite>(ROOT + "/UI/SoundOff.png");
            Image soundPlate = Panel(canvasRect, "Sound", rounded, new Color(0.1f, 0.08f, 0.14f, 0.45f), new Vector2(-80f, -90f), new Vector2(110f, 110f));
            soundPlate.rectTransform.anchorMin = new Vector2(1f, 1f);
            soundPlate.rectTransform.anchorMax = new Vector2(1f, 1f);
            Image speaker = Panel(soundPlate.rectTransform, "Speaker", soundOn, Color.white, Vector2.zero, new Vector2(80f, 80f));
            speaker.raycastTarget = false;
            serialized.FindProperty("_soundButton").objectReferenceValue = soundPlate;
            serialized.FindProperty("_speaker").objectReferenceValue = speaker;
            serialized.FindProperty("_soundOn").objectReferenceValue = soundOn;
            serialized.FindProperty("_soundOff").objectReferenceValue = soundOff;

            // development: frame rate, top right
            GameObject fpsRoot = new GameObject("FPS", typeof(RectTransform));
            fpsRoot.transform.SetParent(canvasRect, false);
            RectTransform fpsRect = fpsRoot.GetComponent<RectTransform>();
            fpsRect.anchorMin = new Vector2(1f, 1f);
            fpsRect.anchorMax = new Vector2(1f, 1f);
            fpsRect.pivot = new Vector2(1f, 1f);
            fpsRect.anchoredPosition = new Vector2(-24f, -160f);
            fpsRect.sizeDelta = new Vector2(600f, 200f);
            // a dark plate behind the numbers: white text on sand was unreadable on the phone
            Image fpsBack = Panel(fpsRect, "Back", rounded, new Color(0.1f, 0.08f, 0.14f, 0.55f), new Vector2(16f, 12f), new Vector2(420f, 170f));
            fpsBack.rectTransform.anchorMin = new Vector2(1f, 1f);
            fpsBack.rectTransform.anchorMax = new Vector2(1f, 1f);
            fpsBack.rectTransform.pivot = new Vector2(1f, 1f);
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
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        #endregion

        /// <summary>Gives a scaled cube the chamfered stone beam's mesh: a 0.12 m bevel whatever the beam's size.</summary>
        private const string PREFABS = ROOT + "/Prefabs/";

        /// <summary>
        /// Tidies the generated scene for people opening it (Ugo, 2026-12-10): the reusable pieces saved as prefabs (the
        /// cannon, the tower, one per gate, level 2) and every root under a named group. No cost at run time: a prefab is
        /// an editor idea, the meshes and materials were already shared assets.
        /// </summary>
        private static void Organise(Cannon cannon, Tower tower, Gate[] gates, Gate[] nextGates)
        {
            Directory.CreateDirectory(PREFABS);
            foreach (Gate gate in gates)
            {
                SavePrefab(gate.gameObject, gate.name.Replace(" ", "_"));
            }
            SavePrefab(cannon.gameObject, "Cannon");
            SavePrefab(tower.gameObject, "Enemy_Tower");
            GameObject next = GameObject.Find("Next Level");
            if (next != null)
            {
                SavePrefab(next, "Level_2");
            }
            string[][] groups =
            {
                new[] { "Player", "Cannon" },
                new[] { "Level 1", "Enemy Tower", "Walls", "Gate ", "Attraction Points", "Team walls" },
                new[] { "Level 2", "Next Level" },
                new[] { "World", "Scenery", "Main Camera", "Sun", "Render Quality" },
                new[] { "Crowd", "Crowd " },
                new[] { "Effects", "Bursts", "Tyre Tracks" },
                new[] { "Interface", "HUD", "EventSystem" },
                new[] { "Game", "Game", "Audio" },
            };
            foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (string[] group in groups)
                {
                    bool match = false;
                    for (int k = 1; k < group.Length; k++)
                    {
                        string key = group[k];
                        match |= key.EndsWith(" ") ? root.name.StartsWith(key) : root.name == key;
                    }
                    if (!match || root.name == group[0] + " group")
                    {
                        continue;
                    }
                    GameObject parent = GameObject.Find("/" + group[0] + " group");
                    if (parent == null)
                    {
                        parent = new GameObject(group[0] + " group");
                    }
                    root.transform.SetParent(parent.transform, true);
                    break;
                }
            }
        }

        /// <summary>Saves a scene object as a prefab (its own file) and keeps the scene's copy linked to it.</summary>
        private static void SavePrefab(GameObject source, string file)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(source))
            {
                PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(source), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            }
            PrefabUtility.SaveAsPrefabAssetAndConnect(source, PREFABS + file + ".prefab", InteractionMode.AutomatedAction);
        }

        private const float BEAM_WIDTH = 0.95f;

        private static void Bevel(GameObject cube, float height, float width, float depth)
        {
            const float BEVEL = 0.12f;
            Mesh mesh = SceneryMeshes.BevelBox(BEVEL / width, BEVEL / height, BEVEL / depth);
            // one asset per beam size: they differ in their bevel's share of the unit box
            mesh.name = "Bevel_" + Mathf.RoundToInt(width * 100f) + "_" + Mathf.RoundToInt(depth * 100f);
            cube.GetComponent<MeshFilter>().sharedMesh = SceneryMeshes.Save(mesh);
        }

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
                // the game's plastic toy sheen
                material.SetFloat("_Smoothness", 0.32f);
                material.SetFloat("_SpecularHighlights", 1f);
                material.SetColor("_SpecColor", new Color(0.35f, 0.35f, 0.35f, 1f));
                material.EnableKeyword("_SPECULAR_COLOR");
            }
            EditorUtility.SetDirty(material);
            return (material);
        }
    }
}
