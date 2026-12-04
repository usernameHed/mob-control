using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Renders the playable scene's camera to a phone-sized PNG, so a change can be seen without opening the editor.
    /// Batch (needs graphics, so no -nographics): -executeMethod MobControl.EditorTools.SceneShot.Run
    /// </summary>
    public static class SceneShot
    {
        [MenuItem("Mob Control/Tools/Screenshot playable camera")]
        public static void Run()
        {
            // The editor compiles shaders in the background and draws a placeholder meanwhile: wait for the real ones.
            EditorSettings.asyncShaderCompilation = false;
            EditorSceneManager.OpenScene("Assets/_MobControl/Scenes/Playable.unity");
            RenderOpenScene();
        }

        /// <summary>Renders the scene as it is now, objects made by code included (a dry run of the gameplay).</summary>
        public static void RenderOpenScene()
        {
            EditorSettings.asyncShaderCompilation = false;
            Camera camera = Camera.main;
            RenderTexture target = new RenderTexture(540, 1170, 24);
            camera.targetTexture = target;
            camera.Render();
            camera.Render();
            RenderTexture.active = target;
            Texture2D image = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            image.Apply();
            camera.targetTexture = null;
            RenderTexture.active = null;
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes("Logs/scene_shot.png", image.EncodeToPNG());
            Debug.Log("[Shot] Logs/scene_shot.png");
        }
    }
}
