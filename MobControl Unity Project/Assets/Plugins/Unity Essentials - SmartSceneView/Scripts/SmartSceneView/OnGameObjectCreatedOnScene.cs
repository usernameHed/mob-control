using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEssentials.SmartSceneView.Extensions;
using static UnityEditor.SceneManagement.EditorSceneManager;

namespace UnityEssentials.SmartSceneView
{
    /// <summary>
    /// Update the sceneView every Update()
    /// </summary>
    [InitializeOnLoad]
    public static class OnGameObjectCreatedOnScene
    {
        private static List<GameObject> _lastGameObjectSelected = new List<GameObject>();
        private static int _maxList = 2;
        
        // a set: with a list, adding the 16 000 names of a scene checked each one against all the others (0.15 to 0.7 s per scene opened)
        private static HashSet<string> _instanceIdKnown = new HashSet<string>();

        /// <summary>
        /// subscribe to EditorApplication.update to be able to call EditorApplication.QueuePlayerLoopUpdate();
        /// We need to do it because unity doens't update when no even are triggered in the scene.
        /// 
        /// Then, Start the timer, this timer will increase every frame (in play or in editor mode), like the normal Time
        /// </summary>
        static OnGameObjectCreatedOnScene()
        {
            if (!UnityEssentialsPreferences.GetBool(UnityEssentialsPreferences.ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE, UnityEssentialsPreferences.DEFAULT_ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE))
            {
                return;
            }

            AppendAllScene();
            //EditorApplication.hierarchyChanged -= OnHierarchyChanged;
            //EditorApplication.hierarchyChanged += OnHierarchyChanged;
#if UNITY_6000_6_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI -= OnHierarchyItemGUI;
#else
            EditorApplication.hierarchyWindowItemOnGUI -= OnHierarchyItemGUIBefore6000_6;
#endif
#if UNITY_6000_6_OR_NEWER
            EditorApplication.hierarchyWindowItemByEntityIdOnGUI += OnHierarchyItemGUI;
#else
            EditorApplication.hierarchyWindowItemOnGUI += OnHierarchyItemGUIBefore6000_6;
#endif
            Selection.selectionChanged += SelectionChanged;
            UnityEditor.SceneManagement.EditorSceneManager.sceneOpened -= SceneOpenedCallback;
            UnityEditor.SceneManagement.EditorSceneManager.sceneOpened += SceneOpenedCallback;
        }

        private static void AppendAllScene()
        {
            _instanceIdKnown.Clear();
            for (int i = 0; i < EditorSceneManager.sceneCount; i++)
            {
                AppendAllTransformInSceneToList(EditorSceneManager.GetSceneAt(i));
            }
        }
        
        private static void SceneOpenedCallback(Scene scene, UnityEditor.SceneManagement.OpenSceneMode mode)
        {
            AppendAllTransformInSceneToList(scene);
        }
        public static void AppendAllTransformInSceneToList(Scene scene)
        {
            if (!scene.IsValid())
            {
                return;
            }
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform[] allChilds = roots[i].GetComponentsInChildren<Transform>(true);
                for (int k = 0; k < allChilds.Length; k++)
                {
                    if (allChilds[k] != null)
                    {
                        string id = scene.path + allChilds[k].name;
                        _instanceIdKnown.Add(id);
                    }
                }
            }
        }

        private static void OnHierarchyChanged()
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
            {
                return;
            }
            
            if (Selection.count == 1
                && Selection.activeGameObject != null
                && EditorSceneManager.sceneCount > 1
                && Selection.activeGameObject.scene.path == EditorSceneManager.GetSceneAt(0).path
                && (GetIndexFromEnd(1) == null || GetIndexFromEnd(1).scene.path != EditorSceneManager.GetSceneAt(0).path)
                && !_instanceIdKnown.Contains(Selection.activeGameObject.scene.path + Selection.activeGameObject.name))
            {
                _instanceIdKnown.Add(Selection.activeGameObject.scene.path + Selection.activeGameObject.name);
                
                if (GetIndexFromEnd(1) == null)
                {
                    MoveGameOjectToSceneAtRoot(Selection.activeGameObject, EditorSceneManager.GetSceneAt(EditorSceneManager.sceneCount - 1));
                }
                else
                {
                    MoveGameOjectToSceneAtRoot(Selection.activeGameObject, GetIndexFromEnd(1).scene);
                }
            }
            AppendAllScene();
        }

        private static void MoveGameOjectToSceneAtRoot(GameObject toMove, Scene scene)
        {
            if (!UnityEssentialsPreferences.GetBool(UnityEssentialsPreferences.ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE, UnityEssentialsPreferences.DEFAULT_ADD_NEW_GAMEOBJECT_TO_LAST_ADDITIVE_SCENE))
            {
                return;
            }
            GameObject[] roots = scene.GetRootGameObjects();
            if (roots.Length == 0 || roots[0] == null)
            {
                return;
            }
            Debug.Log("[Tool] move down!", toMove);
            //toMove.transform.SetParent(roots[0].transform);
            //toMove.transform.SetParent(null);
        }

        private static void SelectionChanged()
        {
            _lastGameObjectSelected.Add(Selection.activeGameObject);
            while (_lastGameObjectSelected.Count > _maxList)
            {
                _lastGameObjectSelected.RemoveAt(0);
            }
        }

        private static GameObject GetIndexFromEnd(int index)
        {
            index = _lastGameObjectSelected.Count - 1 - index;
            if (index < 0 || index >= _lastGameObjectSelected.Count)
            {
                return (null);
            }
            return (_lastGameObjectSelected[index]);
        }
        
#if !UNITY_6000_6_OR_NEWER
        private static readonly EditorApplication.HierarchyWindowItemCallback OnHierarchyItemGUIBefore6000_6 = (id, rect) => OnHierarchyItemGUI(id, rect);
#endif

#if UNITY_6000_3_OR_NEWER
        private static void OnHierarchyItemGUI(EntityId entityId, Rect selectionRect)
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
            {
                return;
            }
            if (entityId == EntityId.None)
            {
                Debug.Log(entityId);
                UnityEngine.Object targetGameObject = EditorUtility.EntityIdToObject(entityId);
                if (targetGameObject == null)
                {
                    return;
                }
                Debug.Log(targetGameObject);
            }
        }
#else
        // EntityId arrived in Unity 6.2-6.3: before it, the hierarchy hands an instance id.
        private static void OnHierarchyItemGUI(int instanceId, Rect selectionRect)
        {
            if (Application.isPlaying || EditorApplication.isCompiling)
            {
                return;
            }
        }
#endif
    }
}
