using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Lays the Playable scene out like the real game (Ugo's iPhone recording, 2026-12-04, in _Claude/brief/reference):
    /// a steep camera far behind the cannon so the whole level fits a portrait screen, the cannon low on the screen and
    /// the enemy tower near the top about 20 m away, a sand lane almost as wide as the screen. Run again after tuning
    /// the numbers here; it only moves the objects it knows by name.
    /// </summary>
    public static class ReferenceLayout
    {
        // The lane: 10 m wide, the cannon at z 0, the tower at z 20 (the recording shows about 1.8 screen widths
        // between them, seen from a camera tilted 58 degrees).
        public const float LANE_WIDTH = 10f;
        public const float TOWER_Z = 20f;
        private const float LANE_START = -6f;
        private const float LANE_END = 50f;

        private static readonly Color SAND = new Color(0.96f, 0.80f, 0.50f);
        private static readonly Color WATER = new Color(0.42f, 0.80f, 0.76f);

        [MenuItem("Mob Control/Setup/Apply reference layout (camera, lane, tower)")]
        public static void Apply()
        {
            Camera camera = Camera.main;
            if (camera != null)
            {
                // Solved against the recording (portrait 9:19.5): the cannon at 78% of the screen's height, the tower
                // at 22%, the lane 87% of the width at the cannon, the far end 0.8 as wide (a narrow lens far away).
                camera.fieldOfView = 30f;
                camera.transform.SetPositionAndRotation(new Vector3(0f, 41.5f, -22.5f), Quaternion.Euler(53f, 0f, 0f));
                camera.backgroundColor = WATER;
                camera.farClipPlane = 120f;
                EditorUtility.SetDirty(camera);
                EditorUtility.SetDirty(camera.transform);
            }
            RenderSettings.fog = false;
            // The camera is now ~50 m from the lane: the sun's shadow must reach that far (one cascade).
            UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset pipeline =
                UnityEngine.Rendering.GraphicsSettings.defaultRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
            if (pipeline != null)
            {
                pipeline.shadowDistance = 85f;
                EditorUtility.SetDirty(pipeline);
            }

            GameObject lane = GameObject.Find("Lane");
            if (lane != null)
            {
                // A Unity plane is 10 m: scale 1 = 10 m wide.
                float length = LANE_END - LANE_START;
                lane.transform.position = new Vector3(0f, 0f, (LANE_START + LANE_END) * 0.5f);
                lane.transform.localScale = new Vector3(LANE_WIDTH / 10f, 1f, length / 10f);
                Renderer renderer = lane.GetComponent<Renderer>();
                if (renderer != null && renderer.sharedMaterial != null)
                {
                    renderer.sharedMaterial.SetColor("_BaseColor", SAND);
                    EditorUtility.SetDirty(renderer.sharedMaterial);
                }
                EditorUtility.SetDirty(lane.transform);
            }

            Place("Cannon", new Vector3(0f, 0f, 0f), 1f);
            // The tower stands about 1.6 cannons wide in the recording; its mesh is 1.2 m wide.
            Place("Enemy Tower", new Vector3(0f, 0f, TOWER_Z), 1.6f);
            Place("Gate Left", new Vector3(-2.2f, 0f, 6f), 1f);
            Place("Gate Right", new Vector3(2.2f, 0f, 10f), 1f);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Layout] Reference layout applied");
        }

        private static void Place(string name, Vector3 position, float scale)
        {
            GameObject found = GameObject.Find(name);
            if (found == null)
            {
                return;
            }
            found.transform.position = position;
            found.transform.localScale = Vector3.one * scale;
            EditorUtility.SetDirty(found.transform);
        }
    }
}
