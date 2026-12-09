using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>One place a conversation can be opened outside the window: Claude Code in a terminal, the dashboard, a code
    /// editor, the Finder. Shared by a tab's right click and the busy button (BusyCompanion)</summary>
    [Serializable]
    internal class OpenTarget
    {
        public string label;
        public string kind;   // "terminal" (value: the command; on Windows encoded for PowerShell), "url", "app" (value: the editor, arg: the folder), "reveal"
        public string value;
        public string arg;
        public string file;   // "app": also opened (the conversation's last exchanges), or empty
        public string url;    // "app": opened a few seconds after the editor (VS Code's Claude Code extension on the session), or empty

        /// <summary>Where `root` (a conversation, or empty) can be opened from here, in the menus' order. `history`: its
        /// last exchanges as text (the open conversation's), shown in the terminal and given to Claude Code as context when
        /// the conversation cannot be resumed there (one of the dashboard), opened beside the folder in VS Code</summary>
        public static List<OpenTarget> For(string root, string history = null)
        {
            List<OpenTarget> list = new List<OpenTarget>();
            string repo = GuestClaude.WorkingFolder(), project = ClaudePaths.Project;
            string session = GuestChat.Active && !string.IsNullOrEmpty(root) ? GuestChat.SessionOf(root) : null;
            string shell = WindowsShell.IsWindows ? "PowerShell" : "Terminal";
            string notes = null;
            if (!string.IsNullOrWhiteSpace(history))
            {
                try
                {
                    notes = ClaudePaths.In("conversation.md");
                    File.WriteAllText(notes, history);
                }
                catch (Exception)
                {
                    notes = null;
                }
            }
            string go = WindowsShell.IsWindows ? "Set-Location -LiteralPath " + WindowsShell.PsQuote(repo) + "; " : "cd " + ShellQuote(repo) + " && ";
            string command;
            if (session != null)
            {
                command = go + "claude --resume " + session; // Claude Code's own session: it shows the whole conversation itself
            }
            else if (notes != null)
            {
                // the last exchanges printed, and given to Claude as context (it waits for the next question, nothing sent)
                command = WindowsShell.IsWindows
                    ? go + "Get-Content -Raw -LiteralPath " + WindowsShell.PsQuote(notes) + "; claude --append-system-prompt ((Get-Content -Raw -LiteralPath "
                        + WindowsShell.PsQuote(notes) + ") -replace '\"', \"'\")"
                    : go + "cat " + ShellQuote(notes) + " && claude --append-system-prompt \"$(cat " + ShellQuote(notes) + ")\"";
            }
            else
            {
                command = go + "claude";
            }
            list.Add(new OpenTarget
            {
                label = session != null ? $"Claude Code ({shell}, this conversation)" : $"Claude Code ({shell})",
                kind = "terminal",
                value = WindowsShell.IsWindows ? Convert.ToBase64String(Encoding.Unicode.GetBytes(command)) : command,
            });
#if !UNITYESSENTIALS_CLAUDE_STORE
            if (!GuestChat.Active)
            {
                list.Add(new OpenTarget { label = "The dashboard (browser)", kind = "url", value = DashboardClient.BaseUrl });
            }
#endif
            Dictionary<string, string> editors = new Dictionary<string, string>();
            try
            {
                editors = Unity.CodeEditor.CodeEditor.Editor.GetFoundScriptEditorPaths();
            }
            catch (Exception)
            {
                // none listed: the Finder line stays
            }
            foreach (KeyValuePair<string, string> editor in editors.OrderBy(e => e.Value))
            {
                string name = Regex.Replace(editor.Value, @"\s*\[[^\]]*\]", "").Trim(); // "Visual Studio Code [1.147.0]"
                // VS Code (and its kin) opens the repository, where Claude works; Rider and Visual Studio the Unity project
                bool folderEditor = Regex.IsMatch(name, "Code|Cursor|Windsurf", RegexOptions.IgnoreCase);
                string folder = folderEditor ? repo : project;
                if (WindowsShell.IsWindows && Path.GetFileName(editor.Key).Equals("devenv.exe", StringComparison.OrdinalIgnoreCase))
                {
                    folder = Directory.GetFiles(project, "*.sln").FirstOrDefault() ?? project; // a bare folder opens nothing useful there
                }
                // VS Code with a local conversation: Claude Code's extension opens that very session (Olivier's "Continue
                // in VS Code"). The link goes to the window in front, and a session opens only in a window on the folder it
                // ran in: that folder first, the link once its window and the extension are up
                bool vsCode = session != null && Regex.IsMatch(name, "Visual Studio Code", RegexOptions.IgnoreCase);
                list.Add(new OpenTarget
                {
                    label = vsCode ? name + " (this conversation)" : name,
                    kind = "app",
                    value = editor.Key,
                    arg = folder,
                    file = folderEditor && notes != null && !vsCode ? notes : "",
                    url = vsCode ? "vscode://anthropic.claude-code/open?session=" + Uri.EscapeDataString(session) : "",
                });
            }
            list.Add(new OpenTarget { label = WindowsShell.IsWindows ? "Explorer" : "Finder", kind = "reveal", value = repo });
            return (list);
        }

        /// <summary>Opened from Unity (a tab's right click)</summary>
        public void Run()
        {
            try
            {
                switch (kind)
                {
                    case "terminal":
                        ClaudeConnect.RunInTerminal(WindowsShell.IsWindows ? Encoding.Unicode.GetString(Convert.FromBase64String(value)) : value);
                        break;
                    case "url":
                        Application.OpenURL(value);
                        break;
                    case "app":
                        if (Application.platform == RuntimePlatform.OSXEditor)
                        {
                            ProcessStartInfo open = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false, ArgumentList = { "-a", value, arg } };
                            if (!string.IsNullOrEmpty(file))
                            {
                                open.ArgumentList.Add(file);
                            }
                            Process.Start(open);
                        }
                        else
                        {
                            ProcessStartInfo start = new ProcessStartInfo(value) { UseShellExecute = false };
                            start.ArgumentList.Add(arg);
                            if (!string.IsNullOrEmpty(file))
                            {
                                start.ArgumentList.Add(file);
                            }
                            Process.Start(start);
                        }
                        if (!string.IsNullOrEmpty(url))
                        {
                            OpenLater(url);
                        }
                        break;
                    default:
                        EditorUtility.RevealInFinder(value);
                        break;
                }
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("Claude", "It could not be opened: " + e.Message, "OK");
            }
        }

        /// <summary>A link opened a few seconds from now (a new VS Code window takes that long to start its extension)</summary>
        private static void OpenLater(string link)
        {
            double at = EditorApplication.timeSinceStartup + 7.0;
            EditorApplication.CallbackFunction open = null;
            open = () =>
            {
                if (EditorApplication.timeSinceStartup < at)
                {
                    return;
                }
                EditorApplication.update -= open;
                Application.OpenURL(link);
            };
            EditorApplication.update += open;
        }

        /// <summary>A path for a POSIX shell line, in single quotes</summary>
        private static string ShellQuote(string s)
        {
            return ("'" + (s ?? "").Replace("'", "'\\''") + "'");
        }
    }

    /// <summary>
    /// A small Claude button over Unity while Unity cannot answer (compiling, reloading its scripts, building, a long
    /// import...: Olivier, 2026-12-09, "notre claude chat n'est plus accessible"). Nothing inside Unity can draw then, so it
    /// is a tiny program of its own: an app of its own on a Mac (Swift, built here like the microphone app), a hidden
    /// Windows PowerShell with a WinForms window on Windows. Unity touches a file ("alive") twice a second; when it has not
    /// for BUSY_SECONDS and Unity is the app in front, the button shows at the bottom right of Unity's window: a click
    /// lists where to go on (Claude Code in a terminal on this conversation, the dashboard, the code editors, the Finder).
    /// It hides as soon as Unity answers again, and ends when Unity ends. Claude itself never stops meanwhile: it runs in a
    /// process of its own, only the window is frozen. Turned off from the window's "..." menu.
    /// </summary>
    [InitializeOnLoad]
    internal static class BusyCompanion
    {
        private const string OFF_KEY = "UnityEssentials.Claude.BusyButtonOff";
        private const string PID_KEY = "UnityEssentials.Claude.BusyButtonPid";
        private const string ID = "com.unityessentials.claude.busy";
        private const string NAME = "Unity Essentials Claude Button";
        private const double TOUCH_EVERY = 0.5, CONTEXT_EVERY = 2;

        private static readonly string AliveFile = ClaudePaths.In("alive");
        private static readonly string ContextFile = ClaudePaths.In("busy.json");
        private static double s_nextTouch, s_nextContext;
        private static string s_written;
        private static bool s_starting;

        /// <summary>The conversation open in the Claude window and its last exchanges (set as it draws): what the button opens</summary>
        public static string Root, History;

        [Serializable]
        private class Context
        {
            public float x, y, w, h;   // Unity's main window: points on a Mac (top-left origin), pixels on Windows
            public List<OpenTarget> items = new List<OpenTarget>();
        }

        static BusyCompanion()
        {
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static bool Supported
        {
            get { return (Application.platform == RuntimePlatform.OSXEditor || Application.platform == RuntimePlatform.WindowsEditor); }
        }

        public static bool On
        {
            get { return (!EditorPrefs.GetBool(OFF_KEY, false)); }
            set
            {
                EditorPrefs.SetBool(OFF_KEY, !value);
                if (!value)
                {
                    StopHelper();
                }
            }
        }

        /// <summary>Started by the Claude window when it opens (not for a project that never opened it)</summary>
        public static void Start()
        {
            if (!Supported || !On || s_starting || HelperAlive())
            {
                return;
            }
            s_starting = true;
            try
            {
                Directory.CreateDirectory(ClaudePaths.Root);
                Touch();
                WriteContext(force: true);
                string pid = Process.GetCurrentProcess().Id.ToString();
                if (Application.platform == RuntimePlatform.OSXEditor)
                {
                    MacApp.PrepareApp(NAME, ID, "busy", SWIFT, PLIST, "The Claude button shown while Unity is busy was not built").ContinueWith(t =>
                    {
                        if (t.Result != null)
                        {
                            MacApp.Open(t.Result, false, 10000, ClaudePaths.Root, pid);
                        }
                        s_starting = false;
                    });
                }
                else
                {
                    string script = WindowsShell.PsScript(PS1, ("dir", ClaudePaths.Root), ("unityPid", pid));
                    Process helper = Process.Start(WindowsShell.PowerShellHidden(script, "-NonInteractive -Sta"));
                    SessionState.SetInt(PID_KEY, helper?.Id ?? 0);
                    s_starting = false;
                }
            }
            catch (Exception e)
            {
                s_starting = false;
                UnityEngine.Debug.LogWarning("[Claude] The Claude button shown while Unity is busy did not start: " + e.Message);
            }
        }

        private static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now >= s_nextTouch)
            {
                s_nextTouch = now + TOUCH_EVERY;
                Touch();
            }
            if (now >= s_nextContext)
            {
                s_nextContext = now + CONTEXT_EVERY;
                WriteContext(force: false);
            }
        }

        /// <summary>"Unity answers": the file's time is what the helper reads</summary>
        private static void Touch()
        {
            try
            {
                if (File.Exists(AliveFile))
                {
                    File.SetLastWriteTimeUtc(AliveFile, DateTime.UtcNow);
                }
                else if (Directory.Exists(ClaudePaths.Root))
                {
                    File.WriteAllText(AliveFile, "");
                }
            }
            catch (Exception)
            {
                // tried again in half a second
            }
        }

        /// <summary>Where the button goes and where Unity's window is, written when it changed</summary>
        private static void WriteContext(bool force)
        {
            if (!force && !HelperAlive())
            {
                return;
            }
            try
            {
                Rect main = EditorGUIUtility.GetMainWindowPosition();
                float scale = Application.platform == RuntimePlatform.WindowsEditor ? EditorGUIUtility.pixelsPerPoint : 1f;
                Context context = new Context { x = main.x * scale, y = main.y * scale, w = main.width * scale, h = main.height * scale, items = OpenTarget.For(Root, History) };
                string json = JsonUtility.ToJson(context);
                if (json != s_written)
                {
                    File.WriteAllText(ContextFile, json);
                    s_written = json;
                }
            }
            catch (Exception)
            {
                // the next one in two seconds
            }
        }

        /// <summary>The helper of this Unity still running (it writes its process id beside the files)</summary>
        private static bool HelperAlive()
        {
            try
            {
                string file = ClaudePaths.In("busy.pid");
                int pid = File.Exists(file) && int.TryParse(File.ReadAllText(file).Trim(), out int read) ? read : SessionState.GetInt(PID_KEY, 0);
                if (pid <= 0)
                {
                    return (false);
                }
                using (Process p = Process.GetProcessById(pid))
                {
                    return (!p.HasExited);
                }
            }
            catch (Exception)
            {
                return (false);
            }
        }

        private static void StopHelper()
        {
            try
            {
                string file = ClaudePaths.In("busy.pid");
                if (File.Exists(file) && int.TryParse(File.ReadAllText(file).Trim(), out int pid))
                {
                    using (Process p = Process.GetProcessById(pid))
                    {
                        p.Kill();
                    }
                }
            }
            catch (Exception)
            {
                // already gone
            }
        }

        private const string PLIST = @"<?xml version=""1.0"" encoding=""UTF-8""?>
<!DOCTYPE plist PUBLIC ""-//Apple//DTD PLIST 1.0//EN"" ""http://www.apple.com/DTDs/PropertyList-1.0.dtd"">
<plist version=""1.0"">
<dict>
	<key>CFBundleIdentifier</key><string>com.unityessentials.claude.busy</string>
	<key>CFBundleName</key><string>Unity Essentials Claude Button</string>
	<key>CFBundleExecutable</key><string>busy</string>
	<key>CFBundlePackageType</key><string>APPL</string>
	<key>CFBundleShortVersionString</key><string>1.0</string>
	<key>CFBundleVersion</key><string>1</string>
	<key>LSUIElement</key><true/>
</dict>
</plist>
";

        // the Mac button: busy <folder> <unity pid>. Shown while <folder>/alive is older than 3 s and Unity is in front
        private const string SWIFT = @"import Cocoa

let dir = CommandLine.arguments.count > 1 ? CommandLine.arguments[1] : "".""
let unityPid = pid_t(CommandLine.arguments.count > 2 ? (Int32(CommandLine.arguments[2]) ?? 0) : 0)
let busySeconds = 3.0
try? String(ProcessInfo.processInfo.processIdentifier).write(toFile: dir + ""/busy.pid"", atomically: true, encoding: .utf8)

final class Pill: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

final class Button: NSObject {
    let panel: Pill
    let button: NSButton
    var items: [[String: Any]] = []
    var menuOpen = false
    var hiddenUntilBack = false

    override init() {
        panel = Pill(contentRect: NSRect(x: 0, y: 0, width: 196, height: 34), styleMask: [.nonactivatingPanel, .borderless], backing: .buffered, defer: false)
        button = NSButton(frame: NSRect(x: 0, y: 0, width: 196, height: 34))
        super.init()
        panel.level = .floating
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = true
        panel.collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary]
        let back = NSView(frame: panel.contentView!.bounds)
        back.wantsLayer = true
        back.layer?.cornerRadius = 17
        back.layer?.backgroundColor = NSColor(calibratedWhite: 0.16, alpha: 0.96).cgColor
        back.layer?.borderColor = NSColor(calibratedRed: 0.85, green: 0.47, blue: 0.34, alpha: 1).cgColor
        back.layer?.borderWidth = 1
        button.isBordered = false
        button.attributedTitle = NSAttributedString(string: ""✳ Claude · Unity is busy"", attributes: [.foregroundColor: NSColor(calibratedRed: 0.85, green: 0.47, blue: 0.34, alpha: 1), .font: NSFont.systemFont(ofSize: 12, weight: .semibold)])
        button.target = self
        button.action = #selector(open)
        back.addSubview(button)
        panel.contentView = back
        Timer.scheduledTimer(withTimeInterval: 0.5, repeats: true) { _ in self.tick() }
    }

    func tick() {
        if unityPid <= 0 || kill(unityPid, 0) != 0 { exit(0) }
        let attrs = try? FileManager.default.attributesOfItem(atPath: dir + ""/alive"")
        let touched = (attrs?[.modificationDate] as? Date) ?? Date()
        let busy = Date().timeIntervalSince(touched) > busySeconds
        if !busy { hiddenUntilBack = false }
        let front = NSWorkspace.shared.frontmostApplication?.processIdentifier == unityPid
        let show = menuOpen || (busy && front && !hiddenUntilBack)
        if show && !panel.isVisible {
            place()
            panel.orderFrontRegardless()
        } else if !show && panel.isVisible {
            panel.orderOut(nil)
        }
    }

    func context() -> [String: Any] {
        guard let data = FileManager.default.contents(atPath: dir + ""/busy.json""),
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return [:] }
        return json
    }

    func place() {
        let c = context()
        let x = c[""x""] as? Double ?? 100, y = c[""y""] as? Double ?? 100, w = c[""w""] as? Double ?? 800, h = c[""h""] as? Double ?? 600
        let screenH = NSScreen.screens.first?.frame.height ?? 900
        panel.setFrameOrigin(NSPoint(x: x + w - 196 - 24, y: screenH - (y + h) + 40))
    }

    @objc func open() {
        let menu = NSMenu()
        let head = NSMenuItem(title: ""Unity is busy: Claude goes on meanwhile. Open in"", action: nil, keyEquivalent: """")
        head.isEnabled = false
        menu.addItem(head)
        items = (context()[""items""] as? [[String: Any]]) ?? []
        for (i, item) in items.enumerated() {
            let entry = NSMenuItem(title: item[""label""] as? String ?? """", action: #selector(run(_:)), keyEquivalent: """")
            entry.target = self
            entry.tag = i
            menu.addItem(entry)
        }
        menu.addItem(NSMenuItem.separator())
        let hide = NSMenuItem(title: ""Hide until Unity is back"", action: #selector(hideNow), keyEquivalent: """")
        hide.target = self
        menu.addItem(hide)
        menuOpen = true
        menu.popUp(positioning: nil, at: NSPoint(x: 0, y: button.frame.height + 4), in: button)
        menuOpen = false
    }

    @objc func hideNow() {
        hiddenUntilBack = true
        panel.orderOut(nil)
    }

    @objc func run(_ sender: NSMenuItem) {
        guard sender.tag < items.count else { return }
        let item = items[sender.tag]
        let kind = item[""kind""] as? String ?? """", value = item[""value""] as? String ?? """", arg = item[""arg""] as? String ?? """"
        switch kind {
        case ""terminal"":
            let escaped = value.replacingOccurrences(of: ""\\"", with: ""\\\\"").replacingOccurrences(of: ""\"""", with: ""\\\"""")
            launch(""/usr/bin/osascript"", [""-e"", ""tell application \""Terminal\"" to do script \"""" + escaped + ""\"""", ""-e"", ""tell application \""Terminal\"" to activate""])
        case ""url"":
            if let url = URL(string: value) { NSWorkspace.shared.open(url) }
        case ""app"":
            let file = item[""file""] as? String ?? """"
            launch(""/usr/bin/open"", [""-a"", value, arg] + (file.isEmpty ? [] : [file]))
            let link = item[""url""] as? String ?? """"
            if let url = URL(string: link), !link.isEmpty {
                DispatchQueue.main.asyncAfter(deadline: .now() + 7) { NSWorkspace.shared.open(url) }
            }
        default:
            NSWorkspace.shared.open(URL(fileURLWithPath: value))
        }
    }

    func launch(_ path: String, _ args: [String]) {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: path)
        p.arguments = args
        try? p.run()
    }
}

let app = NSApplication.shared
app.setActivationPolicy(.accessory)
let pill = Button()
app.run()
";

        // the Windows button: $dir and $unityPid set before it
        private const string PS1 = @"$ErrorActionPreference = 'SilentlyContinue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class UeFront {
    [DllImport(""user32.dll"")] public static extern IntPtr GetForegroundWindow();
    [DllImport(""user32.dll"")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport(""user32.dll"")] public static extern bool SetProcessDPIAware();
    public static uint Pid() { uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid; }
}
'@
[UeFront]::SetProcessDPIAware() | Out-Null
Set-Content -LiteralPath (Join-Path $dir 'busy.pid') -Value $PID
$unity = Get-Process -Id ([int]$unityPid)
$orange = [Drawing.Color]::FromArgb(217, 119, 87)
$form = New-Object Windows.Forms.Form
$form.FormBorderStyle = 'None'; $form.TopMost = $true; $form.ShowInTaskbar = $false; $form.StartPosition = 'Manual'
$form.Size = New-Object Drawing.Size(210, 36); $form.BackColor = [Drawing.Color]::FromArgb(41, 41, 41)
$button = New-Object Windows.Forms.Button
$button.Text = [char]0x2733 + ' Claude - Unity is busy'; $button.Dock = 'Fill'; $button.FlatStyle = 'Flat'
$button.ForeColor = $orange; $button.FlatAppearance.BorderColor = $orange; $button.Font = New-Object Drawing.Font('Segoe UI', 9, [Drawing.FontStyle]::Bold)
$form.Controls.Add($button)
$script:hidden = $false
$script:menuOpen = $false
function Context { try { Get-Content -LiteralPath (Join-Path $dir 'busy.json') -Raw | ConvertFrom-Json } catch { $null } }
function Run($item) {
    switch ($item.kind) {
        'terminal' { Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList @('-NoExit', '-NoProfile', '-EncodedCommand', $item.value) }
        'url' { Start-Process $item.value }
        'app' { $list = @('""' + $item.arg + '""'); if ($item.file) { $list += ('""' + $item.file + '""') }; Start-Process -FilePath $item.value -ArgumentList $list; if ($item.url) { Start-Process -WindowStyle Hidden -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList @('-NoProfile', '-Command', ('Start-Sleep 7; Start-Process ''' + $item.url + '''')) } }
        default { Start-Process explorer.exe ('""' + $item.value + '""') }
    }
}
$button.Add_Click({
    $menu = New-Object Windows.Forms.ContextMenuStrip
    $head = $menu.Items.Add('Unity is busy: Claude goes on meanwhile. Open in'); $head.Enabled = $false
    $c = Context
    if ($c) { foreach ($item in $c.items) { $entry = $menu.Items.Add($item.label); $entry.Tag = $item; $entry.Add_Click({ param($s, $e) Run $s.Tag }) } }
    $menu.Items.Add('-') | Out-Null
    $hide = $menu.Items.Add('Hide until Unity is back'); $hide.Add_Click({ $script:hidden = $true; $form.Hide() })
    $script:menuOpen = $true
    $menu.Add_Closed({ $script:menuOpen = $false })
    $menu.Show($button, 0, $button.Height)
})
$timer = New-Object Windows.Forms.Timer
$timer.Interval = 500
$timer.Add_Tick({
    if ($unity -eq $null -or $unity.HasExited) { $form.Close(); [Windows.Forms.Application]::Exit(); return }
    $alive = Get-Item -LiteralPath (Join-Path $dir 'alive')
    $busy = $alive -and ((Get-Date) - $alive.LastWriteTime).TotalSeconds -gt 3
    if (-not $busy) { $script:hidden = $false }
    $front = [UeFront]::Pid()
    $show = $script:menuOpen -or ($busy -and ($front -eq [uint32]$unityPid -or $front -eq [uint32]$PID) -and -not $script:hidden)
    if ($show -and -not $form.Visible) {
        $c = Context
        if ($c) { $form.Location = New-Object Drawing.Point([int]($c.x + $c.w - 210 - 24), [int]($c.y + $c.h - 36 - 40)) }
        $form.Show()
    } elseif (-not $show -and $form.Visible) { $form.Hide() }
})
$timer.Start()
[Windows.Forms.Application]::Run()
";
    }
}
