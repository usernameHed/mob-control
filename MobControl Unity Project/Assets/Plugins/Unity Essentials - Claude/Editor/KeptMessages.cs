using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Messages written while Claude answers are kept and joined into one for Claude, yet each stays its own bubble on
    /// screen (dashboard repo, src/lib/askKept.ts): set apart by a "---" line, each naming its pictures by their place in
    /// the joined list ("[Picture 3]", "[Pictures 1-2]"). The same format, so a message kept here shows on the phone.
    /// </summary>
    public static class KeptMessages
    {
        private const string SEPARATOR = "\n\n---\n\n";
        private static readonly Regex PictureLabel = new Regex(@"^\[Pictures? (\d+)(?:-(\d+))?\]\s*");

        /// <summary>One message of a joined question, with its own pictures</summary>
        public struct Part
        {
            public string text;
            public List<string> pics;
        }

        /// <summary>`before` (kept so far, or none) with one more message joined</summary>
        public static KeptNext Join(KeptNext before, string text, List<string> pics)
        {
            if (before == null || before.IsEmpty)
            {
                return (new KeptNext { text = text, pics = new List<string>(pics) });
            }
            List<Part> parts = Split(before.text, before.pics);
            parts.Add(new Part { text = text, pics = pics });
            int at = 1;
            List<string> texts = new List<string>();
            foreach (Part p in parts)
            {
                int n = p.pics.Count;
                string label = n == 0 ? null : n == 1 ? $"[Picture {at}]" : $"[Pictures {at}-{at + n - 1}]";
                texts.Add(label == null ? p.text : string.IsNullOrEmpty(p.text) ? label : label + " " + p.text);
                at += n;
            }
            return (new KeptNext { text = string.Join(SEPARATOR, texts), pics = parts.SelectMany(p => p.pics).ToList() });
        }

        /// <summary>The messages a kept or sent question was joined from, each with its own pictures; one alone stays whole</summary>
        public static List<Part> Split(string text, List<string> pics)
        {
            text = text ?? "";
            pics = pics ?? new List<string>();
            if (!text.Contains(SEPARATOR))
            {
                return (new List<Part> { new Part { text = text, pics = pics } });
            }
            return (text.Split(new[] { SEPARATOR }, System.StringSplitOptions.None).Select(part =>
            {
                Match m = PictureLabel.Match(part);
                if (!m.Success)
                {
                    return (new Part { text = part, pics = new List<string>() });
                }
                int from = int.Parse(m.Groups[1].Value), to = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : from;
                return (new Part { text = part.Substring(m.Length), pics = pics.Skip(from - 1).Take(to - from + 1).ToList() });
            }).ToList());
        }
    }
}
