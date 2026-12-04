using MobControl.Playable;
using MobControl.Rendering;
using MobControl.Spike;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Adds the Step 1 crowd test to the open scene: two crowd renderers (blue, red), the test that moves them, and an
    /// FPS label. Run again to rebuild it. Remove the "Crowd Spike" and "Spike HUD" objects when the real crowd exists.
    /// </summary>
    public static class SpikeSetup
    {
        private const string MATERIALS = "Assets/_MobControl/Art/Materials/";

        [MenuItem("Mob Control/Setup/Add crowd test to scene")]
        public static void AddCrowdSpike()
        {
            DestroyIfFound("Crowd Spike");
            DestroyIfFound("Spike HUD");

            SoldierFrames frames = AssetDatabase.LoadAssetAtPath<SoldierFrames>("Assets/_MobControl/Art/Models/Soldier_Run.asset");
            GameObject root = new GameObject("Crowd Spike");
            CrowdSpike spike = root.AddComponent<CrowdSpike>();
            CrowdRenderer blue = AddRenderer(root, "Blue Crowd", frames, Material("Unit_Blue", new Color(0.15f, 0.42f, 1f)), false);
            CrowdRenderer red = AddRenderer(root, "Red Crowd", frames, Material("Unit_Red", new Color(1f, 0.25f, 0.25f)), true);
            Mesh rest = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/_MobControl/Art/Models/Soldier_Rest.asset");
            CrowdGpuRenderer blueGpu = AddGpuRenderer(root, "Blue Crowd GPU", rest, CrowdMaterial("Crowd_Blue", new Color(0.15f, 0.42f, 1f)), false);
            CrowdGpuRenderer redGpu = AddGpuRenderer(root, "Red Crowd GPU", rest, CrowdMaterial("Crowd_Red", new Color(1f, 0.25f, 0.25f)), true);
            SerializedObject serializedSpike = new SerializedObject(spike);
            serializedSpike.FindProperty("_blue").objectReferenceValue = blue;
            serializedSpike.FindProperty("_red").objectReferenceValue = red;
            serializedSpike.FindProperty("_blueGpu").objectReferenceValue = blueGpu;
            serializedSpike.FindProperty("_redGpu").objectReferenceValue = redGpu;
            serializedSpike.ApplyModifiedPropertiesWithoutUndo();

            GameObject hud = new GameObject("Spike HUD", typeof(RectTransform));
            Canvas canvas = hud.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = hud.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            GameObject labelObject = new GameObject("FPS", typeof(RectTransform));
            labelObject.transform.SetParent(hud.transform, false);
            RectTransform rect = labelObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(30f, -30f);
            rect.sizeDelta = new Vector2(-60f, 200f);
            Text label = labelObject.AddComponent<Text>();
            label.font = AssetDatabase.LoadAssetAtPath<Font>("Assets/_MobControl/UI/Outfit-VariableFont.ttf");
            label.fontSize = 56;
            label.color = Color.white;
            label.text = "FPS";
            labelObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);

            FpsCounter counter = labelObject.AddComponent<FpsCounter>();
            SerializedObject serializedCounter = new SerializedObject(counter);
            serializedCounter.FindProperty("_label").objectReferenceValue = label;
            serializedCounter.FindProperty("_crowd").objectReferenceValue = spike;
            serializedCounter.ApplyModifiedPropertiesWithoutUndo();

            AddRenderQuality();

            EditorSceneManager.MarkSceneDirty(root.scene);
            EditorSceneManager.SaveScene(root.scene);
            Selection.activeGameObject = root;
            Debug.Log("[Spike] Crowd test added and scene saved");
        }

        /// <summary>The Playground's resolution and shadow switches; kept in the real game too.</summary>
        private static void AddRenderQuality()
        {
            DestroyIfFound("Render Quality");
            GameObject quality = new GameObject("Render Quality");
            RenderQuality component = quality.AddComponent<RenderQuality>();
            GameObject sun = GameObject.Find("Sun");
            SerializedObject serialized = new SerializedObject(component);
            serialized.FindProperty("_sun").objectReferenceValue = sun != null ? sun.GetComponent<Light>() : null;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static CrowdRenderer AddRenderer(GameObject parent, string name, SoldierFrames frames, Material material, bool facingCamera)
        {
            GameObject child = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            child.transform.SetParent(parent.transform, false);
            child.GetComponent<MeshRenderer>().sharedMaterial = material;
            CrowdRenderer renderer = child.AddComponent<CrowdRenderer>();
            SerializedObject serialized = new SerializedObject(renderer);
            serialized.FindProperty("_frames").objectReferenceValue = frames;
            serialized.FindProperty("_facingCamera").boolValue = facingCamera;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (renderer);
        }

        private static CrowdGpuRenderer AddGpuRenderer(GameObject parent, string name, Mesh rest, Material material, bool facingCamera)
        {
            GameObject child = new GameObject(name);
            child.transform.SetParent(parent.transform, false);
            CrowdGpuRenderer renderer = child.AddComponent<CrowdGpuRenderer>();
            SerializedObject serialized = new SerializedObject(renderer);
            serialized.FindProperty("_soldier").objectReferenceValue = rest;
            serialized.FindProperty("_material").objectReferenceValue = material;
            serialized.FindProperty("_facingCamera").boolValue = facingCamera;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            return (renderer);
        }

        private static Material CrowdMaterial(string name, Color color)
        {
            string path = MATERIALS + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("MobControl/Crowd"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return (material);
        }

        private static Material Material(string name, Color color)
        {
            string path = MATERIALS + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Simple Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(material);
            return (material);
        }

        private static void DestroyIfFound(string name)
        {
            GameObject found = GameObject.Find(name);
            if (found != null)
            {
                Object.DestroyImmediate(found);
            }
        }
    }
}
