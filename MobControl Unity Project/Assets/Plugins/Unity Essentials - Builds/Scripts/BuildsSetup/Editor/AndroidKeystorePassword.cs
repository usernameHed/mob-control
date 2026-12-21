using UnityEditor;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Unity forgets the passwords of the Android keystore at each restart of the editor. When they are empty (and the
    /// project signs with its own keystore), they are filled in Publishing Settings from the .env of the project
    /// (keys: MainBuildSetup.Stores.AndroidKeystorePassEnvKey / AndroidKeyAliasPassEnvKey): at the load of the editor
    /// on Android, on a switch to Android, and from the box "Launch in Prod". Not in the .env yet: the box asks them
    /// once, saves them in the .env, then fills them.
    /// </summary>
    [InitializeOnLoad]
    public static class AndroidKeystorePassword
    {
        //the passwords were filled from the .env in this session (shown in green in the box)
        private const string FILLED_KEY = "AndroidKeystorePassword.Filled";
        private static string s_keystorePass = string.Empty;
        private static string s_aliasPass = string.Empty;

        static AndroidKeystorePassword()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android)
                {
                    FillFromEnv();
                }
            };
        }

        private static MainBuildSetup.StoresSettings Stores => MainBuildSetup.Instance.Stores;
        private static bool IsNeeded => PlayerSettings.Android.useCustomKeystore;
        private static bool IsMissing => string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) || string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass);

        /// fills the empty passwords from the .env. Returns false when the .env has no password for the keystore
        public static bool FillFromEnv()
        {
            if (!IsNeeded || !IsMissing || MainBuildSetup.Instance == null)
            {
                return true;
            }
            string keystore = EnvFile.Get(Stores.AndroidKeystorePassEnvKey);
            if (string.IsNullOrEmpty(keystore))
            {
                return false;
            }
            string alias = EnvFile.Get(Stores.AndroidKeyAliasPassEnvKey);
            PlayerSettings.Android.keystorePass = keystore;
            PlayerSettings.Android.keyaliasPass = string.IsNullOrEmpty(alias) ? keystore : alias;
            SessionState.SetBool(FILLED_KEY, true);
            Debug.Log("Android: keystore passwords filled in Publishing Settings (from the .env)");
            return true;
        }

        /// the passwords are needed and still empty after a try from the .env (on Layout only, so the Layout and the
        /// Repaint draw the same controls)
        public static bool IsMissingAfterEnv()
        {
            if (!IsNeeded)
            {
                return false;
            }
            if (IsMissing && Event.current != null && Event.current.type == EventType.Layout)
            {
                FillFromEnv();
            }
            return IsMissing;
        }

        /// in the Android box of Launch in Prod: green once filled from the .env
        public static void DrawStatus()
        {
            if (IsNeeded && !IsMissingAfterEnv() && SessionState.GetBool(FILLED_KEY, false))
            {
                GUIStyle green = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = new Color(0.25f, 0.75f, 0.3f) } };
                GUILayout.Label("✓ Keystore password filled in Publishing Settings (from the .env)", green);
            }
        }

        /// in the red reminder at the top of the tool: the fields to give the passwords once (saved in the .env)
        public static void DrawPasswordFields()
        {
            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            s_keystorePass = EditorGUILayout.PasswordField(new GUIContent("Keystore password", PlayerSettings.Android.keystoreName), s_keystorePass);
            s_aliasPass = EditorGUILayout.PasswordField(new GUIContent("Alias password", "Key alias " + PlayerSettings.Android.keyaliasName + ". Empty: the same as the keystore"), s_aliasPass);
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(s_keystorePass)))
            {
                if (GUILayout.Button("Save in the .env and fill (Enter)") || (enter && !string.IsNullOrEmpty(s_keystorePass)))
                {
                    Save();
                    GUIUtility.ExitGUI();
                }
            }
        }

        private static void Save()
        {
            if (MainBuildSetup.Instance == null)
            {
                return;
            }
            EnvFile.Set(Stores.AndroidKeystorePassEnvKey, s_keystorePass);
            if (!string.IsNullOrEmpty(s_aliasPass))
            {
                EnvFile.Set(Stores.AndroidKeyAliasPassEnvKey, s_aliasPass);
            }
            s_keystorePass = string.Empty;
            s_aliasPass = string.Empty;
            GUI.FocusControl(null);
            FillFromEnv();
        }
    }

    /// fills the Android keystore passwords on a switch to Android (build tool or Build Profiles)
    public class AndroidKeystorePasswordOnSwitch : UnityEditor.Build.IActiveBuildTargetChanged
    {
        public int callbackOrder => 0;

        public void OnActiveBuildTargetChanged(BuildTarget previousTarget, BuildTarget newTarget)
        {
            if (newTarget == BuildTarget.Android)
            {
                AndroidKeystorePassword.FillFromEnv();
            }
        }
    }
}
