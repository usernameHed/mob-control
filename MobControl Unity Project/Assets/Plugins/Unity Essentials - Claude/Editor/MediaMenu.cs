using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Debug = UnityEngine.Debug;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Right-click on a video or a picture of the chat: Copy (a picture as a picture, as a browser's "Copy image": it pastes in
    /// any app; anything else as its file), Copy file (to paste in the Finder), Save as PNG or Download (a copy where you
    /// choose), Show in Finder / Explorer, and Open (the computer's own player).
    /// A file sent through the dashboard is first read into the media cache, then kept once under its real name, so what
    /// is copied, shown or opened is named like the file that was sent, not like the cache's entry.
    /// </summary>
    internal static class MediaMenu
    {
        private static readonly string NamedFolder = ClaudePaths.In("media/named");

        /// <summary>The menu on this element; its address is read from its userData when the menu opens</summary>
        public static void Attach(VisualElement element)
        {
            Attach(element, () => element.userData as string);
        }

        /// <param name="address">asked each time the menu opens; null or empty: no menu</param>
        public static void Attach(VisualElement element, Func<string> address)
        {
            element.AddManipulator(new ContextualMenuManipulator(e =>
            {
                string src = address();
                if (string.IsNullOrEmpty(src))
                {
                    return;
                }
                bool picture = MayBePicture(src);
                e.menu.AppendAction("Copy", _ => Copy(src));
                if (picture)
                {
                    e.menu.AppendAction("Copy file", _ => CopyFile(src));
                }
                e.menu.AppendAction(picture ? "Save as PNG..." : "Download...", _ => Download(src));
                e.menu.AppendAction(WindowsShell.IsWindows ? "Show in Explorer" : "Show in Finder", _ => Show(src));
                e.menu.AppendAction("Open", _ => Open(src));
            }));
        }

        // a picture's address says it, or says nothing (an answer's picture: a code without extension)
        private static bool MayBePicture(string src)
        {
            SentFile sent = SentFile.Parse(src);
            if (sent != null)
            {
                return (sent.IsPicture);
            }
            string extension = Path.GetExtension(src.Split('?')[0]);
            return (src.StartsWith("data:image/") || extension == "" || MediaTypes.IsPicture(extension));
        }

        /// <summary>What the file is, from its first bytes: a name often lies (a JPEG called .png) or says nothing. Null: not
        /// a picture</summary>
        internal static string PictureKind(string path)
        {
            byte[] head = new byte[12];
            using (FileStream file = File.OpenRead(path))
            {
                if (file.Read(head, 0, head.Length) < head.Length)
                {
                    return (null);
                }
            }
            return (head[0] == 0x89 && head[1] == 'P' && head[2] == 'N' && head[3] == 'G' ? "png"
                : head[0] == 0xFF && head[1] == 0xD8 ? "jpg"
                : head[0] == 'G' && head[1] == 'I' && head[2] == 'F' ? "gif"
                : head[0] == 'R' && head[1] == 'I' && head[8] == 'W' && head[9] == 'E' ? "webp" : null);
        }

        /// <summary>The picture as a real PNG file, at its own size (a GIF: its first frame); null when it is not a picture Unity can read</summary>
        internal static async Task<string> AsPng(string src)
        {
            string folder = Path.Combine(NamedFolder, Hash128.Compute(src).ToString()), png = Path.GetFullPath(Path.Combine(folder, "picture.png"));
            bool waiting = src.StartsWith("data:"); // in the question box, not sent yet: it has no file
            if (!waiting)
            {
                string path = await MediaFiles.Local(src);
                string kind = PictureKind(path);
                if (kind == null || kind == "png")
                {
                    return (kind == null ? null : Path.GetFullPath(path));
                }
                // a file of this computer may have changed since
                if (File.Exists(png) && File.GetLastWriteTimeUtc(png) >= File.GetLastWriteTimeUtc(path))
                {
                    return (png);
                }
            }
            Texture2D whole = await Pictures.Whole(src);
            if (whole == null)
            {
                return (null);
            }
            byte[] pixels = whole.GetRawTextureData();
            UnityEngine.Experimental.Rendering.GraphicsFormat format = whole.graphicsFormat;
            uint width = (uint)whole.width, height = (uint)whole.height;
            UnityEngine.Object.DestroyImmediate(whole);
            // off the main thread: a big screenshot takes about a second to pack
            await Task.Run(() =>
            {
                Directory.CreateDirectory(folder);
                File.WriteAllBytes(png, ImageConversion.EncodeArrayToPNG(pixels, format, width, height));
            });
            return (png);
        }

        /// <summary>A name to save a picture under: its own, or the date when it only has a code</summary>
        internal static string PictureName(string src)
        {
            string name = src.StartsWith("data:") ? "" : Path.GetFileNameWithoutExtension(SentFile.Parse(src)?.name ?? src.Split('?')[0]);
            bool code = name.Length >= 16 && System.Linq.Enumerable.All(name, Uri.IsHexDigit);
            return (name == "" || code ? "Claude picture " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss") : name);
        }

        /// <summary>The file on this computer, under its real name</summary>
        public static async Task<string> Named(string src)
        {
            string own = DashboardClient.LocalPath(src);
            if (own != null && File.Exists(own))
            {
                return (own);
            }
            if (File.Exists(src))
            {
                return (Path.GetFullPath(src));
            }
            string cached = await MediaFiles.Local(src);
            string name = SentFile.Parse(src)?.name ?? Path.GetFileName(src.Split('?')[0]);
            if (string.IsNullOrEmpty(name) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                return (cached);
            }
            string named = Path.Combine(NamedFolder, Hash128.Compute(src).ToString(), name);
            if (!File.Exists(named))
            {
                await Task.Run(() =>
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(named));
                    File.Copy(cached, named, true);
                });
            }
            return (named);
        }

        // macOS: the picture itself on the clipboard, in the two kinds apps ask for. The picture alone, without its file: with
        // both, some apps paste the file's name or its icon. The path is an argument, never inside the script
        private const string COPY_PICTURE_JXA = @"function run(argv) {
    ObjC.import('AppKit');
    const data = $.NSData.dataWithContentsOfFile(argv[0]), image = $.NSImage.alloc.initWithData(data);
    const board = argv.length > 1 ? $.NSPasteboard.pasteboardWithName(argv[1]) : $.NSPasteboard.generalPasteboard;
    const item = $.NSPasteboardItem.alloc.init;
    item.setDataForType(data, 'public.png');
    item.setDataForType(image.TIFFRepresentation, 'public.tiff');
    board.clearContents;
    if (!board.writeObjects($([item]))) { throw new Error('refused by the clipboard'); }
}";

        // Windows: as a bitmap, and as PNG for the apps that keep what is see-through
        private const string COPY_PICTURE_PS1 = @"Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$stream = New-Object System.IO.MemoryStream(,[System.IO.File]::ReadAllBytes($p))
$bitmap = New-Object System.Drawing.Bitmap $stream
$data = New-Object System.Windows.Forms.DataObject
$data.SetImage($bitmap)
$data.SetData('PNG', $false, $stream)
[System.Windows.Forms.Clipboard]::SetDataObject($data, $true)
";

        /// <summary>A picture as a picture, to paste in any app; anything else as its file</summary>
        public static async void Copy(string src)
        {
            try
            {
                string png = MayBePicture(src) && (WindowsShell.IsWindows || Application.platform == RuntimePlatform.OSXEditor) ? await AsPng(src) : null;
                if (png == null)
                {
                    CopyFile(src);
                    return;
                }
                ProcessStartInfo info = WindowsShell.IsWindows
                    ? WindowsShell.PowerShellHidden(WindowsShell.PsScript(COPY_PICTURE_PS1, ("p", png)), "-NonInteractive -STA") // the clipboard needs a single-threaded apartment
                    : ClaudeText.Osascript("-l", "JavaScript", "-e", COPY_PICTURE_JXA, png);
                await Task.Run(() => Run(info));
                Say("Picture copied");
            }
            catch (Exception e)
            {
                Failed(src, "copied", e);
            }
        }

        /// <summary>The file itself, to paste in the Finder, a mail or another chat</summary>
        public static async void CopyFile(string src)
        {
            try
            {
                string path = src.StartsWith("data:") ? await AsPng(src) : await Named(src);
                if (WindowsShell.IsWindows)
                {
                    ProcessStartInfo info = WindowsShell.PowerShellHidden(WindowsShell.PsScript("Set-Clipboard -LiteralPath $p", ("p", path)));
                    await Task.Run(() => Run(info));
                }
                else if (Application.platform == RuntimePlatform.OSXEditor)
                {
                    // the path goes as an argument, never inside the script: no quoting of it can break
                    ProcessStartInfo info = ClaudeText.OsascriptLines(new[] { "on run argv", "set the clipboard to (POSIX file (item 1 of argv))", "end run" });
                    info.ArgumentList.Add(path);
                    await Task.Run(() => Run(info));
                }
                else
                {
                    EditorGUIUtility.systemCopyBuffer = path; // Linux: no file clipboard Unity can reach, the path instead
                }
                Say("File copied");
            }
            catch (Exception e)
            {
                Failed(src, "copied", e);
            }
        }

        /// <summary>A copy where the person chooses: a picture as a real PNG (a GIF stays one, it moves), anything else as it is</summary>
        public static async void Download(string src)
        {
            try
            {
                string from = null, name = null;
                if (MayBePicture(src))
                {
                    from = !src.StartsWith("data:") && PictureKind(await MediaFiles.Local(src)) == "gif" ? await MediaFiles.Local(src) : await AsPng(src);
                    name = from == null ? null : PictureName(src) + (PictureKind(from) == "gif" ? ".gif" : ".png");
                }
                name ??= SentFile.Parse(src)?.name ?? Path.GetFileName(src.Split('?')[0]);
                string to = EditorUtility.SaveFilePanel("Save", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
                    name, Path.GetExtension(name).TrimStart('.'));
                if (string.IsNullOrEmpty(to))
                {
                    return;
                }
                from ??= await MediaFiles.Local(src);
                await Task.Run(() => File.Copy(from, to, true));
                EditorUtility.RevealInFinder(to);
            }
            catch (Exception e)
            {
                Failed(src, "saved", e);
            }
        }

        private static void Say(string words)
        {
            EditorWindow window = EditorWindow.focusedWindow;
            if (window != null)
            {
                window.ShowNotification(new GUIContent(words), 1);
            }
        }

        private static void Failed(string src, string what, Exception e)
        {
            Say("It could not be " + what);
            Debug.LogWarning($"Claude: {(src.StartsWith("data:") ? "the picture" : src)} could not be {what}: {e.GetBaseException().Message}");
        }

        public static async void Show(string src)
        {
            try
            {
                ClaudeConnect.ShowFile(await Named(src));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: {src} could not be shown: {e.GetBaseException().Message}");
            }
        }

        // the copy the viewer already reads: the dashboard gives a file only with the session cookie, so a browser tab or
        // a download link of its address was refused
        public static async void Open(string src)
        {
            try
            {
                EditorUtility.OpenWithDefaultApp(await Named(src));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Claude: {src} could not be opened: {e.GetBaseException().Message}");
                DashboardClient.OpenSent(src);
            }
        }

        private static void Run(ProcessStartInfo info)
        {
            using (Process process = Process.Start(info))
            {
                // off the main thread: a slow PowerShell start never freezes the window
                if (process != null && process.WaitForExit(10000) && process.ExitCode != 0)
                {
                    throw new IOException("the clipboard refused it"); // said to the person, never a copy that silently did nothing
                }
            }
        }
    }
}
