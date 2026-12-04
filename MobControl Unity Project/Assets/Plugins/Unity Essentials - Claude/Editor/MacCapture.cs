using System;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Screen captures on a Mac (drawing on the screen, the window's screenshots) by a tiny app of their own, "Unity Essentials
    /// Capture": run by Unity, macOS' screencapture counts as Unity recording the screen, asked again for each Unity version
    /// installed and again from time to time, even with Unity already allowed. Run by this app (opened with `open`), it is
    /// asked once, in the app's name, and kept whichever Unity runs. The app runs /usr/sbin/screencapture with the arguments
    /// given and writes its exit code, or records a short clip (ScreenCaptureKit to an H.264 .mp4, see ScreenRecorder).
    /// Built the first time it is needed (or when the Claude window opens).
    /// </summary>
    internal static class MacCapture
    {
        private const string SOURCE = @"import AppKit
#if canImport(ScreenCaptureKit)
import ScreenCaptureKit
import AVFoundation
import CoreMedia
#endif

// Unity Essentials Capture: takes screen captures and short screen recordings for Unity's Claude window, as an app of its
// own (opened with `open`), so macOS asks for screen recording once in its name, whichever Unity runs. Usage:
//   capture <done file> <screencapture arguments...>
//     Runs /usr/sbin/screencapture with those arguments, then writes its exit code in <done file>.
//   capture --record <done file> <out.mp4> <stop file> <max seconds> <x> <y> <width> <height>
//     Records the screen holding that rect (global points, top left origin, as Unity's main window) cropped to it (0 0 0 0:
//     the whole main screen), H.264 at 20 fps with the cursor, until <stop file> appears or <max seconds> pass; then
//     writes ""<code>\n<reason>"" in <done file> (0: the clip is written, 4: not allowed or failed, 3: not on this macOS).
// Meanwhile a red outline goes round every screen with a red label (""● Capturing"", or ""● Recording 0:12"" counting), so
// the person always sees when the screen is recorded, kept out of the picture itself, at least 0.7 s so it is seen.
let args = CommandLine.arguments
let recording = args.count >= 2 && args[1] == ""--record""
guard args.count >= 3 && (!recording || args.count >= 10) else
{
    FileHandle.standardError.write(""usage: capture <done file> <screencapture arguments...> | capture --record <done file> <out.mp4> <stop file> <max seconds> <x> <y> <width> <height>\n"".data(using: .utf8)!)
    exit(2)
}
let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let red = NSColor(calibratedRed: 0.90, green: 0.10, blue: 0.14, alpha: 1)

func overlay(_ rect: NSRect) -> NSWindow {
    let w = NSWindow(contentRect: rect, styleMask: .borderless, backing: .buffered, defer: false)
    w.level = .screenSaver
    w.isOpaque = false
    w.backgroundColor = .clear
    w.ignoresMouseEvents = true
    w.hasShadow = false
    w.sharingType = .none
    w.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
    return w
}
var windows: [NSWindow] = []
for screen in NSScreen.screens {
    let w = overlay(screen.frame)
    let v = NSView(frame: NSRect(origin: .zero, size: screen.frame.size))
    v.wantsLayer = true
    v.layer?.borderColor = red.cgColor
    v.layer?.borderWidth = 6
    w.contentView = v
    w.orderFrontRegardless()
    windows.append(w)
}
var badgeLabel: NSTextField? = nil
var recorderKept: AnyObject? = nil // the recording, alive until the app ends
if let main = NSScreen.main?.frame {
    let size = NSSize(width: recording ? 196 : 150, height: 34)
    let badge = overlay(NSRect(x: main.minX + 14, y: main.maxY - size.height - 38, width: size.width, height: size.height))
    let box = NSView(frame: NSRect(origin: .zero, size: size))
    box.wantsLayer = true
    box.layer?.backgroundColor = red.withAlphaComponent(0.94).cgColor
    box.layer?.cornerRadius = 10
    let label = NSTextField(labelWithString: recording ? ""● Recording 0:00"" : ""● Capturing"")
    label.frame = NSRect(x: 12, y: 7, width: size.width - 20, height: 20)
    label.textColor = .white
    label.font = .monospacedDigitSystemFont(ofSize: 14, weight: .bold)
    box.addSubview(label)
    badge.contentView = box
    badge.orderFrontRegardless()
    windows.append(badge)
    badgeLabel = label
}
let shown = Date()

/// Writes the done file and ends, the outline shown 0.7 s at least
func finish(_ code: Int32, _ reason: String) {
    try? (String(code) + ""\n"" + reason).write(toFile: args[2], atomically: true, encoding: .utf8)
    let rest = max(0, 0.7 - Date().timeIntervalSince(shown))
    DispatchQueue.main.asyncAfter(deadline: .now() + rest) { exit(code) }
}

#if canImport(ScreenCaptureKit)
/// The screen's frames into an H.264 .mp4 as they come (ScreenCaptureKit sends a frame only when the screen changes: the
/// last one is written again at the end, so the clip lasts as long as the recording)
@available(macOS 12.3, *)
final class Recorder: NSObject, SCStreamOutput, SCStreamDelegate {
    let queue = DispatchQueue(label: ""unityessentials.record"")
    private let writer: AVAssetWriter
    private let input: AVAssetWriterInput
    var stream: SCStream?
    private var started = false, ending = false
    private var last: CMSampleBuffer?

    init(url: URL, width: Int, height: Int) throws {
        try? FileManager.default.removeItem(at: url)
        writer = try AVAssetWriter(outputURL: url, fileType: .mp4)
        input = AVAssetWriterInput(mediaType: .video, outputSettings: [
            AVVideoCodecKey: AVVideoCodecType.h264,
            AVVideoWidthKey: width,
            AVVideoHeightKey: height,
            AVVideoCompressionPropertiesKey: [
                AVVideoAverageBitRateKey: min(width * height * 3, 6_000_000),
                AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel,
                AVVideoMaxKeyFrameIntervalKey: 40,
            ] as [String: Any],
        ])
        input.expectsMediaDataInRealTime = true
        writer.add(input)
        super.init()
    }

    func stream(_ stream: SCStream, didOutputSampleBuffer buffer: CMSampleBuffer, of type: SCStreamOutputType) {
        guard type == .screen, !ending, buffer.isValid,
              let all = CMSampleBufferGetSampleAttachmentsArray(buffer, createIfNecessary: false) as? [[SCStreamFrameInfo: Any]],
              let raw = all.first?[SCStreamFrameInfo.status] as? Int, SCFrameStatus(rawValue: raw) == .complete else { return }
        if !started {
            guard writer.startWriting() else { return }
            writer.startSession(atSourceTime: buffer.presentationTimeStamp)
            started = true
        }
        if input.isReadyForMoreMediaData && input.append(buffer) {
            last = buffer
        }
    }

    func stream(_ stream: SCStream, didStopWithError error: Error) {
        stop { ok in finish(ok ? 0 : 4, ok ? """" : ""stopped: "" + error.localizedDescription) }
    }

    /// The capture stopped, the last frame held until now, the file closed; `done(true)` when the clip is written
    func stop(_ done: @escaping (Bool) -> Void) {
        queue.async {
            if self.ending { return }
            self.ending = true
            let close = {
                self.queue.async {
                    guard self.started else { done(false); return }
                    let now = CMClockGetTime(CMClockGetHostTimeClock())
                    if let last = self.last, CMTimeCompare(now, last.presentationTimeStamp) > 0, self.input.isReadyForMoreMediaData {
                        var timing = CMSampleTimingInfo(duration: .invalid, presentationTimeStamp: now, decodeTimeStamp: .invalid)
                        var copy: CMSampleBuffer?
                        if CMSampleBufferCreateCopyWithNewTiming(allocator: nil, sampleBuffer: last, sampleTimingEntryCount: 1, sampleTimingArray: &timing, sampleBufferOut: &copy) == noErr, let copy = copy {
                            _ = self.input.append(copy)
                        }
                    }
                    self.last = nil
                    self.input.markAsFinished()
                    self.writer.endSession(atSourceTime: now)
                    self.writer.finishWriting { done(self.writer.status == .completed) }
                }
            }
            if let stream = self.stream {
                stream.stopCapture { _ in close() }
            } else {
                close()
            }
        }
    }
}

@available(macOS 12.3, *)
func record(out: String, stop: String, seconds: Double, area: CGRect) {
    SCShareableContent.getExcludingDesktopWindows(false, onScreenWindowsOnly: false) { content, error in
        guard let content = content else { finish(4, ""denied: "" + (error?.localizedDescription ?? ""no screen"")); return }
        let center = CGPoint(x: area.midX, y: area.midY)
        let main = CGMainDisplayID()
        guard let display = (area.width > 0 ? content.displays.first { $0.frame.contains(center) } : nil)
                ?? content.displays.first(where: { $0.displayID == main }) ?? content.displays.first else { finish(4, ""no screen""); return }
        // this app's own windows (the outline, the label) left out, whatever their sharing type
        let mine = content.applications.filter { $0.processID == ProcessInfo.processInfo.processIdentifier }
        let filter = SCContentFilter(display: display, excludingApplications: mine, exceptingWindows: [])
        let whole = CGRect(x: 0, y: 0, width: display.frame.width, height: display.frame.height)
        var source = whole
        if area.width > 0 && area.height > 0 {
            let local = area.offsetBy(dx: -display.frame.minX, dy: -display.frame.minY).intersection(whole)
            if !local.isNull && local.width >= 64 && local.height >= 64 { source = local }
        }
        let scale = NSScreen.screens.first { ($0.deviceDescription[NSDeviceDescriptionKey(""NSScreenNumber"")] as? NSNumber)?.uint32Value == display.displayID }?.backingScaleFactor ?? 2
        // at most 1920 pixels wide: a minute stays well under 50 MB; even sizes for H.264
        let fit = min(scale, 1920 / source.width)
        let width = max(2, Int(source.width * fit) / 2 * 2), height = max(2, Int(source.height * fit) / 2 * 2)
        let config = SCStreamConfiguration()
        config.sourceRect = source
        config.width = width
        config.height = height
        config.minimumFrameInterval = CMTime(value: 1, timescale: 20)
        config.showsCursor = true
        config.pixelFormat = kCVPixelFormatType_32BGRA
        config.queueDepth = 6
        let recorder: Recorder
        do { recorder = try Recorder(url: URL(fileURLWithPath: out), width: width, height: height) }
        catch { finish(4, ""the file could not be written: "" + error.localizedDescription); return }
        let stream = SCStream(filter: filter, configuration: config, delegate: recorder)
        recorder.stream = stream
        recorderKept = recorder
        do { try stream.addStreamOutput(recorder, type: .screen, sampleHandlerQueue: recorder.queue) }
        catch { finish(4, ""failed: "" + error.localizedDescription); return }
        stream.startCapture { error in
            if let error = error { finish(4, ""denied: "" + error.localizedDescription); return }
            DispatchQueue.main.async {
                let began = Date()
                var ended = false
                // the label counts, the stop file is looked for 4 times a second
                Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { timer in
                    let elapsed = Date().timeIntervalSince(began)
                    let shown = Int(min(elapsed, seconds))
                    badgeLabel?.stringValue = String(format: ""● Recording %d:%02d"", shown / 60, shown % 60)
                    if !ended && (elapsed >= seconds || FileManager.default.fileExists(atPath: stop)) {
                        ended = true
                        timer.invalidate()
                        badgeLabel?.stringValue = ""● Saving…""
                        recorder.stop { ok in finish(ok ? 0 : 4, ok ? """" : ""nothing was recorded"") }
                    }
                }
            }
        }
    }
}
#endif

if recording {
    let number = { (i: Int) -> Double in Double(args[i]) ?? 0 }
    let area = CGRect(x: number(6), y: number(7), width: number(8), height: number(9))
    #if canImport(ScreenCaptureKit)
    if #available(macOS 12.3, *) {
        record(out: args[3], stop: args[4], seconds: max(1, number(5)), area: area)
    } else {
        finish(3, ""macOS 12.3 or newer records the screen"")
    }
    #else
    finish(3, ""this Mac's Swift tools cannot record the screen"")
    #endif
} else {
    DispatchQueue.global().async {
        let run = Process()
        run.executableURL = URL(fileURLWithPath: ""/usr/sbin/screencapture"")
        run.arguments = Array(args.dropFirst(2))
        var code: Int32 = 1
        do { try run.run(); run.waitUntilExit(); code = run.terminationStatus } catch { code = 127 }
        try? String(code).write(toFile: args[1], atomically: true, encoding: .utf8)
        let rest = max(0, 0.7 - Date().timeIntervalSince(shown))
        DispatchQueue.main.asyncAfter(deadline: .now() + rest) { exit(code) }
    }
}
app.run()
";

        private const string ID = "com.unityessentials.claude.capture";

        private const string PLIST = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE plist PUBLIC ""-//Apple//DTD PLIST 1.0//EN"" ""http://www.apple.com/DTDs/PropertyList-1.0.dtd"">
<plist version=""1.0"">
<dict>
	<key>CFBundleIdentifier</key><string>com.unityessentials.claude.capture</string>
	<key>CFBundleName</key><string>Unity Essentials Capture</string>
	<key>CFBundleExecutable</key><string>capture</string>
	<key>CFBundlePackageType</key><string>APPL</string>
	<key>CFBundleShortVersionString</key><string>1.0</string>
	<key>CFBundleVersion</key><string>1</string>
	<key>LSUIElement</key><true/>
	<key>NSScreenCaptureUsageDescription</key><string>Drawing on the screen or recording a short clip for Unity's Claude window: the screen is captured when you start drawing or while you record, and sent with your question.</string>
</dict>
</plist>
";

        private static Task<string> s_app;

        /// <summary>The app made ready in the background (at once when already built), so the first drawing never waits for
        /// swiftc; nothing off a Mac</summary>
        public static Task<string> Prepare()
        {
            if (UnityEngine.Application.platform != RuntimePlatform.OSXEditor)
            {
                return (Task.FromResult<string>(null));
            }
            s_app ??= MacApp.PrepareApp("Unity Essentials Capture", ID, "capture", SOURCE, PLIST,
                "The screen capture app was not built (Xcode's command line tools: xcode-select --install), Unity captures itself");
            return (s_app);
        }

        /// <summary>/usr/sbin/screencapture run with `arguments` by the capture app (by Unity itself when the app could not
        /// be built); true when it ended well within `wait` ms</summary>
        public static bool Run(int wait, params string[] arguments)
        {
            Task<string> built = Prepare();
            string app = built.Wait(wait) ? built.Result : null;
            try
            {
                if (app == null)
                {
                    MacApp.Run("/usr/sbin/screencapture", wait, arguments);
                    return (true);
                }
                string done = Path.Combine(Path.GetTempPath(), "ue-capture-" + Guid.NewGuid().ToString("N") + ".done");
                string[] all = new string[arguments.Length + 1];
                all[0] = done;
                Array.Copy(arguments, 0, all, 1, arguments.Length);
                MacApp.Open(app, true, wait, all);
                bool ok = File.Exists(done) && File.ReadAllText(done).Trim() == "0";
                File.Delete(done);
                return (ok);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Claude] The screen could not be captured (" + e.Message + ").");
                return (false);
            }
        }
    }
}
