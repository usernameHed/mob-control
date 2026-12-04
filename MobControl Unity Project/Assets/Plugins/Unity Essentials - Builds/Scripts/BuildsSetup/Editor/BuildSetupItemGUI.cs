using System.Collections.Generic;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// How a BuildSetupItem is drawn, in a rect: the same for its own inspector (BuildSetupItemEditor)
    /// and for the list of the MainBuildSetup (BuildSetupItemDrawer).
    /// </summary>
    internal static class BuildSetupItemGUI
    {
        //a setup whose name ends like this is a development one (orange), the others are green
        private const string DEV_SUFFIX = "_DEV";
        public static readonly Color COLOR_DEV = new Color(1f, 0.62f, 0.2f);
        public static readonly Color COLOR_RELEASE = new Color(0.35f, 0.78f, 0.45f);

        private const float SPACING = 2f;
        private const float CATEGORY_BEFORE = 4f;
        private const float CATEGORY_HEIGHT = 18f;
        private const float CATEGORY_AFTER = 5f;
        //where the fold of each category is kept (preferences of the editor): one key per category, the same for every setup
        private const string FOLD_KEY = "UnityEssentials.BuildSetup.Fold.";
        private const string FOLD_ICON = "\u25ba";
        private const string UNFOLD_ICON = "\u25bc";

        private static GUIStyle s_CategoryStyle;
        private static GUIStyle s_SlotsStyle;
        private static GUIStyle s_CountStyle;
        private static GUIStyle s_ColumnStyle;
        //a foldout draws its arrow 11 on the left of its rect, as a list does: one more to be on the same column
        private const float LIST_ARROW = 1f;
        private static GUIStyle s_FoldStyle;

        //drawn by hand, in this order; a field added later to BuildSetupItem goes to the "OTHER" part by itself
        private static readonly HashSet<string> HANDLED = new HashSet<string>
        {
            "m_Script", "SetupName", "Icon", "DefaultScreenWidth", "DefaultScreenHeight", "BundleVersion", "BundleVersionCode",
            "SceneToLoad", "ForceSingleInstance", "ResizableWindow", "AllowFullScreenSwitch",
            "FileToMoveToRuntime", "FileToExecuteBeforeBuild", "CommandToExecuteBeforeBuild", "PathToRemoveFromBuild",
            "pathToMove", "ScriptableObjectsToCleanUp", "PlatformSpecific", "Platforms",
            "FileToExecuteAfterBuild", "CommandToExecuteAfterBuild", "CommandToExecuteAfterBuildOnIOS",
            //edited in the Web row of the setup (LaunchInProd.DrawWebOptimization)
            "WebOptimization",
            //drawn in Identity, under the platforms
            "Playable",
        };

        public static bool IsDev(BuildSetupItem setup)
        {
            return setup != null && setup.SetupName != null && setup.SetupName.EndsWith(DEV_SUFFIX);
        }

        public static Color ColorOf(BuildSetupItem setup)
        {
            return IsDev(setup) ? COLOR_DEV : COLOR_RELEASE;
        }

        public static Color CardColor
        {
            get { return EditorGUIUtility.isProSkin ? new Color(0.16f, 0.16f, 0.16f) : new Color(0.84f, 0.84f, 0.84f); }
        }

        /// the sprite in the rect, whole, without stretching it
        public static void DrawSprite(Rect rect, Sprite sprite)
        {
            if (Event.current.type != EventType.Repaint || sprite == null || sprite.texture == null)
            {
                return;
            }
            Texture2D texture = sprite.texture;
            Rect source = sprite.rect;
            if (source.width <= 0f || source.height <= 0f || texture.width <= 0 || texture.height <= 0)
            {
                return;
            }
            Rect uv = new Rect(source.x / texture.width, source.y / texture.height, source.width / texture.width, source.height / texture.height);
            float scale = Mathf.Min(rect.width / source.width, rect.height / source.height);
            Vector2 size = new Vector2(source.width * scale, source.height * scale);
            Rect fitted = new Rect(rect.center.x - size.x * 0.5f, rect.center.y - size.y * 0.5f, size.x, size.y);
            GUI.DrawTextureWithTexCoords(fitted, texture, uv, true);
        }

        private const int KEEP_FOLD_OVER = 5;

        //the lists of "Before The Build" and "After The Build" that have a fold of their own
        private static readonly string[] FOLDED_LISTS =
        {
            "FileToMoveToRuntime", "FileToExecuteBeforeBuild", "CommandToExecuteBeforeBuild", "ScriptableObjectsToCleanUp",
            "FileToExecuteAfterBuild", "CommandToExecuteAfterBuild", "CommandToExecuteAfterBuildOnIOS",
        };

        /// <summary>
        /// When an inspector opens: in "Before The Build" and "After The Build", a list (or a group of folders) with
        /// something inside is unfolded, an empty one is folded. Only the folds: nothing of the asset is changed.
        /// With more than KEEP_FOLD_OVER items, a list stays as it was left: a long one is not opened by itself.
        /// </summary>
        public static void UnfoldFilled(SerializedObject setup)
        {
            if (setup == null || setup.targetObject == null)
            {
                return;
            }
            for (int i = 0; i < FOLDED_LISTS.Length; i++)
            {
                SerializedProperty list = setup.FindProperty(FOLDED_LISTS[i]);
                if (list != null && list.isArray && list.arraySize <= KEEP_FOLD_OVER)
                {
                    list.isExpanded = list.arraySize > 0;
                }
            }
            UnfoldSlots(setup.FindProperty("PathToRemoveFromBuild"), false);
            UnfoldSlots(setup.FindProperty("pathToMove"), true);
        }

        private static void UnfoldSlots(SerializedProperty slots, bool isPair)
        {
            if (slots == null)
            {
                return;
            }
            int filled = 0;
            SerializedProperty slot = slots.Copy();
            SerializedProperty end = slots.GetEndProperty();
            if (slot.NextVisible(true))
            {
                while (!SerializedProperty.EqualContents(slot, end))
                {
                    bool isFilled = isPair
                        ? IsFolderFilled(slot.FindPropertyRelative("From")) || IsFolderFilled(slot.FindPropertyRelative("To"))
                        : IsFolderFilled(slot);
                    if (isFilled)
                    {
                        filled++;
                    }
                    if (!slot.NextVisible(false))
                    {
                        break;
                    }
                }
            }
            if (filled <= KEEP_FOLD_OVER)
            {
                slots.isExpanded = filled > 0;
            }
        }

        /// <summary>
        /// Every field of a BuildSetupItem, in parts, from the top of the rect.
        /// draw false: nothing is drawn, only measured. Returns the height used, the same in both cases.
        /// </summary>
        public static float Layout(Rect position, SerializedObject setup, bool draw)
        {
            int indent = EditorGUI.indentLevel;
            EditorGUI.indentLevel = 0;
            float y = position.y;

            y = Box(position, y, "Identity", Icon("FilterByLabel"), "Identity", draw, (rect, top, drawn) =>
            {
                top = Field(rect, top, setup.FindProperty("SetupName"), "Name", drawn);
                top = ObjectLine(rect, top, setup.FindProperty("Icon"), typeof(Sprite), drawn);
                top = Pair(rect, top, setup.FindProperty("DefaultScreenWidth"), setup.FindProperty("DefaultScreenHeight"), "Default screen", "W", "H", drawn);
                top = Pair(rect, top, setup.FindProperty("BundleVersion"), setup.FindProperty("BundleVersionCode"), "Bundle version", "", "Code", drawn);
                top = TargetPlatforms(rect, top, setup.FindProperty("Platforms"), drawn);
                return Field(rect, top, setup.FindProperty("Playable"), "Playable ad (Unity Playworks / Luna)", drawn);
            });

            SerializedProperty scenes = setup.FindProperty("SceneToLoad");
            y = Box(position, y, "Scenes" + (scenes != null ? "  (" + scenes.arraySize + ")" : ""), SceneIcon, "Scenes", draw, (rect, top, drawn) =>
            {
                //no title nor fold of its own: the category is its title, and already folds it
                return List(rect, top, setup.FindProperty("SceneToLoad"), drawn);
            });

            y = Box(position, y, "Window", Icon("BuildSettings.Standalone.Small"), "Window", draw, (rect, top, drawn) =>
            {
                return Toggles(rect, top, drawn,
                    setup.FindProperty("ForceSingleInstance"), "Single instance",
                    setup.FindProperty("ResizableWindow"), "Resizable",
                    setup.FindProperty("AllowFullScreenSwitch"), "Fullscreen switch");
            });

            y = Box(position, y, "Before The Build", Icon("PlayButton"), "Before", draw, (rect, top, drawn) =>
            {
                top = Field(rect, top, setup.FindProperty("FileToMoveToRuntime"), null, drawn);
                top = Field(rect, top, setup.FindProperty("FileToExecuteBeforeBuild"), null, drawn);
                top = Field(rect, top, setup.FindProperty("CommandToExecuteBeforeBuild"), null, drawn);
                top = Slots(rect, top, setup.FindProperty("PathToRemoveFromBuild"), "Folders removed from the build", false, drawn);
                top = Slots(rect, top, setup.FindProperty("pathToMove"), "Folders moved for the build", true, drawn);
                top = Field(rect, top, setup.FindProperty("ScriptableObjectsToCleanUp"), null, drawn);
                return Platforms(rect, top, setup.FindProperty("PlatformSpecific"), drawn);
            });

            y = Box(position, y, "After The Build", Icon("StepButton"), "After", draw, (rect, top, drawn) =>
            {
                top = Field(rect, top, setup.FindProperty("FileToExecuteAfterBuild"), null, drawn);
                top = Field(rect, top, setup.FindProperty("CommandToExecuteAfterBuild"), null, drawn);
                return Field(rect, top, setup.FindProperty("CommandToExecuteAfterBuildOnIOS"), "Command After Build On iOS (path from the project root)", drawn);
            });

            //the fields this file does not know (added later to BuildSetupItem)
            List<string> others = new List<string>();
            SerializedProperty other = setup.GetIterator();
            if (other.NextVisible(true))
            {
                do
                {
                    if (!HANDLED.Contains(other.name))
                    {
                        others.Add(other.name);
                    }
                }
                while (other.NextVisible(false));
            }
            if (others.Count > 0)
            {
                y = Box(position, y, "Other", Icon("Settings"), "Other", draw, (rect, top, drawn) =>
                {
                    for (int i = 0; i < others.Count; i++)
                    {
                        top = Field(rect, top, setup.FindProperty(others[i]), null, drawn);
                    }
                    return top;
                });
            }

            EditorGUI.indentLevel = indent;
            return y - position.y;
        }

        //the frame of a box and the room left inside, as ExtGUILayout.DrawBoxLayout gives (labels of 0.1 with their margins)
        private const float FRAME_X = 8f;
        private const float FRAME_Y = 5f;
        private const float PAD_X = 4f;
        //in a rect, the arrow of a list or of a struct is drawn on the left of its field: room for it inside the box
        private const float PAD_LEFT = 16f;
        private const float PAD_Y = 3f;
        private const float BOX_AFTER = 2f;

        //same colors as the other Unity Essentials inspectors (UniversalLanguageScriptable, Animate): a dark frame, a lighter inside
        private static Color BoxStroke
        {
            get { return EditorGUIUtility.isProSkin ? new Color(0.16f, 0.16f, 0.16f, 1f) : new Color(0.55f, 0.55f, 0.55f, 1f); }
        }

        private static Color BoxInside
        {
            get { return EditorGUIUtility.isProSkin ? new Color(0.254f, 0.254f, 0.254f, 1f) : new Color(0.8f, 0.8f, 0.8f, 1f); }
        }

        /// what is in a category: draws (or only measures) from 'top' in 'rect', returns where it ends
        private delegate float Content(Rect rect, float top, bool drawn);

        /// <summary>
        /// A category: its title (Category), then, when it is unfolded, its content in a box.
        /// The content is measured first: the box is drawn behind it.
        /// </summary>
        private static float Box(Rect position, float y, string title, Texture icon, string key, bool draw, Content content)
        {
            bool open;
            y = Category(position, y, title, icon, key, draw, true, out open);
            if (!open)
            {
                return y;
            }
            Rect inner = new Rect(position.x + FRAME_X + PAD_LEFT, 0f, Mathf.Max(0f, position.width - FRAME_X * 2f - PAD_LEFT - PAD_X), 0f);
            float top = y + FRAME_Y + PAD_Y;
            float end = content(inner, top, false) + PAD_Y + FRAME_Y;
            if (draw)
            {
                Rect box = new Rect(position.x, y, position.width, end - y);
                EditorGUI.DrawRect(box, BoxStroke);
                EditorGUI.DrawRect(new Rect(box.x + FRAME_X, box.y + FRAME_Y, Mathf.Max(0f, box.width - FRAME_X * 2f), box.height - FRAME_Y * 2f), BoxInside);
                content(inner, top, true);
            }
            return end + BOX_AFTER;
        }

        private static GUIStyle s_BoxStrokeStyle;
        private static GUIStyle s_BoxInsideStyle;

        private static GUIStyle Plain(Color color, RectOffset padding, RectOffset margin)
        {
            Texture2D texture = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixel(0, 0, color);
            texture.Apply();
            GUIStyle style = new GUIStyle { padding = padding, margin = margin };
            style.normal.background = texture;
            return style;
        }

        /// the same box for an inspector drawn with GUILayout: what 'content' draws is inside
        public static void BoxLayout(System.Action content)
        {
            //the textures are lost when the scripts are reloaded
            if (s_BoxStrokeStyle == null || s_BoxStrokeStyle.normal.background == null || s_BoxInsideStyle.normal.background == null)
            {
                s_BoxStrokeStyle = Plain(BoxStroke, new RectOffset((int)FRAME_X, (int)FRAME_X, (int)FRAME_Y, (int)FRAME_Y), new RectOffset(0, 0, 0, (int)BOX_AFTER));
                s_BoxInsideStyle = Plain(BoxInside, new RectOffset((int)PAD_X, (int)PAD_X, (int)PAD_Y, (int)PAD_Y), new RectOffset(0, 0, 0, 0));
            }
            using (new EditorGUILayout.VerticalScope(s_BoxStrokeStyle))
            {
                using (new EditorGUILayout.VerticalScope(s_BoxInsideStyle))
                {
                    content();
                }
            }
        }

        /// a built-in icon of the editor by its name (the one of the dark skin when there is one), null when it does not exist
        public static Texture Icon(string name)
        {
            Texture icon = EditorGUIUtility.isProSkin ? EditorGUIUtility.FindTexture("d_" + name) : null;
            return icon != null ? icon : EditorGUIUtility.FindTexture(name);
        }

        public static Texture SceneIcon
        {
            get { return EditorGUIUtility.ObjectContent(null, typeof(SceneAsset)).image; }
        }

        /// <summary>
        /// The title of a category: its icon and its name between two lines, a click folds or unfolds it.
        /// Same look as ExtGUILayout.Section (Unity Essentials - Extensions), but in a rect: a property drawer has no layout.
        /// open: true when what is under must be drawn (the state before a click of this pass: measured and drawn the same).
        /// rebuildOnToggle: in a rect measured by someone else (a drawer in a list), the inspector is rebuilt after a click,
        /// the list keeps the heights of its lines otherwise.
        /// </summary>
        public static float Category(Rect position, float y, string title, Texture icon, string key, bool draw, bool rebuildOnToggle, out bool open)
        {
            string foldKey = FOLD_KEY + key;
            open = EditorPrefs.GetBool(foldKey, true);
            y += CATEGORY_BEFORE;
            if (draw)
            {
                if (s_CategoryStyle == null)
                {
                    s_CategoryStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleLeft };
                    s_FoldStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
                    s_FoldStyle.normal.textColor = new Color(0.4f, 0.4f, 0.4f, 1f);
                }
                Rect rect = new Rect(position.x, y, position.width, CATEGORY_HEIGHT);

                //folding is not a change of the setup
                bool changed = GUI.changed;
                if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
                {
                    EditorPrefs.SetBool(foldKey, !open);
                    if (rebuildOnToggle)
                    {
                        EditorApplication.delayCall += RebuildInspectors;
                    }
                }
                GUI.changed = changed;

                if (Event.current.type == EventType.Repaint)
                {
                    GUIContent content = new GUIContent(title);
                    float textWidth = s_CategoryStyle.CalcSize(content).x;
                    float iconWidth = icon != null ? 20f : 0f;
                    float block = iconWidth + textWidth;
                    float leftStart = rect.x + 22f;
                    float rightEnd = rect.xMax - 3f;
                    float blockX = Mathf.Max(leftStart, (leftStart + rightEnd - block) * 0.5f);
                    float lineY = Mathf.Round(rect.center.y) - 1f;
                    Color line = EditorGUIUtility.isProSkin ? new Color(0.4f, 0.4f, 0.4f, 1f) : new Color(0.55f, 0.55f, 0.55f, 1f);
                    float rightStart = blockX + block + 8f;
                    if (blockX - 8f > leftStart)
                    {
                        EditorGUI.DrawRect(new Rect(leftStart, lineY, blockX - 8f - leftStart, 2f), line);
                    }
                    if (rightEnd > rightStart)
                    {
                        EditorGUI.DrawRect(new Rect(rightStart, lineY, rightEnd - rightStart, 2f), line);
                    }
                    if (icon != null)
                    {
                        GUI.DrawTexture(new Rect(blockX, rect.y + 1f, 16f, 16f), icon, ScaleMode.ScaleToFit);
                    }
                    GUI.Label(new Rect(blockX + iconWidth, rect.y, textWidth + 2f, rect.height), content, s_CategoryStyle);
                    GUI.Label(new Rect(rect.x, rect.y, 18f, rect.height), open ? UNFOLD_ICON : FOLD_ICON, s_FoldStyle);
                }
            }
            return y + CATEGORY_HEIGHT + CATEGORY_AFTER;
        }

        /// the same title for an inspector drawn with GUILayout. Returns true when what is under must be drawn
        public static bool CategoryLayout(string title, Texture icon, string key)
        {
            Rect rect = GUILayoutUtility.GetRect(10f, CATEGORY_BEFORE + CATEGORY_HEIGHT + CATEGORY_AFTER, GUILayout.ExpandWidth(true));
            bool open;
            Category(rect, rect.y, title, icon, key, true, false, out open);
            return open;
        }

        private static void RebuildInspectors()
        {
            ActiveEditorTracker.sharedTracker.ForceRebuild();
        }

        //the lists drawn by List, kept from one repaint to the next (a list holds what is selected and what is dragged)
        private static readonly Dictionary<Object, Dictionary<string, ReorderableList>> s_Lists = new Dictionary<Object, Dictionary<string, ReorderableList>>();
        private static readonly GUIContent s_NoLabel = new GUIContent(string.Empty);

        private static Dictionary<string, ReorderableList> ListsOf(SerializedObject owner)
        {
            Dictionary<string, ReorderableList> lists;
            if (!s_Lists.TryGetValue(owner.targetObject, out lists))
            {
                lists = new Dictionary<string, ReorderableList>();
                s_Lists[owner.targetObject] = lists;
            }
            return lists;
        }

        /// the list kept for this property, null when there is none yet, or when it was made for another SerializedObject
        /// of the same asset (inspector closed and opened again)
        private static ReorderableList Cached(SerializedProperty property)
        {
            ReorderableList list;
            if (ListsOf(property.serializedObject).TryGetValue(property.propertyPath, out list)
                && list.serializedProperty != null && list.serializedProperty.serializedObject == property.serializedObject)
            {
                return list;
            }
            return null;
        }

        private static ReorderableList Keep(SerializedProperty property, ReorderableList list)
        {
            ListsOf(property.serializedObject)[property.propertyPath] = list;
            return list;
        }

        #region the platforms a setup is made for

        //the platforms offered to tick in the "Identity" of a setup (one it already lists that is not here is shown too)
        private static readonly Platform[] KNOWN_PLATFORMS =
        {
            new Platform { Target = BuildTarget.StandaloneWindows64, IsServer = false },
            new Platform { Target = BuildTarget.StandaloneOSX, IsServer = false },
            new Platform { Target = BuildTarget.StandaloneLinux64, IsServer = false },
            new Platform { Target = BuildTarget.iOS, IsServer = false },
            new Platform { Target = BuildTarget.Android, IsServer = false },
            new Platform { Target = BuildTarget.WebGL, IsServer = false },
            new Platform { Target = BuildTarget.StandaloneLinux64, IsServer = true },
        };

        public struct Platform
        {
            public BuildTarget Target;
            public bool IsServer;
        }

        public static string PlatformName(BuildTarget target, bool isServer)
        {
            string name;
            switch (target)
            {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64: name = "Windows"; break;
                case BuildTarget.StandaloneOSX: name = "macOS"; break;
                case BuildTarget.StandaloneLinux64: name = "Linux"; break;
                case BuildTarget.iOS: name = "iOS"; break;
                case BuildTarget.Android: name = "Android"; break;
                case BuildTarget.WebGL: name = "Web"; break;
                default: name = target.ToString(); break;
            }
            //a dedicated server on Linux is what a game server is built for
            if (isServer && target == BuildTarget.StandaloneLinux64)
            {
                return "Game Server";
            }
            return isServer ? name + " Server" : name;
        }

        public static Texture PlatformIcon(BuildTarget target, bool isServer)
        {
            if (isServer)
            {
                return Icon("BuildSettings.DedicatedServer.Small");
            }
            switch (target)
            {
                case BuildTarget.iOS: return Icon("BuildSettings.iPhone.Small");
                case BuildTarget.Android: return Icon("BuildSettings.Android.Small");
                case BuildTarget.WebGL: return Icon("BuildSettings.WebGL.Small");
                default: return Icon("BuildSettings.Standalone.Small");
            }
        }

        private static bool IsStandalone(BuildTarget target)
        {
            return BuildPipeline.GetBuildTargetGroup(target) == BuildTargetGroup.Standalone;
        }

        /// the platform the editor is on now
        public static Platform CurrentPlatform()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            return new Platform
            {
                Target = target,
                IsServer = IsStandalone(target) && EditorUserBuildSettings.standaloneBuildSubtarget == StandaloneBuildSubtarget.Server
            };
        }

        /// the platforms a setup is made for, as ticked in its "Identity" (none: it is not tied to a platform)
        public static List<Platform> PlatformsOf(BuildSetupItem setup)
        {
            List<Platform> platforms = new List<Platform>();
            if (setup != null && setup.Platforms != null)
            {
                for (int i = 0; i < setup.Platforms.Count; i++)
                {
                    if (setup.Platforms[i] != null)
                    {
                        platforms.Add(new Platform { Target = setup.Platforms[i].Target, IsServer = setup.Platforms[i].DedicatedServer });
                    }
                }
            }
            return platforms;
        }

        public static bool IsSame(Platform a, Platform b)
        {
            //32 and 64 bits of Windows are the same platform here
            bool sameTarget = a.Target == b.Target
                || (PlatformName(a.Target, false) == "Windows" && PlatformName(b.Target, false) == "Windows");
            return sameTarget && a.IsServer == b.IsServer;
        }

        public static bool IsPlatformOf(BuildSetupItem setup, Platform platform)
        {
            List<Platform> platforms = PlatformsOf(setup);
            //no platform ticked: any platform is fine
            if (platforms.Count == 0)
            {
                return true;
            }
            for (int i = 0; i < platforms.Count; i++)
            {
                if (IsSame(platforms[i], platform))
                {
                    return true;
                }
            }
            return false;
        }

        /// the module of this platform is installed in this editor
        public static bool IsInstalled(Platform platform)
        {
            return BuildPipeline.IsBuildTargetSupported(BuildPipeline.GetBuildTargetGroup(platform.Target), platform.Target);
        }

        /// switches the project to a platform (long: the assets are imported again for it). Returns false when refused
        public static bool SwitchTo(Platform platform)
        {
            bool switched;
            if (TrySwitchWithPlatformGuid(platform, out switched))
            {
                //done the way the Build Profiles window of Unity does it
            }
            else if (platform.IsServer)
            {
                EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Server;
                switched = EditorUserBuildSettings.SwitchActiveBuildTarget(UnityEditor.Build.NamedBuildTarget.Server, platform.Target);
            }
            else
            {
                if (IsStandalone(platform.Target))
                {
                    EditorUserBuildSettings.standaloneBuildSubtarget = StandaloneBuildSubtarget.Player;
                }
                switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(platform.Target), platform.Target);
            }
            if (switched)
            {
                ReopenBuildProfilesWindow();
            }
            return switched;
        }

        private const System.Reflection.BindingFlags STATIC_ANY = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;

        /// <summary>
        /// Unity 6: a platform is also known by a GUID (activePlatformGuid), the one the Build Profiles window shows as "Active".
        /// The public SwitchActiveBuildTarget changes the build target but not this GUID: the window kept showing the old
        /// platform. The window switches with the internal SwitchActiveBuildTargetAndSubTargetGuid, used here too.
        /// Returns false when this API is not found (other version of Unity): the public switch is used instead
        /// </summary>
        private static bool TrySwitchWithPlatformGuid(Platform platform, out bool switched)
        {
            switched = false;
            System.Type util = typeof(UnityEditor.Build.Profile.BuildProfile).Assembly.GetType("UnityEditor.Build.Profile.BuildProfileModuleUtil");
            System.Reflection.MethodInfo getPlatformId = util != null ? util.GetMethod("GetPlatformId", STATIC_ANY, null, new[] { typeof(BuildTarget), typeof(StandaloneBuildSubtarget) }, null) : null;
            System.Reflection.MethodInfo switchWithGuid = typeof(EditorUserBuildSettings).GetMethod("SwitchActiveBuildTargetAndSubTargetGuid", STATIC_ANY, null, new[] { typeof(GUID), typeof(BuildTarget), typeof(int) }, null);
            if (getPlatformId == null || switchWithGuid == null)
            {
                return false;
            }
            StandaloneBuildSubtarget subtarget = platform.IsServer ? StandaloneBuildSubtarget.Server : StandaloneBuildSubtarget.Player;
            try
            {
                GUID guid = (GUID)getPlatformId.Invoke(null, new object[] { platform.Target, subtarget });
                if (guid.Empty())
                {
                    return false;
                }
                if (IsStandalone(platform.Target))
                {
                    EditorUserBuildSettings.standaloneBuildSubtarget = subtarget;
                }
                //the subtarget Unity ties to this GUID (Default for a phone, Player / Server for a desktop)
                int guidSubtarget = (int)subtarget;
                System.Reflection.MethodInfo targetOf = util.GetMethod("GetBuildTargetAndSubtarget", STATIC_ANY, null, new[] { typeof(GUID) }, null);
                if (targetOf != null)
                {
                    System.ValueTuple<BuildTarget, StandaloneBuildSubtarget> pair = (System.ValueTuple<BuildTarget, StandaloneBuildSubtarget>)targetOf.Invoke(null, new object[] { guid });
                    guidSubtarget = (int)pair.Item2;
                }
                switched = (bool)switchWithGuid.Invoke(null, new object[] { guid, platform.Target, guidSubtarget });
                return true;
            }
            catch (System.Exception exception)
            {
                Debug.LogWarning("Switch with the platform GUID failed, the public switch is used: " + exception.Message);
                return false;
            }
        }

        /// the Build Profiles window of Unity, when open, keeps showing the platform it was opened on: it is opened again
        private static void ReopenBuildProfilesWindow()
        {
            EditorWindow[] windows = Resources.FindObjectsOfTypeAll<EditorWindow>();
            for (int i = 0; i < windows.Length; i++)
            {
                if (windows[i] == null || windows[i].GetType().Name != "BuildProfileWindow")
                {
                    continue;
                }
                System.Type type = windows[i].GetType();
                windows[i].Close();
                EditorApplication.delayCall += () => EditorWindow.GetWindow(type).Show();
                return;
            }
        }

        private const float CHIP_HEIGHT = 20f;
        private const float CHIP_MIN_WIDTH = 84f;
        private static GUIStyle s_ChipStyle;

        private static int IndexOf(SerializedProperty platforms, Platform platform)
        {
            for (int i = 0; i < platforms.arraySize; i++)
            {
                SerializedProperty element = platforms.GetArrayElementAtIndex(i);
                Platform listed = new Platform
                {
                    Target = (BuildTarget)element.FindPropertyRelative("Target").intValue,
                    IsServer = element.FindPropertyRelative("DedicatedServer").boolValue
                };
                if (IsSame(listed, platform))
                {
                    return i;
                }
            }
            return -1;
        }

        /// <summary>
        /// In "Identity": the platforms the setup is made for, to tick. One button per known platform (and per platform
        /// the setup already lists), pressed when the setup is made for it.
        /// </summary>
        private static float TargetPlatforms(Rect position, float y, SerializedProperty platforms, bool draw)
        {
            if (platforms == null)
            {
                return y;
            }
            //the known platforms, then the ones the setup lists that are not known
            List<Platform> offered = new List<Platform>(KNOWN_PLATFORMS);
            for (int i = 0; i < platforms.arraySize; i++)
            {
                SerializedProperty element = platforms.GetArrayElementAtIndex(i);
                Platform listed = new Platform
                {
                    Target = (BuildTarget)element.FindPropertyRelative("Target").intValue,
                    IsServer = element.FindPropertyRelative("DedicatedServer").boolValue
                };
                bool isKnown = false;
                for (int j = 0; j < offered.Count; j++)
                {
                    if (IsSame(offered[j], listed))
                    {
                        isKnown = true;
                        break;
                    }
                }
                if (!isKnown)
                {
                    offered.Add(listed);
                }
            }

            float line = EditorGUIUtility.singleLineHeight;
            if (draw)
            {
                GUI.Label(new Rect(position.x, y, position.width, line),
                    new GUIContent("Platforms", "The platforms this setup is made for. The Main Build Setup shows them, and offers to switch the project when the editor is on another one"), EditorStyles.boldLabel);
                if (platforms.arraySize == 0)
                {
                    if (s_CountStyle == null)
                    {
                        s_CountStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
                    }
                    GUI.Label(new Rect(position.x + 70f, y, position.width - 74f, line), "none ticked: any platform", s_CountStyle);
                }
            }
            y += line + SPACING;

            int perLine = Mathf.Clamp(Mathf.FloorToInt(position.width / CHIP_MIN_WIDTH), 1, offered.Count);
            int lines = Mathf.CeilToInt(offered.Count / (float)perLine);
            if (draw)
            {
                if (s_ChipStyle == null)
                {
                    s_ChipStyle = new GUIStyle(EditorStyles.miniButton) { fontSize = 10, fixedHeight = 0f, clipping = TextClipping.Clip, imagePosition = ImagePosition.ImageLeft };
                    s_ChipStyle.padding = new RectOffset(3, 3, 0, 0);
                }
                float gap = 3f;
                float width = (position.width - gap * (perLine - 1)) / perLine;
                Vector2 iconSize = EditorGUIUtility.GetIconSize();
                EditorGUIUtility.SetIconSize(new Vector2(14f, 14f));
                for (int i = 0; i < offered.Count; i++)
                {
                    Platform platform = offered[i];
                    Rect chip = new Rect(position.x + (i % perLine) * (width + gap), y + (i / perLine) * (CHIP_HEIGHT + gap), width, CHIP_HEIGHT);
                    int index = IndexOf(platforms, platform);
                    string name = PlatformName(platform.Target, platform.IsServer);
                    string tooltip = platform.IsServer ? name + ": a dedicated server build of " + PlatformName(platform.Target, false) : name;
                    Color background = GUI.backgroundColor;
                    if (index >= 0)
                    {
                        GUI.backgroundColor = Color.Lerp(Color.white, COLOR_RELEASE, 0.8f);
                    }
                    bool isOn = GUI.Toggle(chip, index >= 0, new GUIContent(name, PlatformIcon(platform.Target, platform.IsServer), tooltip), s_ChipStyle);
                    GUI.backgroundColor = background;
                    if (isOn && index < 0)
                    {
                        platforms.arraySize++;
                        SerializedProperty added = platforms.GetArrayElementAtIndex(platforms.arraySize - 1);
                        added.FindPropertyRelative("Target").intValue = (int)platform.Target;
                        added.FindPropertyRelative("DedicatedServer").boolValue = platform.IsServer;
                        Apply(platforms);
                    }
                    else if (!isOn && index >= 0)
                    {
                        platforms.DeleteArrayElementAtIndex(index);
                        Apply(platforms);
                    }
                }
                EditorGUIUtility.SetIconSize(iconSize);
            }
            return y + lines * (CHIP_HEIGHT + 3f) + SPACING;
        }

        #endregion

        //the columns of the table of the platforms: where each one starts and its width, as parts of the line
        private static Rect Column(Rect line, int column)
        {
            float first = line.width * 0.42f;
            float second = line.width * 0.36f;
            float gap = 6f;
            if (column == 0)
            {
                return new Rect(line.x, line.y, first - gap, line.height);
            }
            if (column == 1)
            {
                return new Rect(line.x + first, line.y, second - gap, line.height);
            }
            return new Rect(line.x + first + second, line.y, line.width - first - second, line.height);
        }

        /// <summary>
        /// "Platform Specific" as a table: one line per platform (platform, managed stripping, strip engine code),
        /// instead of a struct holding a list of foldouts.
        /// </summary>
        private static float Platforms(Rect position, float y, SerializedProperty platformSpecific, bool draw)
        {
            SerializedProperty platforms = platformSpecific != null ? platformSpecific.FindPropertyRelative("Platforms") : null;
            if (platforms == null)
            {
                //not the shape this was written for: drawn as any field
                return Field(position, y, platformSpecific, null, draw);
            }
            float line = EditorGUIUtility.singleLineHeight;
            if (draw)
            {
                GUI.Label(new Rect(position.x, y, position.width, line), new GUIContent("Platform Specific", platformSpecific.tooltip), EditorStyles.boldLabel);
            }
            y += line + SPACING;

            ReorderableList list = Cached(platforms);
            if (list == null)
            {
                list = Keep(platforms, new ReorderableList(platforms.serializedObject, platforms.Copy(), true, true, true, true));
                list.elementHeight = line + 4f;
                ReorderableList drawn = list;
                //under its line: the folders removed only for this platform
                list.elementHeightCallback = index =>
                {
                    SerializedProperty folders = drawn.serializedProperty.GetArrayElementAtIndex(index).FindPropertyRelative("FoldersToRemove");
                    return line + 4f + (folders != null ? EditorGUI.GetPropertyHeight(folders, true) + 2f : 0f);
                };
                list.drawHeaderCallback = rect =>
                {
                    if (s_ColumnStyle == null)
                    {
                        s_ColumnStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleLeft };
                    }
                    //the lines start after their handle
                    Rect titles = new Rect(rect.x + 14f, rect.y, rect.width - 14f, rect.height);
                    GUI.Label(Column(titles, 0), "Platform", s_ColumnStyle);
                    GUI.Label(Column(titles, 1), new GUIContent("Managed stripping", "Managed Stripping Level of the player settings"), s_ColumnStyle);
                    GUI.Label(Column(titles, 2), new GUIContent("Strip engine", "Strip Engine Code of the player settings"), s_ColumnStyle);
                };
                list.drawElementCallback = (rect, index, isActive, isFocused) =>
                {
                    SerializedProperty element = drawn.serializedProperty.GetArrayElementAtIndex(index);
                    Rect row = new Rect(rect.x, rect.y + 2f, rect.width, EditorGUIUtility.singleLineHeight);
                    SerializedProperty platform = element.FindPropertyRelative("Platform");
                    SerializedProperty stripping = element.FindPropertyRelative("StrippingLevel");
                    SerializedProperty engine = element.FindPropertyRelative("StripEngineCode");
                    if (platform != null)
                    {
                        EditorGUI.PropertyField(Column(row, 0), platform, GUIContent.none);
                    }
                    if (stripping != null)
                    {
                        EditorGUI.PropertyField(Column(row, 1), stripping, GUIContent.none);
                    }
                    if (engine != null)
                    {
                        EditorGUI.PropertyField(Column(row, 2), engine, GUIContent.none);
                    }
                    SerializedProperty folders = element.FindPropertyRelative("FoldersToRemove");
                    if (folders != null)
                    {
                        Rect under = new Rect(rect.x + 12f, row.yMax + 2f, rect.width - 12f, EditorGUI.GetPropertyHeight(folders, true));
                        EditorGUI.PropertyField(under, folders, new GUIContent("Folders removed (this platform)", "Hidden before the build of this platform only, on top of the folders removed from the build"), true);
                    }
                };
            }
            float height = list.GetHeight();
            if (draw)
            {
                list.DoList(new Rect(position.x, y, position.width, height));
                Apply(platforms);
            }
            return y + height + SPACING;
        }

        /// <summary>
        /// A list without its title line and without its own fold: its lines (numbered, to reorder), then add / remove.
        /// </summary>
        private static float List(Rect position, float y, SerializedProperty property, bool draw)
        {
            if (property == null)
            {
                return y;
            }
            ReorderableList list = Cached(property);
            if (list == null)
            {
                list = Keep(property, new ReorderableList(property.serializedObject, property.Copy(), true, false, true, true));
                list.headerHeight = 2f;
                list.elementHeight = EditorGUIUtility.singleLineHeight + 2f;
                ReorderableList drawn = list;
                list.drawElementCallback = (rect, index, isActive, isFocused) =>
                {
                    SerializedProperty element = drawn.serializedProperty.GetArrayElementAtIndex(index);
                    float line = EditorGUIUtility.singleLineHeight;
                    GUI.Label(new Rect(rect.x, rect.y + 1f, 22f, line), (index + 1).ToString(), EditorStyles.miniLabel);
                    EditorGUI.PropertyField(new Rect(rect.x + 22f, rect.y + 1f, rect.width - 22f, line), element, s_NoLabel);
                };
            }
            float height = list.GetHeight();
            if (draw)
            {
                list.DoList(new Rect(position.x, y, position.width, height));
                Apply(property);
            }
            return y + height + SPACING;
        }

        /// <summary>
        /// What was just changed in a field is written to the asset at once, not at the end of the inspector:
        /// a drawer drawn after it can read the asset again (FolderReferenceDrawer does: serializedObject.Update()),
        /// and what was not written yet is lost. That is how "+" did nothing on the lists placed above the folders.
        /// </summary>
        private static void Apply(SerializedProperty property)
        {
            if (property.serializedObject.hasModifiedProperties)
            {
                property.serializedObject.ApplyModifiedProperties();
            }
        }

        /// label null: the name of the field
        private static float Field(Rect position, float y, SerializedProperty property, string label, bool draw)
        {
            if (property == null)
            {
                return y;
            }
            GUIContent content = label != null ? new GUIContent(label, property.tooltip) : null;
            float height = EditorGUI.GetPropertyHeight(property, content, true);
            if (draw)
            {
                EditorGUI.PropertyField(new Rect(position.x, y, position.width, height), property, content, true);
                Apply(property);
            }
            return y + height + SPACING;
        }

        /// an asset on one line (a Sprite drawn as a field takes a large preview square otherwise)
        private static float ObjectLine(Rect position, float y, SerializedProperty property, System.Type type, bool draw)
        {
            if (property == null)
            {
                return y;
            }
            float height = EditorGUIUtility.singleLineHeight;
            if (draw)
            {
                EditorGUI.ObjectField(new Rect(position.x, y, position.width, height), property, type, new GUIContent(property.displayName, property.tooltip));
                Apply(property);
            }
            return y + height + SPACING;
        }

        /// two fields on one line, each with a short label
        private static float Pair(Rect position, float y, SerializedProperty first, SerializedProperty second, string label, string firstLabel, string secondLabel, bool draw)
        {
            if (first == null || second == null)
            {
                return y;
            }
            float height = EditorGUIUtility.singleLineHeight;
            if (draw)
            {
                Rect fields = EditorGUI.PrefixLabel(new Rect(position.x, y, position.width, height), new GUIContent(label));
                float half = (fields.width - 6f) * 0.5f;
                Short(new Rect(fields.x, fields.y, half, height), first, firstLabel);
                Short(new Rect(fields.x + half + 6f, fields.y, half, height), second, secondLabel);
            }
            return y + height + SPACING;
        }

        private static void Short(Rect rect, SerializedProperty property, string label)
        {
            float labelWidth = string.IsNullOrEmpty(label) ? 0f : EditorStyles.miniLabel.CalcSize(new GUIContent(label)).x + 4f;
            if (labelWidth > 0f)
            {
                GUI.Label(new Rect(rect.x, rect.y, labelWidth, rect.height), label, EditorStyles.miniLabel);
            }
            EditorGUI.PropertyField(new Rect(rect.x + labelWidth, rect.y, Mathf.Max(0f, rect.width - labelWidth), rect.height), property, GUIContent.none);
            Apply(property);
        }

        /// booleans on one line (property, label, property, label...)
        private static float Toggles(Rect position, float y, bool draw, params object[] togglesAndLabels)
        {
            float height = EditorGUIUtility.singleLineHeight;
            if (draw)
            {
                int count = togglesAndLabels.Length / 2;
                float width = position.width / Mathf.Max(1, count);
                for (int i = 0; i < count; i++)
                {
                    SerializedProperty property = togglesAndLabels[i * 2] as SerializedProperty;
                    if (property == null)
                    {
                        continue;
                    }
                    Rect rect = new Rect(position.x + i * width, y, width - 4f, height);
                    EditorGUI.BeginChangeCheck();
                    bool value = EditorGUI.ToggleLeft(rect, new GUIContent((string)togglesAndLabels[i * 2 + 1], property.displayName), property.boolValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.boolValue = value;
                        Apply(property);
                    }
                }
            }
            return y + height + SPACING;
        }

        /// <summary>
        /// A struct of numbered folders (Folder1, Folder2...): only the filled ones are shown, plus one empty to fill.
        /// isPair: each folder is a "From / To" pair instead of one folder.
        /// </summary>
        private static float Slots(Rect position, float y, SerializedProperty slots, string label, bool isPair, bool draw)
        {
            if (slots == null)
            {
                return y;
            }
            int total = 0;
            int filled = 0;
            List<SerializedProperty> shown = new List<SerializedProperty>();
            bool hasEmptyShown = false;
            SerializedProperty slot = slots.Copy();
            SerializedProperty end = slots.GetEndProperty();
            if (slot.NextVisible(true))
            {
                while (!SerializedProperty.EqualContents(slot, end))
                {
                    total++;
                    bool isFilled = isPair
                        ? IsFolderFilled(slot.FindPropertyRelative("From")) || IsFolderFilled(slot.FindPropertyRelative("To"))
                        : IsFolderFilled(slot);
                    if (isFilled)
                    {
                        filled++;
                        shown.Add(slot.Copy());
                    }
                    else if (!hasEmptyShown)
                    {
                        hasEmptyShown = true;
                        shown.Add(slot.Copy());
                    }
                    if (!slot.NextVisible(false))
                    {
                        break;
                    }
                }
            }

            float line = EditorGUIUtility.singleLineHeight;
            if (draw)
            {
                if (s_SlotsStyle == null)
                {
                    s_SlotsStyle = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
                    s_CountStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
                }
                //same column as the arrow and the title of a list
                Rect header = new Rect(position.x - LIST_ARROW, y, position.width + LIST_ARROW, line);
                bool expanded = EditorGUI.Foldout(header, slots.isExpanded, new GUIContent(label, slots.displayName), true, s_SlotsStyle);
                if (expanded != slots.isExpanded)
                {
                    slots.isExpanded = expanded;
                }
                GUI.Label(new Rect(position.xMax - 70f, y, 66f, line), filled + " / " + total, s_CountStyle);
            }
            y += line + SPACING;
            if (!slots.isExpanded)
            {
                return y;
            }
            Rect inner = new Rect(position.x + 2f, y, position.width - 2f, 0f);
            for (int i = 0; i < shown.Count; i++)
            {
                if (isPair)
                {
                    if (draw)
                    {
                        GUI.Label(new Rect(inner.x, y, inner.width, line), shown[i].displayName, EditorStyles.miniBoldLabel);
                    }
                    y += line + SPACING;
                    y = Field(inner, y, shown[i].FindPropertyRelative("From"), null, draw);
                    y = Field(inner, y, shown[i].FindPropertyRelative("To"), null, draw);
                }
                else
                {
                    y = Field(inner, y, shown[i], null, draw);
                }
            }
            return y;
        }

        private static bool IsFolderFilled(SerializedProperty folder)
        {
            if (folder == null)
            {
                return false;
            }
            SerializedProperty guid = folder.FindPropertyRelative("Guid");
            SerializedProperty path = folder.FindPropertyRelative("RealPathWithoutFinalSlash");
            return (guid != null && !string.IsNullOrEmpty(guid.stringValue)) || (path != null && !string.IsNullOrEmpty(path.stringValue));
        }
    }
}
