using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MobControl.EditorTools
{
    /// <summary>
    /// Keeps Ugo's hand edits of the generated scene (Ugo, 2026-12-10: "save them so next time you don't override my
    /// change"). The builder writes what it generated to SceneBuilt.json; before the next build, every object whose
    /// position, rotation or scale differs from that is a hand edit and goes to SceneTweaks.json; after the build, every
    /// tweak is put back. Objects are found by their path in the hierarchy ("Level 1 group/Gate x2/Top"; "#2" for the
    /// third of several brothers with the same name). Objects added or deleted by hand are not kept, nor the interface
    /// (its rects are laid out again from their anchors each time the scene opens).
    /// </summary>
    public static class SceneTweaks
    {
        private const string FOLDER = "Assets/_MobControl/Scripts/Editor/";
        private const string TWEAKS = FOLDER + "SceneTweaks.json";
        private const string BUILT = FOLDER + "SceneBuilt.json";

        [System.Serializable]
        private class Entry
        {
            public string path;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;
        }

        [System.Serializable]
        private class EntryList
        {
            public List<Entry> entries = new List<Entry>();
        }

        /// <summary>Before a build: records the hand edits of the scene (the open one if it is the playable scene, unsaved
        /// edits included, else the saved file) against what the builder made last time.</summary>
        public static void Capture(string scenePath)
        {
            EntryList built = Load(BUILT);
            if (built.entries.Count == 0)
            {
                Debug.Log("[Tweaks] no record of the last build yet: nothing to compare");
                return;
            }
            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != scenePath)
            {
                if (!File.Exists(scenePath))
                {
                    return;
                }
                scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            }
            Dictionary<string, Entry> before = new Dictionary<string, Entry>();
            foreach (Entry entry in built.entries)
            {
                before[entry.path] = entry;
            }
            EntryList tweaks = Load(TWEAKS);
            int found = 0;
            foreach (KeyValuePair<string, Transform> pair in Walk(scene))
            {
                Entry was;
                if (!before.TryGetValue(pair.Key, out was) || Same(was, pair.Value))
                {
                    continue;
                }
                tweaks.entries.RemoveAll(e => e.path == pair.Key);
                tweaks.entries.Add(Make(pair.Key, pair.Value));
                found++;
                Debug.Log("[Tweaks] kept your edit of " + pair.Key);
            }
            Save(TWEAKS, tweaks);
            Debug.Log("[Tweaks] " + found + " new hand edits, " + tweaks.entries.Count + " kept in all");
        }

        /// <summary>After a build: puts every kept edit back, then records the scene as built.</summary>
        public static void ApplyAndRecord(Scene scene)
        {
            EntryList tweaks = Load(TWEAKS);
            Dictionary<string, Transform> byPath = new Dictionary<string, Transform>();
            foreach (KeyValuePair<string, Transform> pair in Walk(scene))
            {
                byPath[pair.Key] = pair.Value;
            }
            foreach (Entry tweak in tweaks.entries)
            {
                Transform target;
                if (!byPath.TryGetValue(tweak.path, out target))
                {
                    Debug.LogWarning("[Tweaks] " + tweak.path + " is no longer in the scene: that edit is not applied");
                    continue;
                }
                target.localPosition = tweak.position;
                target.localRotation = tweak.rotation;
                target.localScale = tweak.scale;
            }
            EntryList built = new EntryList();
            foreach (KeyValuePair<string, Transform> pair in byPath)
            {
                built.entries.Add(Make(pair.Key, pair.Value));
            }
            Save(BUILT, built);
            Debug.Log("[Tweaks] " + tweaks.entries.Count + " hand edits applied");
        }

        [MenuItem("Mob Control/Setup/Forget my scene edits")]
        public static void Forget()
        {
            Save(TWEAKS, new EntryList());
            Debug.Log("[Tweaks] hand edits forgotten: the next build is the builder's alone");
        }

        private static IEnumerable<KeyValuePair<string, Transform>> Walk(Scene scene)
        {
            List<KeyValuePair<string, Transform>> result = new List<KeyValuePair<string, Transform>>();
            GameObject[] roots = scene.GetRootGameObjects();
            Dictionary<string, int> seen = new Dictionary<string, int>();
            foreach (GameObject root in roots)
            {
                Add(result, "", root.transform, seen);
            }
            return (result);
        }

        private static void Add(List<KeyValuePair<string, Transform>> result, string parentPath, Transform node, Dictionary<string, int> siblingsSeen)
        {
            int index;
            siblingsSeen.TryGetValue(node.name, out index);
            siblingsSeen[node.name] = index + 1;
            string path = parentPath + node.name + (index > 0 ? "#" + index : "");
            // the interface lays itself out from its anchors each time the scene opens: its rects always look edited
            if (node is RectTransform)
            {
                return;
            }
            result.Add(new KeyValuePair<string, Transform>(path, node));
            Dictionary<string, int> childrenSeen = new Dictionary<string, int>();
            for (int i = 0; i < node.childCount; i++)
            {
                Add(result, path + "/", node.GetChild(i), childrenSeen);
            }
        }

        private static bool Same(Entry entry, Transform transform)
        {
            return ((entry.position - transform.localPosition).sqrMagnitude < 1e-8f
                && Quaternion.Angle(entry.rotation, transform.localRotation) < 0.01f
                && (entry.scale - transform.localScale).sqrMagnitude < 1e-8f);
        }

        private static Entry Make(string path, Transform transform)
        {
            return (new Entry { path = path, position = transform.localPosition, rotation = transform.localRotation, scale = transform.localScale });
        }

        private static EntryList Load(string path)
        {
            if (!File.Exists(path))
            {
                return (new EntryList());
            }
            EntryList list = JsonUtility.FromJson<EntryList>(File.ReadAllText(path));
            return (list ?? new EntryList());
        }

        private static void Save(string path, EntryList list)
        {
            File.WriteAllText(path, JsonUtility.ToJson(list, true));
        }
    }
}
