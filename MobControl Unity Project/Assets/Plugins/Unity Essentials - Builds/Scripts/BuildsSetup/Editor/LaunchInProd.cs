using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEssentials.BuildSetup.PropertyAttribute.file;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Box "Launch in Prod" under the Actions of the build tool (MainBuildSetupEditor): the steps to send the build of the
    /// platform the editor is on to its store, as buttons "Step 1, Step 2…". Nothing is published by these steps: the
    /// release is published by hand in each store.
    /// - iOS: pod install, open Xcode, archive then open the archive in the Organizer (Distribute App), App Store Connect
    /// - Windows / macOS: Epic (BuildPatchTool setup, publish the Windows and the macOS build with EpicUpload, from any
    ///   platform, each from its folder, Epic Dev Portal) or Steam (SteamCMD setup, upload of the Windows and macOS builds
    ///   with SteamUpload, Steamworks builds page)
    /// - Android: Google Play Console
    /// - WebGL: build in the prod / dev folder, Play (local server, dev or prod url), Deploy to the web host
    ///   (LaunchInProd.Web.cs); a playable ad setup (Playable ticked): the Unity Playworks window and Play in Chrome
    ///   (LaunchInProd.Playable.cs)
    /// The links of the stores are the same for every project (below); the ids they need are in MainBuildSetup.Stores,
    /// filled once per project in the box > Settings.
    /// </summary>
    public static partial class LaunchInProd
    {
        private static GUIStyle s_titleStyle;
        private static GUIStyle s_stepStyle;
        private static bool s_showSettings;

        private static string ProjectDirectory => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static MainBuildSetup.StoresSettings Stores => MainBuildSetup.Instance.Stores;

        /// a path of the settings (relative to the project, or absolute) made absolute
        public static string FromProject(string path)
        {
            return Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(ProjectDirectory, path));
        }

        /// a link of the settings with its {Name} replaced by the field Name of the settings, or null when one is empty
        private static string Link(string template)
        {
            if (string.IsNullOrEmpty(template))
            {
                return null;
            }
            string link = Fill(template, out bool missing);
            return missing ? null : link;
        }

        /// the template with the {Name} that are filled replaced by their value (the empty ones stay as {Name})
        private static string Fill(string template, out bool missing)
        {
            bool anyMissing = false;
            string link = System.Text.RegularExpressions.Regex.Replace(template ?? string.Empty, @"\{(\w+)\}", match =>
            {
                System.Reflection.FieldInfo field = typeof(MainBuildSetup.StoresSettings).GetField(match.Groups[1].Value);
                string value = field?.GetValue(Stores) as string;
                if (string.IsNullOrEmpty(value))
                {
                    anyMissing = true;
                    return match.Value;
                }
                return value;
            });
            missing = anyMissing;
            return link;
        }

        public static string AppStoreConnectUrl => Link(Stores.AppStoreConnectUrl);
        public static string PlayAppListUrl => Link(Stores.PlayAppListUrl);
        public static string PlayDashboardUrl => Link(Stores.PlayDashboardUrl);
        public static string PlayProductionUrl => Link(Stores.PlayProductionUrl);
        public static string EpicPortalUrl => Link(Stores.EpicPortalUrl);
        public static string SteamBuildsUrl => Link(Stores.SteamBuildsUrl);

        public static void Draw(SerializedObject mainBuildSetup)
        {
            if (s_titleStyle == null)
            {
                s_titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
                s_stepStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleLeft };
            }
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            GUILayout.Label("Launch in Prod  ·  " + (target == BuildTarget.WebGL && IsPlayableSetup ? "Playable (WebGL, Unity Playworks)" : target.ToString()), s_titleStyle);
            if (!CanBuildOnThisComputer(target))
            {
                EditorGUILayout.HelpBox(target + " builds need a Mac (Xcode, signing): not possible from this computer.", MessageType.Warning);
                //a macOS build made on a Mac (ex: received on Discord) can still be sent to Epic from here
                if (IsDesktop(target))
                {
                    DrawStore(mainBuildSetup);
                }
                DrawSettings(mainBuildSetup);
                return;
            }
            DrawAddLogs(target);
            DrawSwitchToOtherPlatforms();
            switch (target)
            {
                case BuildTarget.iOS:
                    DrawIOS();
                    break;
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                case BuildTarget.StandaloneOSX:
                    DrawDesktop(target, mainBuildSetup);
                    break;
                case BuildTarget.Android:
                    DrawAndroid();
                    break;
                case BuildTarget.WebGL:
                    if (IsPlayableSetup)
                    {
                        DrawPlayable();
                    }
                    else
                    {
                        DrawWeb();
                    }
                    break;
                default:
                    GUILayout.Label("No store for this platform.", EditorStyles.miniLabel);
                    break;
            }
            if (target != BuildTarget.WebGL)
            {
                GUILayout.Label("Nothing is published here: publish every store at once when all are ready.", EditorStyles.wordWrappedMiniLabel);
            }
            DrawSettings(mainBuildSetup);
            if (ServerFiles.IsShown(MainBuildSetup.Instance.Current))
            {
                ServerFiles.Draw(mainBuildSetup);
            }
        }

        /// iOS and macOS builds are made on a Mac only
        public static bool CanBuildOnThisComputer(BuildTarget target)
        {
            return Application.platform == RuntimePlatform.OSXEditor || (target != BuildTarget.iOS && target != BuildTarget.StandaloneOSX);
        }

        /// Add logs = Development Build of Build Profiles (read by Build). Orange note when it is on in prod: such a
        /// build is slower, has the "Development Build" watermark and must not be sent to a store
        private static void DrawAddLogs(BuildTarget target)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool development = EditorUserBuildSettings.development;
                bool logs = GUILayout.Toggle(development, new GUIContent("Add logs", "Ticks Development Build (Build Profiles): the logs and the stack traces are kept in the build. Slower, with a 'Development Build' watermark: not for the stores"), GUILayout.ExpandWidth(false));
                if (logs != development)
                {
                    EditorUserBuildSettings.development = logs;
                }
                if (logs && !UseDev(target))
                {
                    GUILayout.Label(new GUIContent("Development Build: not for the store", "Untick Add logs before the build sent to the store"), new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = BuildSetupItemGUI.COLOR_DEV } }, GUILayout.Height(18f));
                }
            }
        }

        /// a foldout shifted right by the width of its arrow (Settings, Tools)
        public static bool IndentedFoldout(bool open, GUIContent content)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(14f);
                return EditorGUILayout.Foldout(open, content, true);
            }
        }

        /// the links and ids of the stores of the project, set once
        private static void DrawSettings(SerializedObject mainBuildSetup)
        {
            s_showSettings = IndentedFoldout(s_showSettings, new GUIContent("Settings (ids of the project in the stores)", "Saved in the MainBuildSetup asset: fill the \"To fill\" ids once per project (their tooltips say where to find them). The links of the stores are made from them. The secrets stay in the .env of the project"));
            if (!s_showSettings)
            {
                return;
            }
            mainBuildSetup.Update();
            SerializedProperty stores = mainBuildSetup.FindProperty(nameof(MainBuildSetup.Stores));
            using (new EditorGUI.IndentLevelScope())
            {
                SerializedProperty property = stores.Copy();
                SerializedProperty end = stores.GetEndProperty();
                bool enterChildren = true;
                while (property.NextVisible(enterChildren) && !SerializedProperty.EqualContents(property, end))
                {
                    DrawSetting(property);
                    enterChildren = false;
                }
            }
            mainBuildSetup.ApplyModifiedProperties();
        }

        //the link being edited (its property path, null: none). The links are greyed and show the ids filled in
        //until a click on one of them; a click elsewhere (or the focus leaving it) greys it again
        private static string s_editedLink;
        private static bool s_editedLinkFocused;
        private const string EDITED_LINK_CONTROL = "LaunchInProd.EditedLink";

        private static void DrawSetting(SerializedProperty property)
        {
            //the folders of the Epic builds are edited in their Epic row
            if (property.type == nameof(ExternalFolderReference))
            {
                return;
            }
            bool isLink = property.propertyType == SerializedPropertyType.String && property.name.EndsWith("Url");
            if (!isLink)
            {
                EditorGUILayout.PropertyField(property, true);
                return;
            }
            Rect rect = EditorGUILayout.GetControlRect(true, EditorGUI.GetPropertyHeight(property, true));
            //the header of the category (on the first link) is drawn in the rect, above the field
            Rect field = new Rect(rect.x, rect.yMax - EditorGUIUtility.singleLineHeight, rect.width, EditorGUIUtility.singleLineHeight);
            DrawHeader(property, new Rect(rect.x, rect.y, rect.width, rect.height - field.height));
            bool clicked = Event.current.type == EventType.MouseDown && field.Contains(Event.current.mousePosition);

            if (s_editedLink == property.propertyPath)
            {
                if (Event.current.type == EventType.MouseDown && !clicked)
                {
                    StopEditingLink();
                }
                else
                {
                    //a text field, not a PropertyField: that one would draw the [Header] again inside the field
                    GUI.SetNextControlName(EDITED_LINK_CONTROL);
                    EditorGUI.BeginChangeCheck();
                    string edited = EditorGUI.TextField(field, new GUIContent(property.displayName, "Template: " + property.stringValue + "\n{Name} is the setting Name (shown with its value when filled). Click elsewhere to end"), Fill(property.stringValue, out _));
                    if (EditorGUI.EndChangeCheck())
                    {
                        property.stringValue = Unfill(edited, property.stringValue);
                    }
                    bool focused = GUI.GetNameOfFocusedControl() == EDITED_LINK_CONTROL;
                    if (!s_editedLinkFocused)
                    {
                        EditorGUI.FocusTextInControl(EDITED_LINK_CONTROL);
                        s_editedLinkFocused = focused;
                    }
                    else if (!focused && Event.current.type == EventType.Repaint)
                    {
                        StopEditingLink();
                    }
                    return;
                }
            }
            if (clicked)
            {
                s_editedLink = property.propertyPath;
                s_editedLinkFocused = false;
                Event.current.Use();
                return;
            }
            string shown = Fill(property.stringValue, out bool missing);
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUI.TextField(field, new GUIContent(property.displayName,
                    (missing ? "Some ids are not filled yet ({Name} left).\n" : "") + "Template: " + property.stringValue + "\nSame for every project. Click to edit"), shown);
            }
            EditorGUIUtility.AddCursorRect(field, MouseCursor.Text);
        }

        private static void StopEditingLink()
        {
            s_editedLink = null;
            s_editedLinkFocused = false;
            GUI.FocusControl(null);
            if (EditorWindow.focusedWindow != null)
            {
                EditorWindow.focusedWindow.Repaint();
            }
        }

        /// the edited link back to a template: each filled id of the template becomes {Name} again, so the link follows
        /// when the id changes. Ids with the same value (ex: 2 slugs "game") are given back in the order of the template
        private static string Unfill(string link, string template)
        {
            //the {Name} of the template, in order, with their value when filled
            List<(string name, string value)> ids = new List<(string, string)>();
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(template ?? string.Empty, @"\{(\w+)\}"))
            {
                System.Reflection.FieldInfo field = typeof(MainBuildSetup.StoresSettings).GetField(match.Groups[1].Value);
                string value = field?.GetValue(Stores) as string;
                if (!string.IsNullOrEmpty(value))
                {
                    ids.Add((match.Groups[1].Value, value));
                }
            }
            //the longest values first, so a value inside another one is not replaced in it
            foreach (IGrouping<string, (string name, string value)> sameValue in ids.GroupBy(i => i.value).OrderByDescending(g => g.Key.Length))
            {
                List<string> names = sameValue.Select(i => i.name).Distinct().ToList();
                int found = System.Text.RegularExpressions.Regex.Matches(link, System.Text.RegularExpressions.Regex.Escape(sameValue.Key)).Count;
                if (names.Count == 1)
                {
                    link = link.Replace(sameValue.Key, "{" + names[0] + "}");
                }
                else if (found == names.Count)
                {
                    int index = 0;
                    link = System.Text.RegularExpressions.Regex.Replace(link, System.Text.RegularExpressions.Regex.Escape(sameValue.Key), _ => "{" + names[index++] + "}");
                }
            }
            return link;
        }

        /// the [Header] of a field, drawn as Unity draws it (the field itself is drawn by hand)
        private static void DrawHeader(SerializedProperty property, Rect rect)
        {
            if (rect.height <= 0f)
            {
                return;
            }
            System.Reflection.FieldInfo info = typeof(MainBuildSetup.StoresSettings).GetField(property.name);
            HeaderAttribute header = info == null ? null : (HeaderAttribute)Attribute.GetCustomAttribute(info, typeof(HeaderAttribute));
            if (header != null)
            {
                rect.yMin += EditorGUIUtility.singleLineHeight * 0.5f;
                EditorGUI.LabelField(rect, header.header, EditorStyles.boldLabel);
            }
        }

        /// one numbered step: its label, then its button. Returns true when the button is clicked
        private static bool Step(int number, string button, string tooltip, bool enabled = true, bool done = false, bool primary = false)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Step " + number, s_stepStyle, GUILayout.Width(46f), GUILayout.Height(primary ? PRIMARY_HEIGHT : 22f));
                using (new EditorGUI.DisabledScope(!enabled))
                {
                    return StepButton(button, tooltip, done, primary);
                }
            }
        }

        private static GUIStyle s_primaryStyle;
        //height of the big Build button (and of the label of its row)
        private const float PRIMARY_HEIGHT = 44f;

        private static readonly Color DONE_COLOR = new Color(0.45f, 0.9f, 0.45f);

        /// a button of a step: green with a check mark once the step is done
        /// primary: the big blue button of the tool (Build), as the old "Apply build settings"
        private static bool StepButton(string text, string tooltip, bool done, bool primary = false)
        {
            Color before = GUI.backgroundColor;
            if (done)
            {
                GUI.backgroundColor = DONE_COLOR;
            }
            else if (primary)
            {
                GUI.backgroundColor = Color.Lerp(Color.white, MainBuildSetupEditor.COLOR_ACTION, 0.75f);
            }
            if (s_primaryStyle == null)
            {
                s_primaryStyle = new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
            }
            GUIContent content = new GUIContent(done ? "✓ " + text : text, done ? tooltip + "\n\nDone" : tooltip);
            bool clicked = primary
                ? GUILayout.Button(content, s_primaryStyle, GUILayout.Height(PRIMARY_HEIGHT))
                : GUILayout.Button(content, GUILayout.Height(22f));
            GUI.backgroundColor = before;
            return clicked;
        }

        #region done steps
        //when each step was done last (EditorPrefs, per project and per platform; iOS: per prod / dev folder).
        //A step after Build is done when it was done after the last build: a new build makes them to do again
        public const string STEP_BUILD = "Build";

        private static string StepsContext(BuildTarget target, bool dev)
        {
            bool hasDev = target == BuildTarget.iOS || target == BuildTarget.Android || IsDesktop(target) || target == BuildTarget.WebGL;
            return "LaunchInProd." + Application.dataPath + "." + target + (hasDev ? (dev ? ".dev" : ".prod") : string.Empty);
        }

        private static string CurrentContext => StepsContext(EditorUserBuildSettings.activeBuildTarget, UseDev(EditorUserBuildSettings.activeBuildTarget));

        private static DateTime StepTime(string context, string step)
        {
            string ticks = EditorPrefs.GetString(context + "." + step, string.Empty);
            return long.TryParse(ticks, out long value) ? new DateTime(value) : DateTime.MinValue;
        }

        /// marks a step of the current platform done now
        public static void MarkStep(string step)
        {
            EditorPrefs.SetString(CurrentContext + "." + step, DateTime.Now.Ticks.ToString());
        }

        /// called after a build that succeeded (from the tool or Build Profiles)
        public static void MarkBuilt(BuildTarget target, string outputPath)
        {
            bool dev = false;
            if (MainBuildSetup.Instance != null && !string.IsNullOrEmpty(outputPath))
            {
                //iOS: the folder of the Xcode project; Android: .apk for dev, .aab for prod; WebGL: the dev folder
                dev = target == BuildTarget.Android ? outputPath.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)
                    : IsDesktop(target) ? Path.GetFullPath(outputPath) == Path.GetFullPath(DesktopBuildPath(target == BuildTarget.StandaloneOSX, true))
                    : target == BuildTarget.WebGL ? Path.GetFullPath(outputPath).TrimEnd('/', '\\') == WebFolder(true).TrimEnd('/', '\\')
                    : Path.GetFullPath(outputPath).TrimEnd('/', '\\') == FromProject(Stores.XcodeDevFolder).TrimEnd('/', '\\');
            }
            EditorPrefs.SetString(StepsContext(target, dev) + "." + STEP_BUILD, DateTime.Now.Ticks.ToString());
            //a .aab for Google Play: its version code is now used (saved in the MainBuildSetup, shared by git)
            if (target == BuildTarget.Android && !dev && MainBuildSetup.Instance != null && !string.IsNullOrEmpty(outputPath) && outputPath.EndsWith(".aab", StringComparison.OrdinalIgnoreCase))
            {
                int code = PlayerSettings.Android.bundleVersionCode;
                EditorApplication.delayCall += () =>
                {
                    MainBuildSetup main = MainBuildSetup.Instance;
                    if (main != null && main.Stores.AndroidLastBuiltVersionCode != code)
                    {
                        main.Stores.AndroidLastBuiltVersionCode = code;
                        EditorUtility.SetDirty(main);
                        AssetDatabase.SaveAssetIfDirty(main);
                    }
                };
            }
        }

        #region Android version code
        /// the version code of the last .aab built (0: none known yet)
        public static int LastBuiltAndroidCode => MainBuildSetup.Instance == null ? 0 : Stores.AndroidLastBuiltVersionCode;
        /// the version code is not higher than the one of the last .aab: Google Play would refuse the next .aab
        public static bool AndroidCodeNeedsIncrease => LastBuiltAndroidCode > 0 && PlayerSettings.Android.bundleVersionCode <= LastBuiltAndroidCode;
        public static int NextAndroidCode => Math.Max(LastBuiltAndroidCode, PlayerSettings.Android.bundleVersionCode) + 1;

        /// the next version code, in the current setup and in Unity (as the field of the card)
        public static void IncreaseAndroidCode()
        {
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main == null || main.CurrentIndex < 0 || main.CurrentIndex >= main.BuildsSetups.Count || main.BuildsSetups[main.CurrentIndex] == null)
            {
                PlayerSettings.Android.bundleVersionCode = NextAndroidCode;
                return;
            }
            MainBuildSetupEditor.SetAndroidCode(main.BuildsSetups[main.CurrentIndex], NextAndroidCode);
        }

        /// before a .aab: when its version code was already built, propose the next one. False: canceled
        private static bool CheckAndroidCodeBeforeBuild()
        {
            if (UseDevAndroid || !AndroidCodeNeedsIncrease)
            {
                return true;
            }
            int choice = EditorUtility.DisplayDialogComplex("Android version code",
                "The version code is " + PlayerSettings.Android.bundleVersionCode + ", and the last .aab built had " + LastBuiltAndroidCode
                + ".\nGoogle Play refuses a version code it already has.\n\nSet it to " + NextAndroidCode + " (setup + Unity) and build?",
                "Set " + NextAndroidCode + " and build", "Cancel", "Build anyway");
            if (choice == 1)
            {
                return false;
            }
            if (choice == 0)
            {
                IncreaseAndroidCode();
            }
            return true;
        }

        /// the row of the box when the version code must grow: the reason, and the button to do it
        private static void DrawAndroidCodeWarning()
        {
            if (UseDevAndroid || !AndroidCodeNeedsIncrease)
            {
                return;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Code", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                GUIStyle style = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = BuildSetupItemGUI.COLOR_DEV }, wordWrap = true };
                GUILayout.Label("Version code " + PlayerSettings.Android.bundleVersionCode + " = the last .aab built: Google Play needs a higher one.", style, GUILayout.MinWidth(60f));
                Color before = GUI.backgroundColor;
                GUI.backgroundColor = BuildSetupItemGUI.COLOR_DEV;
                if (GUILayout.Button(new GUIContent("Set " + NextAndroidCode, "Version code " + NextAndroidCode + " in the current setup and in Unity"), GUILayout.Width(70f), GUILayout.Height(22f)))
                {
                    IncreaseAndroidCode();
                }
                GUI.backgroundColor = before;
            }
        }
        #endregion

        private static DateTime LastBuild => StepTime(CurrentContext, STEP_BUILD);
        private static bool IsBuilt => LastBuild > DateTime.MinValue;

        /// the step was done after the last build
        private static bool IsDone(string step)
        {
            return IsBuilt && StepTime(CurrentContext, step) >= LastBuild;
        }

        /// Build of Build Profiles. askLocation: its dialog opens on the build folder of the platform (iOS: the prod / dev
        /// folder); else it builds straight to the build location (Windows / macOS, after their own dialog: BuildDesktop)
        /// run: Build and Run (the player starts once built: on the device for Android)
        private static void BuildPlayer(bool askLocation = true, bool run = false)
        {
            EditorApplication.delayCall += () =>
            {
                try
                {
                    //the dialog opens on the build location of the platform selected in the Build Profiles window: after a
                    //switch of platform it can still be the previous one (ex: the macOS folder for a build of iOS)
                    if (askLocation)
                    {
                        SelectActiveTargetInBuildProfiles();
                    }
                    BuildPlayerOptions options = askLocation ? BuildPlayerWindow.DefaultBuildMethods.GetBuildPlayerOptions(new BuildPlayerOptions()) : OptionsWithoutDialog();
                    //never a build of another platform than the one of the editor (the platform selected in the Build
                    //Profiles window can be another one)
                    if (!CanBuildOnThisComputer(options.target))
                    {
                        EditorUtility.DisplayDialog("Build", "Canceled: " + options.target + " builds need a Mac.", "Ok");
                        return;
                    }
                    if (options.target != EditorUserBuildSettings.activeBuildTarget)
                    {
                        EditorUtility.DisplayDialog("Build", "Canceled: the build would be for " + options.target + ", but the editor is on " + EditorUserBuildSettings.activeBuildTarget + ".", "Ok");
                        return;
                    }
                    if (run)
                    {
                        options.options |= BuildOptions.AutoRunPlayer;
                    }
                    UnityEditor.Build.Reporting.BuildReport report = BuildWithSelectedGroup(options);
                    //iOS: in the Xcode folder of the steps, the next steps follow in one Terminal (pod install, Archive,
                    //then the Organizer opens on Distribute App), in place of the iOS commands of the setup
                    if (options.target == BuildTarget.iOS && report != null && report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded
                        && Path.GetFullPath(options.locationPathName).TrimEnd('/', '\\') == Path.GetFullPath(IOSBuildDirectory).TrimEnd('/', '\\'))
                    {
                        AdditionalActionOnBuild.CancelPendingIOSCommands();
                        RunInTerminal("Setup and Publish", PodInstallScript() + "if [ $ready = 1 ]; then\n" + ArchiveScript(true) + "fi\n");
                    }
                }
                catch (BuildPlayerWindow.BuildMethodException)
                {
                    //canceled in the dialog
                }
            };
        }

        /// <summary>
        /// Saves the open scenes that have changes, before a build: otherwise Unity stops the build on its "Save modified
        /// scenes?" dialog, which nobody answers when the build runs unattended (a build started by a tool, a locked Mac).
        /// The build then holds the scenes as they are in the editor. A scene never saved (no path) is left alone: saving
        /// it would open a file dialog.
        /// </summary>
        public static void SaveOpenScenesBeforeBuild()
        {
            for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++)
            {
                UnityEngine.SceneManagement.Scene scene = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                if (scene.isLoaded && scene.isDirty && !string.IsNullOrEmpty(scene.path))
                {
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                    Debug.Log("[Build] Saved " + scene.path + " before the build, so no dialog stops it");
                }
            }
        }

        /// <summary>
        /// BuildPipeline.BuildPlayer with the platform of the build selected in the Build Profiles window
        /// (selectedBuildTargetGroup) during the build, the previous one back afterwards (also when the build fails).
        /// URP decides some techniques (decals...) from selectedBuildTargetGroup, not from the build target: left on
        /// Standalone during a WebGL build, it stripped all the WebGL decal variants (magenta decals in the build).
        /// selectedStandaloneTarget is left as it is.
        /// </summary>
        public static UnityEditor.Build.Reporting.BuildReport BuildWithSelectedGroup(BuildPlayerOptions options)
        {
            SaveOpenScenesBeforeBuild();
            BuildTargetGroup previous = EditorUserBuildSettings.selectedBuildTargetGroup;
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(options.target);
            try
            {
                if (group != BuildTargetGroup.Unknown && previous != group)
                {
                    EditorUserBuildSettings.selectedBuildTargetGroup = group;
                }
                return BuildPipeline.BuildPlayer(options);
            }
            finally
            {
                if (EditorUserBuildSettings.selectedBuildTargetGroup != previous)
                {
                    EditorUserBuildSettings.selectedBuildTargetGroup = previous;
                }
            }
        }

        /// selects in the Build Profiles window the platform of the editor (active build target)
        private static void SelectActiveTargetInBuildProfiles()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(target);
            if (EditorUserBuildSettings.selectedBuildTargetGroup != group)
            {
                EditorUserBuildSettings.selectedBuildTargetGroup = group;
            }
            if (group == BuildTargetGroup.Standalone && EditorUserBuildSettings.selectedStandaloneTarget != target)
            {
                EditorUserBuildSettings.selectedStandaloneTarget = target;
            }
        }

        /// the options of the platform of the editor (active build target) with its build location, without the dialog
        /// (internal method of Unity; the dialog when it is not found). Not GetBuildPlayerOptionsInternal: it takes the
        /// platform selected in the Build Profiles window, which can be another one
        private static BuildPlayerOptions OptionsWithoutDialog()
        {
            System.Reflection.MethodInfo method = typeof(BuildPlayerWindow.DefaultBuildMethods).GetMethod("GetBuildPlayerOptionsFromActiveBuildTarget",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic, null, new[] { typeof(bool), typeof(BuildPlayerOptions) }, null);
            if (method == null)
            {
                return BuildPlayerWindow.DefaultBuildMethods.GetBuildPlayerOptions(new BuildPlayerOptions());
            }
            try
            {
                return (BuildPlayerOptions)method.Invoke(null, new object[] { false, new BuildPlayerOptions() });
            }
            catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is BuildPlayerWindow.BuildMethodException)
            {
                throw exception.InnerException;
            }
        }
        #endregion

        /// opens a link of the settings, or says it is not set yet
        private static void OpenLink(string url, string name)
        {
            if (string.IsNullOrEmpty(url))
            {
                EditorUtility.DisplayDialog("Launch in Prod", "The ids of the " + name + " are not all filled: Launch in Prod > Settings.", "Ok");
                return;
            }
            Application.OpenURL(url);
        }

        #region iOS
        //the Xcode project the steps work on: the prod one, or the dev one (Settings > Xcode Prod / Dev Folder)
        //prod or dev, per platform (iOS: the Xcode project, Android: the folder of the .aab / .apk)
        public static bool UseDev(BuildTarget target) => SessionState.GetBool("LaunchInProd.UseDev." + target, false);
        private static void SetUseDev(BuildTarget target, bool dev) => SessionState.SetBool("LaunchInProd.UseDev." + target, dev);

        private static bool UseDevXcode
        {
            get => UseDev(BuildTarget.iOS);
            set => SetUseDev(BuildTarget.iOS, value);
        }

        private static string IOSBuildDirectory => FromProject(UseDevXcode ? Stores.XcodeDevFolder : Stores.XcodeProdFolder);

        /// prod for a setup, dev when its name has "DEV" (CLIENT -> prod, CLIENT_DEV -> dev), only when the applied
        /// setup changes: the Prod / Dev radio clicked by hand stays while the same setup is applied again (each edit,
        /// each build)
        public static void UseFolderOfSetup(BuildTarget target, string setupName)
        {
            string key = "LaunchInProd.FolderSetup." + target;
            bool dev = SessionState.GetString(key, string.Empty) == setupName ? UseDev(target) : setupName.ToUpperInvariant().Contains("DEV");
            SessionState.SetString(key, setupName);
            if (target == BuildTarget.iOS)
            {
                UseIOSFolder(dev);
            }
            else if (target == BuildTarget.Android)
            {
                UseAndroidFolder(dev);
            }
            else if (IsDesktop(target))
            {
                UseDesktopFolder(target, dev);
            }
            else if (target == BuildTarget.WebGL)
            {
                UseWebFolder(dev);
            }
        }

        /// makes the iOS build go to the prod or dev Xcode folder: the steps work on it, and Build (Build Profiles) opens
        /// its dialog on it. The folder is created when missing. Called by the Prod / Dev radio, and when a setup is
        /// applied on iOS (dev when its name has "DEV")
        public static void UseIOSFolder(bool dev)
        {
            UseDevXcode = dev;
            string folder = IOSBuildDirectory;
            Directory.CreateDirectory(folder);
            if (EditorUserBuildSettings.GetBuildLocation(BuildTarget.iOS) != folder)
            {
                EditorUserBuildSettings.SetBuildLocation(BuildTarget.iOS, folder);
                Debug.Log("iOS build folder (" + (dev ? "dev" : "prod") + "): " + folder);
            }
        }

        private static string Workspace => Path.Combine(IOSBuildDirectory, Stores.XcodeScheme + ".xcworkspace");
        private static string XcodeProject => Path.Combine(IOSBuildDirectory, Stores.XcodeScheme + ".xcodeproj");

        private static void DrawIOS()
        {
            bool hasProject = Directory.Exists(XcodeProject);
            bool hasWorkspace = Directory.Exists(Workspace);
            //the folder of Build follows the radio (on Layout, so Layout and Repaint draw the same)
            if (Event.current.type == EventType.Layout && EditorUserBuildSettings.GetBuildLocation(BuildTarget.iOS) != IOSBuildDirectory)
            {
                UseIOSFolder(UseDevXcode);
            }
            DrawXcodeFolder("Prod", Stores.XcodeProdFolder, false);
            DrawXcodeFolder("Dev", Stores.XcodeDevFolder, true);
            bool built = hasProject && IsBuilt;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Unity", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(PRIMARY_HEIGHT));
                if (StepButton("Build", "Build of Build Profiles, in the " + (UseDevXcode ? "dev" : "prod") + " Xcode folder: " + IOSBuildDirectory, hasProject && IsBuilt, true))
                {
                    BuildPlayer();
                }
            }
            bool setupDone = built && hasWorkspace && Directory.Exists(Path.Combine(IOSBuildDirectory, "Pods"));
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Xcode", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                using (new EditorGUI.DisabledScope(!hasProject))
                {
                    if (StepButton("Setup", "pod install in the Xcode project folder (makes the .xcworkspace). Installs CocoaPods first when it is missing (asks before)", setupDone))
                    {
                        RunInTerminal("Setup Xcode", PodInstallScript());
                    }
                    if (StepButton("Open", "Opens the .xcworkspace (the .xcodeproj when there is no workspace)", IsDone("Open")))
                    {
                        MarkStep("Open");
                        Process.Start("open", "\"" + (hasWorkspace ? Workspace : XcodeProject) + "\"");
                    }
                    if (StepButton("Publish", "Product > Archive done by xcodebuild (in a Terminal), then the archive opens in the Xcode Organizer: click 'Distribute App' > App Store Connect", built && HasArchiveAfterBuild()))
                    {
                        ArchiveAndDistribute(hasWorkspace);
                    }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Store", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                string url = AppStoreConnectUrl;
                if (SelectableLink(url ?? "App Store Connect (ids not filled: Settings)", "The version of the app in App Store Connect: add the build, What's New, then Submit for Review when every store is ready. Click to select, then Cmd+C", "Open App Store Connect", url != null))
                {
                    MarkStep("Store");
                    OpenLink(url, "app in App Store Connect");
                }
                if (IsDone("Store"))
                {
                    GUILayout.Label(new GUIContent("✓ done", "Opened after the last build"), DoneLabel, GUILayout.Width(44f), GUILayout.Height(18f));
                }
            }
        }

        private static GUIStyle DoneLabel => new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = new Color(0.25f, 0.75f, 0.3f) } };

        /// an archive of the current folder (prod / dev) made after the last build
        private static bool HasArchiveAfterBuild()
        {
            string archives = FromProject(Stores.XcodeArchivesFolder);
            if (!Directory.Exists(archives))
            {
                return false;
            }
            string dev = PlayerSettings.productName + " DEV ";
            foreach (string archive in Directory.GetDirectories(archives, "*.xcarchive"))
            {
                string name = Path.GetFileName(archive);
                if (name.StartsWith(dev) == UseDevXcode && Directory.GetCreationTime(archive) >= LastBuild)
                {
                    return true;
                }
            }
            return false;
        }

        /// a link that can be selected (click, then Cmd+C) and opened with its ↗ button. Returns true when opened
        private static bool SelectableLink(string text, string tooltip, string openTooltip, bool enabled = true)
        {
            GUIStyle style = new GUIStyle(enabled ? EditorStyles.linkLabel : EditorStyles.miniLabel) { fontSize = EditorStyles.miniLabel.fontSize, wordWrap = false, clipping = TextClipping.Clip };
            GUIContent content = new GUIContent(text, tooltip);
            Rect rect = GUILayoutUtility.GetRect(content, style, GUILayout.MinWidth(10f), GUILayout.Height(18f));
            EditorGUI.SelectableLabel(rect, text, style);
            if (enabled && Event.current.type == EventType.Repaint)
            {
                //the underline, under the text only
                float width = Mathf.Min(style.CalcSize(content).x - style.padding.horizontal, rect.width - style.padding.horizontal);
                Rect line = new Rect(rect.x + style.padding.left, rect.y + style.padding.top + style.lineHeight + 1f, width, 1f);
                EditorGUI.DrawRect(line, style.normal.textColor);
            }
            using (new EditorGUI.DisabledScope(!enabled))
            {
                return GUILayout.Button(new GUIContent("↗", openTooltip), EditorStyles.miniButton, GUILayout.Width(24f), GUILayout.Height(18f));
            }
        }

        /// one Xcode project folder: a radio to make the steps work on it, then its path (selectable, ↗ shows it in the Finder)
        private static void DrawXcodeFolder(string name, string folder, bool isDev)
        {
            string full = FromProject(folder);
            bool exists = Directory.Exists(full);
            bool built = Directory.Exists(Path.Combine(full, Stores.XcodeScheme + ".xcodeproj"));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Toggle(UseDevXcode == isDev, new GUIContent(name, "The steps below work on this Xcode project, and Build (Build Profiles) builds in its folder"), EditorStyles.radioButton, GUILayout.Width(52f)) && UseDevXcode != isDev)
                {
                    UseIOSFolder(isDev);
                }
                if (!built)
                {
                    GUILayout.Label(new GUIContent("(not built yet)", "Set in Settings > Xcode " + name + " Folder"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false), GUILayout.Height(18f));
                }
                if (SelectableLink(full, "Xcode " + name.ToLowerInvariant() + " folder: click to select, then Cmd+C", "Show in the Finder", exists))
                {
                    string workspace = Path.Combine(full, Stores.XcodeScheme + ".xcworkspace");
                    string project = Path.Combine(full, Stores.XcodeScheme + ".xcodeproj");
                    EditorUtility.RevealInFinder(Directory.Exists(workspace) ? workspace : Directory.Exists(project) ? project : full);
                }
            }
        }

        /// pod install in the Xcode folder. CocoaPods needs a UTF-8 terminal; when it is missing (new Mac), proposes to
        /// install it (Homebrew when there is one, else gem: asks the password of the Mac). Native first, then with
        /// Rosetta (arch -x86_64) when the native one fails (old gems built for Intel). A project with no native iOS
        /// dependency has no Podfile: nothing to install, the .xcodeproj is opened and archived as it is
        private static string PodInstallScript()
        {
            return "export LANG=en_US.UTF-8 LC_ALL=en_US.UTF-8\n"
                + "export PATH=\"/opt/homebrew/bin:/usr/local/bin:$PATH\"\n"
                + "cd \"" + IOSBuildDirectory + "\" || exit 1\n"
                + "ready=1\n"
                + "pods=1\n"
                + "if [ ! -f Podfile ]; then\n"
                + "  pods=0\n"
                + "  echo \"No Podfile: this project uses no CocoaPods, nothing to install. The .xcodeproj is used as it is.\"\n"
                + "elif ! command -v pod >/dev/null 2>&1; then\n"
                + "  echo \"CocoaPods is not installed: the Xcode project can't get its Pods without it.\"\n"
                + "  read -p \"Install it now? [y/N] \" answer\n"
                + "  if [ \"$answer\" = \"y\" ] || [ \"$answer\" = \"Y\" ]; then\n"
                + "    if command -v brew >/dev/null 2>&1; then brew install cocoapods; else echo \"(asks the password of this Mac)\"; sudo gem install cocoapods; fi\n"
                + "    command -v pod >/dev/null 2>&1 || { echo \"INSTALL FAILED: see https://guides.cocoapods.org/using/getting-started.html\"; ready=0; }\n"
                + "  else\n"
                + "    echo \"Canceled.\"; ready=0\n"
                + "  fi\n"
                + "fi\n"
                + "if [ $ready = 1 ] && [ $pods = 1 ]; then\n"
                + "  pod install || { echo \"Retrying with Rosetta (arch -x86_64)…\"; arch -x86_64 pod install; } || echo \"POD INSTALL FAILED: see the error above.\"\n"
                + "fi\n";
        }

        private static void ArchiveAndDistribute(bool hasWorkspace)
        {
            RunInTerminal("Archive & Distribute", ArchiveScript(hasWorkspace));
        }

        /// Archive by xcodebuild (after installing the iOS platform of Xcode when it is missing), then the archive opens
        /// in the Xcode Organizer
        private static string ArchiveScript(bool hasWorkspace)
        {
            string archives = FromProject(Stores.XcodeArchivesFolder);
            string archive = Path.Combine(archives, PlayerSettings.productName + (UseDevXcode ? " DEV " : " ") + Application.version + " " + DateTime.Now.ToString("yyyy-MM-dd HH-mm") + ".xcarchive");
            string source = hasWorkspace ? "-workspace \"" + Workspace + "\"" : "-project \"" + XcodeProject + "\"";
            string team = string.IsNullOrEmpty(Stores.AppleTeamId) ? string.Empty : " DEVELOPMENT_TEAM=" + Stores.AppleTeamId;
            string script =
                "mkdir -p \"" + archives + "\"\n"
                //after an update, Xcode can miss the iOS platform of its SDK (Settings > Components): no destination then
                + "ready=1\n"
                + "if xcodebuild " + source + " -scheme \"" + Stores.XcodeScheme + "\" -showdestinations 2>&1 | grep -q 'is not installed. Please download'; then\n"
                + "  echo \"The iOS platform of this Xcode is not installed (Xcode > Settings > Components): Archive can't run without it.\"\n"
                + "  read -p \"Download it now (several GB, a few minutes)? [y/N] \" answer\n"
                + "  if [ \"$answer\" = \"y\" ] || [ \"$answer\" = \"Y\" ]; then\n"
                + "    xcodebuild -downloadPlatform iOS || { echo \"DOWNLOAD FAILED: install it from Xcode > Settings > Components.\"; ready=0; }\n"
                + "  else\n"
                + "    echo \"Canceled: install it from Xcode > Settings > Components, then click Publish again.\"; ready=0\n"
                + "  fi\n"
                + "fi\n"
                + "if [ $ready = 1 ]; then\n"
                + "echo \"Product > Archive (xcodebuild): it takes a few minutes…\"\n"
                + "xcodebuild " + source + " -scheme \"" + Stores.XcodeScheme + "\" -configuration Release -destination 'generic/platform=iOS'"
                + " -archivePath \"" + archive + "\" -allowProvisioningUpdates" + team + " CODE_SIGN_STYLE=Automatic archive"
                + " | grep -E --line-buffered 'error:|warning: .*sign|ARCHIVE (SUCCEEDED|FAILED)|\\*\\* '\n"
                + "if [ -d \"" + archive + "\" ]; then\n"
                + "  echo \"Archive done: opening it in the Xcode Organizer. Click 'Distribute App' > App Store Connect > Distribute.\"\n"
                + "  open \"" + archive + "\"\n"
                + "else\n"
                + "  echo \"ARCHIVE FAILED: open Xcode (Step 2) and do Product > Archive to see the error.\"\n"
                + "fi\n"
                + "fi\n";
            return script;
        }
        #endregion

        #region Windows / macOS (Epic, Steam)
        /// the store of the Windows / macOS builds: Steam or Epic. A project links it to its own setting (Kugle: StorePage
        /// of its Main Settings, chosen on top of the tool), else Epic
        public static Func<bool> GetIsSteam;
        public static bool IsSteam => GetIsSteam != null && GetIsSteam();

        public static bool IsDesktop(BuildTarget target) => target == BuildTarget.StandaloneWindows || target == BuildTarget.StandaloneWindows64 || target == BuildTarget.StandaloneOSX;

        /// the build of a desktop platform, named after the version and what it is for:
        /// Build/MacOS/<product> <version>[ - Epic| - Dev].app, Build/Windows/<product> <version>[ - Epic| - Dev]/<product>.exe
        /// (" - Dev": dev build, " - Epic": prod build for Epic, nothing: prod build for another store, ex Steam)
        public static string DesktopBuildPath(bool mac, bool dev)
        {
            string name = PlayerSettings.productName + " " + PlayerSettings.bundleVersion + (dev ? " - Dev" : IsSteam ? string.Empty : " - Epic");
            return mac
                ? Path.Combine(FromProject(Stores.MacOSFolder), name + ".app")
                : Path.Combine(FromProject(Stores.WindowsFolder), name, PlayerSettings.productName + ".exe");
        }

        /// the folder sent to the store: the folder of the .exe, or the .app
        public static string DesktopBuildRoot(bool mac, bool dev)
        {
            string path = DesktopBuildPath(mac, dev);
            return mac ? path : Path.GetDirectoryName(path);
        }

        public static bool DesktopBuildExists(bool mac, bool dev)
        {
            string path = DesktopBuildPath(mac, dev);
            return mac ? Directory.Exists(path) : File.Exists(path);
        }

        /// <summary>
        /// The desktop dev build of the editor's platform, straight to its folder (Build/MacOS/... - Dev.app) without the
        /// file dialog: for builds started by a tool or a script, where nobody is there to answer a dialog
        /// </summary>
        [MenuItem("Tools/Builds/Build Desktop Dev Without Dialog")]
        public static void BuildDesktopDevWithoutDialog()
        {
            UseDesktopFolder(EditorUserBuildSettings.activeBuildTarget, true);
            BuildPlayer(false, false);
        }

        /// <summary>
        /// The same without "Development Build" (no logs, no profiler, no watermark): the build whose numbers are honest.
        /// The Development tick is put back once the build is done.
        /// </summary>
        [MenuItem("Tools/Builds/Build Desktop Release Without Dialog")]
        public static void BuildDesktopReleaseWithoutDialog()
        {
            bool development = EditorUserBuildSettings.development;
            EditorUserBuildSettings.development = false;
            UseDesktopFolder(EditorUserBuildSettings.activeBuildTarget, false);
            BuildPlayer(false, false);
            // queued after the build's own delayed call, so it runs once the build is done
            EditorApplication.delayCall += () => EditorUserBuildSettings.development = development;
        }

        /// makes the desktop build a prod or dev one: Build (Build Profiles) builds there (parent folder created when missing)
        public static void UseDesktopFolder(BuildTarget target, bool dev)
        {
            SetUseDev(target, dev);
            bool mac = target == BuildTarget.StandaloneOSX;
            string path = DesktopBuildPath(mac, dev);
            if (EditorUserBuildSettings.GetBuildLocation(target) != path)
            {
                Directory.CreateDirectory(mac ? Path.GetDirectoryName(path) : Path.GetDirectoryName(Path.GetDirectoryName(path)));
                EditorUserBuildSettings.SetBuildLocation(target, path);
            }
        }

        private static void DrawDesktop(BuildTarget target, SerializedObject mainBuildSetup)
        {
            bool mac = target == BuildTarget.StandaloneOSX;
            //the build location follows the radio and the version (on Layout, so Layout and Repaint draw the same)
            if (Event.current.type == EventType.Layout)
            {
                UseDesktopFolder(target, UseDev(target));
            }
            DrawDesktopMode(target, "Prod", false);
            DrawDesktopMode(target, "Dev", true);
            bool dev = UseDev(target);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Unity", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(PRIMARY_HEIGHT));
                bool built = DesktopBuildExists(mac, dev);
                if (StepButton("Build", "Build of Build Profiles: its dialog opens on " + DesktopBuildPath(mac, dev), built, true))
                {
                    BuildDesktop(target, dev, false);
                }
                if (StepButton("Build and Run", "Build, then starts the game: its dialog opens on " + DesktopBuildPath(mac, dev), false, true))
                {
                    BuildDesktop(target, dev, true);
                }
                //the build can be started from here when this computer runs it (a .app on a Mac, a .exe on Windows)
                if (built && CanRunDesktopBuild(mac) && StepButton("Play", "Starts " + DesktopBuildPath(mac, dev), false, true))
                {
                    RunDesktopBuild(mac, dev);
                }
            }

            DrawStore(mainBuildSetup);
        }

        /// the store follows the store page of the project (IsSteam): no choice here. Its sending, then its link
        private static void DrawStore(SerializedObject mainBuildSetup)
        {
            if (IsSteam)
            {
                DrawSteam(mainBuildSetup);
            }
            else
            {
                DrawEpic(mainBuildSetup);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Store", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                string url = IsSteam ? SteamBuildsUrl : EpicPortalUrl;
                string text = url ?? (IsSteam ? "Steamworks builds (App ID not filled: Settings)" : "Epic Dev Portal (ids not filled: Settings)");
                string tooltip = IsSteam ? "SteamPipe > Builds: set the uploaded build live on a branch. Click to select, then Cmd+C"
                    : "Artifacts and binaries: give each uploaded binary to its platform (Windows / Mac). Click to select, then Cmd+C";
                if (SelectableLink(text, tooltip, IsSteam ? "Open the builds of Steamworks" : "Open the Epic Dev Portal", url != null))
                {
                    MarkStep("Store");
                    OpenLink(url, IsSteam ? "builds in Steamworks" : "product in the Epic Dev Portal");
                }
                if (IsDone("Store"))
                {
                    GUILayout.Label(new GUIContent("✓ done", "Opened after the last build"), DoneLabel, GUILayout.Width(44f), GUILayout.Height(18f));
                }
            }
            //a Windows / macOS build published to Epic: the steps in the Epic Dev Portal to make it the live one
            if (!IsSteam && (EpicUpload.FindBuild(false) is DesktopBuilds.Build windows && EpicUpload.IsPublished(windows)
                             || EpicUpload.FindBuild(true) is DesktopBuilds.Build mac && EpicUpload.IsPublished(mac)))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space(50f);
                    GUILayout.Label("Artifact & binary > Edit > Pencil button > ... > Active update", EditorStyles.miniLabel);
                }
            }
        }

        /// the dialog of Unity does not open on the build location of Windows / macOS: our own dialog, on the folder and
        /// the name of the build (prod / dev), then the build there (to the path chosen in the dialog)
        private static void BuildDesktop(BuildTarget target, bool dev, bool run)
        {
            bool mac = target == BuildTarget.StandaloneOSX;
            string path = DesktopBuildPath(mac, dev);
            string folder = Path.GetDirectoryName(path);
            Directory.CreateDirectory(folder);
            EditorApplication.delayCall += () =>
            {
                string chosen = EditorUtility.SaveFilePanel("Build " + (mac ? "macOS" : "Windows") + (dev ? " (dev)" : " (prod)"), folder,
                    Path.GetFileNameWithoutExtension(path), mac ? "app" : "exe");
                if (string.IsNullOrEmpty(chosen))
                {
                    //canceled: remove the folder made for nothing (Windows: the folder of the version)
                    if (!mac && Directory.Exists(folder) && Directory.GetFileSystemEntries(folder).Length == 0)
                    {
                        Directory.Delete(folder);
                    }
                    return;
                }
                EditorUserBuildSettings.SetBuildLocation(target, chosen);
                BuildPlayer(false, run);
            };
        }

        /// one mode: a radio to build it, then the path of its build (selectable, ↗ shows it in the Finder / Explorer)
        private static void DrawDesktopMode(BuildTarget target, string name, bool dev)
        {
            bool mac = target == BuildTarget.StandaloneOSX;
            string path = DesktopBuildPath(mac, dev);
            bool built = DesktopBuildExists(mac, dev);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Toggle(UseDev(target) == dev, new GUIContent(name, dev ? "Build makes a dev build" : "Build makes the build sent to the store"), EditorStyles.radioButton, GUILayout.Width(52f)) && UseDev(target) != dev)
                {
                    UseDesktopFolder(target, dev);
                }
                if (!built)
                {
                    GUILayout.Label(new GUIContent("(not built yet)", "Set in Settings > Windows / MacOS Folder"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false), GUILayout.Height(18f));
                }
                string folder = Path.GetDirectoryName(DesktopBuildRoot(mac, dev));
                if (SelectableLink(path, "Click to select, then Cmd+C", "Show in the Finder", Directory.Exists(folder)))
                {
                    EditorUtility.RevealInFinder(built ? path : folder);
                }
            }
        }

        /// Epic: Setup, then a row per platform (folder + Publish). Windows and macOS are both sent from here, whatever
        /// the platform and the OS of the editor (BuildPatchTool of the editor's OS uploads the files of either build)
        private static void DrawEpic(SerializedObject mainBuildSetup)
        {
            //Windows and macOS are both sent from here, whatever the platform of the editor: each from its folder (its
            //build folder by default, or the folder of a build received from someone else)
            bool installed = EpicUpload.IsInstalled;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Epic", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                if (StepButton("Setup", installed
                        ? "BuildPatchTool is installed: click to open its folder (" + EpicUpload.ToolDirectory + ")"
                        : "Downloads BuildPatchTool (the tool of Epic to send a build) into " + EpicUpload.ToolDirectory, installed))
                {
                    EpicUpload.Setup();
                }
            }
            mainBuildSetup.Update();
            SerializedProperty stores = mainBuildSetup.FindProperty(nameof(MainBuildSetup.Stores));
            DrawEpicPublish(stores, false, installed);
            DrawEpicPublish(stores, true, installed);
            mainBuildSetup.ApplyModifiedProperties();
        }

        /// one platform sent to Epic: the shared row (folder + build found), with Publish
        private static void DrawEpicPublish(SerializedProperty stores, bool mac, bool installed)
        {
            string name = mac ? "macOS" : "Windows";
            DesktopBuilds.Build build = EpicUpload.FindBuild(mac);
            DrawBuildRow(stores.FindPropertyRelative(mac ? nameof(MainBuildSetup.StoresSettings.EpicMacOSBuildFolder) : nameof(MainBuildSetup.StoresSettings.EpicWindowsBuildFolder)),
                mac, build, build == null ? null : EpicUpload.VersionOf(mac, build.Version), "Epic", EpicUpload.DefaultFolder(mac), () =>
                {
                    using (new EditorGUI.DisabledScope(!installed || build == null))
                    {
                        string tooltip = !installed ? "Setup first (BuildPatchTool)"
                            : build == null ? "No " + name + " build in " + EpicUpload.FolderOf(mac)
                            : "Sends " + build.Source + (build.Zip != null ? " (unzipped first)" : string.Empty) + " to the Epic Games Store (version " + EpicUpload.VersionOf(mac, build.Version) + "), in a terminal. Not published: give it to its platform in the Epic Dev Portal";
                        if (StepButton("Publish (" + name + ")", tooltip, build != null && EpicUpload.IsPublished(build), false))
                        {
                            EpicUpload.Publish(mac);
                        }
                    }
                });
        }

        /// Steam: Setup (SteamCMD), a row per platform (folder + build found + included), then Upload: one build of the
        /// app with the depot of each included platform (SteamUpload)
        private static void DrawSteam(SerializedObject mainBuildSetup)
        {
            bool installed = SteamUpload.IsInstalled;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Steam", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                if (StepButton("Setup", installed
                        ? "SteamCMD is installed: click to open its folder (" + SteamUpload.ToolDirectory + ")"
                        : "Downloads SteamCMD (the tool of Valve to upload a build) into " + SteamUpload.ToolDirectory, installed))
                {
                    SteamUpload.Setup();
                }
            }
            mainBuildSetup.Update();
            SerializedProperty stores = mainBuildSetup.FindProperty(nameof(MainBuildSetup.Stores));
            List<DesktopBuilds.Build> included = new List<DesktopBuilds.Build>();
            foreach (bool mac in new[] { false, true })
            {
                DesktopBuilds.Build build = SteamUpload.FindBuild(mac);
                bool hasDepot = !string.IsNullOrEmpty(SteamUpload.DepotOf(mac));
                DrawBuildRow(stores.FindPropertyRelative(mac ? nameof(MainBuildSetup.StoresSettings.SteamMacOSBuildFolder) : nameof(MainBuildSetup.StoresSettings.SteamWindowsBuildFolder)),
                    mac, build, build?.Version, "Steam", SteamUpload.DefaultFolder(mac), () =>
                    {
                        string depot = hasDepot ? "depot " + SteamUpload.DepotOf(mac) : "no depot id (Settings)";
                        bool include = GUILayout.Toggle(SteamUpload.IsIncluded(mac), new GUIContent("Include", "Upload this platform (" + depot + ") in the next Steam build"), GUILayout.Width(64f), GUILayout.Height(20f));
                        if (include != SteamUpload.IsIncluded(mac))
                        {
                            SteamUpload.SetIncluded(mac, include);
                        }
                    });
                if (SteamUpload.IsIncluded(mac) && build != null && hasDepot)
                {
                    included.Add(build);
                }
            }
            mainBuildSetup.ApplyModifiedProperties();

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Steam", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                using (new EditorGUI.DisabledScope(!installed || included.Count == 0))
                {
                    string tooltip = !installed ? "Setup first (SteamCMD)"
                        : included.Count == 0 ? "Include a platform that has a build and a depot id"
                        : "One build of the app with: " + string.Join(", ", included.Select(b => b.Name)) + ". In a terminal: SteamCMD asks the password (and Steam Guard). Not set live: set it live in Steamworks";
                    string label = "Upload (" + string.Join(" + ", new[] { false, true }.Where(m => SteamUpload.IsIncluded(m)).Select(m => m ? "macOS" : "Windows")) + ")";
                    if (StepButton(label, tooltip, included.Count > 0 && included.All(SteamUpload.IsUploaded), false))
                    {
                        SteamUpload.Upload();
                    }
                }
            }
        }

        /// one platform of a store: where its build is (folder, .app or .zip: FolderReference-like, a folder or a zip can
        /// be dropped on it), then what the store adds (button, box), then the build found there, under it
        private static void DrawBuildRow(SerializedProperty folder, bool mac, DesktopBuilds.Build build, string version, string store, string defaultFolder, Action trailing)
        {
            string name = mac ? "macOS" : "Windows";
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(mac ? "macOS" : "Win", "Where the " + name + " build sent to " + store + " is: the build itself (.app, folder of the .exe), a .zip of it, or a folder holding them (ex: the folder where a build received on Discord was downloaded, zipped or not). Empty: " + defaultFolder),
                    s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                Rect rect = EditorGUILayout.GetControlRect(false, 20f, GUILayout.MinWidth(60f));
                rect.y += 1f;
                EditorGUI.PropertyField(rect, folder, GUIContent.none);
                trailing();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(50f);
                string found = build == null ? "No " + name + " build found here"
                    : "→ " + build.Display(mac) + "  ·  version " + version + (build.VersionFromProject ? " (of the project: not in the build)" : string.Empty) + (build.IsDev ? "  ·  DEV build" : string.Empty);
                GUIStyle style = new GUIStyle(EditorStyles.miniLabel) { clipping = TextClipping.Clip };
                if (build != null && build.IsDev)
                {
                    style.normal.textColor = BuildSetupItemGUI.COLOR_DEV;
                }
                GUILayout.Label(new GUIContent(found, build?.Source), style, GUILayout.MinWidth(10f));
            }
        }
        #endregion

        #region Android
        private static bool UseDevAndroid => UseDev(BuildTarget.Android);
        private static string AndroidFolder => FromProject(Stores.AndroidFolder);

        /// the file the Android build makes: <product>.aab for prod (Google Play), <product>.apk for dev (by hand)
        private static string AndroidBuildPath(bool dev)
        {
            return Path.Combine(AndroidFolder, PlayerSettings.productName + (dev ? ".apk" : ".aab"));
        }

        /// makes the Android build a prod one (.aab) or a dev one (.apk: Build App Bundle off), in the Android folder
        /// (created when missing): Build (Build Profiles) opens its dialog there
        public static void UseAndroidFolder(bool dev)
        {
            SetUseDev(BuildTarget.Android, dev);
            Directory.CreateDirectory(AndroidFolder);
            if (EditorUserBuildSettings.buildAppBundle == dev)
            {
                EditorUserBuildSettings.buildAppBundle = !dev;
            }
            string path = AndroidBuildPath(dev);
            if (EditorUserBuildSettings.GetBuildLocation(BuildTarget.Android) != path)
            {
                EditorUserBuildSettings.SetBuildLocation(BuildTarget.Android, path);
            }
        }

        private static void DrawAndroid()
        {
            //the build file and its format follow the radio (on Layout, so Layout and Repaint draw the same)
            if (Event.current.type == EventType.Layout
                && (EditorUserBuildSettings.GetBuildLocation(BuildTarget.Android) != AndroidBuildPath(UseDevAndroid) || EditorUserBuildSettings.buildAppBundle == UseDevAndroid))
            {
                UseAndroidFolder(UseDevAndroid);
            }
            AndroidKeystorePassword.DrawStatus();
            DrawAndroidMode("AAB", false);
            DrawAndroidMode("APK", true);
            DrawAndroidCodeWarning();

            string build = AndroidBuildPath(UseDevAndroid);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Unity", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(PRIMARY_HEIGHT));
                bool built = File.Exists(build) && IsBuilt;
                if (StepButton("Build", "Build of Build Profiles: " + build + "\n(the version code must grow for each .aab: proposed when it was already built)", built, true)
                    && CheckAndroidCodeBeforeBuild())
                {
                    BuildPlayer();
                }
                //the .apk can be installed and started on the plugged device
                if (UseDevAndroid && StepButton("Build and Run", "Build of Build Profiles: " + build + ", then installs and starts it on the plugged device", false, true))
                {
                    BuildPlayer(true, true);
                }
                //the .apk already built: installed and started on the plugged device (adb), without building again
                if (UseDevAndroid && File.Exists(build) && StepButton("Play", "Installs " + Path.GetFileName(build) + " on the plugged device and starts it (adb of the Android SDK of Unity)", false, true))
                {
                    RunAndroidApk(build);
                }
            }

            string aab = AndroidBuildPath(false);
            if (!UseDevAndroid)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("Play", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(22f));
                    using (new EditorGUI.DisabledScope(!File.Exists(aab)))
                    {
                        if (StepButton("Publish", File.Exists(aab)
                                ? "Sends " + Path.GetFileName(aab) + " to Google Play, as a draft release of Production (not sent for review)"
                                : "Build the .aab of prod first", IsDone("Publish")))
                        {
                            MarkStep("Publish");
                            PublishAndroid(aab);
                        }
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Store", s_stepStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                string url = PlayDashboardUrl;
                if (SelectableLink(url ?? "Google Play Console (ids not filled: Settings)", "Dashboard of the app in the Play Console. Click to select, then Cmd+C", "Open the Play Console", url != null))
                {
                    MarkStep("Store");
                    OpenLink(url, "app in the Play Console");
                }
                if (IsDone("Store"))
                {
                    GUILayout.Label(new GUIContent("✓ done", "Opened after the last build"), DoneLabel, GUILayout.Width(44f), GUILayout.Height(18f));
                }
            }
        }

        /// one mode: a radio to build it, then the path of its build (selectable, ↗ shows it in the Finder)
        private static void DrawAndroidMode(string name, bool dev)
        {
            string path = AndroidBuildPath(dev);
            bool built = File.Exists(path);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Toggle(UseDevAndroid == dev, new GUIContent(name, dev ? "Build makes a .apk, to install by hand" : "Build makes a .aab, for Google Play"), EditorStyles.radioButton, GUILayout.Width(52f)) && UseDevAndroid != dev)
                {
                    UseAndroidFolder(dev);
                }
                if (!built)
                {
                    GUILayout.Label(new GUIContent("(not built yet)", "Set in Settings > Android Folder"), EditorStyles.miniLabel, GUILayout.ExpandWidth(false), GUILayout.Height(18f));
                }
                if (SelectableLink(path, "Click to select, then Cmd+C", "Show in the Finder", Directory.Exists(AndroidFolder)))
                {
                    EditorUtility.RevealInFinder(built ? path : AndroidFolder);
                }
            }
        }

        /// sends the .aab with the publish script (Settings > Android Publish Script) in a Terminal. Without script, or
        /// when it fails (no Google service account yet...): opens the release page and shows the .aab to drag & drop
        private static void PublishAndroid(string aab)
        {
            string fallback = "open \"" + (PlayProductionUrl ?? PlayDashboardUrl ?? "https://play.google.com/console") + "\"\nopen -R \"" + aab + "\"\n";
            string script = string.IsNullOrEmpty(Stores.AndroidPublishScript) ? null : FromProject(Stores.AndroidPublishScript);
            if (script == null || !File.Exists(script) || Application.platform != RuntimePlatform.OSXEditor)
            {
                Application.OpenURL(PlayProductionUrl ?? PlayDashboardUrl ?? "https://play.google.com/console");
                EditorUtility.RevealInFinder(aab);
                return;
            }
            string directory = Path.GetDirectoryName(script);
            RunInTerminal("Publish Android",
                "cd \"" + directory + "\" || exit 1\n"
                + "PYTHON=python3; [ -x venv/bin/python ] && PYTHON=venv/bin/python\n"
                + "if \"$PYTHON\" \"" + script + "\" \"" + aab + "\"; then\n"
                + "  open \"" + (PlayDashboardUrl ?? "https://play.google.com/console") + "\"\n"
                + "else\n"
                + "  echo\n  echo \"Not sent: drag & drop the .aab in the release page (opening it).\"\n"
                + "  " + fallback.Replace("\n", "\n  ").TrimEnd(' ')
                + "fi\n");
        }
        #endregion

        /// runs a bash script in a new Terminal window (macOS), so its progress is shown; the window waits for Enter
        private static void RunInTerminal(string title, string script)
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                EditorUtility.DisplayDialog(title, "This step needs macOS (Xcode).", "Ok");
                return;
            }
            string directory = Path.Combine(ProjectDirectory, "Temp");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "LaunchInProd" + title.Replace(" ", string.Empty).Replace("&", "And") + ".command");
            File.WriteAllText(path, "#!/bin/bash\necho \"== " + title + " ==\"\n" + script + "\necho\nread -p \"Press Enter to close\"\n");
            Process.Start("chmod", "+x \"" + path + "\"")?.WaitForExit();
            Process.Start("open", "-a Terminal \"" + path + "\"");
            Debug.Log(title + ": started in a Terminal");
        }
    }
}
