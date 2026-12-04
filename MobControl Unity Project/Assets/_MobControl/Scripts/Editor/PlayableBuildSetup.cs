using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEssentials.BuildSetup;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Creates the Build Setup of the project (Unity Essentials - Builds): one setup, PLAYABLE, on Web with Playable
    /// ticked, so opening Build Settings shows the playable's steps (the Unity Playworks window, Play in Chrome, the
    /// phone's address). Its icon is the Mob Control logo: applying the setup makes it the Player Settings icon, which
    /// Luna shows on its loading screen. Does nothing when the setup already exists.
    /// </summary>
    public static class PlayableBuildSetup
    {
        private const string FOLDER = "Assets/_MobControl/Settings/Builds";
        private const string MAIN = FOLDER + "/MainBuildSetup.asset";
        private const string PLAYABLE = FOLDER + "/PLAYABLE.asset";

        [MenuItem("Mob Control/Setup/Create playable build setup")]
        public static void Create()
        {
            if (AssetDatabase.LoadAssetAtPath<MainBuildSetup>(MAIN) != null)
            {
                Debug.Log("[Builds] " + MAIN + " already exists");
                Selection.activeObject = AssetDatabase.LoadAssetAtPath<MainBuildSetup>(MAIN);
                return;
            }
            Directory.CreateDirectory(FOLDER);

            BuildSetupItem setup = ScriptableObject.CreateInstance<BuildSetupItem>();
            setup.SetupName = "PLAYABLE";
            setup.Icon = LoadSprite("Assets/_MobControl/UI/Preloader_Icon.png");
            setup.DefaultScreenWidth = 1080;
            setup.DefaultScreenHeight = 1920;
            setup.BundleVersion = "1.0.0";
            setup.BundleVersionCode = 1;
            setup.Playable = true;
            setup.Platforms.Add(new BuildSetupItem.BuildPlatform { Target = BuildTarget.WebGL });
            AssetDatabase.CreateAsset(setup, PLAYABLE);

            // The scene is a SceneReference, set through its serialized field so it keeps its path.
            SerializedObject serializedSetup = new SerializedObject(setup);
            SerializedProperty scenes = serializedSetup.FindProperty("SceneToLoad");
            scenes.arraySize = 1;
            scenes.GetArrayElementAtIndex(0).FindPropertyRelative("sceneAsset").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_MobControl/Scenes/Playable.unity");
            serializedSetup.ApplyModifiedPropertiesWithoutUndo();

            MainBuildSetup main = ScriptableObject.CreateInstance<MainBuildSetup>();
            main.BuildsSetups.Add(setup);
            main.CurrentIndex = 0;
            AssetDatabase.CreateAsset(main, MAIN);
            AssetDatabase.SaveAssets();
            Selection.activeObject = main;
            Debug.Log("[Builds] Created " + MAIN + " with the PLAYABLE setup");
        }

        /// the setup's icon is a single Sprite: the picture is imported as one if it is not yet
        private static Sprite LoadSprite(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null && (importer.textureType != TextureImporterType.Sprite || importer.spriteImportMode != SpriteImportMode.Single))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.SaveAndReimport();
            }
            return (AssetDatabase.LoadAssetAtPath<Sprite>(path));
        }
    }
}
