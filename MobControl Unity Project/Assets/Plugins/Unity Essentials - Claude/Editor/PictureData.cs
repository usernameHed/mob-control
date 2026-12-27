using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// A picture to send with a question, as the data URL the dashboard takes: from a file, or from the clipboard
    /// (Cmd+V, a screenshot copied with Cmd+Ctrl+Shift+4; Ctrl+V and Win+Shift+S on Windows). One too big for the dashboard is made smaller, as its web
    /// app does, instead of refused.
    /// </summary>
    public static class PictureData
    {
        private const int MAX_LENGTH = 1_800_000; // the dashboard keeps one picture up to 1.8 MB of text (shared/ask.ts ASK_PIC_SIZE)
        private const int MAX_SIDE = 2400;
        private const int CLIPBOARD_WAIT_MS = 1500;

        // Windows: the clipboard's picture saved as PNG to $png. A screenshot (Win+Shift+S) or a copied image is a bitmap;
        // a picture file copied in the Explorer is a file list: its first picture file is copied as it is
        private const string CLIPBOARD_PS1 = @"Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$img = [System.Windows.Forms.Clipboard]::GetImage()
if ($img -ne $null) {
    $img.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
} elseif ([System.Windows.Forms.Clipboard]::ContainsFileDropList()) {
    foreach ($f in [System.Windows.Forms.Clipboard]::GetFileDropList()) {
        if ($f -match '\.(png|jpe?g|gif|bmp)$') {
            $bitmap = New-Object System.Drawing.Bitmap $f
            $bitmap.Save($png, [System.Drawing.Imaging.ImageFormat]::Png)
            $bitmap.Dispose()
            break
        }
    }
}
";

        // macOS: files copied in the Finder are said by their paths, one a line; else the picture is saved as PNG to argv[0].
        // The files first: beside them the Finder puts their icon as a picture, and that icon was pasted instead of the file.
        // argv[1]: another clipboard than the person's, for a test
        private const string CLIPBOARD_JXA = @"function run(argv) {
    ObjC.import('AppKit');
    const board = argv.length > 1 ? $.NSPasteboard.pasteboardWithName(argv[1]) : $.NSPasteboard.generalPasteboard;
    const manager = $.NSFileManager.defaultManager, files = [];
    let folder = false;
    for (const item of ObjC.unwrap(board.pasteboardItems) || []) {
        const address = item.stringForType('public.file-url');
        if (address.isNil()) { continue; }
        const path = $.NSURL.URLWithString(address).path, isFolder = Ref();
        if (!manager.fileExistsAtPathIsDirectory(path, isFolder)) { continue; }
        if (isFolder[0]) { folder = true; } else { files.push(ObjC.unwrap(path)); }
    }
    if (files.length > 0 || folder) { return files.join('\n'); }
    for (const type of ['public.png', 'public.tiff', 'public.jpeg', 'public.heic', 'com.compuserve.gif']) {
        let data = board.dataForType(type);
        if (data.isNil()) { continue; }
        if (type !== 'public.png') {
            const picture = $.NSBitmapImageRep.imageRepWithData(data);
            if (picture.isNil()) { continue; }
            data = picture.representationUsingTypeProperties($.NSBitmapImageFileTypePNG, $());
        }
        data.writeToFileAtomically(argv[0], true);
        break;
    }
    return '';
}";

        /// <summary>The picture on the clipboard, or null when it holds none (only words: they paste as words)</summary>
        /// <param name="files">files copied in the Finder (macOS), to add as they are: null is returned with them</param>
        public static string FromClipboard(out List<string> files)
        {
            files = new List<string>();
            try
            {
                return (WindowsShell.IsWindows ? FromWindowsClipboard() : Application.platform == RuntimePlatform.OSXEditor ? FromMacClipboard(files) : null);
            }
            catch (Exception)
            {
                return (null); // no picture: the paste goes on as words
            }
        }

        /// <summary>Windows: PowerShell saves the clipboard's picture as PNG (a screenshot from Win+Shift+S, a copied image).
        /// Words on the clipboard are no picture: they paste at once, without starting PowerShell.</summary>
        private static string FromWindowsClipboard()
        {
            if (!string.IsNullOrEmpty(UnityEditor.EditorGUIUtility.systemCopyBuffer))
            {
                return (null);
            }
            string file = Path.Combine(Path.GetTempPath(), "unity-claude-paste.png");
            File.Delete(file);
            // -STA: the clipboard is only read from a single-threaded apartment
            ProcessStartInfo run = WindowsShell.PowerShellHidden(WindowsShell.PsScript(CLIPBOARD_PS1, ("png", Path.GetFullPath(file))), "-NonInteractive -STA");
            using (Process p = Process.Start(run))
            {
                if (!p.WaitForExit(8000))
                {
                    p.Kill();
                    return (null);
                }
            }
            if (!File.Exists(file) || new FileInfo(file).Length == 0)
            {
                return (null);
            }
            return (FromBytes(File.ReadAllBytes(file), png: true));
        }

        /// <param name="files">the files copied in the Finder, to add as dropped files are; empty: the picture is returned</param>
        private static string FromMacClipboard(List<string> files)
        {
            string file = Path.Combine(Path.GetTempPath(), "unity-claude-paste.png");
            File.Delete(file);
            ProcessStartInfo run = ClaudeText.Osascript("-l", "JavaScript", "-e", CLIPBOARD_JXA, file);
            run.RedirectStandardOutput = true;
            run.StandardOutputEncoding = System.Text.Encoding.UTF8; // names with accents
            // waited for on the main thread: the paste decides from the answer whether it pastes words or a picture, so the
            // caller needs it now. osascript answers in about 0.2 s; past CLIPBOARD_WAIT_MS the paste goes on as words
            using (Process p = Process.Start(run))
            {
                System.Threading.Tasks.Task<string> said = p.StandardOutput.ReadToEndAsync();
                if (!p.WaitForExit(CLIPBOARD_WAIT_MS))
                {
                    p.Kill();
                    return (null);
                }
                files.AddRange(said.Result.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries));
            }
            if (files.Count > 0 || !File.Exists(file) || new FileInfo(file).Length == 0)
            {
                return (null);
            }
            return (FromBytes(File.ReadAllBytes(file), png: true));
        }

        public static string FromFile(string path)
        {
            return (FromBytes(File.ReadAllBytes(path), png: path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>As it is when small enough; else smaller and in JPEG, step by step, until the dashboard takes it</summary>
        public static string FromBytes(byte[] bytes, bool png)
        {
            string url = Url(bytes, png ? "png" : "jpeg");
            if (url.Length <= MAX_LENGTH)
            {
                return (url);
            }
            Texture2D tex = new Texture2D(2, 2);
            try
            {
                if (!tex.LoadImage(bytes))
                {
                    return (null);
                }
                int side = Mathf.Min(MAX_SIDE, Mathf.Max(tex.width, tex.height));
                for (int quality = 85; ; quality -= 10)
                {
                    // each step's smaller copy freed once encoded: one texture per step stayed in memory before
                    Texture2D small = Shrunk(tex, side);
                    try
                    {
                        url = Url(small.EncodeToJPG(Mathf.Max(40, quality)), "jpeg");
                    }
                    finally
                    {
                        UnityEngine.Object.DestroyImmediate(small);
                    }
                    if (url.Length <= MAX_LENGTH)
                    {
                        return (url);
                    }
                    if (quality <= 45)
                    {
                        side = side * 3 / 4; // quality alone was not enough: fewer pixels too
                    }
                    if (side < 320)
                    {
                        return (null);
                    }
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        private static string Url(byte[] bytes, string type)
        {
            return ($"data:image/{type};base64,{Convert.ToBase64String(bytes)}");
        }

        /// <summary>The picture at most `side` pixels on its longest edge, scaled on the GPU</summary>
        private static Texture2D Shrunk(Texture2D tex, int side)
        {
            float k = Mathf.Min(1f, side / (float)Mathf.Max(tex.width, tex.height));
            int w = Mathf.Max(1, Mathf.RoundToInt(tex.width * k)), h = Mathf.Max(1, Mathf.RoundToInt(tex.height * k));
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D small = new Texture2D(w, h, TextureFormat.RGB24, false);
            small.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            small.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(rt);
            return (small);
        }
    }
}
