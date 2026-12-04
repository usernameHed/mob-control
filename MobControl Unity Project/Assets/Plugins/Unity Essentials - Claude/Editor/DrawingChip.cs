using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A drawing in the chat: its picture and its note (DrawingReader) travel as two attachments, the note right after the
    /// picture, and show as one chip ("not just a screenshot, a drawing info"): the picture marked
    /// "Drawing" with what it shows under it, read from the note's file name. Opened big, the viewer shows the note beside it.
    /// </summary>
    internal static class DrawingChip
    {
        private const string PREFIX = "Drawing ";
        private const string SEPARATOR = " - ";
        private static readonly string Folder = ClaudePaths.In("drawings");
        private static readonly Dictionary<string, string> NoteOfPicture = new Dictionary<string, string>(); // picture address: note name or address

        /// <summary>A file name made by DrawingReader: "Drawing 1130-134501 - Scene view, Cylinder.md"</summary>
        public static bool IsNote(string name)
        {
            return (!string.IsNullOrEmpty(name) && name.StartsWith(PREFIX) && name.EndsWith(".md") && name.Contains(SEPARATOR));
        }

        private static string Summary(string name)
        {
            int at = name.IndexOf(SEPARATOR, StringComparison.Ordinal) + SEPARATOR.Length;
            return (name.Substring(at, name.Length - at - 3));
        }

        /// <param name="note">the note's address once uploaded, or its file name while it still goes up</param>
        public static VisualElement Element(string picture, string note, string noteName, float height)
        {
            NoteOfPicture[picture] = note;
            VisualElement chip = new VisualElement();
            chip.AddToClassList("drawing-chip");
            VisualElement frame = new VisualElement();
            frame.AddToClassList("drawing-frame");
            frame.Add(Pictures.Element(picture, 200, height: height));
            Label badge = new Label("✎ Drawing") { pickingMode = PickingMode.Ignore };
            badge.AddToClassList("drawing-badge");
            frame.Add(badge);
            chip.Add(frame);
            Label caption = new Label(Summary(noteName)) { tooltip = "What the drawing shows, read when it was drawn: click the picture for the whole note" };
            caption.AddToClassList("drawing-caption");
            chip.Add(caption);
            return (chip);
        }

        /// <summary>The note of the picture at this address, or null when it is not a drawing</summary>
        public static string NoteOf(string picture)
        {
            return (picture != null && NoteOfPicture.TryGetValue(picture, out string note) ? note : null);
        }

        /// <summary>The note's words: from this computer's copy when it was drawn here, else from the dashboard</summary>
        public static async void Load(string note, Action<string> done)
        {
            string name = SentFile.Parse(note)?.name ?? note;
            int end = name.IndexOf(SEPARATOR, StringComparison.Ordinal);
            string local = end > PREFIX.Length ? Path.Combine(Folder, name.Substring(PREFIX.Length, end - PREFIX.Length), name) : "";
            try
            {
                done(File.Exists(local) ? File.ReadAllText(local) : Encoding.UTF8.GetString(await DashboardClient.GetBytes(note)));
            }
            catch (Exception)
            {
                done("The drawing's note is not available offline.");
            }
        }
    }
}
