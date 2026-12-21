using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// The .env of the project (next to Assets, out of git): KEY=value lines, same format as Unity Essentials - Env.
    /// Holds the secrets of the tool (Epic client secret, Steam and Android keystore passwords...). Read once and kept
    /// until the file changes (the inspector asks for it on every repaint). The secrets of the tool are never copied into
    /// a build: a setup that copies the .env into the game (a server that needs its keys) gets it without them
    /// (WithoutToolSecrets).
    /// </summary>
    public static class EnvFile
    {
        private static Dictionary<string, string> s_values;
        private static DateTime s_readTime;
        private static bool s_gitChecked;

        public static string Path => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", ".env"));

        public static Dictionary<string, string> Read()
        {
            string path = Path;
            DateTime time = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (s_values != null && time == s_readTime)
            {
                return s_values;
            }
            s_readTime = time;
            s_values = new Dictionary<string, string>();
            if (time == DateTime.MinValue)
            {
                return s_values;
            }
            foreach (string line in File.ReadAllLines(path))
            {
                int equal = line.IndexOf('=');
                if (line.TrimStart().StartsWith("#") || equal <= 0)
                {
                    continue;
                }
                s_values[line.Substring(0, equal).Trim()] = line.Substring(equal + 1).Trim().Trim('"', '\'');
            }
            return s_values;
        }

        public static string Get(string key)
        {
            return !string.IsNullOrEmpty(key) && Read().TryGetValue(key, out string value) ? value : null;
        }

        /// sets KEY=value: replaces the line of the key, else adds it at the end (the other lines are kept as they are)
        public static void Set(string key, string value)
        {
            List<string> lines = File.Exists(Path) ? new List<string>(File.ReadAllLines(Path)) : new List<string>();
            int index = lines.FindIndex(line => KeyOf(line) == key);
            string entry = key + "=" + value;
            if (index >= 0)
            {
                lines[index] = entry;
            }
            else
            {
                lines.Add(entry);
            }
            File.WriteAllLines(Path, lines);
            s_values = null;
            WarnIfNotIgnoredByGit();
        }

        /// the keys of the .env the tool itself uses for its secrets (store passwords and keys), from the settings
        public static HashSet<string> ToolSecretKeys()
        {
            HashSet<string> keys = new HashSet<string>();
            MainBuildSetup main = MainBuildSetup.Instance;
            if (main == null)
            {
                return keys;
            }
            MainBuildSetup.StoresSettings stores = main.Stores;
            foreach (string key in new[] { stores.EpicClientIdEnvKey, stores.EpicClientSecretEnvKey, stores.SteamPasswordEnvKey,
                stores.AndroidKeystorePassEnvKey, stores.AndroidKeyAliasPassEnvKey, main.ServerFiles.PasswordEnvKey })
            {
                if (!string.IsNullOrEmpty(key))
                {
                    keys.Add(key);
                }
            }
            return keys;
        }

        /// the lines of a .env without the secrets of the tool: what a build may hold
        public static string[] WithoutToolSecrets(IEnumerable<string> lines)
        {
            HashSet<string> secrets = ToolSecretKeys();
            return lines.Where(line => !secrets.Contains(KeyOf(line))).ToArray();
        }

        private static string KeyOf(string line)
        {
            int equal = line.IndexOf('=');
            return line.TrimStart().StartsWith("#") || equal <= 0 ? null : line.Substring(0, equal).Trim();
        }

        /// once per session: a warning when git would commit the .env (the project is a git repo and .env is not ignored)
        private static void WarnIfNotIgnoredByGit()
        {
            if (s_gitChecked)
            {
                return;
            }
            s_gitChecked = true;
            try
            {
                string folder = System.IO.Path.GetDirectoryName(Path);
                ProcessStartInfo start = new ProcessStartInfo("git", "check-ignore -q .env")
                {
                    WorkingDirectory = folder,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process git = Process.Start(start))
                {
                    if (git == null || !git.WaitForExit(3000))
                    {
                        return;
                    }
                    //0: ignored, 1: not ignored, 128: not a repo (or no git)
                    if (git.ExitCode == 1)
                    {
                        Debug.LogWarning("Builds: " + Path + " holds passwords and is not ignored by git. Add the line .env to your .gitignore so it is never committed.");
                    }
                }
            }
            catch (Exception)
            {
                //no git on this computer: nothing to check
            }
        }
    }
}
