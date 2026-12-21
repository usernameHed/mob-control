using UnityEditor;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// When the Build Profiles (or Build Settings) window gets the focus, the MainBuildSetup is selected, so the setups
    /// are next to it. A project without a MainBuildSetup keeps its selection.
    /// </summary>
    [InitializeOnLoad]
    public static class EventOnBuildSettingsOpen
    {
        static EventOnBuildSettingsOpen()
        {
            CallBackOnEditorWindowOpen.OnBuildSettingsOpen -= OnBuildSettingsOpen;
            CallBackOnEditorWindowOpen.OnBuildSettingsOpen += OnBuildSettingsOpen;
        }

        public static void OnBuildSettingsOpen()
        {
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main == null)
            {
                return;
            }
            Selection.activeObject = main;
            EditorGUIUtility.PingObject(main);
        }
    }
}
