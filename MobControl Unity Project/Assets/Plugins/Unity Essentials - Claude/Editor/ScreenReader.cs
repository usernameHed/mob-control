using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEditorInternal;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// What Unity cannot ask itself about the screen, from a small macOS tool (Swift source below, built once by MacApp with
    /// swiftc, shared by every project): the windows on screen front to back (which app was under a drawing), and the text
    /// macOS' Vision reads in a part of a picture, so Claude is told what was drawn around instead of guessing it from a
    /// shrunk screenshot. Built the first time it is needed (or when the Claude window opens); never waited for on Unity's
    /// main thread: until it is ready, nothing is read. No swiftc: nothing is read, and the drawing says so.
    /// Windows: no window list; the text is read by Windows' own OCR (WindowsOcr), started on the capture as soon as it is
    /// made (in Windows()), so the drawing finds it read. Linux: nothing is read.
    /// </summary>
    internal static class ScreenReader
    {
        private const string SOURCE = @"// The Claude window's eyes on macOS (ScreenReader.cs has MacApp build this once): what Unity cannot ask itself.
//   screenreader windows [all]            the windows on screen (all: on every Space too), front to back, as JSON
//                                         (owner app and process, title, window number, bounds in points)
//   screenreader text <png> <x,y,w,h>...  the text Vision reads in each rectangle of the picture (pixels, top-left origin)
import AppKit
import CoreGraphics
import Foundation
import Vision

func printJson(_ value: Any) {
    let data = try! JSONSerialization.data(withJSONObject: value, options: [])
    FileHandle.standardOutput.write(data)
}

func windows(_ all: Bool) {
    let options: CGWindowListOption = all ? [.optionAll] : [.optionOnScreenOnly, .excludeDesktopElements]
    let list = (CGWindowListCopyWindowInfo(options, kCGNullWindowID) as? [[String: Any]]) ?? []
    var out: [[String: Any]] = []
    for w in list {
        guard let bounds = w[kCGWindowBounds as String] as? [String: Double] else { continue }
        let alpha = w[kCGWindowAlpha as String] as? Double ?? 1
        if alpha <= 0.01 { continue }
        out.append([
            ""owner"": w[kCGWindowOwnerName as String] as? String ?? """",
            ""title"": w[kCGWindowName as String] as? String ?? """",
            ""layer"": w[kCGWindowLayer as String] as? Int ?? 0,
            ""id"": w[kCGWindowNumber as String] as? Int ?? 0,
            ""pid"": w[kCGWindowOwnerPID as String] as? Int ?? 0,
            ""x"": bounds[""X""] ?? 0, ""y"": bounds[""Y""] ?? 0, ""w"": bounds[""Width""] ?? 0, ""h"": bounds[""Height""] ?? 0,
        ])
    }
    printJson([""windows"": out])
}

func text(_ path: String, _ rects: [String]) {
    guard let source = CGImageSourceCreateWithURL(URL(fileURLWithPath: path) as CFURL, nil),
          let image = CGImageSourceCreateImageAtIndex(source, 0, nil) else {
        printJson([""regions"": []])
        return
    }
    var regions: [[String: Any]] = []
    for r in rects {
        let n = r.split(separator: "","").compactMap { Double($0) }
        var lines: [[String: Any]] = []
        if n.count == 4, let crop = image.cropping(to: CGRect(x: n[0], y: n[1], width: n[2], height: n[3])) {
            let request = VNRecognizeTextRequest()
            request.recognitionLevel = .accurate
            request.usesLanguageCorrection = false // names such as ""Cylinder (1)"" or ""SdfShape"" are not words to correct
            try? VNImageRequestHandler(cgImage: crop, options: [:]).perform([request])
            let cw = Double(crop.width), ch = Double(crop.height)
            for o in request.results ?? [] {
                guard let best = o.topCandidates(1).first else { continue }
                let b = o.boundingBox // normalised, bottom-left origin
                lines.append([
                    ""text"": best.string, ""confidence"": Double(best.confidence),
                    ""x"": n[0] + b.minX * cw, ""y"": n[1] + (1 - b.maxY) * ch, ""w"": b.width * cw, ""h"": b.height * ch,
                ])
            }
        }
        regions.append([""lines"": lines])
    }
    printJson([""regions"": regions])
}

let args = CommandLine.arguments
if args.count >= 2 && args[1] == ""windows"" {
    windows(args.count >= 3 && args[2] == ""all"")
} else if args.count >= 3 && args[1] == ""text"" {
    text(args[2], Array(args.dropFirst(3)))
} else {
    FileHandle.standardError.write(""usage: screenreader windows [all] | text <png> <x,y,w,h>...\n"".data(using: .utf8)!)
    exit(1)
}
";

#pragma warning disable 0649 // filled from the tool's JSON
        [Serializable]
        public class Window
        {
            public string owner, title;
            public int layer, id, pid;
            public float x, y, w, h;

            public Rect Bounds { get { return (new Rect(x, y, w, h)); } }
        }

        [Serializable]
        public class Line
        {
            public string text;
            public float confidence, x, y, w, h;

            public Rect Bounds { get { return (new Rect(x, y, w, h)); } }
        }

        [Serializable] private class WindowList { public List<Window> windows = new List<Window>(); }
        [Serializable] private class Region { public List<Line> lines = new List<Line>(); }
        [Serializable] private class RegionList { public List<Region> regions = new List<Region>(); }
#pragma warning restore 0649

        private static Task<string> s_tool;
        private const int WINDOWS_TEXT_WAIT = 1500; // ms, at most, on Unity's main thread for a reading not done yet
        private const double CAPTURE_FRESH = 30;   // s: the drawing's capture written this recently is the one on screen

        /// <summary>The tool made ready in the background (at once when already built); nothing off a Mac</summary>
        public static Task<string> Prepare()
        {
            if (Application.platform != RuntimePlatform.OSXEditor)
            {
                return (Task.FromResult<string>(null));
            }
            s_tool ??= MacApp.PrepareTool("screenreader", SOURCE, "The screen reader was not built (drawings go without the text read on them)");
            return (s_tool);
        }

        /// <summary>The tool's path once it can be run, else null (its build started). Waits for the build, at most
        /// `wait` ms, only off Unity's main thread: the editor never freezes for it</summary>
        public static string Ready(int wait = 20000)
        {
            Task<string> built = Prepare();
            if (!built.IsCompleted && (InternalEditorUtility.CurrentThreadIsMainThread() || !built.Wait(wait)))
            {
                return (null);
            }
            return (built.Result);
        }

        /// <summary>The windows on screen, front first, in screen points (all: on every Space too, hidden or not)</summary>
        public static List<Window> Windows(bool all = false)
        {
            if (WindowsOcr.Supported)
            {
                WarmCapture();
                return (new List<Window>());
            }
            string tool = Ready();
            if (tool == null)
            {
                return (new List<Window>());
            }
            string json = Run(tool, 5000, all ? new[] { "windows", "all" } : new[] { "windows" });
            try
            {
                return (JsonUtility.FromJson<WindowList>(json)?.windows ?? new List<Window>());
            }
            catch (Exception)
            {
                return (new List<Window>());
            }
        }

        /// <summary>The text read in each rectangle of the PNG (pixels, top-left origin), its lines in the picture's pixels</summary>
        public static List<List<Line>> Text(string png, IList<RectInt> rects)
        {
            List<List<Line>> none = rects.Select(_ => new List<Line>()).ToList();
            if (WindowsOcr.Supported)
            {
                List<Line> all = rects.Count == 0 ? null : WindowsOcr.Lines(png, WINDOWS_TEXT_WAIT);
                return (all == null ? none : rects.Select(r => all.Where(l => Inside(l, r)).ToList()).ToList());
            }
            string tool = rects.Count == 0 ? null : Ready();
            if (tool == null)
            {
                return (none);
            }
            List<string> args = new List<string> { "text", png };
            args.AddRange(rects.Select(r => string.Join(",", new[] { r.x, r.y, r.width, r.height }.Select(v => v.ToString(CultureInfo.InvariantCulture)))));
            try
            {
                List<Region> regions = JsonUtility.FromJson<RegionList>(Run(tool, 15000, args.ToArray()))?.regions;
                return (regions != null && regions.Count == rects.Count ? regions.Select(r => r.lines).ToList() : none);
            }
            catch (Exception)
            {
                return (none);
            }
        }

        /// <summary>A line read on the whole picture that belongs to a rectangle: its centre inside, or half of it</summary>
        private static bool Inside(Line l, RectInt r)
        {
            Rect area = new Rect(r.x, r.y, r.width, r.height), b = l.Bounds;
            if (area.Contains(b.center))
            {
                return (true);
            }
            float w = Mathf.Min(b.xMax, area.xMax) - Mathf.Max(b.xMin, area.xMin), h = Mathf.Min(b.yMax, area.yMax) - Mathf.Max(b.yMin, area.yMin);
            return (w > 0 && h > 0 && w * h >= 0.5f * b.width * b.height);
        }

        /// <summary>Windows: the drawing's capture just made (ScreenDrawWindow's draw-capture.png, read before its window
        /// covers the screen) starts being read now, while the user draws</summary>
        private static void WarmCapture()
        {
            try
            {
                string capture = ClaudePaths.In("draw-capture.png");
                if (File.Exists(capture) && (DateTime.UtcNow - File.GetLastWriteTimeUtc(capture)).TotalSeconds < CAPTURE_FRESH)
                {
                    WindowsOcr.Start(capture);
                }
            }
            catch (Exception)
            {
                // read when the drawing is done instead
            }
        }

        /// <summary>The tool's JSON, or why there is none ("" when it took too long)</summary>
        private static string Run(string tool, int timeout, params string[] arguments)
        {
            MacApp.Run(tool, timeout, out string output, out string errors, arguments);
            return (output.Length > 0 ? output : errors);
        }
    }
}
