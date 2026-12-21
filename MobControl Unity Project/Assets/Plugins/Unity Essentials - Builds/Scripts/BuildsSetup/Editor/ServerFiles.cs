using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Networking;
using UnityEssentials.ExcludedFolderForBuild.PropertyAttribute.Folder;
using Object = UnityEngine.Object;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Box "Server files" of the build tool (under Launch in Prod), shown when the current setup builds a dedicated server:
    /// sends the files of a folder of the project to a server (MainBuildSetup.ServerFiles), as one zip posted to the URL
    /// of prod or dev (dev when the name of the setup ends with DEV), or deletes them there (DELETE on the same URL).
    /// The login goes in the headers: the user, and the password read from the .env of the project (only over https, or
    /// to this computer: never in clear over the network).
    /// Under it, "Assets to push": assets that update something on the server by one of their methods (ex: a setup pushed
    /// to an API), each with a Push button calling it by reflection, for the dev or the prod server.
    /// </summary>
    public static class ServerFiles
    {
        private const int TIMEOUT = 240;

        private static GUIStyle s_rowStyle;
        private static UnityWebRequest s_request;
        private static string s_requestName;
        //the result of the last Send / Delete, shown in the box
        private static string s_lastResult;
        private static bool s_lastFailed;

        private static MainBuildSetup.ServerFilesSettings Settings => MainBuildSetup.Instance.ServerFiles;

        /// the box is shown for the setups that build a dedicated server
        public static bool IsShown(BuildSetupItem setup)
        {
            return setup != null && setup.Platforms.Exists(p => p.DedicatedServer);
        }

        public static void Draw(SerializedObject mainBuildSetup)
        {
            BuildSetupItem setup = MainBuildSetup.Instance == null ? null : MainBuildSetup.Instance.Current;
            if (setup == null)
            {
                return;
            }
            if (s_rowStyle == null)
            {
                s_rowStyle = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleLeft };
            }
            bool dev = BuildSetupItemGUI.IsDev(setup);

            GUILayout.Space(6f);
            GUILayout.Label("Server files  ·  " + (dev ? "dev" : "prod"), EditorStyles.boldLabel);

            mainBuildSetup.Update();
            SerializedProperty settings = mainBuildSetup.FindProperty(nameof(MainBuildSetup.ServerFiles));
            DrawUrl(settings, nameof(MainBuildSetup.ServerFilesSettings.ProdUrl), "Prod", !dev);
            DrawUrl(settings, nameof(MainBuildSetup.ServerFilesSettings.DevUrl), "Dev", dev);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent("Folder", "Folder of the project holding the files to send (subfolders included, the .meta left out)"), s_rowStyle, GUILayout.Width(46f), GUILayout.Height(18f));
                EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.Folder)), GUIContent.none);
                using (new EditorGUI.DisabledScope(FolderAsset == null))
                {
                    if (GUILayout.Button(new GUIContent("Show", "Shows the folder in the Project window"), EditorStyles.miniButton, GUILayout.Width(44f), GUILayout.Height(18f)))
                    {
                        Selection.activeObject = FolderAsset;
                        EditorGUIUtility.PingObject(FolderAsset);
                    }
                }
            }
            mainBuildSetup.ApplyModifiedProperties();

            string url = dev ? Settings.DevUrl : Settings.ProdUrl;
            string folder = FolderPath;
            bool busy = s_request != null;
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(50f);
                using (new EditorGUI.DisabledScope(busy || string.IsNullOrEmpty(url) || folder == null))
                {
                    if (GUILayout.Button(new GUIContent("Send", "Zips the files of the folder and posts them to " + url), GUILayout.Height(22f)))
                    {
                        Send(url, folder, dev);
                    }
                }
                using (new EditorGUI.DisabledScope(busy || string.IsNullOrEmpty(url)))
                {
                    if (GUILayout.Button(new GUIContent("Delete on server", "Deletes the files on the server: DELETE on " + url), GUILayout.Height(22f)))
                    {
                        Delete(url, dev);
                    }
                }
                if (!string.IsNullOrEmpty(Settings.LocalCacheFolder))
                {
                    string cache = LocalCachePath;
                    if (GUILayout.Button(new GUIContent("Local cache", "Opens the folder where the game keeps the files it downloaded: " + cache), GUILayout.Height(22f)))
                    {
                        if (Directory.Exists(cache))
                        {
                            EditorUtility.RevealInFinder(cache);
                        }
                        else
                        {
                            Debug.Log("No local cache yet: " + cache);
                        }
                    }
                }
            }
            DrawStatus(busy, folder);
            DrawAssetPushes(settings, dev);
            DrawSettings(settings);
            mainBuildSetup.ApplyModifiedProperties();
        }

        /// one URL: the one used by the current setup is in bold
        private static void DrawUrl(SerializedProperty settings, string field, string name, bool used)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUIStyle style = used ? s_rowStyle : EditorStyles.miniLabel;
                GUILayout.Label(new GUIContent(name, used ? "URL used by the current setup" : "URL of the " + name.ToLowerInvariant() + " setups"), style, GUILayout.Width(46f), GUILayout.Height(18f));
                SerializedProperty property = settings.FindPropertyRelative(field);
                property.stringValue = EditorGUILayout.TextField(property.stringValue);
            }
        }

        private static string s_countedFolder;
        private static double s_countedAt;
        private static int s_counted;

        private static void DrawStatus(bool busy, string folder)
        {
            string text;
            Color color = EditorStyles.miniLabel.normal.textColor;
            if (busy)
            {
                float progress = s_request.method == UnityWebRequest.kHttpVerbPOST ? s_request.uploadProgress : s_request.downloadProgress;
                text = s_requestName + "… " + Mathf.RoundToInt(progress * 100f) + "%";
            }
            else if (!string.IsNullOrEmpty(s_lastResult))
            {
                text = s_lastResult;
                color = s_lastFailed ? new Color(1f, 0.4f, 0.35f) : new Color(0.25f, 0.75f, 0.3f);
            }
            else if (folder == null)
            {
                text = "Choose the folder of the files to send";
            }
            else
            {
                //counted every few seconds, not on each repaint
                if (s_countedFolder != folder || EditorApplication.timeSinceStartup - s_countedAt > 3.0)
                {
                    s_countedFolder = folder;
                    s_countedAt = EditorApplication.timeSinceStartup;
                    s_counted = Files(folder).Count;
                }
                text = s_counted + " files in " + Settings.Folder.RealPathWithoutFinalSlash;
            }
            GUIStyle style = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true, normal = { textColor = color } };
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(50f);
                GUILayout.Label(text, style);
            }
        }

        /// the assets that update something on the server by one of their methods: a row each (asset, method, Push)
        private static void DrawAssetPushes(SerializedProperty settings, bool dev)
        {
            GUILayout.Space(4f);
            GUILayout.Label(new GUIContent("Assets to push", "Assets that update something on the server by one of their methods: Push calls it for the "
                + (dev ? "dev" : "prod") + " server. The method takes no parameter, or a bool first (true: dev, false: prod)"), s_rowStyle);
            SerializedProperty list = settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.AssetPushes));
            for (int i = 0; i < list.arraySize; i++)
            {
                SerializedProperty element = list.GetArrayElementAtIndex(i);
                SerializedProperty target = element.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.AssetPush.Target));
                SerializedProperty method = element.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.AssetPush.Method));
                using (new EditorGUILayout.HorizontalScope())
                {
                    target.objectReferenceValue = EditorGUILayout.ObjectField(target.objectReferenceValue, typeof(Object), false);
                    List<MethodInfo> methods = PushMethods(target.objectReferenceValue);
                    string[] names = methods.ConvertAll(m => m.Name).ToArray();
                    int index = Array.IndexOf(names, method.stringValue);
                    using (new EditorGUI.DisabledScope(names.Length == 0))
                    {
                        string[] shown = names.Length == 0 ? new[] { "(no method)" } : index < 0 && !string.IsNullOrEmpty(method.stringValue) ? names.Append(method.stringValue + " (missing)").ToArray() : names;
                        int shownIndex = index >= 0 ? index : !string.IsNullOrEmpty(method.stringValue) && names.Length > 0 ? names.Length : 0;
                        int chosen = EditorGUILayout.Popup(shownIndex, shown, GUILayout.Width(150f));
                        if (names.Length > 0 && chosen < names.Length && (chosen != index))
                        {
                            method.stringValue = names[chosen];
                            index = chosen;
                        }
                    }
                    using (new EditorGUI.DisabledScope(index < 0))
                    {
                        if (GUILayout.Button(new GUIContent("Push", "Calls " + method.stringValue + " of the asset for the " + (dev ? "dev" : "prod") + " server"), EditorStyles.miniButton, GUILayout.Width(44f), GUILayout.Height(18f)))
                        {
                            Object asset = target.objectReferenceValue;
                            MethodInfo info = methods[index];
                            EditorApplication.delayCall += () => Push(asset, info, dev);
                        }
                    }
                    if (GUILayout.Button(new GUIContent("x", "Removes this asset from the list (nothing changes on the server)"), EditorStyles.miniButton, GUILayout.Width(20f), GUILayout.Height(18f)))
                    {
                        list.DeleteArrayElementAtIndex(i);
                        break;
                    }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Space(50f);
                if (GUILayout.Button(new GUIContent("+ Add an asset", "An asset with a method that updates something on the server"), EditorStyles.miniButton))
                {
                    list.InsertArrayElementAtIndex(list.arraySize);
                    SerializedProperty added = list.GetArrayElementAtIndex(list.arraySize - 1);
                    added.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.AssetPush.Target)).objectReferenceValue = null;
                    added.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.AssetPush.Method)).stringValue = string.Empty;
                }
            }
        }

        /// the methods of the class of the asset (and its parents, up to the classes of Unity) a Push can call: they
        /// return nothing and take no parameter, or a bool first and only optional ones after it
        private static List<MethodInfo> PushMethods(Object asset)
        {
            List<MethodInfo> methods = new List<MethodInfo>();
            if (asset == null)
            {
                return methods;
            }
            HashSet<string> names = new HashSet<string>();
            for (Type type = asset.GetType(); type != null && type.Assembly != typeof(Object).Assembly && type.Namespace?.StartsWith("UnityEngine") != true; type = type.BaseType)
            {
                foreach (MethodInfo method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (method.IsSpecialName || method.ContainsGenericParameters || method.ReturnType != typeof(void) || !IsPushSignature(method) || !names.Add(method.Name))
                    {
                        continue;
                    }
                    methods.Add(method);
                }
            }
            methods.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            return methods;
        }

        //the messages Unity sends to a ScriptableObject: never a push
        private static readonly HashSet<string> UNITY_MESSAGES = new HashSet<string> { "Awake", "OnEnable", "OnDisable", "OnDestroy", "OnValidate", "Reset" };

        private static bool IsPushSignature(MethodInfo method)
        {
            if (UNITY_MESSAGES.Contains(method.Name))
            {
                return false;
            }
            ParameterInfo[] parameters = method.GetParameters();
            for (int i = 0; i < parameters.Length; i++)
            {
                bool allowed = (i == 0 && parameters[i].ParameterType == typeof(bool)) || parameters[i].IsOptional;
                if (!allowed)
                {
                    return false;
                }
            }
            return true;
        }

        private static void Push(Object asset, MethodInfo method, bool dev)
        {
            if (asset == null)
            {
                return;
            }
            ParameterInfo[] parameters = method.GetParameters();
            bool takesServer = parameters.Length > 0 && parameters[0].ParameterType == typeof(bool);
            string server = takesServer ? Server(dev) : "the server";
            if (!EditorUtility.DisplayDialog("Push to " + (takesServer ? (dev ? "DEV" : "PROD") : "the server"), "Call " + method.Name + " of " + asset.name + " for " + server + "?", "Push", "Cancel"))
            {
                return;
            }
            object[] args = new object[parameters.Length];
            for (int i = 0; i < parameters.Length; i++)
            {
                args[i] = i == 0 && takesServer ? dev : Type.Missing;
            }
            Debug.Log("Server files: " + asset.name + "." + method.Name + " for " + server, asset);
            try
            {
                method.Invoke(asset, args);
            }
            catch (TargetInvocationException e)
            {
                Debug.LogException(e.InnerException ?? e, asset);
            }
        }

        private static bool s_showSettings;

        /// the login, the field of the zip and the local cache: set once per project
        private static void DrawSettings(SerializedProperty settings)
        {
            s_showSettings = LaunchInProd.IndentedFoldout(s_showSettings, new GUIContent("Settings (login, zip field, local cache)", "Saved in the MainBuildSetup asset. The password stays in the .env of the project"));
            if (!s_showSettings)
            {
                return;
            }
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.ZipField)));
            EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.User)));
            EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.UserHeader)));
            EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.PasswordHeader)));
            SerializedProperty key = settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.PasswordEnvKey));
            EditorGUILayout.PropertyField(key);
            if (!string.IsNullOrEmpty(key.stringValue) && EnvFile.Get(key.stringValue) == null)
            {
                EditorGUILayout.HelpBox("No " + key.stringValue + " in " + EnvFile.Path, MessageType.Warning);
            }
            SerializedProperty keyDev = settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.PasswordEnvKeyDev));
            EditorGUILayout.PropertyField(keyDev);
            if (!string.IsNullOrEmpty(keyDev.stringValue) && EnvFile.Get(keyDev.stringValue) == null)
            {
                EditorGUILayout.HelpBox("No " + keyDev.stringValue + " in " + EnvFile.Path, MessageType.Warning);
            }
            EditorGUILayout.PropertyField(settings.FindPropertyRelative(nameof(MainBuildSetup.ServerFilesSettings.LocalCacheFolder)));
            EditorGUI.indentLevel--;
        }

        private static Object FolderAsset
        {
            get
            {
                FolderReference folder = Settings.Folder;
                if (folder == null || string.IsNullOrEmpty(folder.Guid))
                {
                    return null;
                }
                return AssetDatabase.LoadAssetAtPath<Object>(AssetDatabase.GUIDToAssetPath(folder.Guid));
            }
        }

        /// the folder on the disk, or null when none is chosen (or it was deleted)
        private static string FolderPath
        {
            get
            {
                Object asset = FolderAsset;
                if (asset == null)
                {
                    return null;
                }
                string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", AssetDatabase.GetAssetPath(asset)));
                return Directory.Exists(path) ? path : null;
            }
        }

        private static string LocalCachePath => Path.Combine(Application.persistentDataPath, Settings.LocalCacheFolder.TrimStart('/', '\\'));

        private static List<string> Files(string folder)
        {
            List<string> files = new List<string>();
            foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(file);
                if (!name.EndsWith(".meta") && !name.StartsWith("."))
                {
                    files.Add(file);
                }
            }
            return files;
        }

        private static string Server(bool dev) => dev ? "the DEV server" : "the PROD server";

        private static void Send(string url, string folder, bool dev)
        {
            List<string> files = Files(folder);
            if (files.Count == 0)
            {
                EditorUtility.DisplayDialog("Server files", "No file to send in " + folder, "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Server files", "Send the " + files.Count + " files of " + Settings.Folder.RealPathWithoutFinalSlash + " to " + Server(dev) + "?\n\n" + url, "Send", "Cancel"))
            {
                return;
            }
            byte[] zip;
            using (MemoryStream stream = new MemoryStream())
            {
                using (ZipArchive archive = new ZipArchive(stream, ZipArchiveMode.Create, true))
                {
                    HashSet<string> names = new HashSet<string>();
                    foreach (string file in files)
                    {
                        //flat in the zip, as the server expects: two files of the same name in 2 subfolders, the first one is kept
                        string name = Path.GetFileName(file);
                        if (!names.Add(name))
                        {
                            Debug.LogWarning("Server files: " + name + " is twice in the folder, only the first one is sent (" + file + ")");
                            continue;
                        }
                        ZipArchiveEntry entry = archive.CreateEntry(name);
                        using (Stream entryStream = entry.Open())
                        using (FileStream fileStream = File.OpenRead(file))
                        {
                            fileStream.CopyTo(entryStream);
                        }
                    }
                }
                zip = stream.ToArray();
            }
            List<IMultipartFormSection> form = new List<IMultipartFormSection>
            {
                new MultipartFormFileSection(Settings.ZipField, zip, Settings.ZipField + ".zip", "application/zip")
            };
            Start(UnityWebRequest.Post(url, form), "Sending " + files.Count + " files (" + EditorUtility.FormatBytes(zip.Length) + ") to " + Server(dev), dev);
        }

        private static void Delete(string url, bool dev)
        {
            if (!EditorUtility.DisplayDialog("Server files", "Delete the files on " + Server(dev) + "?\n\n" + url, "Delete", "Cancel"))
            {
                return;
            }
            Start(UnityWebRequest.Delete(url), "Deleting the files on " + Server(dev), dev);
        }

        /// the password may go to this URL: https, or this computer (localhost)
        private static bool IsSafeForPassword(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri))
            {
                return false;
            }
            return uri.Scheme == Uri.UriSchemeHttps || uri.IsLoopback;
        }

        private static void Start(UnityWebRequest request, string name, bool dev)
        {
            string passwordKey = dev && !string.IsNullOrEmpty(Settings.PasswordEnvKeyDev) ? Settings.PasswordEnvKeyDev : Settings.PasswordEnvKey;
            if (!string.IsNullOrEmpty(passwordKey) && !IsSafeForPassword(request.url))
            {
                EditorUtility.DisplayDialog("Server files", "Not sent: the password would go in clear over the network to " + request.url
                    + "\nUse an https URL (or remove Password Env Key in the settings of this box).", "Ok");
                request.Dispose();
                return;
            }
            if (!string.IsNullOrEmpty(Settings.User))
            {
                request.SetRequestHeader(Settings.UserHeader, Settings.User);
            }
            if (!string.IsNullOrEmpty(passwordKey))
            {
                string password = EnvFile.Get(passwordKey);
                if (password == null)
                {
                    Debug.LogWarning("Server files: no " + passwordKey + " in " + EnvFile.Path + ", sent without password");
                }
                else
                {
                    request.SetRequestHeader(Settings.PasswordHeader, password);
                }
            }
            if (request.downloadHandler == null)
            {
                request.downloadHandler = new DownloadHandlerBuffer();
            }
            request.timeout = TIMEOUT;
            s_request = request;
            s_requestName = name;
            s_lastResult = null;
            Debug.Log("Server files: " + name + " (" + request.url + ")");
            request.SendWebRequest();
            EditorApplication.update -= Poll;
            EditorApplication.update += Poll;
        }

        private static void Poll()
        {
            if (s_request == null)
            {
                EditorApplication.update -= Poll;
                return;
            }
            InternalEditorUtility.RepaintAllViews();
            if (!s_request.isDone)
            {
                return;
            }
            EditorApplication.update -= Poll;
            string answer = s_request.downloadHandler != null ? s_request.downloadHandler.text : string.Empty;
            s_lastFailed = s_request.result != UnityWebRequest.Result.Success;
            s_lastResult = s_lastFailed
                ? s_requestName + ": failed (" + s_request.responseCode + " " + s_request.error + ")"
                : s_requestName + ": done";
            if (s_lastFailed)
            {
                Debug.LogError("Server files: " + s_lastResult + "\n" + answer);
            }
            else
            {
                Debug.Log("Server files: " + s_lastResult + "\n" + answer);
            }
            s_request.Dispose();
            s_request = null;
        }
    }
}
