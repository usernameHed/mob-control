#if UNITY_EDITOR_OSX
using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Unity started from the Hub has no LANG: the tools it runs get an ASCII terminal, and the pod install of the iOS
    /// build (External Dependency Manager, run inside the editor) fails ("Unicode Normalization not appropriate for
    /// ASCII-8BIT", "CocoaPods requires your terminal to be using UTF-8 encoding"), so the Xcode project has no Pods /
    /// workspace. Sets LANG and LC_ALL to UTF-8 in the editor only during an iOS build, and puts the old values back once
    /// the build is over. The scripts of this tool that run pod (Launch in Prod, the setup commands) export them themselves.
    /// </summary>
    public class CocoaPodsUtf8Environment : IPreprocessBuildWithReport
    {
        private const string UTF8_LOCALE = "en_US.UTF-8";
        private static readonly string[] s_names = { "LANG", "LC_ALL" };
        //the values before the build (null: not set), null when nothing to put back
        private static string[] s_before;

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.iOS || s_before != null)
            {
                return;
            }
            string[] before = new string[s_names.Length];
            bool changed = false;
            for (int i = 0; i < s_names.Length; i++)
            {
                before[i] = Environment.GetEnvironmentVariable(s_names[i]);
                if (string.IsNullOrEmpty(before[i]) || before[i].IndexOf("UTF-8", StringComparison.OrdinalIgnoreCase) < 0)
                {
                    Environment.SetEnvironmentVariable(s_names[i], UTF8_LOCALE);
                    changed = true;
                }
            }
            if (!changed)
            {
                return;
            }
            s_before = before;
            EditorApplication.delayCall -= RestoreAfterBuild;
            EditorApplication.delayCall += RestoreAfterBuild;
        }

        /// once the build is over (done, failed or canceled)
        private static void RestoreAfterBuild()
        {
            if (BuildPipeline.isBuildingPlayer)
            {
                EditorApplication.delayCall += RestoreAfterBuild;
                return;
            }
            if (s_before == null)
            {
                return;
            }
            for (int i = 0; i < s_names.Length; i++)
            {
                Environment.SetEnvironmentVariable(s_names[i], s_before[i]);
            }
            s_before = null;
        }
    }
}
#endif
