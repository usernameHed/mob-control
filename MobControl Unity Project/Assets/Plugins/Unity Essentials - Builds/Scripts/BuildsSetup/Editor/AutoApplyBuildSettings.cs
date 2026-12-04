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
    /// </summary>
    [InitializeOnLoad]
    public static class AutoApplyBuildSettings
    {
        //number of inspectors of the tool open
        public static int OpenTools;
        private static bool s_pending;

        static AutoApplyBuildSettings()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode && OpenTools > 0)
                {
                    ApplySoon();
                }
            };
            Undo.postprocessModifications += modifications =>
            {
                MainBuildSetup main = MainBuildSetup.Instance;
                if (main == null || main.CurrentIndex < 0 || main.CurrentIndex >= main.BuildsSetups.Count)
                {
                    return modifications;
                }
                Object current = main.BuildsSetups[main.CurrentIndex];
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

        /// applies the current setup on the next editor update (once, however many asks)
        public static void ApplySoon()
        {
            if (s_pending)
            {
                return;
            }
            s_pending = true;
            EditorApplication.delayCall += () =>
            {
                s_pending = false;
                Apply();
            };
        }

        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || BuildPipeline.isBuildingPlayer)
            {
                return;
            }
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main == null || main.CurrentIndex < 0 || main.CurrentIndex >= main.BuildsSetups.Count || main.BuildsSetups[main.CurrentIndex] == null)
            {
                return;
            }
            AdditionalActionOnBuild.ApplyBuildSettings(main.BuildsSetups[main.CurrentIndex], null);
        }
    }
}
