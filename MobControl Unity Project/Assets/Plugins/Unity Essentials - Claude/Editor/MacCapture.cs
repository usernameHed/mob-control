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
    /// given and writes its exit code, or records a short clip (ScreenCaptureKit to an H.264 .mp4, see ScreenRecorder) of Unity's
    /// window, of the whole screen holding it, or of an area the person drags on a dimmed overlay the app shows itself;
    /// while it films, ✎ draws live on the recorded area (the strokes filmed, their bar not).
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
//   capture --record <done file> <out.mp4> <stop file> <max seconds> <x> <y> <width> <height> [window|screen|select|pane]
//     <x> <y> <width> <height>: Unity's main window (global points, top left origin). window (the default): that rect;
//     screen: the whole display holding it; select: a dimmed overlay on that display, the person drags the rect to record
//     (Esc, a click without a drag or <stop file> cancel); pane: Unity's editor windows listed in <out.mp4>.panes (lines
//     ""kind x y w h tx ty tw th id title"", tabs, the same points as Unity's window, the front ones first, rewritten by Unity
//     as they move; kind ""pane"": a window shown, ""tab"": a dock area's tab header at tx ty tw th, its window to show in
//     x y w h) get a green frame and their title under the mouse; a click records that one (a tab: its id written in
//     <out.mp4>.picked, Unity shows that window and writes its place ""x y w h"" in <out.mp4>.area). Esc, a right click or
//     <stop file> cancel. <out.mp4>.ready is written once the overlay is up (Unity times the start with it). H.264 at 20 fps with the cursor, until <stop file> appears or
//     <max seconds> pass; <out.mp4>.go is written when the first frames are being recorded; while <out.mp4>.draw exists the
//     mouse draws live on the recorded area (filmed), with a small bar beside it (not filmed); then writes
//     ""<code>\n<reason>"" in <done file> (0: the clip is written, 4: not allowed or failed, 3: not on this macOS, 5: cancelled).
// Meanwhile a red outline goes round what is captured (every screen for a capture, the recorded area for a recording) with
// a red label (""● Capturing"", or ""● Recording 0:12"" counting, a click on it stops the recording), so the person always sees when the screen is recorded, kept
// out of the picture itself, at least 0.7 s so it is seen.
var args = CommandLine.arguments
let app = NSApplication.shared
app.setActivationPolicy(.accessory)
// capture --wait <command file>: started ahead (Unity's record menu opening) and idle until Unity writes the real arguments
// in <command file>, one per line (""quit"": ends), so the overlay shows at once on the click; ends by itself after 45 s
if args.count >= 3 && args[1] == ""--wait"" {
    let command = args[2], until = Date().addingTimeInterval(45)
    while true {
        if let text = try? String(contentsOfFile: command, encoding: .utf8) {
            try? FileManager.default.removeItem(atPath: command)
            if text.hasPrefix(""quit"") { exit(0) }
            args = [args[0]] + text.split(separator: ""\n"").map(String.init)
            break
        }
        if Date() > until { exit(0) }
        usleep(8_000)
    }
}
let recording = args.count >= 2 && args[1] == ""--record""
guard args.count >= 3 && (!recording || args.count >= 10) else
{
    FileHandle.standardError.write(""usage: capture <done file> <screencapture arguments...> | capture --record <done file> <out.mp4> <stop file> <max seconds> <x> <y> <width> <height> [window|screen|select|pane]\n"".data(using: .utf8)!)
    exit(2)
}
let mode = recording && args.count >= 11 ? args[10] : ""window""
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
var badgeLabel: NSTextField? = nil
var recorderKept: AnyObject? = nil // the recording, alive until the app ends
var shown = Date()
var badgeHover = false
var badgeStopped = false

/// The recording's label takes clicks (the outline does not): a click writes the stop file, as the chat's ● does; under the
/// mouse it says ""■ Stop"". A non-activating panel: a click never takes the focus from Unity
final class BadgeView: NSView {
    var stopFile: String?
    var count = ""● Recording 0:00"" { didSet { refresh() } }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { return true }
    override func hitTest(_ point: NSPoint) -> NSView? { return frame.contains(point) ? self : nil } // the text inside too
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }
    override func cursorUpdate(with event: NSEvent) { NSCursor.pointingHand.set() }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach { removeTrackingArea($0) }
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseEnteredAndExited, .cursorUpdate, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }

    override func mouseEntered(with event: NSEvent) { badgeHover = true; refresh() }
    override func mouseExited(with event: NSEvent) { badgeHover = false; refresh() }

    override func mouseDown(with event: NSEvent) {
        guard let stop = stopFile, !badgeStopped else { return }
        badgeStopped = true
        FileManager.default.createFile(atPath: stop, contents: nil)
        refresh()
    }

    func refresh() {
        let stopping = badgeHover && !badgeStopped
        layer?.backgroundColor = (stopping ? red.blended(withFraction: 0.25, of: .black) ?? red : red.withAlphaComponent(0.94)).cgColor
        badgeLabel?.stringValue = badgeStopped ? ""● Saving…"" : stopping ? ""■ Stop"" : count
    }
}
var badgeView: BadgeView? = nil

/// Top left global points (Unity's, ScreenCaptureKit's) to AppKit's bottom left ones, and back (the same flip)
func flipped(_ r: CGRect) -> CGRect {
    let top = NSScreen.screens.first?.frame.maxY ?? 0
    return CGRect(x: r.minX, y: top - r.maxY, width: r.width, height: r.height)
}

/// The red outline round each of `areas` (AppKit points) and the red label by the first one: above it when there is room
/// on its screen, else inside its top left corner
func showOutline(_ areas: [NSRect]) {
    for area in areas {
        let screen = NSScreen.screens.first { $0.frame.intersects(area) }?.frame ?? area
        let frame = area.insetBy(dx: -4, dy: -4).intersection(screen)
        let w = overlay(frame)
        let v = NSView(frame: NSRect(origin: .zero, size: frame.size))
        v.wantsLayer = true
        v.layer?.borderColor = red.cgColor
        v.layer?.borderWidth = 6
        w.contentView = v
        w.orderFrontRegardless()
        windows.append(w)
    }
    guard let first = areas.first else { return }
    let size = NSSize(width: recording ? 196 : 150, height: 34)
    let room = NSScreen.screens.first { $0.frame.intersects(first) }?.visibleFrame ?? first
    var at = NSPoint(x: first.minX, y: first.maxY + 8)
    if at.y + size.height > room.maxY || at.x + size.width > room.maxX {
        at = NSPoint(x: first.minX + 14, y: first.maxY - size.height - (first.maxY >= room.maxY ? 38 : 14))
    }
    let badge: NSWindow
    let box: NSView
    if recording && args.count >= 5 {
        // a panel that takes clicks without becoming the active app
        let panel = NSPanel(contentRect: NSRect(origin: at, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.level = .screenSaver
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.sharingType = .none
        panel.hidesOnDeactivate = false
        panel.becomesKeyOnlyIfNeeded = true
        panel.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
        let view = BadgeView(frame: NSRect(origin: .zero, size: size))
        view.stopFile = args[4]
        badgeView = view
        badge = panel
        box = view
    } else {
        badge = overlay(NSRect(origin: at, size: size))
        box = NSView(frame: NSRect(origin: .zero, size: size))
    }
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
    shown = Date()
}

/// Writes the done file and ends, the outline shown 0.7 s at least
func finish(_ code: Int32, _ reason: String) {
    try? (String(code) + ""\n"" + reason).write(toFile: args[2], atomically: true, encoding: .utf8)
    let rest = windows.isEmpty ? 0 : max(0, 0.7 - Date().timeIntervalSince(shown))
    DispatchQueue.main.asyncAfter(deadline: .now() + rest) { exit(code) }
}

// ---- Selection: a dimmed overlay on one screen, a rect dragged with its size shown ----

/// A panel that takes the keys (Esc) without Unity having to give way: a non-activating panel becomes key at once
final class PickWindow: NSPanel {
    override var canBecomeKey: Bool { return true }
    override var canBecomeMain: Bool { return true }
}

final class PickView: NSView {
    var picked: ((NSRect?) -> Void)?
    private var start: NSPoint?
    private var current: NSPoint?
    private let font = NSFont.monospacedDigitSystemFont(ofSize: 12, weight: .semibold)

    override var acceptsFirstResponder: Bool { return true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { return true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }
    override func cursorUpdate(with event: NSEvent) { NSCursor.crosshair.set() }
    override func mouseMoved(with event: NSEvent) { NSCursor.crosshair.set() }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach { removeTrackingArea($0) }
        // the crosshair even while this app is not the active one
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.cursorUpdate, .mouseMoved, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }

    /// The dragged rect, in this view's points
    private var selection: NSRect? {
        guard let a = start, let b = current else { return nil }
        return NSRect(x: min(a.x, b.x), y: min(a.y, b.y), width: abs(a.x - b.x), height: abs(a.y - b.y)).integral
    }

    override func draw(_ dirty: NSRect) {
        let dim = NSBezierPath(rect: bounds)
        let s = selection
        if let s = s, s.width > 0, s.height > 0 {
            dim.appendRect(s)
            dim.windingRule = .evenOdd
        }
        NSColor(white: 0, alpha: 0.4).setFill()
        dim.fill()
        let text: String
        let attributes: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: NSColor.white]
        if let s = s, s.width > 0, s.height > 0 {
            NSColor.white.setStroke()
            let edge = NSBezierPath(rect: s.insetBy(dx: -0.5, dy: -0.5))
            edge.lineWidth = 1
            edge.stroke()
            text = ""\(Int(s.width)) × \(Int(s.height))""
        } else {
            text = ""Drag to choose the area to record · Esc to cancel""
        }
        let size = (text as NSString).size(withAttributes: attributes)
        let pill = NSSize(width: size.width + 16, height: size.height + 8)
        var at: NSPoint
        if let s = s, s.width > 0, s.height > 0 {
            // under the rect's bottom right corner, else inside it
            at = NSPoint(x: min(s.maxX - pill.width, bounds.maxX - pill.width - 4), y: s.minY - pill.height - 6)
            if at.y < bounds.minY + 4 { at.y = s.minY + 6 }
            at.x = max(bounds.minX + 4, at.x)
        } else {
            at = NSPoint(x: bounds.midX - pill.width / 2, y: bounds.midY - pill.height / 2)
        }
        NSColor(white: 0, alpha: 0.75).setFill()
        NSBezierPath(roundedRect: NSRect(origin: at, size: pill), xRadius: 6, yRadius: 6).fill()
        (text as NSString).draw(at: NSPoint(x: at.x + 8, y: at.y + 4), withAttributes: attributes)
    }

    override func mouseDown(with event: NSEvent) {
        NSCursor.crosshair.set()
        start = convert(event.locationInWindow, from: nil)
        current = start
        needsDisplay = true
    }

    override func mouseDragged(with event: NSEvent) {
        current = convert(event.locationInWindow, from: nil)
        needsDisplay = true
    }

    override func mouseUp(with event: NSEvent) {
        current = convert(event.locationInWindow, from: nil)
        let s = selection
        // a click without a drag cancels
        picked?(s != nil && s!.width >= 8 && s!.height >= 8 ? s : nil)
    }

    override func rightMouseDown(with event: NSEvent) { picked?(nil) }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { picked?(nil) } else { super.keyDown(with: event) }
    }

    override func cancelOperation(_ sender: Any?) { picked?(nil) }
}

/// The person drags the area to record on `screen`; `done` gets it in global AppKit points, nil when cancelled (Esc, a click,
/// the stop file, 2 minutes without a choice)
func pickArea(on screen: NSScreen, stop: String, _ done: @escaping (NSRect?) -> Void) {
    let window = PickWindow(contentRect: screen.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    window.level = .screenSaver
    window.isOpaque = false
    window.backgroundColor = .clear
    window.hasShadow = false
    window.sharingType = .none
    window.acceptsMouseMovedEvents = true
    window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
    window.hidesOnDeactivate = false
    window.becomesKeyOnlyIfNeeded = false
    let view = PickView(frame: NSRect(origin: .zero, size: screen.frame.size))
    window.contentView = view
    var ended = false
    var watch: Timer? = nil
    let began = Date()
    view.picked = { local in
        if ended { return }
        ended = true
        watch?.invalidate()
        window.orderOut(nil)
        NSCursor.arrow.set()
        done(local.map { $0.offsetBy(dx: screen.frame.minX, dy: screen.frame.minY) })
    }
    if #available(macOS 14.0, *) {
        app.activate()
    } else {
        app.activate(ignoringOtherApps: true)
    }
    window.makeKeyAndOrderFront(nil)
    window.makeFirstResponder(view)
    NSCursor.crosshair.set()
    watch = Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { _ in
        if FileManager.default.fileExists(atPath: stop) || Date().timeIntervalSince(began) > 120 {
            view.picked?(nil)
        }
    }
}

// ---- An editor window picked: a see-through overlay on every screen, the window under the mouse framed in green ----

let green = NSColor(calibratedRed: 0.31, green: 0.82, blue: 0.55, alpha: 1)

/// One of Unity's editor windows: `rect` where it shows (recorded), `tab` its tab header when listed as a tab (hovered there)
struct Pane: Equatable {
    var rect: NSRect
    var tab: NSRect?
    var id: String
    var title: String
}
var panes: [Pane] = [] // AppKit points, the front ones first
var hoveredPane: Pane? = nil
var paneViews: [PaneView] = []

/// Unity's list read again (a list being rewritten or unreadable keeps the last one)
func loadPanes(_ file: String) {
    guard let text = try? String(contentsOfFile: file, encoding: .utf8) else { return }
    var read: [Pane] = []
    for line in text.split(separator: ""\n"") {
        let p = line.split(separator: ""\t"", maxSplits: 10, omittingEmptySubsequences: false).map(String.init)
        guard p.count == 11, let n = Optional(p[1...8].compactMap { Double($0) }), n.count == 8, n[2] > 0, n[3] > 0 else { continue }
        let rect = flipped(CGRect(x: n[0], y: n[1], width: n[2], height: n[3]))
        let tab: NSRect? = p[0] == ""tab"" && n[6] > 0 && n[7] > 0 ? flipped(CGRect(x: n[4], y: n[5], width: n[6], height: n[7])) : nil
        read.append(Pane(rect: rect, tab: tab, id: p[9], title: p[10]))
    }
    panes = read
}

/// The window under `point` (AppKit global points): a tab header first, else a shown window; every screen's overlay
/// drawn again when it changes
func hover(_ point: NSPoint) {
    let found = panes.first { $0.tab?.contains(point) ?? false } ?? panes.first { $0.tab == nil && $0.rect.contains(point) }
    if found != hoveredPane {
        hoveredPane = found
        paneViews.forEach { $0.needsDisplay = true }
    }
}

final class PaneView: NSView {
    var picked: ((Pane?) -> Void)?
    var origin = NSPoint.zero // this screen's corner in global points
    private let font = NSFont.systemFont(ofSize: 12, weight: .semibold)

    override var acceptsFirstResponder: Bool { return true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { return true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }
    override func cursorUpdate(with event: NSEvent) { NSCursor.pointingHand.set() }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach { removeTrackingArea($0) }
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.cursorUpdate, .mouseMoved, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }

    private func global(_ event: NSEvent) -> NSPoint {
        let p = convert(event.locationInWindow, from: nil)
        return NSPoint(x: p.x + origin.x, y: p.y + origin.y)
    }

    override func mouseMoved(with event: NSEvent) { hover(global(event)) }

    override func draw(_ dirty: NSRect) {
        NSColor(white: 0, alpha: 0.01).setFill() // all but see-through: the clicks come here, not to the window under
        bounds.fill()
        let attributes: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: NSColor.white]
        if let pane = hoveredPane {
            let r = pane.rect.offsetBy(dx: -origin.x, dy: -origin.y)
            if r.intersects(bounds) {
                green.withAlphaComponent(0.14).setFill()
                NSBezierPath(roundedRect: r, xRadius: 6, yRadius: 6).fill()
                green.setStroke()
                let edge = NSBezierPath(roundedRect: r.insetBy(dx: 1.5, dy: 1.5), xRadius: 6, yRadius: 6)
                edge.lineWidth = 3
                edge.stroke()
                let size = (pane.title as NSString).size(withAttributes: attributes)
                let chip = NSRect(x: r.minX + 8, y: r.maxY - size.height - 16, width: size.width + 16, height: size.height + 8)
                green.setFill()
                NSBezierPath(roundedRect: chip, xRadius: 6, yRadius: 6).fill()
                (pane.title as NSString).draw(at: NSPoint(x: chip.minX + 8, y: chip.minY + 4), withAttributes: [.font: font, .foregroundColor: NSColor.black])
            }
            if let tab = pane.tab?.offsetBy(dx: -origin.x, dy: -origin.y), tab.intersects(bounds) {
                // the tab header itself: where the click brings that window to the front
                green.withAlphaComponent(0.3).setFill()
                NSBezierPath(roundedRect: tab, xRadius: 4, yRadius: 4).fill()
                green.setStroke()
                let edge = NSBezierPath(roundedRect: tab.insetBy(dx: 1, dy: 1), xRadius: 4, yRadius: 4)
                edge.lineWidth = 2
                edge.stroke()
            }
            return
        }
        let text = ""Click an editor window to record it · Esc to cancel""
        let size = (text as NSString).size(withAttributes: attributes)
        let pill = NSRect(x: bounds.midX - size.width / 2 - 8, y: bounds.maxY - size.height - 70, width: size.width + 16, height: size.height + 8)
        NSColor(white: 0, alpha: 0.75).setFill()
        NSBezierPath(roundedRect: pill, xRadius: 6, yRadius: 6).fill()
        (text as NSString).draw(at: NSPoint(x: pill.minX + 8, y: pill.minY + 4), withAttributes: attributes)
    }

    override func mouseDown(with event: NSEvent) {
        hover(global(event))
        if let pane = hoveredPane { picked?(pane) } // a click beside every window: nothing, another try
    }

    override func rightMouseDown(with event: NSEvent) { picked?(nil) }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { picked?(nil) } else { super.keyDown(with: event) }
    }

    override func cancelOperation(_ sender: Any?) { picked?(nil) }
}

/// The person clicks one of Unity's editor windows (listed in `file`, kept fresh); `done` gets its rect in global AppKit
/// points, nil when cancelled (Esc, a right click, the stop file, 2 minutes without a choice)
func pickPane(out: String, stop: String, _ done: @escaping (NSRect?) -> Void) {
    let file = out + "".panes""
    loadPanes(file)
    var overlays: [NSWindow] = []
    var ended = false
    var watch: Timer? = nil
    let began = Date()
    let finishPick: (Pane?) -> Void = { pane in
        if ended { return }
        ended = true
        watch?.invalidate()
        overlays.forEach { $0.orderOut(nil) }
        NSCursor.arrow.set()
        guard let pane = pane else { done(nil); return }
        if pane.tab == nil { done(pane.rect); return }
        // a tab: Unity brings its window to the front and says where it is (its predicted place after 2.5 s)
        let area = out + "".area""
        try? FileManager.default.removeItem(atPath: area)
        try? pane.id.write(toFile: out + "".picked"", atomically: true, encoding: .utf8)
        let asked = Date()
        Timer.scheduledTimer(withTimeInterval: 0.03, repeats: true) { t in
            if let text = try? String(contentsOfFile: area, encoding: .utf8) {
                let n = text.split(whereSeparator: { $0 == "" "" || $0 == ""\t"" || $0 == ""\n"" }).compactMap { Double($0) }
                if n.count == 4 && n[2] > 0 && n[3] > 0 {
                    t.invalidate()
                    done(flipped(CGRect(x: n[0], y: n[1], width: n[2], height: n[3])))
                    return
                }
            }
            if Date().timeIntervalSince(asked) > 2.5 || FileManager.default.fileExists(atPath: stop) {
                t.invalidate()
                done(FileManager.default.fileExists(atPath: stop) ? nil : pane.rect)
            }
        }
    }
    for screen in NSScreen.screens {
        let window = PickWindow(contentRect: screen.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        window.level = .screenSaver
        window.isOpaque = false
        window.backgroundColor = .clear
        window.hasShadow = false
        window.sharingType = .none
        window.ignoresMouseEvents = false // see-through, yet every click comes here
        window.acceptsMouseMovedEvents = true
        window.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
        window.hidesOnDeactivate = false
        window.becomesKeyOnlyIfNeeded = false
        let view = PaneView(frame: NSRect(origin: .zero, size: screen.frame.size))
        view.origin = screen.frame.origin
        view.picked = finishPick
        window.contentView = view
        window.orderFrontRegardless()
        overlays.append(window)
        paneViews.append(view)
    }
    if #available(macOS 14.0, *) {
        app.activate()
    } else {
        app.activate(ignoringOtherApps: true)
    }
    if let first = overlays.first(where: { $0.frame.contains(NSEvent.mouseLocation) }) ?? overlays.first {
        first.makeKeyAndOrderFront(nil)
        first.makeFirstResponder(first.contentView)
    }
    hover(NSEvent.mouseLocation)
    FileManager.default.createFile(atPath: out + "".ready"", contents: Data(String(Date().timeIntervalSince1970).utf8))
    watch = Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { _ in
        if FileManager.default.fileExists(atPath: stop) || Date().timeIntervalSince(began) > 120 {
            finishPick(nil)
            return
        }
        loadPanes(file) // windows moved, a tab switched
        hover(NSEvent.mouseLocation)
    }
}

// ---- Live drawing on the recording (Unity's ✎ while it films): strokes on a see-through panel over the recorded area,
// filmed with it; a small toolbar beside the area, kept out of the clip. On while <out.mp4>.draw exists; Done or Esc here
// removes that file, so Unity's button follows ----

let inkColors: [NSColor] = [ // ScreenDrawWindow's colours, its 5 pt line
    NSColor(calibratedRed: 1, green: 0.15, blue: 0.15, alpha: 1), NSColor(calibratedRed: 1, green: 0.85, blue: 0.1, alpha: 1),
    NSColor(calibratedRed: 0.2, green: 0.85, blue: 0.3, alpha: 1), .white,
]
let inkWidth: CGFloat = 5
let fadeAfter: TimeInterval = 3, fadeFor: TimeInterval = 0.5

final class InkStroke {
    let color: NSColor
    var points: [NSPoint] = []
    var ended: Date? = nil
    init(color: NSColor) { self.color = color }
}

/// Shared by the canvas and its toolbar
final class Ink {
    var strokes: [InkStroke] = []
    var color = inkColors[0]
    var fade = false
    var on = false
    var drawFile = """"
    weak var canvas: InkView?
    weak var bar: InkBar?
    var canvasWindow: NSWindow?
    var barWindow: NSWindow?
    var fadeTimer: Timer?

    func set(_ wanted: Bool) {
        if wanted == on { return }
        on = wanted
        strokes.removeAll()
        canvas?.needsDisplay = true
        canvasWindow?.ignoresMouseEvents = !wanted
        barWindow?.ignoresMouseEvents = !wanted
        barWindow?.alphaValue = wanted ? 1 : 0
        if wanted {
            canvasWindow?.makeKey()
            canvasWindow?.makeFirstResponder(canvas)
            NSCursor.crosshair.set()
        } else {
            try? FileManager.default.removeItem(atPath: drawFile)
            NSCursor.arrow.set()
        }
        bar?.needsDisplay = true
    }

    func changed() {
        canvas?.needsDisplay = true
        bar?.needsDisplay = true
        if fade && fadeTimer == nil {
            fadeTimer = Timer.scheduledTimer(withTimeInterval: 1.0 / 30, repeats: true) { [weak self] t in
                guard let self = self else { t.invalidate(); return }
                let now = Date()
                self.strokes.removeAll { s in s.ended.map { now.timeIntervalSince($0) > fadeAfter + fadeFor } ?? false }
                self.canvas?.needsDisplay = true
                if !self.fade { t.invalidate(); self.fadeTimer = nil }
            }
        }
    }
}
let ink = Ink()

final class InkView: NSView {
    override var acceptsFirstResponder: Bool { return true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { return true }
    override func resetCursorRects() { if ink.on { addCursorRect(bounds, cursor: .crosshair) } }
    override func cursorUpdate(with event: NSEvent) { if ink.on { NSCursor.crosshair.set() } }

    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach { removeTrackingArea($0) }
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.cursorUpdate, .activeAlways, .inVisibleRect], owner: self, userInfo: nil))
    }

    override func draw(_ dirty: NSRect) {
        let now = Date()
        for s in ink.strokes where !s.points.isEmpty {
            var alpha: CGFloat = 1
            if ink.fade, let ended = s.ended {
                alpha = CGFloat(max(0, min(1, 1 - (now.timeIntervalSince(ended) - fadeAfter) / fadeFor)))
            }
            s.color.withAlphaComponent(alpha).setStroke()
            let path = NSBezierPath()
            path.lineWidth = inkWidth
            path.lineCapStyle = .round
            path.lineJoinStyle = .round
            path.move(to: s.points[0])
            if s.points.count == 1 { path.line(to: NSPoint(x: s.points[0].x + 0.1, y: s.points[0].y)) }
            for p in s.points.dropFirst() { path.line(to: p) }
            path.stroke()
        }
    }

    override func mouseDown(with event: NSEvent) {
        guard ink.on else { return }
        let s = InkStroke(color: ink.color)
        s.points.append(convert(event.locationInWindow, from: nil))
        ink.strokes.append(s)
        ink.changed()
    }

    override func mouseDragged(with event: NSEvent) {
        guard ink.on, let s = ink.strokes.last, s.ended == nil else { return }
        let p = convert(event.locationInWindow, from: nil)
        if let last = s.points.last, hypot(p.x - last.x, p.y - last.y) < 2 { return }
        s.points.append(p)
        needsDisplay = true
    }

    override func mouseUp(with event: NSEvent) {
        ink.strokes.last?.ended = Date()
        ink.changed()
    }

    override func keyDown(with event: NSEvent) {
        if event.keyCode == 53 { ink.set(false) }
        else if event.modifierFlags.contains(.command) && event.charactersIgnoringModifiers == ""z"" { _ = ink.strokes.popLast(); ink.changed() }
        else { super.keyDown(with: event) }
    }

    override func cancelOperation(_ sender: Any?) { ink.set(false) }
}

/// Colours, Undo, Clear, Fade (strokes fade 3 s after they end, like a laser pointer), Done: ScreenDrawWindow's bar look
final class InkBar: NSView {
    private var hits: [(NSRect, () -> Void)] = []
    private let font = NSFont.systemFont(ofSize: 12, weight: .medium)
    static let height: CGFloat = 36

    static func width() -> CGFloat {
        let font = NSFont.systemFont(ofSize: 12, weight: .medium)
        var w: CGFloat = 12 + CGFloat(inkColors.count) * 28
        for t in [""Undo"", ""Clear"", ""Fade"", ""Done""] { w += (t as NSString).size(withAttributes: [.font: font]).width + 20 + 6 }
        return w + 6
    }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { return true }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .pointingHand) }

    override func draw(_ dirty: NSRect) {
        hits.removeAll()
        NSColor(white: 0.1, alpha: 0.92).setFill()
        NSBezierPath(roundedRect: bounds, xRadius: 12, yRadius: 12).fill()
        var x: CGFloat = 12
        let mid = bounds.midY
        for c in inkColors {
            let r = NSRect(x: x, y: mid - 11, width: 22, height: 22)
            c.setFill()
            NSBezierPath(ovalIn: r).fill()
            if c == ink.color {
                NSColor.white.setStroke()
                let ring = NSBezierPath(ovalIn: r.insetBy(dx: -2.5, dy: -2.5))
                ring.lineWidth = 2
                ring.stroke()
            }
            hits.append((r.insetBy(dx: -3, dy: -6), { ink.color = c; ink.changed() }))
            x += 28
        }
        let buttons: [(String, Bool, NSColor?, () -> Void)] = [
            (""Undo"", false, nil, { _ = ink.strokes.popLast(); ink.changed() }),
            (""Clear"", false, nil, { ink.strokes.removeAll(); ink.changed() }),
            (""Fade"", ink.fade, nil, { ink.fade.toggle(); ink.changed() }),
            (""Done"", false, NSColor(calibratedRed: 0.85, green: 0.45, blue: 0.25, alpha: 1), { ink.set(false) }),
        ]
        for (title, lit, back, act) in buttons {
            let size = (title as NSString).size(withAttributes: [.font: font])
            let r = NSRect(x: x, y: mid - 12, width: size.width + 20, height: 24)
            (back ?? (lit ? NSColor(calibratedRed: 0.3, green: 0.49, blue: 1, alpha: 1) : NSColor(white: 0.32, alpha: 1))).setFill()
            NSBezierPath(roundedRect: r, xRadius: 6, yRadius: 6).fill()
            (title as NSString).draw(at: NSPoint(x: r.minX + 10, y: r.midY - size.height / 2), withAttributes: [.font: font, .foregroundColor: NSColor.white])
            hits.append((r, act))
            x += r.width + 6
        }
    }

    override func mouseDown(with event: NSEvent) {
        let p = convert(event.locationInWindow, from: nil)
        if let hit = hits.first(where: { $0.0.contains(p) }) { hit.1() }
        needsDisplay = true
    }
}

/// The canvas over `area` and the bar beside it (AppKit points), both on screen at once but empty and click-through until
/// drawing is turned on; the bar's window is returned to be kept out of the clip
func makeInk(over area: NSRect, drawFile: String) -> NSWindow {
    ink.drawFile = drawFile
    let canvas = NSPanel(contentRect: area, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    canvas.level = .screenSaver
    canvas.isOpaque = false
    canvas.backgroundColor = .clear
    canvas.hasShadow = false
    canvas.hidesOnDeactivate = false
    canvas.ignoresMouseEvents = true
    canvas.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
    let view = InkView(frame: NSRect(origin: .zero, size: area.size))
    canvas.contentView = view
    canvas.orderFrontRegardless()
    ink.canvas = view
    ink.canvasWindow = canvas
    // the bar under the area, else above it, else inside its bottom (a whole screen)
    let size = NSSize(width: InkBar.width(), height: InkBar.height)
    let room = NSScreen.screens.first { $0.frame.intersects(area) }?.visibleFrame ?? area
    var at = NSPoint(x: area.midX - size.width / 2, y: area.minY - size.height - 10)
    if at.y < room.minY { at.y = area.maxY + 10 }
    if at.y + size.height > room.maxY { at.y = max(room.minY, area.minY) + 80 }
    at.x = max(room.minX + 4, min(at.x, room.maxX - size.width - 4))
    let bar = NSPanel(contentRect: NSRect(origin: at, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    bar.level = .screenSaver
    bar.isOpaque = false
    bar.backgroundColor = .clear
    bar.hasShadow = false
    bar.hidesOnDeactivate = false
    bar.sharingType = .none
    bar.ignoresMouseEvents = true
    bar.alphaValue = 0
    bar.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
    let barView = InkBar(frame: NSRect(origin: .zero, size: size))
    bar.contentView = barView
    bar.orderFrontRegardless()
    ink.bar = barView
    ink.barWindow = bar
    return bar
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

/// Records `area` (global top left points): the display holding its centre, cropped to it unless `whole` (0 0 0 0: the
/// whole main display). The outline, the label and the drawing bar are put on screen first and left out of the capture by
/// their window ids (the drawing canvas is filmed); then the frames come
@available(macOS 12.3, *)
func record(out: String, stop: String, seconds: Double, area: CGRect, whole: Bool) {
    SCShareableContent.getExcludingDesktopWindows(false, onScreenWindowsOnly: false) { content, error in
        guard let content = content else { finish(4, ""denied: "" + (error?.localizedDescription ?? ""no screen"")); return }
        let center = CGPoint(x: area.midX, y: area.midY)
        let main = CGMainDisplayID()
        guard let display = (area.width > 0 ? content.displays.first { $0.frame.contains(center) } : nil)
                ?? content.displays.first(where: { $0.displayID == main }) ?? content.displays.first else { finish(4, ""no screen""); return }
        let full = CGRect(x: 0, y: 0, width: display.frame.width, height: display.frame.height)
        var source = full
        if !whole && area.width > 0 && area.height > 0 {
            let local = area.offsetBy(dx: -display.frame.minX, dy: -display.frame.minY).intersection(full)
            if !local.isNull && local.width >= 16 && local.height >= 16 { source = local }
        }
        let recorded = flipped(source.offsetBy(dx: display.frame.minX, dy: display.frame.minY))
        DispatchQueue.main.async {
            let firstNew = windows.count
            showOutline([recorded])
            let hidden = Array(windows[firstNew...]) + [makeInk(over: recorded, drawFile: out + "".draw"")]
            let ids = Set(hidden.map { CGWindowID($0.windowNumber) })
            SCShareableContent.getExcludingDesktopWindows(false, onScreenWindowsOnly: false) { content, error in
                guard let content = content else { finish(4, ""denied: "" + (error?.localizedDescription ?? ""no screen"")); return }
                // this app's outline, label and bar left out, whatever their sharing type; its drawing canvas filmed
                let mine = content.windows.filter { ids.contains($0.windowID) }
                let filter = SCContentFilter(display: display, excludingWindows: mine)
                capture(out: out, stop: stop, seconds: seconds, display: display, filter: filter, source: source)
            }
        }
    }
}

@available(macOS 12.3, *)
func capture(out: String, stop: String, seconds: Double, display: SCDisplay, filter: SCContentFilter, source: CGRect) {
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
            FileManager.default.createFile(atPath: out + "".go"", contents: nil)
            let began = Date()
            var ended = false
            // the label counts; the stop file and the drawing's file are looked at 4 times a second
            Timer.scheduledTimer(withTimeInterval: 0.25, repeats: true) { timer in
                let elapsed = Date().timeIntervalSince(began)
                let shown = Int(min(elapsed, seconds))
                badgeView?.count = String(format: ""● Recording %d:%02d"", shown / 60, shown % 60)
                if !ended {
                    ink.set(FileManager.default.fileExists(atPath: ink.drawFile))
                }
                if !ended && (elapsed >= seconds || FileManager.default.fileExists(atPath: stop)) {
                    ended = true
                    timer.invalidate()
                    ink.set(false)
                    badgeStopped = true
                    badgeView?.refresh()
                    (recorderKept as? Recorder)?.stop { ok in finish(ok ? 0 : 4, ok ? """" : ""nothing was recorded"") }
                }
            }
        }
    }
}
#endif

if recording {
    let number = { (i: Int) -> Double in Double(args[i]) ?? 0 }
    let unity = CGRect(x: number(6), y: number(7), width: number(8), height: number(9))
    #if canImport(ScreenCaptureKit)
    if #available(macOS 12.3, *) {
        let out = args[3], stop = args[4], seconds = max(1, number(5))
        if mode == ""pane"" {
            DispatchQueue.main.async {
                pickPane(out: out, stop: stop) { picked in
                    guard let picked = picked else { finish(5, ""cancelled""); return }
                    DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                        record(out: out, stop: stop, seconds: seconds, area: flipped(picked), whole: false)
                    }
                }
            }
        } else if mode == ""select"" {
            let center = flipped(unity)
            let screen = NSScreen.screens.first { $0.frame.contains(NSPoint(x: center.midX, y: center.midY)) } ?? NSScreen.main ?? NSScreen.screens.first
            if let screen = screen {
                DispatchQueue.main.async {
                    pickArea(on: screen, stop: stop) { picked in
                        guard let picked = picked else { finish(5, ""cancelled""); return }
                        // the overlay gone from the screen before the first frame
                        DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) {
                            record(out: out, stop: stop, seconds: seconds, area: flipped(picked), whole: false)
                        }
                    }
                }
            } else {
                finish(4, ""no screen"")
            }
        } else {
            record(out: out, stop: stop, seconds: seconds, area: unity, whole: mode == ""screen"")
        }
    } else {
        finish(3, ""macOS 12.3 or newer records the screen"")
    }
    #else
    finish(3, ""this Mac's Swift tools cannot record the screen"")
    #endif
} else {
    // a capture: the outline round every screen, the label on the main one
    let main = NSScreen.main?.frame
    showOutline((main.map { [$0] } ?? []) + NSScreen.screens.map { $0.frame }.filter { $0 != main })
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
