using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Reads and changes the Build Settings: the scenes (ticked, added, removed) and the icon of the desktop player.
    /// </summary>
    public static class ExtBuildSettings
    {
        // time in seconds that we have to wait before we query again when IsReadOnly() is called.
        public static float minCheckWait = 3;

        static float lastTimeChecked = 0;
        static bool cachedReadonlyVal = true;

        /// <summary>
        /// A small container for tracking scene data BuildSettings
        /// </summary>
        public struct BuildScene
        {
            public int buildIndex;
            public GUID assetGUID;
            public string assetPath;
            public EditorBuildSettingsScene scene;
        }

        /// <summary>
        /// Check if the build settings asset is readonly.
        /// Caches value and only queries state a max of every 'minCheckWait' seconds.
        /// </summary>
        static public bool IsReadOnly()
        {
            float curTime = Time.realtimeSinceStartup;
            float timeSinceLastCheck = curTime - lastTimeChecked;

            if (timeSinceLastCheck > minCheckWait)
            {
                lastTimeChecked = curTime;
                cachedReadonlyVal = QueryBuildSettingsStatus();
            }

            return cachedReadonlyVal;
        }

        /// <summary>
        /// A blocking call to the Version Control system to see if the build settings asset is readonly.
        /// Use BuildSettingsIsReadOnly for version that caches the value for better responsivenes.
        /// </summary>
        static private bool QueryBuildSettingsStatus()
        {
            // If no version control provider, assume not readonly
            if (UnityEditor.VersionControl.Provider.enabled == false)
                return false;

            // If we cannot checkout, then assume we are not readonly
            if (UnityEditor.VersionControl.Provider.hasCheckoutSupport == false)
                return false;

            //// If offline (and are using a version control provider that requires checkout) we cannot edit.
            //if (UnityEditor.VersionControl.Provider.onlineState == UnityEditor.VersionControl.OnlineState.Offline)
            //    return true;

            // Try to get status for file
            var status = UnityEditor.VersionControl.Provider.Status("ProjectSettings/EditorBuildSettings.asset", false);
            status.Wait();

            // If no status listed we can edit
            if (status.assetList == null || status.assetList.Count != 1)
                return true;

            // If is checked out, we can edit
            if (status.assetList[0].IsState(UnityEditor.VersionControl.Asset.States.CheckedOutLocal))
                return false;

            return true;
        }

        /// <summary>
        /// For a given Scene Asset object reference, extract its build settings data, including buildIndex.
        /// </summary>
        static public BuildScene GetBuildScene(UnityEngine.Object sceneObject)
        {
            BuildScene entry = new BuildScene()
            {
                buildIndex = -1,
                assetGUID = new GUID(string.Empty)
            };

            if (sceneObject as SceneAsset == null)
                return entry;

            entry.assetPath = AssetDatabase.GetAssetPath(sceneObject);
            entry.assetGUID = new GUID(AssetDatabase.AssetPathToGUID(entry.assetPath));

            for (int index = 0; index < EditorBuildSettings.scenes.Length; ++index)
            {
                if (entry.assetGUID.Equals(EditorBuildSettings.scenes[index].guid))
                {
                    entry.scene = EditorBuildSettings.scenes[index];
                    entry.buildIndex = index;
                    return entry;
                }
            }

            return entry;
        }

        /// <summary>
        /// Enable/Disable a given scene in the buildSettings
        /// </summary>
        static public void SetBuildSceneState(BuildScene buildScene, bool enabled)
        {
            bool modified = false;
            EditorBuildSettingsScene[] scenesToModify = EditorBuildSettings.scenes;
            foreach (var curScene in scenesToModify)
            {
                if (curScene.guid.Equals(buildScene.assetGUID))
                {
                    curScene.enabled = enabled;
                    modified = true;
                    break;
                }
            }
            if (modified)
                EditorBuildSettings.scenes = scenesToModify;
        }

        /// <summary>
        /// Display Dialog to add a scene to build settings
        /// </summary>
        static public void AddBuildScene(BuildScene buildScene, bool force = false, bool enabled = true)
        {
            if (force == false)
            {
                int selection = EditorUtility.DisplayDialogComplex(
                    "Add Scene To Build",
                    "You are about to add scene at " + buildScene.assetPath + " To the Build Settings.",
                    "Add as Enabled",       // option 0
                    "Add as Disabled",      // option 1
                    "Cancel (do nothing)"); // option 2

                switch (selection)
                {
                    case 0: // enabled
                        enabled = true;
                        break;
                    case 1: // disabled
                        enabled = false;
                        break;
                    default:
                    case 2: // cancel
                        return;
                }
            }

            EditorBuildSettingsScene newScene = new EditorBuildSettingsScene(buildScene.assetGUID, enabled);
            List<EditorBuildSettingsScene> tempScenes = EditorBuildSettings.scenes.ToList();
            tempScenes.Add(newScene);
            EditorBuildSettings.scenes = tempScenes.ToArray();
        }

        /// <summary>
        /// Display Dialog to remove a scene from build settings (or just disable it)
        /// </summary>
        static public void RemoveBuildScene(BuildScene buildScene, bool force = false)
        {
            bool onlyDisable = false;
            if (force == false)
            {
                int selection = -1;

                string title = "Remove Scene From Build";
                string details = string.Format("You are about to remove the following scene from build settings:\n    {0}\n    buildIndex: {1}\n\n{2}",
                                buildScene.assetPath, buildScene.buildIndex,
                                "This will modify build settings, but the scene asset will remain untouched.");
                string confirm = "Remove From Build";
                string alt = "Just Disable";
                string cancel = "Cancel (do nothing)";

                if (buildScene.scene.enabled)
                {
                    details += "\n\nIf you want, you can also just disable it instead.";
                    selection = EditorUtility.DisplayDialogComplex(title, details, confirm, alt, cancel);
                }
                else
                {
                    selection = EditorUtility.DisplayDialog(title, details, confirm, cancel) ? 0 : 2;
                }

                switch (selection)
                {
                    case 0: // remove
                        break;
                    case 1: // disable
                        onlyDisable = true;
                        break;
                    default:
                    case 2: // cancel
                        return;
                }
            }

            // User chose to not remove, only disable the scene
            if (onlyDisable)
            {
                SetBuildSceneState(buildScene, false);
            }
            // User chose to fully remove the scene from build settings
            else
            {
                List<EditorBuildSettingsScene> tempScenes = EditorBuildSettings.scenes.ToList();
                tempScenes.RemoveAll(scene => scene.guid.Equals(buildScene.assetGUID));
                EditorBuildSettings.scenes = tempScenes.ToArray();
            }
        }

        /// <summary>
        /// Open the default Unity Build Settings window
        /// </summary>
        static public void OpenBuildSettings()
        {
            EditorWindow.GetWindow(typeof(BuildPlayerWindow));
        }

        /// <summary>
        /// The scenes of the list, in its order, first and ticked in the Build Settings (the first one is the scene the
        /// build starts with), then the other scenes of the Build Settings, unticked. A scene of the list missing from
        /// the Build Settings is added (a new project, a scene made since). An empty list changes nothing (a setup with
        /// no scene would untick every scene). Written only when something changes.
        /// </summary>
        static public void SetOnlyThoseSceneActive(string[] scenePath)
        {
            if (scenePath == null || scenePath.Length == 0)
            {
                return;
            }
            EditorBuildSettingsScene[] current = EditorBuildSettings.scenes;
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>();
            foreach (string path in scenePath)
            {
                if (!string.IsNullOrEmpty(path) && !scenes.Any(s => s.path == path))
                {
                    scenes.Add(new EditorBuildSettingsScene(path, true));
                }
            }
            foreach (EditorBuildSettingsScene scene in current)
            {
                if (!scenes.Any(s => s.path == scene.path))
                {
                    scenes.Add(new EditorBuildSettingsScene(scene.path, false));
                }
            }
            bool changed = scenes.Count != current.Length;
            for (int i = 0; !changed && i < scenes.Count; i++)
            {
                changed = scenes[i].path != current[i].path || scenes[i].enabled != current[i].enabled;
            }
            if (changed)
            {
                EditorBuildSettings.scenes = scenes.ToArray();
            }
        }

        //public static void SetIcons(Texture2D[][] textures, NamedBuildTarget buildTarget)
        //{
        //    var platform = buildTarget;// NamedBuildTarget.iOS;
        //    var kind = UnityEditor.Android.AndroidPlatformIconKind.Adaptive;
        //
        //    var icons = PlayerSettings.GetPlatformIcons(platform, kind);
        //
        //    //Assign textures to each available icon slot.
        //    for (var i = 0; i < icons.Length; i++)
        //    {
        //        icons[i].SetTextures(textures[i]);
        //    }
        //    PlayerSettings.SetPlatformIcons(platform, kind, icons);
        //}

        //public static void SetDefaultIconCurrentPlatform(Texture2D icon)
        //{
        //    NamedBuildTarget buildTarget = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
        //    SetIcons(new Texture2D[][] { new Texture2D[] { icon }, new Texture2D[] { icon } }, buildTarget);
        //}

        public static void SetIconCurrentPlatform(Texture2D icon)
        {
            //only the Windows / macOS icon: the icons of iOS and Android are set by hand (their store icons). Checked at
            //runtime: right after a platform switch, the code is still compiled for the previous platform
            BuildTargetGroup group = EditorUserBuildSettings.selectedBuildTargetGroup;
            if (group != BuildTargetGroup.Standalone)
            {
                return;
            }
            //the array must have exactly one icon per slot of the platform (IndexOutOfRangeException otherwise)
            int slots = PlayerSettings.GetIconSizes(NamedBuildTarget.FromBuildTargetGroup(group), IconKind.Any).Length;
            if (slots == 0)
            {
                return;
            }
            //already this icon in every slot: nothing to write
            Texture2D[] current = PlayerSettings.GetIcons(NamedBuildTarget.FromBuildTargetGroup(group), IconKind.Any);
            if (current != null && current.Length == slots && current.All(t => t == icon))
            {
                return;
            }
            Texture2D[] icons = new Texture2D[slots];
            for (int i = 0; i < slots; i++)
            {
                icons[i] = icon;
            }
            PlayerSettings.SetIcons(NamedBuildTarget.FromBuildTargetGroup(group), icons, IconKind.Any);
        }

    }
}
