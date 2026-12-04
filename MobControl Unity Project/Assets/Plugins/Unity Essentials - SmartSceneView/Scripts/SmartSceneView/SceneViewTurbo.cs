using UnityEditor;
using UnityEngine;

namespace UnityEssentials.SmartSceneView
{
    /// <summary>
    /// Update the sceneView every Update()
    /// </summary>
    [InitializeOnLoad]
    public static class SceneViewTurbo
    {
        /// <summary>
        /// subscribe to EditorApplication.update to be able to call EditorApplication.QueuePlayerLoopUpdate();
        /// We need to do it because unity doens't update when no even are triggered in the scene.
        /// 
        /// Then, Start the timer, this timer will increase every frame (in play or in editor mode), like the normal Time
        /// </summary>
        static SceneViewTurbo()
        {
            EditorApplication.update += EditorUpdate;
        }

        // Edit mode: the player loop (Update of the ExecuteInEditMode scripts + repaint of every window: scene, project, console...)
        // was asked at every editor tick. Now 10 times per second at most when nothing moves (an action of the user still repaints at once).
        // Same time slices in every copy of this code: their asks fall in the same editor tick and count as one
        private const double EDIT_MODE_REFRESH_PER_SECOND = 10;
        private static long _lastEditModeRefreshSlice = -1;

        private static bool IsTimeToRefreshEditMode()
        {
            long slice = (long)(EditorApplication.timeSinceStartup * EDIT_MODE_REFRESH_PER_SECOND);
            if (slice == _lastEditModeRefreshSlice)
            {
                return (false);
            }
            _lastEditModeRefreshSlice = slice;
            return (true);
        }

        /// <summary>
        /// called every editorUpdate, tell unity to execute the Update() method
        /// even if no event are triggered in the scene
        /// in the scene.
        /// 
        /// called every frame in play and in editor, thanks to EditorApplication.QueuePlayerLoopUpdate();
        /// add to the current time, then save the current time for later.
        /// </summary>
        private static void EditorUpdate()
        {
            if (!Application.isPlaying && IsTimeToRefreshEditMode() && EditorPrefs.GetBool(UnityEssentialsPreferences.APPLY_SCENEVIEW_TURBO, UnityEssentialsPreferences.DEFAULT_APPLY_SCENEVIEW_TURBO))
            {
                EditorApplication.QueuePlayerLoopUpdate();
            }
        }
    }
}