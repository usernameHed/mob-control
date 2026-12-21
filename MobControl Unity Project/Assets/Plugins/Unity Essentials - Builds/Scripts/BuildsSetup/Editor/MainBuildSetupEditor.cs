using UnityEngine;
using UnityEditor;
using System.Collections.Generic;
using UnityEssentials.Extensions.GenericEditor;
using static UnityEditor.EditorGUILayout;
using UnityEngine.SceneManagement;
using UnityEssentials.SceneWorkflow.PropertyAttribute.SceneReference;
using System.Linq;
using System.IO;
using System;

namespace UnityEssentials.BuildSetup
{
	/// <summary>
	/// The inspector of the MainBuildSetup (the Build Setup tool): the current setup (card, versions, platforms), every
	/// setup as a grid (click to use one), and the actions (Launch in Prod, pre / post-build by hand). The current setup
	/// is applied to the project by itself (AutoApplyBuildSettings). With no setup yet it offers to make the first one
	/// from the project as it is. Menu Unity Essentials > Builds > Build Setup selects it, or creates it.
	/// </summary>
	[CustomEditor(typeof(MainBuildSetup))]
    public class MainBuildSetupEditor : BaseEditor<MainBuildSetup>
    {
        private int _index;

        protected virtual void OnEnable()
        {
            this.UpdateEditor();
            //ExtSerializedProperties.SetObjectReferenceValueIfEmpty<SplineBase>(this.GetPropertie("_spline"), _target.transform);
            _index = _target.CurrentIndex;
            this.ApplyModification();
            //opening the tool (and each domain reload while it is open: editor start, end of play) applies the setup
            AutoApplyBuildSettings.OpenTools++;
            AutoApplyBuildSettings.ApplySoon(true);

            //the setups of the list: their filled lists unfolded, their empty ones folded (see BuildSetupItemGUI.UnfoldFilled)
            for (int i = 0; i < _target.BuildsSetups.Count; i++)
            {
                if (_target.BuildsSetups[i] == null)
                {
                    continue;
                }
                using (SerializedObject setup = new SerializedObject(_target.BuildsSetups[i]))
                {
                    BuildSetupItemGUI.UnfoldFilled(setup);
                }
            }
        }

        protected virtual void OnDisable()
        {
            AutoApplyBuildSettings.OpenTools = Mathf.Max(0, AutoApplyBuildSettings.OpenTools - 1);
        }

        [MenuItem("Unity Essentials/Builds/Build Setup", priority = 100)]
        private static void OpenBuildSetup()
        {
            SelectOrCreate();
        }

        //where the menu creates the MainBuildSetup of a project that has none
        public const string DEFAULT_FOLDER = "Assets/Settings/Build Setup";

        /// selects the MainBuildSetup of the project; when there is none, offers to create it (with a first setup)
        public static void SelectOrCreate()
        {
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main == null)
            {
                if (!EditorUtility.DisplayDialog("Build Setup", "This project has no Main Build Setup yet.\n\nCreate one in " + DEFAULT_FOLDER
                    + "/, with a first setup made from the project as it is now (version, screen size, the scenes ticked in the Build Profiles) ?", "Create", "Cancel"))
                {
                    return;
                }
                main = CreateMainBuildSetup();
            }
            Selection.activeObject = main;
            EditorGUIUtility.PingObject(main);
        }

        /// Assets/Settings/Build Setup/MainBuildSetup.asset and its first setup GAME.asset
        public static MainBuildSetup CreateMainBuildSetup()
        {
            CreateFolders(DEFAULT_FOLDER);
            MainBuildSetup main = ScriptableObject.CreateInstance<MainBuildSetup>();
            AssetDatabase.CreateAsset(main, AssetDatabase.GenerateUniqueAssetPath(DEFAULT_FOLDER + "/MainBuildSetup.asset"));
            main.BuildsSetups.Add(CreateSetupAsset(DEFAULT_FOLDER, "GAME"));
            main.CurrentIndex = 0;
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssets();
            return main;
        }

        /// a new setup asset in the folder, made from the project as it is (BuildSetupItem.FillFromProject)
        public static BuildSetupItem CreateSetupAsset(string folder, string setupName)
        {
            BuildSetupItem setup = ScriptableObject.CreateInstance<BuildSetupItem>();
            setup.SetupName = setupName;
            setup.FillFromProject();
            AssetDatabase.CreateAsset(setup, AssetDatabase.GenerateUniqueAssetPath(folder + "/" + setupName + ".asset"));
            return setup;
        }

        /// Assets/A/B: every folder of the path that is missing
        private static void CreateFolders(string path)
        {
            string current = "Assets";
            string[] parts = path.Split('/');
            for (int i = 1; i < parts.Length; i++)
            {
                if (!AssetDatabase.IsValidFolder(current + "/" + parts[i]))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current += "/" + parts[i];
            }
        }

        [MenuItem("Unity Essentials/Builds/Remove Deleted Scenes")]
        public static void CleanUpDeletedScenes()
        {
            var currentScenes = EditorBuildSettings.scenes;
            var filteredScenes = currentScenes.Where(ebss => File.Exists(ebss.path)).ToArray();
            EditorBuildSettings.scenes = filteredScenes;

            ExtBuildSettings.OpenBuildSettings();
        }

        protected override List<string> GetExcludedPropertiesInInspector()
        {
            List<string> excluded = base.GetExcludedPropertiesInInspector();
            excluded.Add("EditorFile");
            return excluded;
        }

        #region look of the inspector

        private const float CARD_HEIGHT = 72f;
        //the card has a second line (the Android bundle version code) when the editor is on Android
        private static bool ShowsAndroidCode => EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android;
        private static float CardHeight => CARD_HEIGHT + (ShowsAndroidCode ? 18f : 0f);
        private const float GRID_CELL_HEIGHT = 26f;
        private const float GRID_SPACING = 3f;
        private static readonly Color COLOR_DEV = BuildSetupItemGUI.COLOR_DEV;
        private static readonly Color COLOR_RELEASE = BuildSetupItemGUI.COLOR_RELEASE;
        internal static readonly Color COLOR_ACTION = new Color(0.35f, 0.65f, 1f);

        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;
        private GUIStyle _badgeStyle;
        private GUIStyle _gridStyle;
        private GUIStyle _gridCurrentStyle;
        private GUIStyle _sceneCountStyle;
        private GUIStyle _hintStyle;
        private GUIStyle _platformStyle;
        private GUIStyle _okStyle;

        private void InitStyles()
        {
            //every style, not only the first: an inspector left open keeps its styles when the scripts are reloaded,
            //and a style added since is still missing
            if (_titleStyle != null && _sceneCountStyle != null && _hintStyle != null && _platformStyle != null && _gridStyle != null && _gridStyle.padding.right == 58)
            {
                return;
            }
            _titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 17, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            _subtitleStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            _badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
            _badgeStyle.normal.textColor = Color.black;
            _gridStyle = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, fontSize = 11 };
            _gridStyle.padding = new RectOffset(28, 58, 0, 0);
            _gridCurrentStyle = new GUIStyle(_gridStyle) { fontStyle = FontStyle.Bold };
            _sceneCountStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight, fontSize = 9 };
            _sceneCountStyle.normal.textColor = new Color(0.62f, 0.62f, 0.62f, 1f);
            _hintStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, fontSize = 9 };
            _hintStyle.normal.textColor = new Color(0.55f, 0.55f, 0.55f, 1f);
            _platformStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip, fontSize = 12 };
            _okStyle = new GUIStyle(EditorStyles.miniLabel);
            _okStyle.normal.textColor = COLOR_RELEASE;
        }

        private static bool IsDev(BuildSetupItem setup)
        {
            return BuildSetupItemGUI.IsDev(setup);
        }

        private static Color ColorOf(BuildSetupItem setup)
        {
            return BuildSetupItemGUI.ColorOf(setup);
        }

        private static void DrawSprite(Rect rect, Sprite sprite)
        {
            BuildSetupItemGUI.DrawSprite(rect, sprite);
        }

        private void SelectIndex(int index)
        {
            index = Mathf.Clamp(index, 0, Mathf.Max(0, _target.BuildsSetups.Count - 1));
            bool changedSetup = index != _target.CurrentIndex;
            serializedObject.FindProperty(nameof(_target.CurrentIndex)).intValue = index;
            this.ApplyModification();
            if (changedSetup)
            {
                EditorApplication.delayCall += ProposeSwitchToSetupPlatform;
            }
        }

        /// the setup chosen is not made for the platform of the editor: propose to switch the project to its platform
        /// (the "Switch project to" button stays there when this is cancelled)
        private void ProposeSwitchToSetupPlatform()
        {
            BuildSetupItem setup = CurrentSetup();
            BuildSetupItemGUI.Platform current = BuildSetupItemGUI.CurrentPlatform();
            if (setup == null || BuildSetupItemGUI.IsPlatformOf(setup, current))
            {
                return;
            }
            List<BuildSetupItemGUI.Platform> platforms = BuildSetupItemGUI.PlatformsOf(setup).FindAll(BuildSetupItemGUI.IsInstalled);
            string note = setup.SetupName + " is not made for " + BuildSetupItemGUI.PlatformName(current.Target, current.IsServer) + ".\n";
            if (platforms.Count == 1)
            {
                AskSwitch(platforms[0], note);
            }
            else if (platforms.Count == 2)
            {
                string first = BuildSetupItemGUI.PlatformName(platforms[0].Target, platforms[0].IsServer);
                string second = BuildSetupItemGUI.PlatformName(platforms[1].Target, platforms[1].IsServer);
                int choice = EditorUtility.DisplayDialogComplex("Switch project", note + "Switch the project to one of its platforms ?\nThe assets are imported again for this platform: it can take a while.", first, "Cancel", second);
                if (choice != 1 && !BuildSetupItemGUI.SwitchTo(platforms[choice == 0 ? 0 : 1]))
                {
                    Debug.LogError("The project could not be switched to " + (choice == 0 ? first : second) + ".");
                }
                Repaint();
            }
            //more platforms (or none installed): the "Switch project to" button lists them
        }

        /// the current setup: icon, name, versions, with the previous / next arrows
        private void DrawCurrentSetup()
        {
            BuildSetupItem setup = _target.BuildsSetups[_target.CurrentIndex];
            using (new HorizontalScope())
            {
                EditorGUI.BeginDisabledGroup(_target.CurrentIndex <= 0);
                if (GUILayout.Button(new GUIContent("◄", "Previous setup"), GUILayout.Width(28f), GUILayout.Height(CardHeight)))
                {
                    SelectIndex(_target.CurrentIndex - 1);
                }
                EditorGUI.EndDisabledGroup();

                Rect card = GUILayoutUtility.GetRect(120f, CardHeight, GUILayout.ExpandWidth(true));
                DrawCard(card, setup);

                EditorGUI.BeginDisabledGroup(_target.CurrentIndex >= _target.BuildsSetups.Count - 1);
                if (GUILayout.Button(new GUIContent("►", "Next setup"), GUILayout.Width(28f), GUILayout.Height(CardHeight)))
                {
                    SelectIndex(_target.CurrentIndex + 1);
                }
                EditorGUI.EndDisabledGroup();
            }
        }

        private void DrawCard(Rect card, BuildSetupItem setup)
        {
            Color accent = ColorOf(setup);
            EditorGUI.DrawRect(card, BuildSetupItemGUI.CardColor);
            EditorGUI.DrawRect(new Rect(card.x, card.y, 4f, card.height), accent);

            float iconSize = card.height - 16f;
            DrawSprite(new Rect(card.x + 14f, card.y + 8f, iconSize, iconSize), setup != null ? setup.Icon : null);

            float textX = card.x + 14f + iconSize + 12f;
            float textWidth = Mathf.Max(0f, card.xMax - textX - 8f);
            string name = setup != null ? setup.SetupName : "(missing setup)";
            GUI.Label(new Rect(textX, card.y + 8f, textWidth, 24f), name, _titleStyle);

            //the versions, editable: written in the setup and in Unity (Player Settings) as soon as they are valid
            float extra = 0f;
            if (setup != null)
            {
                float after = DrawEditableValue(new Rect(textX, card.y + 32f, textWidth, 16f), "Version", VERSION_CONTROL, setup.BundleVersion,
                    ref _versionEdit, ref _versionErrorUntil, IsVersion, value => SetVersion(setup, value), "x.x.x expected (ex: 6.0.1)",
                    "Version of the game (Player Settings > Version, iOS build number): saved in this setup and in Unity as soon as it is valid. Empty: unchanged");
                GUI.Label(new Rect(after + 6f, card.y + 32f, Mathf.Max(0f, card.xMax - after - 14f), 16f),
                    "·   setup " + (_target.CurrentIndex + 1) + " / " + _target.BuildsSetups.Count, _subtitleStyle);
                if (ShowsAndroidCode)
                {
                    extra = 18f;
                    float codeRight = DrawEditableValue(new Rect(textX, card.y + 50f, textWidth, 16f), "Android version code", ANDROID_CODE_CONTROL, setup.BundleVersionCode.ToString(),
                        ref _androidCodeEdit, ref _androidCodeErrorUntil, IsAndroidCode, value => SetAndroidCode(setup, int.Parse(value)), "a number expected (ex: 171)",
                        "Bundle version code of Android (must grow for each build sent to Google Play): saved in this setup and in Unity as soon as it is valid. Empty: unchanged");
                    //already used by the last .aab: Google Play needs a higher one
                    if (LaunchInProd.AndroidCodeNeedsIncrease && _androidCodeEdit == null)
                    {
                        GUIContent increase = new GUIContent("already built → " + LaunchInProd.NextAndroidCode, "The last .aab built had the version code " + LaunchInProd.LastBuiltAndroidCode + ": Google Play refuses a code it already has. Click to set " + LaunchInProd.NextAndroidCode);
                        float width = EditorStyles.miniButton.CalcSize(increase).x;
                        Color before = GUI.backgroundColor;
                        GUI.backgroundColor = COLOR_DEV;
                        if (GUI.Button(new Rect(codeRight + 6f, card.y + 50f, width, 16f), increase, EditorStyles.miniButton))
                        {
                            LaunchInProd.IncreaseAndroidCode();
                        }
                        GUI.backgroundColor = before;
                    }
                }
            }

            //the platform of the editor, clearly: in orange when this setup is not made for it
            BuildSetupItemGUI.Platform platform = BuildSetupItemGUI.CurrentPlatform();
            bool isFine = BuildSetupItemGUI.IsPlatformOf(setup, platform);
            Texture platformIcon = BuildSetupItemGUI.PlatformIcon(platform.Target, platform.IsServer);
            float platformX = textX;
            if (platformIcon != null)
            {
                if (Event.current.type == EventType.Repaint)
                {
                    GUI.DrawTexture(new Rect(textX, card.y + 50f + extra, 16f, 16f), platformIcon, ScaleMode.ScaleToFit);
                }
                platformX += 20f;
            }
            Color text = _platformStyle.normal.textColor;
            _platformStyle.normal.textColor = isFine ? text : COLOR_DEV;
            GUI.Label(new Rect(platformX, card.y + 49f + extra, Mathf.Max(0f, card.xMax - platformX - 8f), 18f),
                new GUIContent(BuildSetupItemGUI.PlatformName(platform.Target, platform.IsServer) + (isFine ? string.Empty : "   ⚠ not a platform of this setup"),
                    "The platform the editor is on now"), _platformStyle);
            _platformStyle.normal.textColor = text;

            if (IsDev(setup) && card.width > 260f)
            {
                Rect badge = new Rect(card.xMax - 44f, card.y + 8f, 36f, 16f);
                EditorGUI.DrawRect(badge, accent);
                GUI.Label(badge, "DEV", _badgeStyle);
            }
        }

        #region editable versions of the card
        private const string VERSION_CONTROL = "MainBuildSetup.Version";
        private const string ANDROID_CODE_CONTROL = "MainBuildSetup.AndroidCode";
        private const double ERROR_SHOWN_FOR = 4d;
        //the text being typed (null: not being edited, the value is shown) and until when the error stays after a revert
        private string _versionEdit;
        private string _androidCodeEdit;
        private double _versionErrorUntil;
        private double _androidCodeErrorUntil;
        private GUIStyle _errorStyle;

        private static bool IsVersion(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d+\.\d+\.\d+$");
        private static bool IsAndroidCode(string text) => System.Text.RegularExpressions.Regex.IsMatch(text, @"^\d{1,9}$") && int.Parse(text) > 0;

        private static void SetVersion(BuildSetupItem setup, string version)
        {
            Undo.RecordObject(setup, "Version");
            setup.BundleVersion = version;
            EditorUtility.SetDirty(setup);
            PlayerSettings.bundleVersion = version;
            PlayerSettings.iOS.buildNumber = version;
        }

        public static void SetAndroidCode(BuildSetupItem setup, int code)
        {
            Undo.RecordObject(setup, "Android version code");
            setup.BundleVersionCode = code;
            EditorUtility.SetDirty(setup);
            PlayerSettings.Android.bundleVersionCode = code;
        }

        /// "label [field]": the typed text is applied each time it is valid. When the field is left (or Enter) with an
        /// invalid text, it goes back to the value and an error is shown for a few seconds. Empty: the value is kept.
        /// Returns the right of what was drawn
        private float DrawEditableValue(Rect line, string label, string control, string value, ref string edit, ref double errorUntil,
            Func<string, bool> isValid, Action<string> apply, string expected, string tooltip)
        {
            if (_errorStyle == null)
            {
                _errorStyle = new GUIStyle(_subtitleStyle) { normal = { textColor = new Color(1f, 0.35f, 0.3f) }, fontStyle = FontStyle.Bold };
            }
            double now = EditorApplication.timeSinceStartup;
            bool focused = GUI.GetNameOfFocusedControl() == control;
            bool enter = focused && Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            if (edit != null && (!focused || enter))
            {
                string typed = edit.Trim();
                if (typed.Length > 0 && !isValid(typed))
                {
                    errorUntil = now + ERROR_SHOWN_FOR;
                }
                edit = null;
                if (enter)
                {
                    GUI.FocusControl(null);
                    Event.current.Use();
                }
            }

            float labelWidth = _subtitleStyle.CalcSize(new GUIContent(label)).x + 2f;
            GUI.Label(new Rect(line.x, line.y, labelWidth, line.height), new GUIContent(label, tooltip), _subtitleStyle);
            Rect field = new Rect(line.x + labelWidth, line.y, 64f, line.height);
            GUI.Label(field, new GUIContent(string.Empty, tooltip));
            GUI.SetNextControlName(control);
            EditorGUI.BeginChangeCheck();
            string text = EditorGUI.TextField(field, edit ?? value, EditorStyles.miniTextField);
            if (EditorGUI.EndChangeCheck())
            {
                edit = text;
                string typed = text.Trim();
                if (typed.Length > 0 && isValid(typed) && typed != value)
                {
                    apply(typed);
                }
            }

            float right = field.xMax;
            bool invalid = edit != null && edit.Trim().Length > 0 && !isValid(edit.Trim());
            if (invalid || now < errorUntil)
            {
                string error = invalid ? expected : expected + ": reverted";
                float width = _errorStyle.CalcSize(new GUIContent(error)).x;
                GUI.Label(new Rect(right + 6f, line.y, width, line.height), error, _errorStyle);
                right += 6f + width;
                if (!invalid)
                {
                    Repaint();
                }
            }
            return right;
        }
        #endregion

        #region important settings of the project

        private static readonly Color COLOR_IMPORTANT = new Color(1f, 0.8f, 0.25f);
        private const float IMPORTANT_HEIGHT = 26f;
        private bool _editImportant;
        private GUIStyle _importantStyle;
        //one SerializedObject per asset holding an important setting, kept from one event to the next
        private readonly Dictionary<UnityEngine.Object, SerializedObject> _importantTargets = new Dictionary<UnityEngine.Object, SerializedObject>();

        private SerializedObject ImportantTarget(UnityEngine.Object target)
        {
            SerializedObject serialized;
            if (!_importantTargets.TryGetValue(target, out serialized) || serialized.targetObject == null)
            {
                serialized = new SerializedObject(target);
                _importantTargets[target] = serialized;
            }
            serialized.UpdateIfRequiredOrScript();
            return serialized;
        }

        /// <summary>
        /// Under the card of the current setup: the settings of the project chosen as important for a build
        /// (MainBuildSetup.ImportantSettings: any field of any asset), editable here. The gear chooses them.
        /// </summary>
        private void DrawImportantSettings()
        {
            SerializedProperty list = serializedObject.FindProperty("ImportantSettings");
            if (list == null)
            {
                return;
            }
            if (_importantStyle == null)
            {
                _importantStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            }
            //changing one of these settings is not a change of the build setup: nothing to apply at the end of the inspector
            bool changed = GUI.changed;
            GUIContent gear = new GUIContent(BuildSetupItemGUI.Icon("Settings"), "Choose the settings of the project shown here");
            bool hasGear = false;
            GUILayout.Space(3f);
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(i);
                UnityEngine.Object target = entry.FindPropertyRelative("Target").objectReferenceValue;
                string path = entry.FindPropertyRelative("Property").stringValue;
                if (target == null || string.IsNullOrEmpty(path))
                {
                    continue;
                }
                Rect row = GUILayoutUtility.GetRect(10f, IMPORTANT_HEIGHT, GUILayout.ExpandWidth(true));
                EditorGUI.DrawRect(row, BuildSetupItemGUI.CardColor);
                EditorGUI.DrawRect(new Rect(row.x, row.y, 4f, row.height), COLOR_IMPORTANT);

                SerializedObject serialized = ImportantTarget(target);
                SerializedProperty property = serialized.FindProperty(path);
                string label = entry.FindPropertyRelative("Label").stringValue;
                if (string.IsNullOrEmpty(label))
                {
                    label = property != null ? property.displayName : path;
                }
                float line = EditorGUIUtility.singleLineHeight;
                float y = row.y + (row.height - line) * 0.5f;
                float labelWidth = Mathf.Min(row.width * 0.4f, 160f);
                Rect labelRect = new Rect(row.x + 12f, y, labelWidth, line);
                if (GUI.Button(labelRect, new GUIContent(label, "In " + target.name + " (click: show it in the project)"), _importantStyle))
                {
                    EditorGUIUtility.PingObject(target);
                }
                float gearWidth = hasGear ? 0f : 24f;
                Rect value = new Rect(labelRect.xMax + 6f, y, Mathf.Max(0f, row.xMax - labelRect.xMax - 12f - gearWidth), line);
                if (property == null)
                {
                    EditorGUI.HelpBox(value, "no field \"" + path + "\" in " + target.name, MessageType.None);
                }
                else
                {
                    DrawValue(value, property);
                    if (serialized.hasModifiedProperties)
                    {
                        serialized.ApplyModifiedProperties();
                    }
                }
                if (!hasGear)
                {
                    hasGear = true;
                    _editImportant = GUI.Toggle(new Rect(row.xMax - 24f, y, 20f, line), _editImportant, gear, EditorStyles.iconButton);
                }
            }
            if (!hasGear)
            {
                //nothing chosen yet: only the gear, on a thin line
                Rect row = GUILayoutUtility.GetRect(10f, EditorGUIUtility.singleLineHeight, GUILayout.ExpandWidth(true));
                GUI.Label(new Rect(row.x + 4f, row.y, row.width - 30f, row.height), "No important setting of the project shown here", _hintStyle);
                _editImportant = GUI.Toggle(new Rect(row.xMax - 24f, row.y, 20f, row.height), _editImportant, gear, EditorStyles.iconButton);
            }
            if (_editImportant)
            {
                BuildSetupItemGUI.BoxLayout(() => DrawImportantSettingsChoice(list));
            }
            GUI.changed = changed;
        }

        /// <summary>
        /// The value of a field alone on one line. By hand for the simple types: a PropertyField also draws what is
        /// written above the field in its class ([Header], [Space]...), which has no place here.
        /// </summary>
        private static void DrawValue(Rect rect, SerializedProperty property)
        {
            EditorGUI.BeginChangeCheck();
            switch (property.propertyType)
            {
                case SerializedPropertyType.Enum:
                    int index = EditorGUI.Popup(rect, property.enumValueIndex, property.enumDisplayNames);
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.enumValueIndex = index;
                    }
                    break;
                case SerializedPropertyType.Boolean:
                    bool isOn = EditorGUI.Toggle(rect, property.boolValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.boolValue = isOn;
                    }
                    break;
                case SerializedPropertyType.Integer:
                    int number = EditorGUI.IntField(rect, property.intValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.intValue = number;
                    }
                    break;
                case SerializedPropertyType.Float:
                    float value = EditorGUI.FloatField(rect, property.floatValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.floatValue = value;
                    }
                    break;
                case SerializedPropertyType.String:
                    string text = EditorGUI.TextField(rect, property.stringValue);
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.stringValue = text;
                    }
                    break;
                default:
                    EditorGUI.EndChangeCheck();
                    EditorGUI.PropertyField(rect, property, GUIContent.none, false);
                    break;
            }
        }

        private const float PLATFORMS_HEIGHT = 30f;
        private GUIStyle _platformButtonStyle;
        private GUIStyle _platformCurrentStyle;

        /// short name of a platform on its button (a Linux dedicated server is the game server)
        private static string PlatformButtonName(BuildSetupItemGUI.Platform platform)
        {
            return BuildSetupItemGUI.PlatformName(platform.Target, platform.IsServer);
        }

        /// <summary>
        /// Under the important settings, one line, always: the platforms the current setup is made for, one button each.
        /// The one the editor is on is green. When the editor is on none of them, the line starts with an orange
        /// "Switch project to" button. A click on a platform switches the project to it, after a confirmation.
        /// </summary>
        private void DrawPlatforms()
        {
            BuildSetupItem setup = CurrentSetup();
            if (setup == null)
            {
                return;
            }
            if (_platformButtonStyle == null || _platformCurrentStyle == null)
            {
                _platformButtonStyle = new GUIStyle(EditorStyles.miniButton) { fontSize = 10, fixedHeight = 0f, clipping = TextClipping.Clip, imagePosition = ImagePosition.ImageLeft };
                _platformButtonStyle.padding = new RectOffset(3, 3, 0, 0);
                _platformCurrentStyle = new GUIStyle(_platformButtonStyle) { fontStyle = FontStyle.Bold };
            }
            List<BuildSetupItemGUI.Platform> platforms = BuildSetupItemGUI.PlatformsOf(setup);
            BuildSetupItemGUI.Platform current = BuildSetupItemGUI.CurrentPlatform();
            bool isCurrentFine = BuildSetupItemGUI.IsPlatformOf(setup, current);
            //a setup with no platform ticked is fine anywhere: only the platform of the editor is shown
            bool isAny = platforms.Count == 0;
            if (isAny)
            {
                platforms.Add(current);
            }

            //switching the platform is not a change of the setup
            bool changed = GUI.changed;
            GUILayout.Space(3f);
            Rect row = GUILayoutUtility.GetRect(10f, PLATFORMS_HEIGHT, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(row, BuildSetupItemGUI.CardColor);
            EditorGUI.DrawRect(new Rect(row.x, row.y, 4f, row.height), isCurrentFine ? COLOR_RELEASE : COLOR_DEV);

            float gap = 3f;
            Rect buttons = new Rect(row.x + 10f, row.y + 4f, row.width - 16f, row.height - 8f);
            Color background = GUI.backgroundColor;
            if (!isCurrentFine)
            {
                //first: the editor is on a platform this setup is not made for
                string currentName = BuildSetupItemGUI.PlatformName(current.Target, current.IsServer);
                GUIContent label = new GUIContent("Switch project to", "The editor is on " + currentName + ", which is not a platform of " + setup.SetupName);
                float switchWidth = Mathf.Min(_platformCurrentStyle.CalcSize(label).x + 12f, buttons.width * 0.5f);
                Rect first = new Rect(buttons.x, buttons.y, switchWidth, buttons.height);
                GUI.backgroundColor = Color.Lerp(Color.white, COLOR_DEV, 0.8f);
                if (GUI.Button(first, label, _platformCurrentStyle))
                {
                    if (platforms.Count == 1)
                    {
                        BuildSetupItemGUI.Platform only = platforms[0];
                        EditorApplication.delayCall += () => AskSwitch(only);
                    }
                    else
                    {
                        GenericMenu menu = new GenericMenu();
                        for (int i = 0; i < platforms.Count; i++)
                        {
                            BuildSetupItemGUI.Platform choice = platforms[i];
                            string choiceName = PlatformButtonName(choice);
                            if (BuildSetupItemGUI.IsInstalled(choice))
                            {
                                menu.AddItem(new GUIContent(choiceName), false, () => AskSwitch(choice));
                            }
                            else
                            {
                                menu.AddDisabledItem(new GUIContent(choiceName + " (module not installed)"));
                            }
                        }
                        menu.DropDown(first);
                    }
                }
                GUI.backgroundColor = background;
                buttons = new Rect(first.xMax + gap, buttons.y, Mathf.Max(0f, buttons.xMax - first.xMax - gap), buttons.height);
            }

            float width = (buttons.width - gap * (platforms.Count - 1)) / Mathf.Max(1, platforms.Count);
            Vector2 iconSize = EditorGUIUtility.GetIconSize();
            EditorGUIUtility.SetIconSize(new Vector2(14f, 14f));
            for (int i = 0; i < platforms.Count; i++)
            {
                BuildSetupItemGUI.Platform platform = platforms[i];
                bool isCurrent = BuildSetupItemGUI.IsSame(platform, current);
                string name = PlatformButtonName(platform);
                string tooltip = isCurrent
                    ? "The editor is on " + name + (isAny ? ". " + setup.SetupName + " has no platform ticked in its \"Identity\": any platform is fine" : string.Empty)
                    : (BuildSetupItemGUI.IsInstalled(platform) ? "Click: switch the project to " + name : name + ": module not installed in this editor");
                //what fits in the button: the icon and the name, else the name alone, else the icon alone
                Texture icon = BuildSetupItemGUI.PlatformIcon(platform.Target, platform.IsServer);
                GUIStyle style = isCurrent ? _platformCurrentStyle : _platformButtonStyle;
                GUIContent content = new GUIContent(name, icon, tooltip);
                if (style.CalcSize(content).x > width)
                {
                    content = new GUIContent(name, tooltip);
                    if (style.CalcSize(content).x > width && icon != null)
                    {
                        content = new GUIContent(icon, tooltip);
                    }
                }
                Rect rect = new Rect(buttons.x + i * (width + gap), buttons.y, width, buttons.height);
                if (isCurrent)
                {
                    GUI.backgroundColor = Color.Lerp(Color.white, COLOR_RELEASE, 0.8f);
                }
                if (GUI.Button(rect, content, style) && !isCurrent)
                {
                    BuildSetupItemGUI.Platform chosen = platform;
                    EditorApplication.delayCall += () => AskSwitch(chosen);
                }
                GUI.backgroundColor = background;
            }
            EditorGUIUtility.SetIconSize(iconSize);
            GUI.changed = changed;
        }

        private void AskSwitch(BuildSetupItemGUI.Platform platform)
        {
            AskSwitch(platform, string.Empty);
        }

        /// note: said first in the confirmation (why this switch may not be what is wanted)
        private void AskSwitch(BuildSetupItemGUI.Platform platform, string note)
        {
            string name = BuildSetupItemGUI.PlatformName(platform.Target, platform.IsServer);
            if (!BuildSetupItemGUI.IsInstalled(platform))
            {
                EditorUtility.DisplayDialog("Switch project", "The module of " + name + " is not installed in this editor (Unity Hub > Installs > Add modules).", "Ok");
                return;
            }
            if (!EditorUtility.DisplayDialog("Switch project", note + "Switch the project to " + name + " ?\nThe assets are imported again for this platform: it can take a while.", "Switch", "Cancel"))
            {
                return;
            }
            if (!BuildSetupItemGUI.SwitchTo(platform))
            {
                Debug.LogError("The project could not be switched to " + name + ".");
            }
            Repaint();
        }

        /// the choice of the important settings: for each one its asset, its field, its name here
        private void DrawImportantSettingsChoice(SerializedProperty list)
        {
            GUILayout.Label("Settings of the project shown above (any field of any asset)", _hintStyle);
            int removed = -1;
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty entry = list.GetArrayElementAtIndex(i);
                SerializedProperty target = entry.FindPropertyRelative("Target");
                SerializedProperty path = entry.FindPropertyRelative("Property");
                SerializedProperty label = entry.FindPropertyRelative("Label");
                using (new HorizontalScope())
                {
                    EditorGUILayout.PropertyField(target, GUIContent.none, GUILayout.MinWidth(60f));
                    if (target.objectReferenceValue != null)
                    {
                        List<string> names = new List<string>();
                        List<string> shown = new List<string>();
                        SerializedProperty field = ImportantTarget(target.objectReferenceValue).GetIterator();
                        if (field.NextVisible(true))
                        {
                            do
                            {
                                if (field.name != "m_Script")
                                {
                                    names.Add(field.propertyPath);
                                    shown.Add(field.displayName);
                                }
                            }
                            while (field.NextVisible(false));
                        }
                        int selected = names.IndexOf(path.stringValue);
                        int chosen = EditorGUILayout.Popup(selected, shown.ToArray(), GUILayout.MinWidth(60f));
                        if (chosen != selected && chosen >= 0)
                        {
                            path.stringValue = names[chosen];
                        }
                    }
                    else
                    {
                        GUILayout.Label("choose an asset", _hintStyle, GUILayout.MinWidth(60f));
                    }
                    label.stringValue = EditorGUILayout.TextField(label.stringValue, GUILayout.MinWidth(40f));
                    if (GUILayout.Button(new GUIContent("\u2212", "Not shown any more (the setting itself is not touched)"), EditorStyles.miniButton, GUILayout.Width(22f)))
                    {
                        removed = i;
                    }
                }
            }
            using (new HorizontalScope())
            {
                GUILayout.Label("asset  \u00b7  field  \u00b7  name shown (empty: the name of the field)", _hintStyle);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("+", "Shows one more setting"), EditorStyles.miniButton, GUILayout.Width(26f)))
                {
                    list.arraySize++;
                    SerializedProperty added = list.GetArrayElementAtIndex(list.arraySize - 1);
                    added.FindPropertyRelative("Target").objectReferenceValue = null;
                    added.FindPropertyRelative("Property").stringValue = string.Empty;
                    added.FindPropertyRelative("Label").stringValue = string.Empty;
                }
            }
            if (removed >= 0)
            {
                list.DeleteArrayElementAtIndex(removed);
            }
            if (serializedObject.hasModifiedProperties)
            {
                serializedObject.ApplyModifiedProperties();
            }
        }

        #endregion

        //the setup being dragged in the grid: where it was taken (-1: none), where it would land, where the mouse took it
        private int _dragFrom = -1;
        private int _dragHover = -1;
        private bool _isDragging;
        private Vector2 _dragStart;
        private Vector2 _dragOffset;
        private Vector2 _dragMouse;
        private const float DRAG_THRESHOLD = 6f;

        /// <summary>
        /// Every setup as a box: a click uses it (without going through the ones in between), a drag moves it in the list
        /// (the others make room while it is dragged), a right click opens its menu.
        /// </summary>
        private void DrawSetupsGrid()
        {
            int count = _target.BuildsSetups.Count;
            int columns = EditorGUIUtility.currentViewWidth > 640f ? 4 : 2;
            int rows = Mathf.CeilToInt(count / (float)columns);
            if (count > 0)
            {
                Rect area = GUILayoutUtility.GetRect(10f, rows * (GRID_CELL_HEIGHT + GRID_SPACING), GUILayout.ExpandWidth(true));
                HandleGrid(area, count, columns);
            }
            else
            {
                EditorGUILayout.HelpBox("No setup yet: add one below.", MessageType.Info);
            }
            DrawGridFooter();
            DrawSelectedSetup();
        }

        private static Rect CellAt(Rect area, int slot, int columns)
        {
            float width = (area.width - GRID_SPACING * (columns - 1)) / columns;
            return new Rect(area.x + (slot % columns) * (width + GRID_SPACING), area.y + (slot / columns) * (GRID_CELL_HEIGHT + GRID_SPACING), width, GRID_CELL_HEIGHT);
        }

        private void HandleGrid(Rect area, int count, int columns)
        {
            int controlId = GUIUtility.GetControlID(FocusType.Passive);
            Event current = Event.current;
            int hover = -1;
            for (int slot = 0; slot < count; slot++)
            {
                if (CellAt(area, slot, columns).Contains(current.mousePosition))
                {
                    hover = slot;
                    break;
                }
            }

            switch (current.GetTypeForControl(controlId))
            {
                case EventType.MouseDown:
                    if (hover < 0)
                    {
                        break;
                    }
                    if (current.button == 0)
                    {
                        GUIUtility.hotControl = controlId;
                        _dragFrom = hover;
                        _dragHover = hover;
                        _isDragging = false;
                        _dragStart = current.mousePosition;
                        _dragMouse = current.mousePosition;
                        _dragOffset = current.mousePosition - CellAt(area, hover, columns).position;
                        current.Use();
                    }
                    else if (current.button == 1)
                    {
                        ShowSetupMenu(hover);
                        current.Use();
                    }
                    break;

                case EventType.MouseDrag:
                    if (GUIUtility.hotControl != controlId)
                    {
                        break;
                    }
                    if (!_isDragging && (current.mousePosition - _dragStart).magnitude > DRAG_THRESHOLD)
                    {
                        _isDragging = true;
                    }
                    if (_isDragging && hover >= 0)
                    {
                        _dragHover = hover;
                    }
                    _dragMouse = current.mousePosition;
                    current.Use();
                    Repaint();
                    break;

                case EventType.MouseUp:
                    if (GUIUtility.hotControl != controlId)
                    {
                        break;
                    }
                    GUIUtility.hotControl = 0;
                    int from = _dragFrom;
                    int to = _dragHover;
                    bool wasDragging = _isDragging;
                    _dragFrom = -1;
                    _dragHover = -1;
                    _isDragging = false;
                    current.Use();
                    if (wasDragging)
                    {
                        if (to != from && from >= 0 && to >= 0)
                        {
                            MoveSetup(from, to);
                        }
                    }
                    else if (hover == from && from >= 0 && from != _target.CurrentIndex)
                    {
                        SelectIndex(from);
                        //the same as a field changed: the new current setup is applied at the end of the inspector
                        GUI.changed = true;
                    }
                    Repaint();
                    break;

                case EventType.Repaint:
                    DrawGrid(area, count, columns);
                    break;
            }
        }

        private void DrawGrid(Rect area, int count, int columns)
        {
            //while a setup is dragged, the others are shown where they would be if it was dropped now, with a hole for it
            List<int> order = new List<int>(count);
            for (int i = 0; i < count; i++)
            {
                order.Add(i);
            }
            bool isDragging = _isDragging && _dragFrom >= 0 && _dragFrom < count;
            if (isDragging)
            {
                order.RemoveAt(_dragFrom);
                order.Insert(Mathf.Clamp(_dragHover, 0, order.Count), -1);
            }
            for (int slot = 0; slot < order.Count; slot++)
            {
                Rect cell = CellAt(area, slot, columns);
                if (order[slot] < 0)
                {
                    DrawHole(cell, _target.BuildsSetups[_dragFrom]);
                }
                else
                {
                    DrawCell(cell, order[slot], !isDragging && GUIUtility.hotControl != 0 && order[slot] == _dragFrom);
                }
            }
            if (isDragging)
            {
                //the dragged setup, under the mouse, over the rest
                Rect cell = CellAt(area, 0, columns);
                Rect ghost = new Rect(_dragMouse - _dragOffset, cell.size);
                EditorGUI.DrawRect(new Rect(ghost.x + 2f, ghost.y + 3f, ghost.width, ghost.height), new Color(0f, 0f, 0f, 0.35f));
                Color before = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, 0.92f);
                DrawCell(ghost, _dragFrom, true);
                GUI.color = before;
            }
        }

        private void DrawCell(Rect cell, int index, bool isPressed)
        {
            BuildSetupItem setup = _target.BuildsSetups[index];
            bool isCurrent = index == _target.CurrentIndex;
            string name = setup != null ? setup.SetupName : "(missing setup)";

            Color background = GUI.backgroundColor;
            if (isCurrent)
            {
                GUI.backgroundColor = Color.Lerp(Color.white, ColorOf(setup), 0.8f);
            }
            (isCurrent ? _gridCurrentStyle : _gridStyle).Draw(cell, new GUIContent(name), false, isPressed, false, false);
            GUI.backgroundColor = background;

            DrawSprite(new Rect(cell.x + 6f, cell.y + 4f, cell.height - 8f, cell.height - 8f), setup != null ? setup.Icon : null);
            if (setup != null && setup.SceneToLoad != null)
            {
                //the number of scenes, then the icon of a scene
                GUI.Label(new Rect(cell.xMax - 58f, cell.y, 30f, cell.height), new GUIContent(setup.SceneToLoad.Count.ToString()), _sceneCountStyle);
                Texture sceneIcon = BuildSetupItemGUI.SceneIcon;
                if (sceneIcon != null)
                {
                    Color tint = GUI.color;
                    GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * 0.75f);
                    GUI.DrawTexture(new Rect(cell.xMax - 27f, cell.center.y - 6f, 12f, 12f), sceneIcon, ScaleMode.ScaleToFit);
                    GUI.color = tint;
                }
            }
            if (IsDev(setup))
            {
                EditorGUI.DrawRect(new Rect(cell.xMax - 10f, cell.center.y - 3f, 6f, 6f), COLOR_DEV);
            }
        }

        /// where the dragged setup would land: an empty frame of its color
        private void DrawHole(Rect cell, BuildSetupItem setup)
        {
            Color color = ColorOf(setup);
            EditorGUI.DrawRect(cell, new Color(color.r, color.g, color.b, 0.12f));
            Color line = new Color(color.r, color.g, color.b, 0.8f);
            EditorGUI.DrawRect(new Rect(cell.x, cell.y, cell.width, 1f), line);
            EditorGUI.DrawRect(new Rect(cell.x, cell.yMax - 1f, cell.width, 1f), line);
            EditorGUI.DrawRect(new Rect(cell.x, cell.y, 1f, cell.height), line);
            EditorGUI.DrawRect(new Rect(cell.xMax - 1f, cell.y, 1f, cell.height), line);
        }

        private void ShowSetupMenu(int index)
        {
            BuildSetupItem setup = _target.BuildsSetups[index];
            GenericMenu menu = new GenericMenu();
            if (index == _target.CurrentIndex)
            {
                menu.AddDisabledItem(new GUIContent("Use this setup"));
            }
            else
            {
                menu.AddItem(new GUIContent("Use this setup"), false, () => UseSetup(index));
            }
            if (setup != null)
            {
                menu.AddItem(new GUIContent("Show its asset in the project"), false, () => EditorGUIUtility.PingObject(setup));
            }
            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("Remove from the list"), false, () => RemoveSetup(index));
            menu.ShowAsContext();
        }

        /// from a menu (not inside the inspector): the setup is made current, and applied as a click on it does
        private void UseSetup(int index)
        {
            serializedObject.Update();
            SelectIndex(index);
            if (_index != _target.CurrentIndex)
            {
                ExtBuildSettings.OpenBuildSettings();
            }
            ApplyBuildSettings();
            _index = _target.CurrentIndex;
            Repaint();
        }

        /// under the grid: add an existing setup, create one, remove the current one
        private void DrawGridFooter()
        {
            using (new HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Click: use it  \u00b7  Drag: move it  \u00b7  Right click: more", "The number in each box is its number of scenes"), _hintStyle, GUILayout.MinWidth(20f));
                GUILayout.FlexibleSpace();

                //not a change of the setups already there: nothing to apply
                bool changed = GUI.changed;
                BuildSetupItem existing = (BuildSetupItem)EditorGUILayout.ObjectField(null, typeof(BuildSetupItem), false, GUILayout.Width(120f));
                Rect field = GUILayoutUtility.GetLastRect();
                if (Event.current.type == EventType.Repaint)
                {
                    //over the "None (Build Setup Item)" of the empty field
                    EditorGUI.DrawRect(new Rect(field.x + 2f, field.y + 2f, field.width - 22f, field.height - 4f), EditorGUIUtility.isProSkin ? new Color(0.165f, 0.165f, 0.165f) : new Color(0.94f, 0.94f, 0.94f));
                    GUI.Label(new Rect(field.x + 4f, field.y, field.width - 24f, field.height), "Add an existing\u2026", _hintStyle);
                }
                if (existing != null)
                {
                    AddSetup(existing);
                }
                if (GUILayout.Button(new GUIContent("+", "Creates a new setup (a new asset next to this one) and adds it to the list"), EditorStyles.miniButtonLeft, GUILayout.Width(26f)))
                {
                    CreateSetup();
                }
                EditorGUI.BeginDisabledGroup(_target.BuildsSetups.Count == 0);
                if (GUILayout.Button(new GUIContent("\u2212", "Removes the current setup from the list (its asset is kept)"), EditorStyles.miniButtonRight, GUILayout.Width(26f)))
                {
                    int index = _target.CurrentIndex;
                    EditorApplication.delayCall += () => RemoveSetup(index);
                }
                EditorGUI.EndDisabledGroup();
                GUI.changed = changed;
            }
        }

        //the content of the current setup, under the grid, can be folded (kept in the preferences of the editor)
        private const string KEY_SELECTED_OPEN = "UnityEssentials.BuildSetup.Fold.Main.Selected";
        private GUIStyle _selectedFoldStyle;

        /// <summary>
        /// Under the grid: the content of the current setup (the same as its own inspector).
        /// </summary>
        private void DrawSelectedSetup()
        {
            if (_target.BuildsSetups.Count == 0 || _target.CurrentIndex < 0 || _target.CurrentIndex >= _target.BuildsSetups.Count)
            {
                return;
            }
            BuildSetupItem setup = _target.BuildsSetups[_target.CurrentIndex];
            if (setup == null)
            {
                EditorGUILayout.HelpBox("The current setup of the list is empty (its asset was deleted ?). Remove it, or use another one.", MessageType.Warning);
                return;
            }
            GUILayout.Space(4f);
            Rect line = GUILayoutUtility.GetRect(10f, 1f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(line, new Color(0.5f, 0.5f, 0.5f, 0.35f));
            //folding the content of the setup is not a change of the setup
            bool changed = GUI.changed;
            bool isOpen = EditorPrefs.GetBool(KEY_SELECTED_OPEN, true);
            if (_selectedFoldStyle == null)
            {
                _selectedFoldStyle = new GUIStyle(EditorStyles.foldout) { fontStyle = FontStyle.Bold };
            }
            using (new HorizontalScope())
            {
                //the arrow of a foldout is drawn on the left of its rect: room for it inside the box
                GUILayout.Space(12f);
                Rect title = GUILayoutUtility.GetRect(60f, EditorGUIUtility.singleLineHeight + 2f, GUILayout.ExpandWidth(true));
                bool wanted = EditorGUI.Foldout(title, isOpen, new GUIContent(setup.SetupName, "The content of the current setup"), true, _selectedFoldStyle);
                if (wanted != isOpen)
                {
                    EditorPrefs.SetBool(KEY_SELECTED_OPEN, wanted);
                }
                if (GUILayout.Button(new GUIContent("Show asset", "Shows the asset of this setup in the project"), EditorStyles.miniButton, GUILayout.Width(76f)))
                {
                    EditorGUIUtility.PingObject(setup);
                }
            }
            GUI.changed = changed;
            if (!isOpen)
            {
                return;
            }
            SerializedObject serialized = BuildSetupItemDrawer.SerializedOf(setup);
            float height = BuildSetupItemGUI.Layout(new Rect(0f, 0f, EditorGUIUtility.currentViewWidth, 0f), serialized, false);
            Rect rect = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            BuildSetupItemGUI.Layout(rect, serialized, true);
            serialized.ApplyModifiedProperties();
        }

        #region the list of the setups (add, remove, move)

        /// the current setup stays the same asset when the list changes around it (no other setup gets applied)
        private void KeepCurrent(BuildSetupItem current)
        {
            serializedObject.Update();
            int index = current != null ? _target.BuildsSetups.IndexOf(current) : -1;
            if (index < 0)
            {
                index = Mathf.Clamp(_target.CurrentIndex, 0, Mathf.Max(0, _target.BuildsSetups.Count - 1));
            }
            serializedObject.FindProperty(nameof(_target.CurrentIndex)).intValue = index;
            serializedObject.ApplyModifiedProperties();
            _index = _target.CurrentIndex;
        }

        private BuildSetupItem CurrentSetup()
        {
            return (_target.CurrentIndex >= 0 && _target.CurrentIndex < _target.BuildsSetups.Count) ? _target.BuildsSetups[_target.CurrentIndex] : null;
        }

        private void MoveSetup(int from, int to)
        {
            BuildSetupItem current = CurrentSetup();
            serializedObject.Update();
            serializedObject.FindProperty(nameof(_target.BuildsSetups)).MoveArrayElement(from, to);
            serializedObject.ApplyModifiedProperties();
            KeepCurrent(current);
        }

        private void AddSetup(BuildSetupItem setup)
        {
            if (setup == null)
            {
                return;
            }
            if (_target.BuildsSetups.Contains(setup))
            {
                Debug.Log(setup.SetupName + " is already in the list of the setups.");
                EditorGUIUtility.PingObject(setup);
                return;
            }
            BuildSetupItem current = CurrentSetup();
            serializedObject.Update();
            SerializedProperty list = serializedObject.FindProperty(nameof(_target.BuildsSetups));
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = setup;
            serializedObject.ApplyModifiedProperties();
            KeepCurrent(current);
        }

        /// a new setup: an asset next to the MainBuildSetup, made from the project as it is, added at the end of the list
        private void CreateSetup(string setupName = "NEW_SETUP")
        {
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(_target));
            if (string.IsNullOrEmpty(folder))
            {
                folder = "Assets";
            }
            BuildSetupItem setup = CreateSetupAsset(folder.Replace('\\', '/'), setupName);
            AssetDatabase.SaveAssets();
            AddSetup(setup);
            EditorGUIUtility.PingObject(setup);
        }

        /// out of the list only: the asset of the setup is kept
        private void RemoveSetup(int index)
        {
            if (index < 0 || index >= _target.BuildsSetups.Count)
            {
                return;
            }
            BuildSetupItem removed = _target.BuildsSetups[index];
            BuildSetupItem current = CurrentSetup();
            bool isCurrent = index == _target.CurrentIndex;
            string name = removed != null ? removed.SetupName : "(missing setup)";
            string message = "Remove " + name + " from the list of the setups ?\nIts asset is kept in the project."
                + (isCurrent && _target.BuildsSetups.Count > 1 ? "\n\nIt is the current setup: another one becomes the current one, and its build settings are applied." : string.Empty);
            if (!EditorUtility.DisplayDialog("Remove a setup", message, "Remove", "Cancel"))
            {
                return;
            }
            serializedObject.Update();
            SerializedProperty list = serializedObject.FindProperty(nameof(_target.BuildsSetups));
            //deleting an element that holds an asset only empties it the first time
            if (list.GetArrayElementAtIndex(index).objectReferenceValue != null)
            {
                list.GetArrayElementAtIndex(index).objectReferenceValue = null;
            }
            list.DeleteArrayElementAtIndex(index);
            serializedObject.ApplyModifiedProperties();
            KeepCurrent(isCurrent ? null : current);
            if (isCurrent && _target.BuildsSetups.Count > 0)
            {
                ExtBuildSettings.OpenBuildSettings();
                ApplyBuildSettings();
            }
            Repaint();
        }

        #endregion

        private void DrawActions()
        {
            //no "Apply build settings": the current setup is applied by itself (see AutoApplyBuildSettings)
            if (GUILayout.Button("Open Build Profiles", GUILayout.Height(22f)))
            {
                OpenBuildSettings();
            }
            GUILayout.Space(4f);
            LaunchInProd.Draw(serializedObject);

            _showTools = LaunchInProd.IndentedFoldout(_showTools, new GUIContent("Tools", "Rarely needed: run the pre-build / post-build of the setup by hand, add the open scenes to it"));
            if (_showTools)
            {
                using (new HorizontalScope())
                {
                    if (GUILayout.Button("Exec pre-build", GUILayout.Height(22f)))
                    {
                        AdditionalActionOnBuild.ManualOnPreprocessBuild();
                    }
                    if (GUILayout.Button("Exec post-build", GUILayout.Height(22f)))
                    {
                        AdditionalActionOnBuild.ManualOnPostprocessBuild();
                    }
                }
                if (GUILayout.Button(new GUIContent("Add open scenes", "Adds the scenes open in the editor to the current setup"), GUILayout.Height(22f)))
                {
                    AddOpenSceneTo(_target.CurrentIndex);
                }
            }
        }

        private static bool _showTools;

        private static readonly Color COLOR_REMINDER = new Color(1f, 0.38f, 0.33f);

        /// <summary>
        /// What must not be forgotten before a build, at the top, and only when there is something to say.
        /// </summary>
        private void DrawReminders()
        {
#if PLATFORM_ANDROID || UNITY_ANDROID
            //an Android build can not be signed without them, and Unity forgets them at each start of the editor:
            //taken from the .env, else typed here once (then saved in the .env)
            if (AndroidKeystorePassword.IsMissingAfterEnv())
            {
                DrawReminder("Android: the password of the keystore is not filled, and not in the .env. Type it once: it is saved in the .env (out of git) and filled by itself next times.",
                    AndroidKeystorePassword.DrawPasswordFields);
            }
#endif
            //Windows / macOS with Epic: Publish needs the BuildPatchTool client, typed here once (then saved in the .env)
            if (EpicUpload.IsSecretMissing())
            {
                DrawReminder("Epic: the client id / secret of BuildPatchTool is not in the .env. Type it once: it is saved in the .env (out of git).",
                    EpicUpload.DrawSecretFields);
            }
            //Windows / macOS with Steam: the password of the Steam account, typed here once (then saved in the .env), given
            //to SteamCMD by the upload script
            if (SteamUpload.IsPasswordMissing())
            {
                DrawReminder("Steam: the password of the account " + _target.Stores.SteamAccount + " is not in the .env. Type it once: it is saved in the .env (keep it out of git) and given to SteamCMD by the upload.",
                    SteamUpload.DrawPasswordField);
            }
        }

        /// a red reminder: its text, then what it asks (drawn under the text, optional)
        private void DrawReminder(string text, Action content = null)
        {
            GUILayout.Space(3f);
            Rect box = EditorGUILayout.BeginVertical();
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(box, BuildSetupItemGUI.CardColor);
                EditorGUI.DrawRect(new Rect(box.x, box.y, 4f, box.height), COLOR_REMINDER);
            }
            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(10f);
                Texture icon = BuildSetupItemGUI.Icon("console.erroricon.sml");
                if (icon != null)
                {
                    GUILayout.Label(icon, GUILayout.Width(16f), GUILayout.Height(16f));
                }
                GUILayout.Label(new GUIContent(text, text), EditorStyles.wordWrappedMiniLabel);
            }
            if (content != null)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(30f);
                    using (new EditorGUILayout.VerticalScope())
                    {
                        content();
                    }
                    GUILayout.Space(6f);
                }
            }
            GUILayout.Space(4f);
            EditorGUILayout.EndVertical();
        }

        #endregion

        /// <summary>
        /// No setup yet (a new MainBuildSetup): what a setup is, and a button for the first one. Nothing else is drawn
        /// (and nothing is applied to the project) until there is one.
        /// </summary>
        private void DrawFirstSetupHelp()
        {
            GUILayout.Space(4f);
            EditorGUILayout.HelpBox("No build setup yet.\n\nA setup is one kind of build of the project (the game, a dev build, a server, a tool...): "
                + "its scenes, icon, version, and what to do around the build. The one in use is applied to the Player Settings and the Build Profiles.\n\n"
                + "The first one is made from the project as it is now: version, Android version code, screen size and the scenes ticked in the Build Profiles. "
                + "So nothing changes until you edit it.", MessageType.Info);
            if (GUILayout.Button(new GUIContent("Create the first setup", "Creates GAME.asset next to this asset, from the project as it is, and makes it the current setup"), GUILayout.Height(28f)))
            {
                CreateSetup("GAME");
                KeepCurrent(null);
                AutoApplyBuildSettings.ApplySoon(true);
                GUIUtility.ExitGUI();
            }
            GUILayout.Space(4f);
            EditorGUILayout.LabelField("Or add a setup asset you already have:", EditorStyles.miniLabel);
            BuildSetupItem existing = (BuildSetupItem)EditorGUILayout.ObjectField(null, typeof(BuildSetupItem), false);
            if (existing != null)
            {
                AddSetup(existing);
                KeepCurrent(null);
                AutoApplyBuildSettings.ApplySoon(true);
            }
        }

        /// a setup with no scene: the Build Settings scenes are kept as they are (an empty list would untick them all)
        private void DrawNoSceneWarning(BuildSetupItem setup)
        {
            if (setup == null || (setup.SceneToLoad != null && setup.SceneToLoad.Count > 0))
            {
                return;
            }
            EditorGUILayout.HelpBox(setup.SetupName + " has no scene: the scenes ticked in the Build Profiles are kept as they are. Add its scenes below (Scenes), or with Tools > Add open scenes.", MessageType.Warning);
        }

        public override void OnInspectorGUI()
        {
            BeginInspector();
            InitStyles();

            if (_target.BuildsSetups.Count == 0)
            {
                DrawFirstSetupHelp();
                return;
            }

            EditorGUI.BeginChangeCheck();

            if (_target.CurrentIndex >= 0 && _target.CurrentIndex < _target.BuildsSetups.Count)
            {
                GUILayout.Space(4f);
                DrawCurrentSetup();
                DrawNoSceneWarning(_target.Current);
            }
            DrawReminders();
            DrawImportantSettings();
            DrawPlatforms();
            //WebGL: Build / Play / Publish of the current setup are in Actions > Launch in Prod (the inspector of a single
            //setup keeps its own row, LaunchInProd.DrawWebSetupRow)
            if (BuildSetupItemGUI.CategoryLayout("All Setups", BuildSetupItemGUI.Icon("BuildSettings.Standalone.Small"), "Main.Setups"))
            {
                BuildSetupItemGUI.BoxLayout(DrawSetupsGrid);
            }
            if (BuildSetupItemGUI.CategoryLayout("Actions", BuildSetupItemGUI.Icon("PlayButton"), "Main.Actions"))
            {
                BuildSetupItemGUI.BoxLayout(DrawActions);
            }

            if (EditorGUI.EndChangeCheck())
            {
                if (serializedObject.FindProperty(nameof(_target.CurrentIndex)).intValue < 0)
                {
                    serializedObject.FindProperty(nameof(_target.CurrentIndex)).intValue = 0;
                }
                else if (serializedObject.FindProperty(nameof(_target.CurrentIndex)).intValue >= _target.BuildsSetups.Count && _target.BuildsSetups.Count != 0)
                {
                    serializedObject.FindProperty(nameof(_target.CurrentIndex)).intValue = _target.BuildsSetups.Count - 1;
                }
                
                this.ApplyModification();
                if (_index != _target.CurrentIndex)
                {
                    //another setup: applied at once
                    ExtBuildSettings.OpenBuildSettings();
                    ApplyBuildSettings();
                }
                else
                {
                    //an edit: applied once the typing stops, and only when the setup really changed
                    AutoApplyBuildSettings.ApplySoon();
                }
            }
            _index = _target.CurrentIndex;
        }

        private void ApplyBuildSettings()
        {
            if (_target.CurrentIndex < 0 || _target.CurrentIndex >= _target.BuildsSetups.Count)
            {
                return;
            }
            BuildSetupItem setup = _target.BuildsSetups[_target.CurrentIndex];
            if (setup == null)
            {
                return;
            }
            AdditionalActionOnBuild.ApplyBuildSettings(setup, null);
        }

        private void AddOpenSceneTo(int index)
        {
            if (_target.BuildsSetups.Count == 0 || index < 0 || index >= _target.BuildsSetups.Count)
            {
                return;
            }
            List<Scene> currentActiveScene = GetAllActivesScene();
            bool added = false;
            for (int i = 0; i < currentActiveScene.Count; i++)
            {
                if (!_target.BuildsSetups[index].ContainScene(currentActiveScene[i]))
                {
                    _target.BuildsSetups[index].SceneToLoad.Add(new SceneReference() { ScenePath = currentActiveScene[i].path });
                    Debug.Log("Add " + currentActiveScene[i].name + " to " + _target.BuildsSetups[index].SetupName);
                    added = true;
                }
            }
            if (!added)
            {
                Debug.Log("Nothing to add.");
            }
            else
            {
                EditorUtility.SetDirty(_target);
            }
        }

        private static List<Scene> GetAllActivesScene()
        {
            List<Scene> scenes = new List<Scene>();
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                scenes.Add(SceneManager.GetSceneAt(i));
            }
            return (scenes);
        }

        private void OpenBuildSettings()
        {
            ExtBuildSettings.OpenBuildSettings();
        }
    }
}
