using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// What Claude knows and can do here, under the top bar's button, so the person sees
    /// how much of the project and the editor it is connected to: the files it reads with every question (CLAUDE.md, _Claude/, the person's own
    /// rules), its skills, and what it is connected to (the editor, the requests bridge, builds, Chrome, MCP servers).
    /// Read from disk each time it opens: a few small folders, nothing kept.
    /// </summary>
    public static class ClaudeKnows
    {
        private const string MEMORY_DOCS = "https://code.claude.com/docs/en/memory";
        private const string SKILLS_DOCS = "https://code.claude.com/docs/en/skills";
        private const string MCP_DOCS = "https://code.claude.com/docs/en/mcp";
        private const string CHROME_URL = "https://claude.com/claude-in-chrome";

        private static string Home { get { return (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)); } }

        /// <summary>Paths compared without case on Windows ("c:\" and "C:\" are the same folder there)</summary>
        private static StringComparison PathCase
        {
            get { return (WindowsShell.IsWindows ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal); }
        }

        /// <summary>The panel over the window, under the button; a click beside it or Escape closes it</summary>
        public static void Open(VisualElement root, VisualElement button, Action setUp)
        {
            VisualElement backdrop = new VisualElement { focusable = true };
            backdrop.AddToClassList("proj-backdrop");
            ScrollView box = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            box.AddToClassList("knows-panel");
            Rect origin = root.worldBound;
            box.style.right = Mathf.Max(6, origin.xMax - button.worldBound.xMax);
            box.style.top = button.worldBound.yMax - origin.y + 6;
            Action close = () => backdrop.RemoveFromHierarchy();
            Fill(box, () => { close(); setUp(); });
            backdrop.Add(box);
            backdrop.RegisterCallback<ClickEvent>(e =>
            {
                if (e.target == backdrop)
                {
                    close();
                }
            });
            backdrop.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    close();
                    e.StopPropagation();
                }
            });
            root.Add(backdrop);
            backdrop.Focus();
        }

        private static void Fill(VisualElement box, Action setUp)
        {
            string repo = GuestClaude.WorkingFolder();
            VisualElement head = new VisualElement();
            head.AddToClassList("usage-head");
            head.Add(new Label("What Claude knows and can do here"));
            box.Add(head);
            ClaudeConnect.Status s = ClaudeConnect.Last;
            if (GuestChat.Active && s != null)
            {
                string who = ClaudeConnect.LooksLikeApiKey(ClaudeConnect.ApiKey) ? "an API key" : s.SignedIn ? s.Email + (string.IsNullOrEmpty(s.Plan) ? "" : $" ({s.Plan} plan)") : "?";
                box.Add(Note($"{s.Version.Replace(" (Claude Code)", "")} · Claude Code with {who}"));
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            else if (!GuestChat.Active)
            {
                box.Add(Note("Answers from the dashboard, with Claude Code on your Mac"));
            }
#endif

            // ---- what it is connected to ----
            // compact, the panel stays short: each ability a small box, what it does on hover
            Section(box, "Connected", MCP_DOCS);
            VisualElement tiles = new VisualElement();
            tiles.AddToClassList("knows-tiles");
            box.Add(tiles);
            tiles.Add(Tile(true, "Unity editor", "Sees the open scene, the selection and the console errors with each question"));
            tiles.Add(Tile(true, "Editor bridge", "Recompiles, runs tests, edits scenes, runs menu items, plays and profiles the game"));
#if UNITY_EDITOR_OSX || UNITY_EDITOR_WIN
            tiles.Add(Tile(true, "Drawings", "Draw on the screen (✎) to show Claude where"));
#endif
            tiles.Add(Tile(true, "Pictures & files", "Drop pictures, videos and files in the chat: Claude reads them"));
            bool builds = UnityEditor.Compilation.CompilationPipeline.GetAssemblies().Any(a => a.name == "UnityEssentials.BuildSetup.Editor" || a.name == "UnityEssentials.BuildSetup");
            tiles.Add(Tile(builds, "Builds", builds ? "Builds every platform from the build setups (Unity Essentials - Builds)" : "Add Unity Essentials - Builds to let Claude build"));
            string config = ReadUserConfig(); // ~/.claude.json, read once for the whole panel: it can be large
            bool chrome = ChromeConnected(config);
            tiles.Add(Tile(chrome, "Chrome", chrome ? "Claude in Chrome: opens pages, clicks, reads them" : "Not installed: click to see how", chrome ? (Action)null : () => Application.OpenURL(CHROME_URL)));
            foreach (string server in McpServers(repo, config))
            {
                tiles.Add(Tile(true, server, "MCP server"));
            }
            // ---- the files read with every question ----
            Section(box, "Files Claude reads", MEMORY_DOCS);
            string claudeMd = Path.Combine(repo, "CLAUDE.md");
            if (File.Exists(claudeMd))
            {
                box.Add(FileRow("CLAUDE.md", "The project's rules and map", claudeMd));
                // the files it imports (@path lines) and the rest of _Claude/
                HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFullPath(claudeMd) };
                foreach (string import in Imports(claudeMd, repo))
                {
                    if (shown.Add(import))
                    {
                        box.Add(FileRow(Relative(repo, import), File.Exists(import) ? "Imported by CLAUDE.md" : "Imported by CLAUDE.md, missing", import, File.Exists(import)));
                    }
                }
                string folder = Path.Combine(repo, "_Claude");
                if (Directory.Exists(folder))
                {
                    foreach (string doc in Directory.GetFiles(folder, "*.md").OrderBy(f => f))
                    {
                        if (shown.Add(Path.GetFullPath(doc)))
                        {
                            box.Add(FileRow(Relative(repo, doc), "Read when CLAUDE.md points to it", doc));
                        }
                    }
                }
            }
            else
            {
                box.Add(Row(false, "No CLAUDE.md yet", "Claude knows only the code. Click to let it set up the project.", setUp));
            }
            string own = Path.Combine(Home, ".claude", "CLAUDE.md");
            if (File.Exists(own))
            {
                box.Add(FileRow("Your own rules", "~/.claude/CLAUDE.md, for every project", own));
            }
            // this window's notes, learnt by trial and error in Unity: read before testing or filming, added to as it learns
            string knowledge = GuestClaude.KnowledgeFolder;
            if (knowledge != null)
            {
                box.Add(FileRow("Unity notes", "What Claude learnt testing and filming in Unity: read for those tasks, a line added each time it learns something", Path.Combine(knowledge, "README.md")));
            }

            // ---- skills: the project's, the person's, and those of the plugins installed for here ----
            List<(string name, string about, string path)> skills = Skills(Path.Combine(repo, ".claude", "skills"))
                .Concat(Skills(Path.Combine(Home, ".claude", "skills")))
                .Concat(PluginSkills(repo))
                .GroupBy(k => k.name).Select(g => g.First()).OrderBy(k => k.name).ToList();
            Section(box, $"Skills ({skills.Count})", SKILLS_DOCS);
            if (skills.Count == 0)
            {
                box.Add(Note("None yet: Claude Code's own abilities only."));
            }
            VisualElement chips = new VisualElement();
            chips.AddToClassList("knows-chips");
            box.Add(chips);
            foreach ((string name, string about, string path) in skills)
            {
                Label chip = new Label(name) { tooltip = about + "\n" + path };
                chip.AddToClassList("knows-chip");
                string at = path;
                chip.RegisterCallback<ClickEvent>(_ => ClaudeConnect.ShowFile(at));
                chips.Add(chip);
            }

            if (GuestChat.Active && GuestClaude.ReadOnlyHere)
            {
                box.Add(Note("This repository is read only for Claude (" + GuestClaude.READ_ONLY_FILE + "): it answers, it does not edit."));
            }
        }

        // ---- reading what is on disk ----

        /// <summary>The files a CLAUDE.md imports: its lines "@path" (relative to it, or ~/...)</summary>
        private static IEnumerable<string> Imports(string claudeMd, string repo)
        {
            foreach (string line in File.ReadAllLines(claudeMd))
            {
                Match m = Regex.Match(line.Trim(), "^@(\\S+)$");
                if (!m.Success)
                {
                    continue;
                }
                string path = m.Groups[1].Value;
                yield return (Path.GetFullPath(path.StartsWith("~/") ? Path.Combine(Home, path.Substring(2)) : Path.Combine(repo, path)));
            }
        }

        /// <summary>The skills of a folder: one sub-folder each, its SKILL.md's name and description</summary>
        private static IEnumerable<(string name, string about, string path)> Skills(string folder)
        {
            if (!Directory.Exists(folder))
            {
                yield break;
            }
            foreach (string dir in Directory.GetDirectories(folder))
            {
                string file = Path.Combine(dir, "SKILL.md");
                if (!File.Exists(file))
                {
                    continue;
                }
                string text = File.ReadAllText(file);
                string name = Front(text, "name");
                string about = Front(text, "description");
                yield return (string.IsNullOrEmpty(name) ? Path.GetFileName(dir) : name, Short(about), file);
            }
        }

        /// <summary>The skills of the plugins installed for every project, or for this one</summary>
        private static IEnumerable<(string name, string about, string path)> PluginSkills(string repo)
        {
            string list = Path.Combine(Home, ".claude", "plugins", "installed_plugins.json");
            if (!File.Exists(list))
            {
                yield break;
            }
            string json = File.ReadAllText(list);
            // {"scope": "user"|"project", "projectPath": "...", "installPath": "..."} per install: read without a JSON map type
            foreach (Match m in Regex.Matches(json, "\\{[^{}]*\"installPath\"\\s*:\\s*\"([^\"]+)\"[^{}]*\\}"))
            {
                string entry = m.Value;
                string scope = Regex.Match(entry, "\"scope\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                string project = Regex.Match(entry, "\"projectPath\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value;
                // JSON's "C:\\Users\\..." read back to single backslashes; Windows' paths ignore case
                string projectPath = string.IsNullOrEmpty(project) ? "" : Path.GetFullPath(project.Replace("\\\\", "\\"));
                bool here = scope == "user" || (projectPath.Length > 0 && (projectPath.StartsWith(repo, PathCase) || repo.StartsWith(projectPath, PathCase)));
                if (!here)
                {
                    continue;
                }
                foreach ((string name, string about, string path) skill in Skills(Path.Combine(m.Groups[1].Value.Replace("\\\\", "\\"), "skills")))
                {
                    yield return (skill);
                }
            }
        }

        /// <summary>The MCP servers Claude Code starts here: the person's, this project's in their settings, the repository's .mcp.json</summary>
        private static IEnumerable<string> McpServers(string repo, string json)
        {
            List<string> names = new List<string>();
            if (json != null)
            {
                names.AddRange(ServerNames(json, 0));
                // the project's key: on Windows Claude Code may write it with "/" or with "\\" (JSON's backslash), any case
                foreach (string key in new[] { repo.Replace("\\", "\\\\"), repo.Replace('\\', '/') }.Distinct())
                {
                    int at = json.IndexOf("\"" + key + "\"", PathCase);
                    if (at >= 0)
                    {
                        names.AddRange(ServerNames(json, at));
                        break;
                    }
                }
            }
            string mcp = Path.Combine(repo, ".mcp.json");
            if (File.Exists(mcp))
            {
                names.AddRange(ServerNames(File.ReadAllText(mcp), 0));
            }
            return (names.Distinct());
        }

        /// <summary>The keys of the first "mcpServers" object after a place in a JSON text</summary>
        private static IEnumerable<string> ServerNames(string json, int from)
        {
            int at = json.IndexOf("\"mcpServers\"", from, StringComparison.Ordinal);
            if (at < 0)
            {
                yield break;
            }
            int open = json.IndexOf('{', at);
            int depth = 0;
            for (int i = open; i >= 0 && i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"')
                {
                    int end = json.IndexOf('"', i + 1);
                    // a key directly inside mcpServers: a string at depth 1 followed by ':' and '{'
                    if (depth == 1 && end > 0 && Regex.IsMatch(json.Substring(end + 1, Math.Min(8, json.Length - end - 1)), "^\\s*:\\s*\\{"))
                    {
                        yield return (json.Substring(i + 1, end - i - 1));
                    }
                    i = end;
                }
                else if (c == '{')
                {
                    depth++;
                }
                else if (c == '}' && --depth == 0)
                {
                    yield break;
                }
            }
        }

        private static bool ChromeConnected(string config)
        {
            return (config != null && Regex.IsMatch(config, "\"cachedChromeExtensionInstalled\"\\s*:\\s*true"));
        }

        /// <summary>Claude Code's own settings of this person (~/.claude.json); null when there are none or they cannot be read</summary>
        private static string ReadUserConfig()
        {
            try
            {
                string path = Path.Combine(Home, ".claude.json");
                return (File.Exists(path) ? File.ReadAllText(path) : null);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: ~/.claude.json could not be read ({e.Message})");
                return (null);
            }
        }

        /// <summary>A field of a SKILL.md's front matter (between the first two "---" lines)</summary>
        private static string Front(string text, string field)
        {
            Match m = Regex.Match(text, "\\A---\\s*\\n(.*?)\\n---", RegexOptions.Singleline);
            if (!m.Success)
            {
                return ("");
            }
            Match f = Regex.Match(m.Groups[1].Value, "^" + field + ":[ \\t]*(.*)$((?:\\n[ \\t]+.*)*)", RegexOptions.Multiline);
            if (!f.Success)
            {
                return ("");
            }
            // "description: >" or "|": the text is on the indented lines under it
            string value = f.Groups[1].Value.Trim();
            if (value == "" || value == ">" || value == "|" || value == ">-" || value == "|-")
            {
                value = f.Groups[2].Value;
            }
            return (Regex.Replace(value, "\\s+", " ").Trim().Trim('"', '\''));
        }

        private static string Short(string s)
        {
            s = (s ?? "").Replace('\n', ' ').Trim();
            int dot = s.IndexOf(". ", StringComparison.Ordinal);
            if (dot > 0 && dot < 140)
            {
                s = s.Substring(0, dot + 1);
            }
            return (s.Length <= 140 ? s : s.Substring(0, 139) + "…");
        }

        private static string Relative(string repo, string path)
        {
            string full = Path.GetFullPath(path);
            return (full.StartsWith(repo, PathCase) ? full.Substring(repo.Length).TrimStart('/', '\\') : full.Replace(Home, "~"));
        }

        // ---- the rows ----

        private static void Section(VisualElement box, string title, string docs)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("usage-head");
            Label name = new Label(title);
            name.AddToClassList("knows-section");
            row.Add(name);
            Label link = new Label("?") { tooltip = docs };
            link.AddToClassList("usage-link");
            link.AddToClassList("knows-help");
            link.RegisterCallback<ClickEvent>(_ => Application.OpenURL(docs));
            row.Add(link);
            box.Add(row);
        }

        private static VisualElement FileRow(string name, string about, string path, bool on = true)
        {
            // one line each: what it is and where, on hover
            return (Row(on, name, null, on ? () => ClaudeConnect.ShowFile(path) : (Action)null, about + "\n" + path));
        }

        /// <summary>An ability as a small box: its dot, its name; what it does on hover</summary>
        private static VisualElement Tile(bool on, string name, string about, Action click = null)
        {
            VisualElement tile = new VisualElement { tooltip = about };
            tile.AddToClassList("knows-tile");
            VisualElement dot = new VisualElement();
            dot.AddToClassList("knows-dot");
            dot.EnableInClassList("knows-on", on);
            tile.Add(dot);
            Label n = new Label(name);
            n.AddToClassList("knows-tile-name");
            tile.Add(n);
            if (click != null)
            {
                tile.AddToClassList("knows-click");
                tile.RegisterCallback<ClickEvent>(_ => click());
            }
            return (tile);
        }

        private static VisualElement Row(bool on, string name, string about, Action click = null, string tooltip = null)
        {
            VisualElement row = new VisualElement { tooltip = tooltip ?? "" };
            row.AddToClassList("knows-row");
            VisualElement dot = new VisualElement();
            dot.AddToClassList("knows-dot");
            dot.EnableInClassList("knows-on", on);
            row.Add(dot);
            VisualElement text = new VisualElement();
            text.AddToClassList("knows-text");
            Label n = new Label(name);
            n.AddToClassList("knows-name");
            text.Add(n);
            if (!string.IsNullOrEmpty(about))
            {
                Label a = new Label(about);
                a.AddToClassList("knows-about");
                text.Add(a);
            }
            row.Add(text);
            if (click != null)
            {
                row.AddToClassList("knows-click");
                row.RegisterCallback<ClickEvent>(_ => click());
            }
            return (row);
        }

        private static Label Note(string text)
        {
            Label note = new Label(text);
            note.AddToClassList("usage-note");
            return (note);
        }
    }
}
