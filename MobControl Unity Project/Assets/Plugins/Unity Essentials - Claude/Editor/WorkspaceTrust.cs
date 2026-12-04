using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Claude Code asks whether to trust a folder when it opens in a terminal, but not when it runs headless (`claude -p`,
    /// as the local login runs it): a downloaded repository's hooks (.claude/settings.json, .claude/settings.local.json)
    /// and MCP servers (.mcp.json) would run as soon as Claude starts. Before the first local run in a repository that has
    /// any, one dialog lists the commands they run: Trust or Cancel. The answer is kept per repository and per content of
    /// those commands (asked again when they change). Unity's own MCP server, written by ProjectTools, is not listed.
    /// </summary>
    internal static class WorkspaceTrust
    {
        private const string PREF = "UnityEssentials.Claude.Trusted.";
        private const int SHOWN = 12;
        private static readonly string[] Settings = { ".claude/settings.json", ".claude/settings.local.json" };
        private static string s_declined; // the repository and its commands refused in this editor session

        /// <summary>
        /// True when Claude may start here: nothing runs on its start, or the person trusted these commands. A dialog asks
        /// the first time; <paramref name="asked"/> false (a send the person did not click, as a kept message going by
        /// itself) does not ask again what was refused in this session
        /// </summary>
        public static bool Check(bool asked)
        {
            string repo;
            List<string> commands;
            try
            {
                repo = GuestClaude.WorkingFolder();
                commands = StartupCommands(repo);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude chat: the project's Claude settings were not read ({e.Message})");
                return (true); // nothing could be read: nothing found to warn about
            }
            if (commands.Count == 0)
            {
                return (true);
            }
            string key = PREF + Hash128.Compute(repo);
            string hash = Hash128.Compute(string.Join("\n", commands)).ToString();
            if (EditorPrefs.GetString(key, "") == hash)
            {
                return (true);
            }
            if (!asked && s_declined == key + hash)
            {
                return (false);
            }
            string list = string.Join("\n", commands.Take(SHOWN).Select(c => "• " + ClaudeText.Short(c, 160)));
            if (commands.Count > SHOWN)
            {
                list += $"\n… and {commands.Count - SHOWN} more";
            }
            bool trusted = EditorUtility.DisplayDialog("Trust this project?",
                $"This project runs these commands when Claude starts:\n\n{list}\n\nThey come from {repo}. Trust this project?",
                "Trust", "Cancel");
            if (trusted)
            {
                EditorPrefs.SetString(key, hash);
                s_declined = null;
            }
            else
            {
                s_declined = key + hash;
            }
            return (trusted);
        }

        /// <summary>What runs when Claude starts in this folder: its hooks, then its MCP servers other than Unity's own</summary>
        private static List<string> StartupCommands(string repo)
        {
            List<string> found = new List<string>();
            foreach (string name in Settings)
            {
                string text = ReadOrNull(Path.Combine(repo, name));
                if (text == null || !text.Contains("\"hooks\""))
                {
                    continue;
                }
                Dictionary<string, object> settings = Json.Parse(text) as Dictionary<string, object>;
                if (settings == null)
                {
                    found.Add($"hooks in {name} (the file could not be read)");
                    continue;
                }
                if (!settings.TryGetValue("hooks", out object hooks) || !(hooks is Dictionary<string, object> events))
                {
                    continue;
                }
                foreach (KeyValuePair<string, object> e in events)
                {
                    List<string> commands = new List<string>();
                    CollectCommands(e.Value, commands);
                    found.AddRange(commands.Select(c => $"{e.Key} hook ({name}): {c}"));
                }
            }
            string mcpText = ReadOrNull(Path.Combine(repo, ".mcp.json"));
            if (mcpText != null)
            {
                Dictionary<string, object> mcp = Json.Parse(mcpText) as Dictionary<string, object>;
                if (mcp == null)
                {
                    found.Add("MCP servers in .mcp.json (the file could not be read)");
                }
                else if (mcp.TryGetValue("mcpServers", out object servers) && servers is Dictionary<string, object> named)
                {
                    foreach (KeyValuePair<string, object> server in named)
                    {
                        if (server.Key == ProjectTools.MCP_NAME)
                        {
                            continue; // Unity's own, written by this window's setup
                        }
                        found.Add($"MCP server \"{server.Key}\" (.mcp.json): {Describe(server.Value as Dictionary<string, object>)}");
                    }
                }
            }
            return (found);
        }

        private static void CollectCommands(object node, List<string> into)
        {
            if (node is Dictionary<string, object> map)
            {
                foreach (KeyValuePair<string, object> pair in map)
                {
                    if (pair.Key == "command" && pair.Value is string command)
                    {
                        into.Add(command);
                    }
                    else
                    {
                        CollectCommands(pair.Value, into);
                    }
                }
            }
            else if (node is List<object> list)
            {
                foreach (object item in list)
                {
                    CollectCommands(item, into);
                }
            }
        }

        private static string Describe(Dictionary<string, object> server)
        {
            if (server == null)
            {
                return ("?");
            }
            if (server.TryGetValue("command", out object command) && command is string run)
            {
                string args = server.TryGetValue("args", out object a) && a is List<object> list ? " " + string.Join(" ", list.Select(x => x?.ToString() ?? "")) : "";
                return (run + args);
            }
            return (server.TryGetValue("url", out object url) && url is string address ? address : "?");
        }

        private static string ReadOrNull(string path)
        {
            return (File.Exists(path) ? File.ReadAllText(path) : null);
        }

        /// <summary>A small JSON reader: objects as dictionaries, arrays as lists, strings, numbers as double, bools, null.
        /// Null for a text it cannot read</summary>
        private static class Json
        {
            public static object Parse(string text)
            {
                try
                {
                    int i = 0;
                    object value = Value(text, ref i);
                    Space(text, ref i);
                    return (i == text.Length ? value : null);
                }
                catch (Exception)
                {
                    return (null);
                }
            }

            private static void Space(string s, ref int i)
            {
                while (i < s.Length && char.IsWhiteSpace(s[i]))
                {
                    i++;
                }
            }

            private static object Value(string s, ref int i)
            {
                Space(s, ref i);
                char c = s[i];
                if (c == '{')
                {
                    Dictionary<string, object> map = new Dictionary<string, object>();
                    i++;
                    Space(s, ref i);
                    if (s[i] == '}')
                    {
                        i++;
                        return (map);
                    }
                    while (true)
                    {
                        Space(s, ref i);
                        string key = Text(s, ref i);
                        Space(s, ref i);
                        Expect(s, ref i, ':');
                        map[key] = Value(s, ref i);
                        Space(s, ref i);
                        if (s[i] == ',')
                        {
                            i++;
                            continue;
                        }
                        Expect(s, ref i, '}');
                        return (map);
                    }
                }
                if (c == '[')
                {
                    List<object> list = new List<object>();
                    i++;
                    Space(s, ref i);
                    if (s[i] == ']')
                    {
                        i++;
                        return (list);
                    }
                    while (true)
                    {
                        list.Add(Value(s, ref i));
                        Space(s, ref i);
                        if (s[i] == ',')
                        {
                            i++;
                            continue;
                        }
                        Expect(s, ref i, ']');
                        return (list);
                    }
                }
                if (c == '"')
                {
                    return (Text(s, ref i));
                }
                if (Word(s, ref i, "true"))
                {
                    return (true);
                }
                if (Word(s, ref i, "false"))
                {
                    return (false);
                }
                if (Word(s, ref i, "null"))
                {
                    return (null);
                }
                int start = i;
                while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0)
                {
                    i++;
                }
                if (i == start)
                {
                    throw new FormatException("unexpected character");
                }
                return (double.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture));
            }

            private static bool Word(string s, ref int i, string word)
            {
                if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0)
                {
                    return (false);
                }
                i += word.Length;
                return (true);
            }

            private static void Expect(string s, ref int i, char c)
            {
                if (s[i] != c)
                {
                    throw new FormatException($"'{c}' expected");
                }
                i++;
            }

            private static string Text(string s, ref int i)
            {
                Expect(s, ref i, '"');
                StringBuilder b = new StringBuilder();
                while (s[i] != '"')
                {
                    char c = s[i++];
                    if (c != '\\')
                    {
                        b.Append(c);
                        continue;
                    }
                    char e = s[i++];
                    switch (e)
                    {
                        case 'n': b.Append('\n'); break;
                        case 't': b.Append('\t'); break;
                        case 'r': b.Append('\r'); break;
                        case 'b': b.Append('\b'); break;
                        case 'f': b.Append('\f'); break;
                        case 'u': b.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber)); i += 4; break;
                        default: b.Append(e); break;
                    }
                }
                i++;
                return (b.ToString());
            }
        }
    }
}
