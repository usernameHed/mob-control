// Files with a question: the file picker, the drawing, uploads, drops on the window and pasted pictures.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace UnityEssentials.Claude
{
    public partial class ClaudeChatWindow
    {
        // ---- Files with a question: a picture goes as it is, anything else (a video, a PDF, a zip) is uploaded and goes
        // as a file chip, as the dashboard's ("I cannot add a video or a file here?") ----

        private const string UPLOADING = "uploading:"; // a file on its way up holds its place in the box until it has an address
#if !UNITYESSENTIALS_CLAUDE_STORE
#endif

        private const string LAST_FOLDER_PREF = "UnityEssentials.Claude.LastFolder";
        private Button _drawButton;
        private ClaudeTalk _talk;

        /// <summary>"+": the picker opens where the last file was taken, the Desktop the first time; several
        /// files can be picked at once</summary>
        private async void AttachFile()
        {
            string folder = EditorPrefs.GetString(LAST_FOLDER_PREF, "");
            if (!Directory.Exists(folder))
            {
                folder = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
            }
            List<string> paths = await FilePicker.Pick("Add pictures, videos or any files", folder);
            if (paths.Count == 0)
            {
                return;
            }
            EditorPrefs.SetString(LAST_FOLDER_PREF, Path.GetDirectoryName(paths[0]));
            foreach (string path in paths)
            {
                AddFile(path);
            }
        }

        /// <summary>"✎": the screen captured and drawn on (while a clip is recorded: live drawing on it, see ScreenRecorder); the result joins the question as a picture, and right after it
        /// the note of what the drawing shows (uploaded as a file: Claude reads it, the chat shows both as one chip)</summary>
        private void DrawOnScreen()
        {
            if (ScreenRecorder.Filming)
            {
                // while it films: live strokes on the recording (filmed with it), not a frozen picture; again: back to normal
                ScreenRecorder.SetLiveDrawing(!ScreenRecorder.LiveDrawing);
                ShowRecording();
                return;
            }
            // the drawing covers the screen, this button included (its picture): a click there again cancels, as a toggle
            Rect button = _drawButton.worldBound;
            button.position += position.position;
            ScreenDrawWindow.Begin((picture, note) =>
            {
                AddFile(picture);
                if (note != null)
                {
                    AddFile(note);
                }
            }, button);
        }

        /// <summary>A picture drawn on in the viewer (PictureDraw) joins the question, the box ready to type in</summary>
        /// <param name="instead">the picture of the box it was drawn on, whose place it takes; null: added</param>
        internal void AddDrawnPicture(string path, string instead)
        {
            int at = instead != null ? _pics.IndexOf(instead) : -1;
            string url = at >= 0 ? PictureData.FromFile(path) : null;
            if (url != null)
            {
                _pics[at] = url;
                RenderComposerPics();
            }
            else
            {
                AddFile(path);
            }
            _input?.Focus();
        }

        /// <summary>One file into the box: shown at once, uploaded meanwhile when it is not a picture</summary>
        private void AddFile(string path)
        {
            path = Path.GetFullPath(path);
            if (!File.Exists(path))
            {
                return;
            }
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
            {
                string url = PictureData.FromFile(path);
                if (url != null)
                {
                    _pics.Add(url);
                    RenderComposerPics();
                    return;
                }
            }
#if !UNITYESSENTIALS_CLAUDE_STORE
            long size = new FileInfo(path).Length;
            if (size > DashboardClient.FILE_MAX && !GuestChat.Active)
            {
                EditorUtility.DisplayDialog("Claude", $"{Path.GetFileName(path)} is too big for the dashboard (1 GB at most).", "OK");
                return;
            }
#endif
            _ = Upload(path);
        }

        private async Task Upload(string path)
        {
            string name = Path.GetFileName(path), place = UPLOADING + Guid.NewGuid().ToString("N") + ":" + name;
            _pics.Add(place);
            RenderComposerPics();
            try
            {
                string url = await DashboardClient.Upload(path, name, MediaTypes.MimeOf(path));
                int at = _pics.IndexOf(place);
                if (at >= 0)
                {
                    _pics[at] = url; // still wanted: not removed while it went up
                }
                if (MediaThumbs.Wanted(MediaTypes.MimeOf(path)))
                {
                    // a video or a GIF shows a still of itself, made from the file still on this computer
                    _ = MakeThumb(path, url);
                }
            }
            catch (Exception e)
            {
                _pics.Remove(place);
                EditorUtility.DisplayDialog("Claude", $"{name} was not sent: {Reason(e)}", "OK");
            }
            RenderComposerPics();
        }

        private async Task MakeThumb(string path, string url)
        {
            if (await MediaThumbs.Make(path, url) && _pics.Contains(url))
            {
                RenderComposerPics();
            }
        }

        /// <summary>Files dropped on the chat, from the Finder or Unity's Project window, join the question; while they are
        /// dragged over it, a green outline says "Drop here" (without it nothing showed that a drop would work)</summary>
        private void AcceptDrops(VisualElement target)
        {
            VisualElement zone = new VisualElement { pickingMode = PickingMode.Ignore };
            zone.AddToClassList("drop-zone");
            Label hint = new Label("Drop here to add to your question") { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("drop-zone-text");
            zone.Add(hint);
            zone.style.display = DisplayStyle.None;
            target.Add(zone);
            void Show(bool on)
            {
                zone.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
                if (on)
                {
                    zone.BringToFront();
                }
            }
            target.RegisterCallback<DragEnterEvent>(_ => Show(DragAndDrop.paths != null && DragAndDrop.paths.Length > 0));
            target.RegisterCallback<DragLeaveEvent>(e =>
            {
                // leaving a child for another child of the chat is not leaving the chat
                if (!target.worldBound.Contains(e.mousePosition))
                {
                    Show(false);
                }
            });
            target.RegisterCallback<DragExitedEvent>(_ => Show(false));
            target.RegisterCallback<DragUpdatedEvent>(_ =>
            {
                if (DragAndDrop.paths != null && DragAndDrop.paths.Length > 0)
                {
                    DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                    Show(true);
                }
            });
            target.RegisterCallback<DragPerformEvent>(_ =>
            {
                Show(false);
                if (DragAndDrop.paths == null || DragAndDrop.paths.Length == 0)
                {
                    return;
                }
                DragAndDrop.AcceptDrag();
                foreach (string path in DragAndDrop.paths)
                {
                    AddFile(path);
                }
            });
        }

        private double _pastedAt;

        /// <summary>Cmd+V in the box: a picture on the clipboard, or files copied in the Finder, join the question (words still paste as words).
        /// Both the key and the editor's Paste command come: the first one in takes it</summary>
        private bool PastePicture()
        {
            if (EditorApplication.timeSinceStartup - _pastedAt < 0.5)
            {
                return (true);
            }
            string url = PictureData.FromClipboard(out List<string> files);
            if (files.Count > 0)
            {
                foreach (string path in files)
                {
                    AddFile(path);
                }
                _pastedAt = EditorApplication.timeSinceStartup;
                return (true);
            }
            if (url == null)
            {
                return (false);
            }
            _pastedAt = EditorApplication.timeSinceStartup;
            _pics.Add(url);
            RenderComposerPics();
            return (true);
        }
    }
}
