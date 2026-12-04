using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// The text on a drawing's screen capture on Windows, as macOS' Vision reads it on a Mac (ScreenReader.Text): Windows'
    /// own OCR (Windows.Media.Ocr, in Windows 10 and 11, offline, free), reached from Windows PowerShell 5.1, which can load
    /// WinRT types. The whole capture is read once in the background, started as soon as the capture is made (the drawing
    /// takes a few seconds, the reading about one); when the drawing is done its lines are only filtered by each mark's
    /// area. Never more than a short wait on Unity's main thread; PowerShell, the OCR or a language pack missing: no text,
    /// the drawing goes without it.
    /// </summary>
    internal static class WindowsOcr
    {
        private const int TIMEOUT_MS = 30000;
        private const int KEEP = 2; // the reads kept: the capture being drawn on, and the one before

        // the script: the PNG at $png read by the user's OCR language (else the first one Windows has), its lines written as
        // JSON {"lines":[{"text","confidence","x","y","w","h"}]} in the picture's pixels, top-left origin, to $out
        private const string SCRIPT = @"$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Runtime.WindowsRuntime
$asTask = ([System.WindowsRuntimeSystemExtensions].GetMethods() | Where-Object { $_.Name -eq 'AsTask' -and $_.GetParameters().Count -eq 1 -and $_.GetParameters()[0].ParameterType.Name -eq 'IAsyncOperation`1' })[0]
function Await($op, [Type]$type) { $t = $asTask.MakeGenericMethod($type).Invoke($null, @($op)); $t.Wait(-1) | Out-Null; $t.Result }
[Windows.Storage.StorageFile, Windows.Storage, ContentType = WindowsRuntime] | Out-Null
[Windows.Graphics.Imaging.BitmapDecoder, Windows.Graphics, ContentType = WindowsRuntime] | Out-Null
[Windows.Media.Ocr.OcrEngine, Windows.Foundation, ContentType = WindowsRuntime] | Out-Null
$lines = New-Object System.Collections.Generic.List[object]
$engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromUserProfileLanguages()
if ($engine -eq $null) {
    $first = [Windows.Media.Ocr.OcrEngine]::AvailableRecognizerLanguages | Select-Object -First 1
    if ($first -ne $null) { $engine = [Windows.Media.Ocr.OcrEngine]::TryCreateFromLanguage($first) }
}
if ($engine -ne $null) {
    $file = Await ([Windows.Storage.StorageFile]::GetFileFromPathAsync($png)) ([Windows.Storage.StorageFile])
    $stream = Await ($file.OpenAsync([Windows.Storage.FileAccessMode]::Read)) ([Windows.Storage.Streams.IRandomAccessStream])
    $decoder = Await ([Windows.Graphics.Imaging.BitmapDecoder]::CreateAsync($stream)) ([Windows.Graphics.Imaging.BitmapDecoder])
    $max = [double][Windows.Media.Ocr.OcrEngine]::MaxImageDimension
    $scale = [Math]::Min(1.0, $max / [Math]::Max($decoder.PixelWidth, $decoder.PixelHeight))
    if ($scale -lt 1.0) {
        $transform = New-Object Windows.Graphics.Imaging.BitmapTransform
        $transform.ScaledWidth = [uint32][Math]::Floor($decoder.PixelWidth * $scale)
        $transform.ScaledHeight = [uint32][Math]::Floor($decoder.PixelHeight * $scale)
        $bitmap = Await ($decoder.GetSoftwareBitmapAsync([Windows.Graphics.Imaging.BitmapPixelFormat]::Bgra8, [Windows.Graphics.Imaging.BitmapAlphaMode]::Premultiplied, $transform, [Windows.Graphics.Imaging.ExifOrientationMode]::IgnoreExifOrientation, [Windows.Graphics.Imaging.ColorManagementMode]::DoNotColorManage)) ([Windows.Graphics.Imaging.SoftwareBitmap])
    } else {
        $bitmap = Await ($decoder.GetSoftwareBitmapAsync()) ([Windows.Graphics.Imaging.SoftwareBitmap])
    }
    $result = Await ($engine.RecognizeAsync($bitmap)) ([Windows.Media.Ocr.OcrResult])
    foreach ($line in $result.Lines) {
        $x0 = [double]::MaxValue; $y0 = [double]::MaxValue; $x1 = 0.0; $y1 = 0.0
        foreach ($word in $line.Words) {
            $r = $word.BoundingRect
            $x0 = [Math]::Min($x0, $r.X); $y0 = [Math]::Min($y0, $r.Y)
            $x1 = [Math]::Max($x1, $r.X + $r.Width); $y1 = [Math]::Max($y1, $r.Y + $r.Height)
        }
        if ($x1 -le $x0) { continue }
        $lines.Add([ordered]@{ text = $line.Text; confidence = 1.0; x = $x0 / $scale; y = $y0 / $scale; w = ($x1 - $x0) / $scale; h = ($y1 - $y0) / $scale })
    }
    $stream.Dispose()
}
[System.IO.File]::WriteAllText($out, (@{ lines = $lines } | ConvertTo-Json -Depth 4 -Compress), (New-Object System.Text.UTF8Encoding $false))
";

#pragma warning disable 0649 // filled from the script's JSON
        [Serializable] private class LineList { public List<ScreenReader.Line> lines = new List<ScreenReader.Line>(); }
#pragma warning restore 0649

        private static readonly object s_lock = new object();
        private static readonly List<KeyValuePair<string, Task<List<ScreenReader.Line>>>> s_reads = new List<KeyValuePair<string, Task<List<ScreenReader.Line>>>>();
        private static readonly string Folder = ClaudePaths.In("ocr");

        public static bool Supported
        {
            get { return (WindowsShell.IsWindows); }
        }

        /// <summary>The picture's reading started in the background (once per picture, by its content)</summary>
        public static void Start(string png)
        {
            if (Supported)
            {
                _ = Read(png);
            }
        }

        /// <summary>Every line read on the picture (its pixels, top-left origin), waiting `wait` ms at most for the reading
        /// started earlier (or now); null when there is none (yet), or off Windows</summary>
        public static List<ScreenReader.Line> Lines(string png, int wait)
        {
            Task<List<ScreenReader.Line>> read = Supported ? Read(png) : null;
            if (read == null || !(read.IsCompleted || read.Wait(Math.Max(0, wait))))
            {
                return (null);
            }
            return (read.Status == TaskStatus.RanToCompletion ? read.Result : null);
        }

        /// <summary>The reading of this picture's content, started if it was not</summary>
        private static Task<List<ScreenReader.Line>> Read(string png)
        {
            byte[] bytes;
            string key;
            try
            {
                bytes = File.ReadAllBytes(png);
                using (MD5 md5 = MD5.Create())
                {
                    key = Convert.ToBase64String(md5.ComputeHash(bytes));
                }
            }
            catch (Exception)
            {
                return (null);
            }
            lock (s_lock)
            {
                foreach (KeyValuePair<string, Task<List<ScreenReader.Line>>> r in s_reads)
                {
                    if (r.Key == key)
                    {
                        return (r.Value);
                    }
                }
                // a copy of its own: the capture file is replaced by the next drawing while this one is read
                string copy = Path.Combine(Folder, "read-" + Guid.NewGuid().ToString("N") + ".png");
                Task<List<ScreenReader.Line>> task = Task.Run(() => Run(bytes, copy));
                s_reads.Add(new KeyValuePair<string, Task<List<ScreenReader.Line>>>(key, task));
                while (s_reads.Count > KEEP)
                {
                    s_reads.RemoveAt(0);
                }
                return (task);
            }
        }

        private static List<ScreenReader.Line> Run(byte[] png, string copy)
        {
            string output = Path.ChangeExtension(copy, ".json");
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(copy, png);
                string script = "$png = " + WindowsShell.PsQuote(copy) + "\n$out = " + WindowsShell.PsQuote(output) + "\n" + SCRIPT;
                ProcessStartInfo info = new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive " + WindowsShell.PowerShellArgs(script))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
                };
                using (Process p = Process.Start(info))
                {
                    Task<string> errors = p.StandardError.ReadToEndAsync(); // read as it comes: a full pipe would stall it
                    if (!p.WaitForExit(TIMEOUT_MS))
                    {
                        p.Kill();
                        return (null);
                    }
                    if (!File.Exists(output))
                    {
                        string why = errors.Wait(1000) ? errors.Result.Trim() : "";
                        UnityEngine.Debug.Log("[Claude] Windows' text reading gave nothing for the drawing" + (why.Length > 0 ? ": " + why.Split('\n')[0] : "") + ".");
                        return (null);
                    }
                }
                return (JsonUtility.FromJson<LineList>(File.ReadAllText(output))?.lines ?? new List<ScreenReader.Line>());
            }
            catch (Exception)
            {
                return (null); // no PowerShell, or Windows without its OCR: the drawing goes without the text
            }
            finally
            {
                foreach (string file in new[] { copy, output })
                {
                    try
                    {
                        File.Delete(file);
                    }
                    catch (Exception)
                    {
                        // never written
                    }
                }
            }
        }
    }
}
