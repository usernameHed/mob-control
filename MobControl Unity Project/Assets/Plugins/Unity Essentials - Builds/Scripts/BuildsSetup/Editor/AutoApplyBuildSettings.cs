using UnityEditor;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Applies the current setup to the project by itself, so it is never missed (no "Apply build settings" button):
    /// - when the tool opens, and at each domain reload while it is open (editor start, end of play): MainBuildSetupEditor.OnEnable
    /// - at the end of play while the tool is open (also when the play mode does not reload the domain)
    /// - when the setup changes, or the tool is edited: MainBuildSetupEditor.OnInspectorGUI
    /// - when the current setup is edited anywhere else (its own inspector...): bundle version, scenes...
    /// A build applies it too (AdditionalActionOnBuild.OnPreprocessBuild).
    /// An edit is applied once the typing stops (half a second), and only when the setup really changed (a foldout or a
    /// click that changes nothing writes nothing). Nothing happens in a project without a MainBuildSetup.
    /// </summary>
    [InitializeOnLoad]
    public static class AutoApplyBuildSettings
    {
        //number of inspectors of the tool open
        public static int OpenTools;

        //wait after the last edit before applying (one apply for a whole word typed)
        private const double DEBOUNCE_SECONDS = 0.5d;
        private static bool s_pending;
        private static bool s_pendingForce;
        private static double s_applyAt;
        //what was applied last (the setup and its values): an apply of the same thing is skipped
        private static string s_lastApplied;

        static AutoApplyBuildSettings()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && OpenTools > 0)
                {
                    ApplySoon(true);
                }
            };
            Undo.postprocessModifications += modifications =>
            {
                //cheap first: only an edit of a setup or of the MainBuildSetup can matter
                bool isSetup = false;
                foreach (UndoPropertyModification modification in modifications)
                {
                    Object edited = modification.currentValue?.target;
                    if (edited is BuildSetupItem || edited is MainBuildSetup)
                    {
                        isSetup = true;
                        break;
                    }
                }
                if (!isSetup)
                {
                    return modifications;
                }
                MainBuildSetup main = MainBuildSetup.Instance;
                BuildSetupItem current = main != null ? main.Current : null;
                if (current == null)
                {
                    return modifications;
                }
                foreach (UndoPropertyModification modification in modifications)
                {
                    Object edited = modification.currentValue?.target;
                    if (edited != null && (edited == current || edited == main))
                    {
                        ApplySoon();
                        break;
                    }
                }
                return modifications;
            };
        }

        /// <summary>
        /// Applies the current setup a moment after the last ask (once, however many asks). force: applied even when
        /// the setup did not change since the last apply (the tool opens, end of play: the project may have changed).
        /// </summary>
        public static void ApplySoon(bool force = false)
        {
            s_applyAt = EditorApplication.timeSinceStartup + (force ? 0d : DEBOUNCE_SECONDS);
            s_pendingForce |= force;
            if (s_pending)
            {
                return;
            }
            s_pending = true;
            EditorApplication.update += WaitThenApply;
        }

        private static void WaitThenApply()
        {
            if (EditorApplication.timeSinceStartup < s_applyAt)
            {
                return;
            }
            EditorApplication.update -= WaitThenApply;
            bool force = s_pendingForce;
            s_pending = false;
            s_pendingForce = false;
            Apply(force);
        }

        public static void Apply()
        {
            Apply(true);
        }

        private static void Apply(bool force)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
            {
                return;
            }
            MainBuildSetup main = MainBuildSetup.Instance;
            BuildSetupItem setup = main != null ? main.Current : null;
            if (setup == null)
            {
                return;
            }
            string signature = AssetDatabase.GetAssetPath(setup) + "|" + setup.name + "|" + EditorUserBuildSettings.activeBuildTarget + "|" + EditorJsonUtility.ToJson(setup);
            if (!force && signature == s_lastApplied)
            {
                return;
            }
            s_lastApplied = signature;
            AdditionalActionOnBuild.ApplyBuildSettings(setup, null);
        }
    }
}
