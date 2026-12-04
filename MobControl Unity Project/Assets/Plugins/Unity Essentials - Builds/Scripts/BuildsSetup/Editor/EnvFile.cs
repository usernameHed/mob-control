using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace UnityEssentials.BuildSetup
{
    /// <summary>
    /// The .env of the project (next to Assets, out of git): KEY=value lines, same format as Unity Essentials - Env.
    /// Holds the secrets of the tool (Epic client secret, Android keystore passwords...).
    /// </summary>
    public static class EnvFile
    {
        public static string Path => System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", ".env"));

        public static Dictionary<string, string> Read()
        {
            Dictionary<string, string> values = new Dictionary<string, string>();
            if (!File.Exists(Path))
            {
                return values;
            }
            foreach (string line in File.ReadAllLines(Path))
            {
                int equal = line.IndexOf('=');
                if (line.TrimStart().StartsWith("#") || equal <= 0)
                {
                    continue;
                }
                values[line.Substring(0, equal).Trim()] = line.Substring(equal + 1).Trim().Trim('"', '\'');
            }
            return values;
        }

        public static string Get(string key)
        {
            return !string.IsNullOrEmpty(key) && Read().TryGetValue(key, out string value) ? value : null;
        }

        /// sets KEY=value: replaces the line of the key, else adds it at the end (the other lines are kept as they are)
        public static void Set(string key, string value)
        {
            List<string> lines = File.Exists(Path) ? new List<string>(File.ReadAllLines(Path)) : new List<string>();
            int index = lines.FindIndex(line => !line.TrimStart().StartsWith("#") && line.IndexOf('=') > 0 && line.Substring(0, line.IndexOf('=')).Trim() == key);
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
        }
    }
}
