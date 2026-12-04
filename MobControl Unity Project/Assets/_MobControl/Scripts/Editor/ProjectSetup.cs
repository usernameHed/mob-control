using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MobControl.EditorTools
{
    /// <summary>
    /// One-shot setup of the project for Luna: a URP asset limited to what Luna supports, light import settings,
    /// and the first scene. Safe to run again (it only fills what is missing, the asset report is rewritten).
    /// Batch: Unity -batchmode -quit -executeMethod MobControl.EditorTools.ProjectSetup.Run
    /// </summary>
    public static class ProjectSetup
    {
        private const string ROOT = "Assets/_MobControl";
        private const string SETTINGS = ROOT + "/Settings";
        private const string SCENE = ROOT + "/Scenes/Playable.unity";

        [MenuItem("Mob Control/Setup/Run project setup")]
        public static void Run()
        {
            UniversalRenderPipelineAsset pipeline = CreatePipeline();
            GraphicsSettings.defaultRenderPipeline = pipeline;
            for (int i = 0; i < QualitySettings.count; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = pipeline;
            }
            // Luna runs WebGL2 with Unity 6, which supports linear lighting; colours then match the editor.
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.productName = "Mob Control";
            PlayerSettings.companyName = "Voodoo";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;

            ApplyImportSettings();
            CreateSceneIfMissing();
            WriteAssetReport();
            AssetDatabase.SaveAssets();
            Debug.Log("[Setup] Done");
        }

        private static UniversalRenderPipelineAsset CreatePipeline()
        {
            Directory.CreateDirectory(SETTINGS);
            string path = SETTINGS + "/URP_Playable.asset";
            UniversalRenderPipelineAsset existing = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
            if (existing != null)
            {
                return (existing);
            }

            UniversalRendererData renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            // Forward only: Luna has no deferred path.
            renderer.renderingMode = RenderingMode.Forward;
            renderer.postProcessData = null;
            AssetDatabase.CreateAsset(renderer, SETTINGS + "/URP_Playable_Renderer.asset");

            UniversalRenderPipelineAsset pipeline = UniversalRenderPipelineAsset.Create(renderer);
            // No HDR in Luna, and no post-processing to feed it anyway.
            pipeline.supportsHDR = false;
            pipeline.msaaSampleCount = 1;
            pipeline.renderScale = 1f;
            // One directional light casts (the only realtime shadow Luna has), one cascade: a phone pays per cascade.
            pipeline.shadowDistance = 45f;
            pipeline.shadowCascadeCount = 1;
            pipeline.mainLightShadowmapResolution = 1024;
            pipeline.maxAdditionalLightsCount = 0;
            pipeline.supportsCameraDepthTexture = false;
            pipeline.supportsCameraOpaqueTexture = false;
            AssetDatabase.CreateAsset(pipeline, path);
            // Soft shadows have no public setter; the game's shadows are soft, and Luna supports them.
            SerializedObject serialized = new SerializedObject(pipeline);
            serialized.FindProperty("m_SoftShadowsSupported").boolValue = true;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (pipeline);
        }

        /// <summary>Luna re-encodes everything anyway; these keep the editor close to what the playable will show.</summary>
        private static void ApplyImportSettings()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ROOT }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }
                bool isUi = path.Contains("/UI/");
                importer.textureType = isUi ? TextureImporterType.Sprite : TextureImporterType.Default;
                importer.maxTextureSize = 512;
                importer.mipmapEnabled = !isUi;
                importer.SaveAndReimport();
            }

            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { ROOT }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                {
                    continue;
                }
                importer.forceToMono = true;
                AudioImporterSampleSettings settings = importer.defaultSampleSettings;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.5f;
                // The music streams; short effects stay decompressed so they start instantly.
                settings.loadType = path.Contains("Music") ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }

            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ROOT }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer == null)
                {
                    continue;
                }
                importer.meshCompression = ModelImporterMeshCompression.High;
                importer.isReadable = false;
                importer.importCameras = false;
                importer.importLights = false;
                importer.importBlendShapes = false;
                // The crowd's run cycle is baked to meshes later (Step 2): the units stay generic rigs, never humanoid.
                importer.animationType = path.Contains("Normie") || path.Contains("ANIM") ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
            }
        }

        private static void CreateSceneIfMissing()
        {
            if (File.Exists(SCENE))
            {
                return;
            }
            UnityEngine.SceneManagement.Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Behind and above the cannon, looking up the lane, like the game.
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.55f, 0.78f, 0.98f);
            camera.fieldOfView = 60f;
            camera.farClipPlane = 120f;
            cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 11f, -9f), Quaternion.Euler(38f, 0f, 0f));
            cameraObject.AddComponent<UniversalAdditionalCameraData>().renderPostProcessing = false;

            GameObject lightObject = new GameObject("Sun");
            Light sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.9f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.6f;
            lightObject.transform.rotation = Quaternion.Euler(55f, -30f, 0f);

            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.32f, 0.36f, 0.45f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = camera.backgroundColor;
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 90f;

            Shader lit = Shader.Find("Universal Render Pipeline/Simple Lit");
            GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Lane";
            ground.transform.position = new Vector3(0f, 0f, 18f);
            ground.transform.localScale = new Vector3(1.2f, 1f, 5f);
            ground.GetComponent<Renderer>().sharedMaterial = SaveMaterial("Lane", lit, new Color(0.62f, 0.66f, 0.74f), null);
            Object.DestroyImmediate(ground.GetComponent<Collider>());

            Place("Art/Models/Cannon_Classic.fbx", "Cannon", new Vector3(0f, 0f, 0f), SaveMaterial("Cannon", lit, Color.white, "Art/Textures/Cannon_Diffuse.png"));
            Place("Art/Models/Tower_Standard_MESH.fbx", "Enemy Tower", new Vector3(0f, 0f, 38f), SaveMaterial("Tower", lit, Color.white, "Art/Textures/Tower_Diffuse.png"));
            Material gate = SaveMaterial("Gate", lit, new Color(0.35f, 0.55f, 1f), null);
            Place("Art/Models/SideGates.fbx", "Gate Left", new Vector3(-2.5f, 0f, 14f), gate);
            Place("Art/Models/SideGates.fbx", "Gate Right", new Vector3(2.5f, 0f, 22f), gate);

            EditorSceneManager.SaveScene(scene, SCENE);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(SCENE, true) };
        }

        private static Material SaveMaterial(string name, Shader shader, Color color, string texturePath)
        {
            string path = ROOT + "/Art/Materials/" + name + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                return (existing);
            }
            Material material = new Material(shader);
            material.SetColor("_BaseColor", color);
            if (texturePath != null)
            {
                material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ROOT + "/" + texturePath));
            }
            AssetDatabase.CreateAsset(material, path);
            return (material);
        }

        private static void Place(string modelPath, string name, Vector3 position, Material material)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(ROOT + "/" + modelPath);
            if (model == null)
            {
                Debug.LogWarning("[Setup] Missing model " + modelPath);
                return;
            }
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
            instance.name = name;
            instance.transform.position = position;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                // The cannon ships with a flat quad meant for a baked shadow texture the kit does not include.
                if (renderer.name == "ShadowPlane")
                {
                    renderer.gameObject.SetActive(false);
                    continue;
                }
                Material[] materials = new Material[renderer.sharedMaterials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    materials[i] = material;
                }
                renderer.sharedMaterials = materials;
            }
        }

        /// <summary>Triangles and bounds of every model, for ASSETS.md and to judge the scale of each FBX.</summary>
        private static void WriteAssetReport()
        {
            StringBuilder report = new StringBuilder();
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ROOT }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                int triangles = 0;
                int vertices = 0;
                int meshes = 0;
                Bounds bounds = new Bounds();
                bool first = true;
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    Mesh mesh = asset as Mesh;
                    if (mesh == null)
                    {
                        continue;
                    }
                    meshes++;
                    vertices += mesh.vertexCount;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                    {
                        triangles += (int)mesh.GetIndexCount(s) / 3;
                    }
                }
                foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
                {
                    if (first)
                    {
                        bounds = renderer.bounds;
                        first = false;
                    }
                    else
                    {
                        bounds.Encapsulate(renderer.bounds);
                    }
                }
                int clips = 0;
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is AnimationClip && !asset.name.StartsWith("__preview__"))
                    {
                        clips++;
                    }
                }
                report.AppendLine(Path.GetFileName(path) + ": meshes " + meshes + ", vertices " + vertices + ", triangles " + triangles
                    + ", size " + bounds.size.ToString("F2") + ", clips " + clips);
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/asset_report.txt", report.ToString());
            Debug.Log("[Setup] Asset report\n" + report);
        }
    }
}
