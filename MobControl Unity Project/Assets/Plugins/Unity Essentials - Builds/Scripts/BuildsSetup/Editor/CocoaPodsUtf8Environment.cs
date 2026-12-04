#if UNITY_EDITOR_OSX
using System;
using UnityEditor;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// Unity started from the Hub has no LANG: the tools it runs get an ASCII terminal, and the pod install of the iOS
    /// build (External Dependency Manager) fails ("Unicode Normalization not appropriate for ASCII-8BIT", "CocoaPods
    /// requires your terminal to be using UTF-8 encoding"), so the Xcode project has no Pods / workspace.
    /// Sets LANG (and LC_ALL) to UTF-8 in the process of the editor: every tool started from it gets them
    /// </summary>
    [InitializeOnLoad]
    public static class CocoaPodsUtf8Environment
    {
        private const string UTF8_LOCALE = "en_US.UTF-8";

        static CocoaPodsUtf8Environment()
        {
            SetIfNotUtf8("LANG");
            SetIfNotUtf8("LC_ALL");
        }

        private static void SetIfNotUtf8(string name)
        {
            string value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrEmpty(value) || value.IndexOf("UTF-8", StringComparison.OrdinalIgnoreCase) < 0)
            {
                Environment.SetEnvironmentVariable(name, UTF8_LOCALE);
            }
        }
    }
}
#endif
