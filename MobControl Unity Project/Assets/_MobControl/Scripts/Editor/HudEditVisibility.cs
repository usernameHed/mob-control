using UnityEditor;
using UnityEngine;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Out of Play mode the HUD (labels, hand, meter, FPS plate) is hidden from the Game view, so the scene's look
    /// can be judged on its own; it comes back the moment Play starts. Only the canvas's enabled flag is touched,
    /// and only in the editor: it is switched back on before a save, and the HUD turns it on itself when the game
    /// starts (Hud.Init), so an exported build always shows it.
    /// </summary>
    [InitializeOnLoad]
    public static class HudEditVisibility
    {
        static HudEditVisibility()
        {
            EditorApplication.playModeStateChanged += OnPlayMode;
            EditorApplication.delayCall += Apply;
            UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += (scene, mode) => Apply();
            // never saved hidden: on before a save, hidden again after
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaving += (scene, path) => Set(true);
            UnityEditor.SceneManagement.EditorSceneManager.sceneSaved += scene => Apply();
        }

        private static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                // back on before the scene is copied into Play mode
                Set(true);
            }
            else if (change == PlayModeStateChange.EnteredEditMode)
            {
                Apply();
            }
        }

        private static void Apply()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Set(false);
            }
        }

        private static void Set(bool visible)
        {
            GameObject hud = GameObject.Find("HUD");
            Canvas canvas = hud != null ? hud.GetComponent<Canvas>() : null;
            if (canvas != null && canvas.enabled != visible)
            {
                // hideFlags-free and not marked dirty: the scene keeps the canvas enabled on disk
                canvas.enabled = visible;
            }
        }
    }
}
