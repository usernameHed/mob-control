using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.UIElements;
using UnityEngine.UIElements.Experimental;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The dashboard's small Markdown (src/components/Ask.tsx, "A small Markdown"): paragraphs, headings, lists, quotes,
    /// fenced code, tables, `code`, **bold**, *italic*, links and pictures, drawn with UI Toolkit labels in rich text.
    /// Every label is selectable, so an answer can be copied as on the web.
    /// </summary>
    public static class MarkdownView
    {
        private static readonly Regex Heading = new Regex(@"^(#{1,4})\s+(.*)$");
        private static readonly Regex ListItem = new Regex(@"^(\s*)([-*+]|\d+[.)])\s+(.*)$");
        private static readonly Regex Picture = new Regex(@"^!\[([^\]]*)\]\(([^)\s]+)\)\s*$");
        private static readonly Regex TableRule = new Regex(@"^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?\s*$");
        private static readonly Regex Inline = new Regex(@"(`[^`]+`)|(\*\*[^*]+\*\*)|(!?\[[^\]]+\]\([^)\s]+\))|(https?://[^\s)<>]+)|(\*[^*\s][^*]*\*)|(_[^_\s][^_]*_)");

        public static VisualElement Render(string markdown)
        {
            VisualElement root = new VisualElement();
            root.AddToClassList("md");
            string[] lines = (markdown ?? "").Replace("\r\n", "\n").Split('\n');
            StringBuilder paragraph = new StringBuilder();

            void Flush()
            {
                if (paragraph.Length == 0)
                {
                    return;
                }
                root.Add(Text(paragraph.ToString().Trim(), "md-p"));
                paragraph.Clear();
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (line.TrimStart().StartsWith("```"))
                {
                    Flush();
                    string language = line.TrimStart().Substring(3).Trim().ToLowerInvariant();
                    StringBuilder code = new StringBuilder();
                    for (i++; i < lines.Length && !lines[i].TrimStart().StartsWith("```"); i++)
                    {
                        code.AppendLine(lines[i]);
                    }
                    root.Add(CodeBlock(code.ToString().TrimEnd('\n'), language));
                    continue;
                }
                if (line.TrimStart().StartsWith("|") && i + 1 < lines.Length && TableRule.IsMatch(lines[i + 1].Trim()))
                {
                    Flush();
                    List<string> rows = new List<string> { line };
                    for (i += 2; i < lines.Length && lines[i].TrimStart().StartsWith("|"); i++)
                    {
                        rows.Add(lines[i]);
                    }
                    i--;
                    root.Add(Table(rows));
                    continue;
                }
                if (string.IsNullOrWhiteSpace(line))
                {
                    Flush();
                    continue;
                }
                Match m;
                if ((m = Heading.Match(line)).Success)
                {
                    Flush();
                    root.Add(Text($"<b>{InlineRich(m.Groups[2].Value)}</b>", "md-h" + m.Groups[1].Value.Length, rich: true));
                    continue;
                }
                if ((m = Picture.Match(line.Trim())).Success)
                {
                    Flush();
                    // a video the dashboard keeps (an answer's video sent from the Mac): its card with a still, played in the viewer, not
                    // read as a picture (which failed and showed "Not available offline")
                    string src = m.Groups[2].Value;
                    root.Add(SentFile.Parse(src) is SentFile sent && !sent.IsPicture
                        ? (sent.IsVideo ? ClaudeChatWindow.PreviewCard(src, sent.name, true) : ClaudeChatWindow.FileChip(src, sent))
                        : Pictures.Element(src, 640, fit: true));
                    continue;
                }
                if ((m = ListItem.Match(line)).Success)
                {
                    Flush();
                    root.Add(ListRow(m.Groups[1].Value.Length, m.Groups[2].Value, m.Groups[3].Value));
                    continue;
                }
                if (line.StartsWith(">"))
                {
                    Flush();
                    root.Add(Text(InlineRich(line.TrimStart('>', ' ')), "md-quote", rich: true));
                    continue;
                }
                // a soft line break joins the paragraph, as Markdown does
                if (paragraph.Length > 0)
                {
                    paragraph.Append(' ');
                }
                paragraph.Append(InlineRich(line.Trim()));
            }
            Flush();
            return (root);
        }

        /// <summary>A label that keeps its text selectable and opens its links</summary>
        public static Label Text(string text, string cls, bool rich = true)
        {
            Label label = new Label(rich ? text : Escape(text)) { enableRichText = true };
            label.AddToClassList(cls);
            label.selection.isSelectable = true;
            label.RegisterCallback<PointerUpLinkTagEvent>(e => OpenLink(e.linkID, label));
            return (label);
        }

        // a file of this computer named in an answer, one click from it: "file:<path>" shows it (pinged in the Project window, else in the Finder), "preview:<path>" opens a
        // picture or a video in the chat's viewer
        private const string FILE_LINK = "file:", PREVIEW_LINK = "preview:";

        private static void OpenLink(string link, VisualElement from)
        {
            if (link.StartsWith(FILE_LINK))
            {
                ClaudeConnect.ShowFile(link.Substring(FILE_LINK.Length));
            }
            else if (link.StartsWith(PREVIEW_LINK))
            {
                MediaView.OpenFile(from, link.Substring(PREVIEW_LINK.Length));
            }
            else
            {
                Application.OpenURL(Absolute(link));
            }
        }

        // what each piece of an answer was found to name, so a redraw does not ask the disk again: at most FOUND_MOST
        // entries (emptied when full), and a "not found" asked again after NOT_FOUND_SECONDS (the file may be written since)
        private const int FOUND_MOST = 500;
        private const double NOT_FOUND_SECONDS = 10;
        private static readonly Dictionary<string, (string path, double at)> Found = new Dictionary<string, (string, double)>();

        /// <summary>The file or folder of this computer a piece of an answer names (absolute, ~/..., or from the repository
        /// or the Unity project, a ":line" after it allowed); null when it names none</summary>
        public static string LocalFile(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 400 || text.Contains("\n") || text.StartsWith("http"))
            {
                return (null);
            }
            double now = UnityEditor.EditorApplication.timeSinceStartup;
            if (Found.TryGetValue(text, out (string path, double at) known) && (known.path != null || now - known.at < NOT_FOUND_SECONDS))
            {
                return (known.path);
            }
            string path = Regex.Replace(text.Trim(), @":\d+(-\d+)?$", "");
            string found = null;
            // a piece like `a|b` or `<T>` is no path: on Windows Path.Combine throws on it (and broke the answer's drawing)
            if (path.IndexOfAny(System.IO.Path.GetInvalidPathChars()) >= 0 || path.IndexOfAny(new[] { '<', '>', '|', '"', '*', '?' }) >= 0)
            {
                Found[text] = (null, now);
                return (null);
            }
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string candidate in new[]
            {
                path,
                path.StartsWith("~/") ? System.IO.Path.Combine(home, path.Substring(2)) : null,
                System.IO.Path.Combine(GuestClaude.WorkingFolder(), path),
                System.IO.Path.Combine(Application.dataPath, "..", path),
            })
            {
                try
                {
                    if (candidate != null && (candidate.Contains("/") || candidate.Contains("\\")) && (System.IO.File.Exists(candidate) || System.IO.Directory.Exists(candidate)))
                    {
                        found = System.IO.Path.GetFullPath(candidate);
                        break;
                    }
                }
                catch (Exception)
                {
                    // not a path
                }
            }
            if (Found.Count >= FOUND_MOST)
            {
                Found.Clear();
            }
            Found[text] = (found, now);
            return (found);
        }

        private static readonly Regex Named = new Regex(@"`([^`]+)`|\]\(([^)]+)\)");

        /// <summary>The pictures and videos of this computer a text names (in `code` or as a link's address), each once</summary>
        public static IEnumerable<string> LocalMedia(string text)
        {
            HashSet<string> seen = new HashSet<string>();
            foreach (Match m in Named.Matches(text ?? ""))
            {
                string named = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
                if (named.StartsWith("/api/"))
                {
                    continue;
                }
                string path = LocalFile(named);
                if (path != null && IsMedia(path) && System.IO.File.Exists(path) && seen.Add(path))
                {
                    yield return (path);
                }
            }
        }

        public static bool IsMedia(string path)
        {
            return (MediaTypes.IsPicture(path) || MediaTypes.IsVideo(path));
        }

        public static bool IsVideo(string path)
        {
            if (SentFile.Parse(path) is SentFile sent)
            {
                return (sent.IsVideo); // "/api/upload/up_...?n=a.mp4&t=video%2Fmp4": its type says, not its end
            }
            return (MediaTypes.IsVideo(path));
        }

        /// <summary>A file named in an answer: its name a link that shows it, and a preview link for a picture or a video</summary>
        private static string FileLinks(string shown, string path)
        {
            string links = $"<link=\"{FILE_LINK}{path.Replace("\"", "%22")}\"><color=#e0b48a><u>{Escape(shown)}</u></color></link>";
            if (IsMedia(path))
            {
                links += $" <link=\"{PREVIEW_LINK}{path.Replace("\"", "%22")}\"><color=#4c7eff><u>▶ Preview</u></color></link>";
            }
            return (links);
        }

        private static VisualElement ListRow(int indent, string marker, string text)
        {
            VisualElement row = new VisualElement();
            row.AddToClassList("md-li");
            row.style.marginLeft = indent * 6;
            Label dot = new Label(char.IsDigit(marker[0]) ? marker : "•");
            dot.AddToClassList("md-li-mark");
            row.Add(dot);
            row.Add(Text(InlineRich(text), "md-li-text"));
            return (row);
        }

        private static VisualElement CodeBlock(string code, string language)
        {
            VisualElement box = new VisualElement();
            box.AddToClassList("md-code");
            box.Add(Text(code, "md-code-text", rich: false));
            // Copy and Run side by side under the block (as Claude's own chat): Copy on every block, Run on a command.
            // A "! " before a command is Claude Code's prompt prefix, not part of it: left out of both
            code = Regex.Replace(code, @"^\s*!\s+", "");
            VisualElement actions = new VisualElement();
            actions.AddToClassList("md-code-actions");
            box.Add(actions);
            Button copy = null;
            copy = new Button(() =>
            {
                UnityEditor.EditorGUIUtility.systemCopyBuffer = code.TrimEnd();
                copy.text = "Copied";
                copy.schedule.Execute(() => copy.text = "Copy").StartingIn(1500);
            }) { text = "Copy", tooltip = "Copy this to the clipboard" };
            copy.AddToClassList("md-code-run");
            actions.Add(copy);
            if (IsCommand(code, language))
            {
                // a command Claude asks the person to run: run in a terminal in front, where they see it run and answer its
                // questions, rather than copied there by hand. An answer may be led by what it read (a README, a web page):
                // the whole command is shown first, and runs only once the person says so
                string where = WindowsShell.IsWindows ? "PowerShell" : "Terminal";
                Button run = new Button(() => ConfirmAndRun(code, where)) { text = "Run in " + where };
                run.tooltip = $"Shows this command, then runs it in a new {where} window if you say so";
                run.AddToClassList("md-code-run");
                actions.Add(run);
            }
            return (box);
        }

        private static void ConfirmAndRun(string code, string where)
        {
            string command = code.TrimEnd();
            if (UnityEditor.EditorUtility.DisplayDialog($"Run this in {where}?", "Claude wrote this command. Run it only if you understand it and trust it:\n\n" + command, "Run", "Cancel"))
            {
                ClaudeConnect.RunInTerminal(command);
            }
        }

        private static readonly HashSet<string> ShellLanguages = new HashSet<string> { "bash", "sh", "zsh", "shell", "console", "terminal" };
        // the first words that make an unmarked block a command (Claude often leaves the language out of a one-line command)
        private static readonly HashSet<string> CommandWords = new HashSet<string>
        {
            "open", "cd", "git", "gh", "brew", "npm", "npx", "node", "python", "python3", "pip", "pip3", "curl", "xcrun", "xcodebuild",
            "unity", "sudo", "defaults", "tccutil", "chmod", "mkdir", "ls", "cat", "claude", "pod", "gem", "rsync", "cp", "mv", "killall",
        };

        /// <summary>A block marked as a shell, or unmarked and starting with a known command</summary>
        private static bool IsCommand(string code, string language)
        {
            if (ShellLanguages.Contains(language))
            {
                return (true);
            }
            if (language.Length > 0)
            {
                return (false);
            }
            string first = code.TrimStart();
            int end = first.IndexOfAny(new[] { ' ', '\t', '\n' });
            string word = end < 0 ? first : first.Substring(0, end);
            // a script by its path ("Assets/_Claude/build_agent.sh" send-server prod, ./run.sh, /usr/bin/...) is a command too
            return (CommandWords.Contains(word) || word.StartsWith("\"") || word.StartsWith("./") || word.StartsWith("/") || word.Contains(".sh"));
        }

        private static VisualElement Table(List<string> rows)
        {
            VisualElement table = new VisualElement();
            table.AddToClassList("md-table");
            for (int r = 0; r < rows.Count; r++)
            {
                VisualElement row = new VisualElement();
                row.AddToClassList("md-tr");
                if (r == 0)
                {
                    row.AddToClassList("md-th");
                }
                foreach (string cell in rows[r].Trim().Trim('|').Split('|'))
                {
                    row.Add(Text(InlineRich(cell.Trim()), "md-td"));
                }
                table.Add(row);
            }
            return (table);
        }

        /// <summary>Markdown's inline marks as TextCore rich text; everything else shown as typed (no stray tags)</summary>
        public static string InlineRich(string text)
        {
            StringBuilder sb = new StringBuilder();
            int at = 0;
            foreach (Match m in Inline.Matches(text))
            {
                sb.Append(Escape(text.Substring(at, m.Index - at)));
                string t = m.Value;
                if (m.Groups[1].Success)
                {
                    string inner = t.Substring(1, t.Length - 2);
                    string local = LocalFile(inner);
                    if (local != null)
                    {
                        sb.Append(FileLinks(inner, local));
                    }
                    else
                    {
                        sb.Append("<color=#e0b48a>").Append(Escape(inner)).Append("</color>");
                    }
                }
                else if (m.Groups[2].Success)
                {
                    // the inside parsed again: "**[name](url)**" is a bold link, not the brackets as typed
                    sb.Append("<b>").Append(InlineRich(t.Substring(2, t.Length - 4))).Append("</b>");
                }
                else if (m.Groups[3].Success)
                {
                    int close = t.IndexOf("](", StringComparison.Ordinal);
                    string label = t.Substring(t[0] == '!' ? 2 : 1, close - (t[0] == '!' ? 2 : 1)), url = t.Substring(close + 2, t.Length - close - 3);
                    string local = url.StartsWith("/api/") ? null : LocalFile(url);
                    sb.Append(local != null ? FileLinks(label, local) : Link(url, label));
                }
                else if (m.Groups[4].Success)
                {
                    sb.Append(Link(t, t));
                }
                else
                {
                    sb.Append("<i>").Append(InlineRich(t.Substring(1, t.Length - 2))).Append("</i>");
                }
                at = m.Index + m.Length;
            }
            sb.Append(Escape(text.Substring(at)));
            return (sb.ToString());
        }

        private static string Link(string url, string label)
        {
            return ($"<link=\"{url.Replace("\"", "%22")}\"><color=#4c7eff><u>{Escape(label)}</u></color></link>");
        }

        /// <summary>Text shown as typed: a "&lt;" in an answer (code, generics) must not start a rich text tag</summary>
        public static string Escape(string s)
        {
            return (string.IsNullOrEmpty(s) || s.IndexOf('<') < 0 ? s : "<noparse>" + s.Replace("</noparse>", "</ noparse>") + "</noparse>");
        }

        private static string Absolute(string url)
        {
#if !UNITYESSENTIALS_CLAUDE_STORE
            return (url.StartsWith("/") ? DashboardClient.BaseUrl + url : url);
#else
            return (url);
#endif
        }
    }
}
