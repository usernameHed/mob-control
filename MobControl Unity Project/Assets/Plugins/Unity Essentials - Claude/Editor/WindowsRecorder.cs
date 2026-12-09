using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// "Record a clip" on Windows, with nothing to install: Windows PowerShell 5.1 (in every Windows 10 and 11) films the
    /// screen area of Unity's main window, the whole monitor holding it, or an area the person drags first on that monitor
    /// (a dimmed full-screen form in the same PowerShell, Esc or a click without a drag cancels) in the background (System.Drawing, 10 frames a second, the cursor drawn in), one
    /// JPEG per frame in Library/UnityEssentials.Claude/recordings/&lt;stamp&gt;/, until the stop file appears or a minute has
    /// passed. While it films, a red outline and a "● Recording 0:12" label (a click on it stops) sit on the filmed area: a click-through window
    /// kept out of the frames by Windows (Windows 10 2004 and newer; on older ones no outline, the composer's red pill only).
    /// Then Unity encodes the frames into an H.264 .mp4 (UnityEditor.Media.MediaEncoder) on the main thread, a few frames
    /// per editor update so the editor stays usable, at a steady 10 fps following the frames' real times, and deletes them.
    /// While it films, ✎ in the chat (a draw file) turns on live drawing: strokes on the area, filmed (Ink).
    /// The recorder's C# is compiled once by PowerShell into Library/UnityEssentials.Claude/recorder (a DLL reused after).
    /// </summary>
    internal static class WindowsRecorder
    {
        public const int FPS = 10;
        private const int MAX_WIDTH = 1920, MAX_HEIGHT = 1200; // bigger windows are scaled down (H.264 and upload sizes)
        private const int BUDGET_MS = 25; // the encoding's share of each editor update
        private const string FIRST_FRAME = "frame-00000.jpg";

        // PowerShell's part: the recorder loaded (compiled the first time), run, and its answer written to $done as the Mac
        // app writes its own ("0", or "1" and why on the next line). Variables set before it: $dir $stop $done $max
        // $unityPid $x $y $w $h $fps $maxW $maxH $cs $dll $mode $choose $draw $panes
        private const string SCRIPT = @"$ErrorActionPreference = 'Stop'
$why = $null
try {
    $loaded = $false
    if (Test-Path -LiteralPath $dll) {
        try { Add-Type -LiteralPath $dll; $loaded = $true } catch { $loaded = $false }
    }
    if (-not $loaded) {
        $source = [System.IO.File]::ReadAllText($cs)
        $refs = @('System.Drawing', 'System.Windows.Forms')
        try {
            Add-Type -TypeDefinition $source -ReferencedAssemblies $refs -OutputAssembly $dll -OutputType Library
            Add-Type -LiteralPath $dll
        } catch {
            Add-Type -TypeDefinition $source -ReferencedAssemblies $refs
        }
    }
    $why = [UeClipRecorder]::Run($dir, $stop, $draw, $panes, [int]$max, [int]$unityPid, [int]$x, [int]$y, [int]$w, [int]$h, [int]$fps, [int]$maxW, [int]$maxH, [string]$mode, [int]$choose)
} catch {
    $why = $_.Exception.Message
    if (-not $why) { $why = 'the recording failed' }
}
$code = '0'
if ($why) { $code = '1' }
[System.IO.File]::WriteAllText($done, ($code + ""`n"" + $why), (New-Object System.Text.UTF8Encoding $false))
";

        // The recorder, compiled by Windows PowerShell 5.1's Add-Type (C# 5: no $"", no ?., no =>). Coordinates are the
        // screen's real pixels (the process is made DPI aware first), Unity's window found by its process id.
        private const string RECORDER = @"using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using Microsoft.Win32;

public static class UeClipRecorder
{
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct CURSORINFO { public int cbSize; public int flags; public IntPtr hCursor; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] private struct ICONINFO { public bool fIcon; public int xHotspot; public int yHotspot; public IntPtr hbmMask; public IntPtr hbmColor; }
    private delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [DllImport(""user32.dll"")] private static extern bool SetProcessDPIAware();
    [DllImport(""user32.dll"")] private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport(""user32.dll"")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport(""user32.dll"")] private static extern int GetWindowThreadProcessId(IntPtr hWnd, out int pid);
    [DllImport(""user32.dll"")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport(""user32.dll"")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport(""user32.dll"")] private static extern IntPtr GetWindow(IntPtr hWnd, int cmd);
    [DllImport(""user32.dll"", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport(""user32.dll"")] private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
    [DllImport(""dwmapi.dll"")] private static extern int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out RECT rect, int size);
    [DllImport(""user32.dll"")] private static extern bool GetCursorInfo(ref CURSORINFO info);
    [DllImport(""user32.dll"")] private static extern bool GetIconInfo(IntPtr icon, out ICONINFO info);
    [DllImport(""user32.dll"")] private static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport(""gdi32.dll"")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport(""gdi32.dll"")] private static extern bool BitBlt(IntPtr dest, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport(""user32.dll"")] private static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport(""user32.dll"")] private static extern int ReleaseDC(IntPtr hWnd, IntPtr dc);
    [DllImport(""user32.dll"")] private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, int affinity);

    private static IntPtr s_cursor = IntPtr.Zero;
    private static int s_hotX, s_hotY;

    /// <summary>Films until the stop file, the time limit or Unity's end; null when frames were written, else why not
    /// (""cancelled"" when the area's choice was given up). `mode`: ""window"" (Unity's), ""screen"" (the monitor holding it)
    /// , ""select"" (an area dragged on that monitor, at most `chooseSeconds` to choose it) or ""pane"" (one of Unity's editor
    /// windows listed in `panesFile`, clicked)</summary>
    public static string Run(string dir, string stopFile, string drawFile, string panesFile, int maxSeconds, int unityPid, int x, int y, int w, int h, int fps, int maxW, int maxH, string mode, int chooseSeconds)
    {
        Aware();
        Rectangle area = Rectangle.Intersect(UnityArea(unityPid, new Rectangle(x, y, w, h)), SystemInformation.VirtualScreen);
        if (area.Width < 16 || area.Height < 16)
        {
            return ""Unity's window is not on a screen"";
        }
        if (mode == ""pane"")
        {
            Rectangle picked;
            if (!PanePicker.Pick(panesFile.Substring(0, panesFile.Length - "".panes"".Length), stopFile, chooseSeconds, out picked))
            {
                return ""cancelled"";
            }
            area = Rectangle.Intersect(picked, SystemInformation.VirtualScreen);
            if (area.Width < 16 || area.Height < 16)
            {
                return ""cancelled"";
            }
        }
        else if (mode == ""screen"" || mode == ""select"")
        {
            Rectangle monitor = Screen.FromRectangle(area).Bounds;
            area = monitor;
            if (mode == ""select"")
            {
                Rectangle picked;
                if (!Picker.Pick(monitor, stopFile, chooseSeconds, out picked))
                {
                    return ""cancelled"";
                }
                area = Rectangle.Intersect(picked, monitor);
                if (area.Width < 16 || area.Height < 16)
                {
                    return ""cancelled"";
                }
            }
        }
        double scale = Math.Min(1.0, Math.Min((double)maxW / area.Width, (double)maxH / area.Height));
        if (scale >= 1.0)
        {
            area.Width &= ~1; // H.264 wants even sizes
            area.Height &= ~1;
        }
        int ow = Math.Max(2, ((int)(area.Width * scale)) & ~1);
        int oh = Math.Max(2, ((int)(area.Height * scale)) & ~1);
        ImageCodecInfo jpeg = null;
        foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
        {
            if (codec.FormatID == ImageFormat.Jpeg.Guid)
            {
                jpeg = codec;
            }
        }
        EncoderParameters quality = new EncoderParameters(1);
        quality.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
        Process unity = null;
        try
        {
            unity = Process.GetProcessById(unityPid);
        }
        catch (Exception)
        {
            unity = null;
        }
        int step = Math.Max(20, 1000 / Math.Max(1, fps));
        StringBuilder times = new StringBuilder();
        int count = 0;
        string failed = null; // the first frame's error, told when no frame at all was taken
        Overlay overlay = Overlay.Open(area, stopFile);
        Ink ink = new Ink(area, drawFile);
        Stopwatch clock = Stopwatch.StartNew();
        try
        {
            using (Bitmap shot = new Bitmap(area.Width, area.Height, PixelFormat.Format24bppRgb))
            using (Bitmap small = scale < 1.0 ? new Bitmap(ow, oh, PixelFormat.Format24bppRgb) : null)
            {
                while (clock.ElapsedMilliseconds < maxSeconds * 1000L && !File.Exists(stopFile))
                {
                    if (unity != null && count % 10 == 0 && unity.HasExited)
                    {
                        break;
                    }
                    long at = clock.ElapsedMilliseconds;
                    try
                    {
                        using (Graphics g = Graphics.FromImage(shot))
                        {
                            // CaptureBlt: layered windows too (the live drawing's strokes); the outline, label and bar stay out (affinity)
                            // BitBlt itself: .NET Framework's CopyFromScreen refuses SourceCopy | CaptureBlt (not a valid enum value)
                            IntPtr screen = GetDC(IntPtr.Zero);
                            IntPtr into = g.GetHdc();
                            try
                            {
                                BitBlt(into, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020 | 0x40000000);
                            }
                            finally
                            {
                                g.ReleaseHdc(into);
                                ReleaseDC(IntPtr.Zero, screen);
                            }
                            DrawCursor(g, area);
                        }
                        Bitmap frame = shot;
                        if (small != null)
                        {
                            using (Graphics g = Graphics.FromImage(small))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                                g.DrawImage(shot, 0, 0, ow, oh);
                            }
                            frame = small;
                        }
                        string file = Path.Combine(dir, ""frame-"" + count.ToString(""00000"") + "".jpg"");
                        string part = file + "".part"";
                        frame.Save(part, jpeg, quality);
                        File.Move(part, file);
                        times.Append(count).Append(' ').Append(at).Append('\n');
                        count++;
                    }
                    catch (Exception e)
                    {
                        // the secure desktop (UAC, lock screen) cannot be copied: that frame is skipped
                        if (failed == null)
                        {
                            failed = e.Message;
                        }
                    }
                    if (overlay != null)
                    {
                        overlay.Tick(clock.ElapsedMilliseconds);
                    }
                    ink.Follow(File.Exists(drawFile));
                    ink.Tick();
                    long next = (at / step + 1) * step;
                    while (clock.ElapsedMilliseconds < next)
                    {
                        Application.DoEvents();
                        Thread.Sleep((int)Math.Max(1, Math.Min(15, next - clock.ElapsedMilliseconds)));
                    }
                }
            }
        }
        finally
        {
            ink.Dispose();
            if (overlay != null)
            {
                overlay.Close();
                overlay.Dispose();
            }
        }
        File.WriteAllText(Path.Combine(dir, ""frames.txt""), times.ToString());
        return (count == 0 ? (failed != null ? ""no frame could be taken: "" + failed : ""nothing was recorded"") : null);
    }

    /// <summary>Real pixels everywhere (per monitor on Windows 10 1703+, else the system's scale)</summary>
    private static void Aware()
    {
        try
        {
            if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
            {
                return;
            }
        }
        catch (Exception)
        {
            // older Windows: no such function
        }
        try
        {
            SetProcessDPIAware();
        }
        catch (Exception)
        {
        }
    }

    /// <summary>Unity's main window: its process' visible top window titled ""... - Unity ..."" (else its biggest one), in real
    /// pixels without the invisible borders; the editor's own guess when none is found</summary>
    private static Rectangle UnityArea(int pid, Rectangle guess)
    {
        IntPtr best = IntPtr.Zero;
        long bestScore = -1;
        EnumWindows(delegate (IntPtr hWnd, IntPtr unused)
        {
            int owner;
            GetWindowThreadProcessId(hWnd, out owner);
            if (owner != pid || !IsWindowVisible(hWnd) || IsIconic(hWnd) || GetWindow(hWnd, 4) != IntPtr.Zero)
            {
                return true;
            }
            RECT r;
            if (!Bounds(hWnd, out r))
            {
                return true;
            }
            StringBuilder title = new StringBuilder(512);
            GetWindowText(hWnd, title, 512);
            long score = (long)(r.Right - r.Left) * (r.Bottom - r.Top);
            if (title.ToString().IndexOf("" - Unity "", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                score += 1L << 40;
            }
            if (score > bestScore)
            {
                bestScore = score;
                best = hWnd;
            }
            return true;
        }, IntPtr.Zero);
        RECT b;
        if (best != IntPtr.Zero && Bounds(best, out b) && b.Right - b.Left > 16 && b.Bottom - b.Top > 16)
        {
            return Rectangle.FromLTRB(b.Left, b.Top, b.Right, b.Bottom);
        }
        return guess;
    }

    private static bool Bounds(IntPtr hWnd, out RECT r)
    {
        try
        {
            if (DwmGetWindowAttribute(hWnd, 9, out r, Marshal.SizeOf(typeof(RECT))) == 0 && r.Right > r.Left)
            {
                return true; // DWMWA_EXTENDED_FRAME_BOUNDS
            }
        }
        catch (Exception)
        {
        }
        return GetWindowRect(hWnd, out r);
    }

    /// <summary>The mouse pointer drawn where it is, by its hot spot (a screen copy has no pointer)</summary>
    private static void DrawCursor(Graphics g, Rectangle area)
    {
        CURSORINFO info = new CURSORINFO();
        info.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
        if (!GetCursorInfo(ref info) || (info.flags & 1) == 0 || info.hCursor == IntPtr.Zero)
        {
            return;
        }
        if (info.hCursor != s_cursor)
        {
            ICONINFO icon;
            if (GetIconInfo(info.hCursor, out icon))
            {
                s_hotX = icon.xHotspot;
                s_hotY = icon.yHotspot;
                if (icon.hbmMask != IntPtr.Zero)
                {
                    DeleteObject(icon.hbmMask);
                }
                if (icon.hbmColor != IntPtr.Zero)
                {
                    DeleteObject(icon.hbmColor);
                }
            }
            s_cursor = info.hCursor;
        }
        IntPtr hdc = g.GetHdc();
        try
        {
            DrawIconEx(hdc, info.pt.X - area.X - s_hotX, info.pt.Y - area.Y - s_hotY, info.hCursor, 0, 0, 0, IntPtr.Zero, 3);
        }
        finally
        {
            g.ReleaseHdc(hdc);
        }
    }

    private static int Build()
    {
        try
        {
            object v = Registry.GetValue(@""HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion"", ""CurrentBuildNumber"", ""0"");
            int build;
            return (int.TryParse(Convert.ToString(v), out build) ? build : 0);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    /// <summary>The area to film, dragged on a dimmed monitor: a see-through hole where it is dragged, a white edge and its
    /// size beside it; Esc, a right click, a click without a drag, the stop file or the time limit cancel. Shown modal
    /// in this same process, gone from the screen before the first frame</summary>
    private sealed class Picker : Form
    {
        private static readonly Color Hole = Color.FromArgb(255, 0, 255);
        private readonly Font _font = new Font(""Segoe UI"", 10f, FontStyle.Bold);
        private readonly string _stopFile;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly int _limitMs;
        private readonly System.Windows.Forms.Timer _watch = new System.Windows.Forms.Timer();
        private Point _start;
        private Point _current;
        private bool _dragging;
        private bool _picked;

        private Picker(Rectangle monitor, string stopFile, int seconds)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = monitor;
            BackColor = Color.Black;
            TransparencyKey = Hole; // the dragged area: a hole straight onto the screen
            Opacity = 0.45;
            DoubleBuffered = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            Text = ""Choose the area to record"";
            _stopFile = stopFile;
            _limitMs = Math.Max(5, seconds) * 1000;
            _watch.Interval = 250;
            _watch.Tick += delegate (object sender, EventArgs e)
            {
                if (File.Exists(_stopFile) || _clock.ElapsedMilliseconds > _limitMs)
                {
                    Close();
                }
            };
        }

        /// <summary>True with the area (screen pixels) when one was dragged</summary>
        public static bool Pick(Rectangle monitor, string stopFile, int seconds, out Rectangle area)
        {
            area = Rectangle.Empty;
            using (Picker picker = new Picker(monitor, stopFile, seconds))
            {
                picker._watch.Start();
                picker.ShowDialog();
                picker._watch.Stop();
                if (!picker._picked)
                {
                    return false;
                }
                Rectangle local = picker.Selection();
                area = new Rectangle(local.X + monitor.X, local.Y + monitor.Y, local.Width, local.Height);
            }
            // the form gone from the screen (and from the compositor) before the first frame is copied
            Application.DoEvents();
            Thread.Sleep(150);
            return true;
        }

        private Rectangle Selection()
        {
            return Rectangle.FromLTRB(Math.Min(_start.X, _current.X), Math.Min(_start.Y, _current.Y), Math.Max(_start.X, _current.X), Math.Max(_start.Y, _current.Y));
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate(); // the keys (Esc) come here
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                Close();
                return;
            }
            _start = e.Location;
            _current = e.Location;
            _dragging = true;
            Capture = true;
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (_dragging)
            {
                _current = e.Location;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!_dragging)
            {
                return;
            }
            _dragging = false;
            _current = e.Location;
            Rectangle s = Selection();
            _picked = s.Width >= 8 && s.Height >= 8; // a click without a drag cancels
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None; // no soft edges: they would blend with the see-through color
            string text;
            Rectangle s = Selection();
            Rectangle pill;
            if (_dragging && s.Width > 0 && s.Height > 0)
            {
                using (Pen pen = new Pen(Color.White, 1f))
                {
                    g.DrawRectangle(pen, s.X - 1, s.Y - 1, s.Width + 1, s.Height + 1);
                }
                using (SolidBrush hole = new SolidBrush(Hole))
                {
                    g.FillRectangle(hole, s);
                }
                text = s.Width + "" × "" + s.Height;
                Size size = TextRenderer.MeasureText(text, _font);
                pill = new Rectangle(s.Right - size.Width - 16, s.Bottom + 6, size.Width + 16, size.Height + 6);
                if (pill.Bottom > ClientSize.Height - 4)
                {
                    pill.Y = s.Bottom - pill.Height - 6;
                }
                pill.X = Math.Max(4, Math.Min(pill.X, ClientSize.Width - pill.Width - 4));
            }
            else
            {
                text = ""Drag to choose the area to record · Esc to cancel"";
                Size size = TextRenderer.MeasureText(text, _font);
                pill = new Rectangle((ClientSize.Width - size.Width) / 2 - 10, (ClientSize.Height - size.Height) / 2 - 4, size.Width + 20, size.Height + 8);
            }
            using (SolidBrush dark = new SolidBrush(Color.FromArgb(20, 20, 20)))
            {
                g.FillRectangle(dark, pill);
            }
            TextRenderer.DrawText(g, text, _font, pill, Color.White, Color.FromArgb(20, 20, 20), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _watch.Dispose();
                _font.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>One of Unity's editor windows clicked: the list Unity keeps fresh (""x y w h title"" per line, tabs, pixels,
    /// the front ones first), the one under the mouse framed in green with its title on a see-through, click-through form,
    /// the clicks taken by a nearly invisible one over every monitor. Esc, a right click, the stop file or the time limit
    /// cancel; a click beside every window does nothing</summary>
    private sealed class PanePicker : Form
    {
        private sealed class Pane
        {
            public Rectangle Rect;   // where the window shows (recorded)
            public Rectangle Header; // a tab's header (hovered there), empty for a shown window
            public string Id;
            public string Title;
        }

        private readonly string _file;
        private readonly string _stopFile;
        private readonly int _limitMs;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly System.Windows.Forms.Timer _watch = new System.Windows.Forms.Timer();
        private readonly PaneFrame _frame;
        private List<Pane> _panes = new List<Pane>();
        private Pane _hovered;
        private bool _picked;

        private PanePicker(string file, string stopFile, int seconds)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Color.Black;
            Opacity = 0.01; // unseen, yet every click comes here
            KeyPreview = true;
            Cursor = Cursors.Hand;
            Text = ""Choose the window to record"";
            _file = file;
            _stopFile = stopFile;
            _limitMs = Math.Max(5, seconds) * 1000;
            _frame = new PaneFrame();
            _watch.Interval = 250;
            _watch.Tick += delegate (object sender, EventArgs e)
            {
                if (File.Exists(_stopFile) || _clock.ElapsedMilliseconds > _limitMs)
                {
                    Close();
                    return;
                }
                ReadList();
                Hover(Cursor.Position);
            };
        }

        /// <summary>True with the window's rect (screen pixels) when one was clicked</summary>
        public static bool Pick(string clip, string stopFile, int seconds, out Rectangle area)
        {
            area = Rectangle.Empty;
            string file = clip + "".panes"";
            Pane pane;
            using (PanePicker picker = new PanePicker(file, stopFile, seconds))
            {
                picker.ReadList();
                picker._frame.Show();
                picker._watch.Start();
                picker.Hover(Cursor.Position);
                picker.ShowDialog();
                picker._watch.Stop();
                picker._frame.Close();
                picker._frame.Dispose();
                if (!picker._picked || picker._hovered == null)
                {
                    return false;
                }
                pane = picker._hovered;
            }
            Application.DoEvents();
            area = pane.Rect;
            if (!pane.Header.IsEmpty)
            {
                // a tab: Unity brings its window to the front and writes where it is (else its predicted place after 2.5 s)
                string placed = clip + "".area"";
                try
                {
                    File.Delete(placed);
                    File.WriteAllText(clip + "".picked"", pane.Id);
                }
                catch (Exception)
                {
                }
                Stopwatch asked = Stopwatch.StartNew();
                while (asked.ElapsedMilliseconds < 2500 && !File.Exists(stopFile))
                {
                    Rectangle told;
                    if (ReadArea(placed, out told))
                    {
                        area = told;
                        break;
                    }
                    Thread.Sleep(30);
                }
                if (File.Exists(stopFile))
                {
                    return false;
                }
            }
            Thread.Sleep(150); // both forms gone from the screen before the first frame
            return true;
        }

        /// <summary>Unity's list read again (being rewritten or unreadable: the last one kept)</summary>
        private void ReadList()
        {
            try
            {
                if (!File.Exists(_file))
                {
                    return;
                }
                // ""kind x y w h tx ty tw th id title"" (EditorPanes)
                List<Pane> read = new List<Pane>();
                foreach (string line in File.ReadAllLines(_file, Encoding.UTF8))
                {
                    string[] parts = line.Split(new char[] { '\t' }, 11);
                    if (parts.Length != 11)
                    {
                        continue;
                    }
                    int[] n = new int[8];
                    bool ok = true;
                    for (int k = 0; k < 8 && ok; k++)
                    {
                        ok = int.TryParse(parts[k + 1], out n[k]);
                    }
                    if (!ok || n[2] <= 0 || n[3] <= 0)
                    {
                        continue;
                    }
                    Pane pane = new Pane();
                    pane.Rect = new Rectangle(n[0], n[1], n[2], n[3]);
                    pane.Header = parts[0] == ""tab"" && n[6] > 0 && n[7] > 0 ? new Rectangle(n[4], n[5], n[6], n[7]) : Rectangle.Empty;
                    pane.Id = parts[9];
                    pane.Title = parts[10];
                    read.Add(pane);
                }
                _panes = read;
            }
            catch (Exception)
            {
            }
        }

        private void Hover(Point screen)
        {
            // a tab header first, else a shown window
            Pane found = null;
            foreach (Pane pane in _panes)
            {
                if (!pane.Header.IsEmpty && pane.Header.Contains(screen))
                {
                    found = pane;
                    break;
                }
            }
            if (found == null)
            {
                foreach (Pane pane in _panes)
                {
                    if (pane.Header.IsEmpty && pane.Rect.Contains(screen))
                    {
                        found = pane;
                        break;
                    }
                }
            }
            bool same = found == null ? _hovered == null
                : (_hovered != null && _hovered.Rect == found.Rect && _hovered.Header == found.Header && _hovered.Title == found.Title);
            if (!same)
            {
                _hovered = found;
                _frame.Show(found == null ? Rectangle.Empty : found.Rect, found == null ? Rectangle.Empty : found.Header, found == null ? null : found.Title, screen);
            }
        }

        /// <summary>""x y w h"" written by Unity once the tab's window is in front</summary>
        private static bool ReadArea(string file, out Rectangle area)
        {
            area = Rectangle.Empty;
            try
            {
                if (!File.Exists(file))
                {
                    return false;
                }
                string[] n = File.ReadAllText(file).Split(new char[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
                int x, y, w, h;
                if (n.Length == 4 && int.TryParse(n[0], out x) && int.TryParse(n[1], out y) && int.TryParse(n[2], out w) && int.TryParse(n[3], out h) && w > 0 && h > 0)
                {
                    area = new Rectangle(x, y, w, h);
                    return true;
                }
            }
            catch (Exception)
            {
            }
            return false;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate(); // the keys (Esc) come here
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                Close();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Hover(Cursor.Position);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                Close();
                return;
            }
            Hover(Cursor.Position);
            if (_hovered != null)
            {
                _picked = true;
                Close();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _watch.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>The green frame and title of the window under the mouse (or a hint), see-through and click-through</summary>
    private sealed class PaneFrame : Form
    {
        private static readonly Color Key = Color.FromArgb(255, 0, 255);
        private static readonly Color Green = Color.FromArgb(79, 209, 139);
        private readonly Font _font = new Font(""Segoe UI"", 10f, FontStyle.Bold);
        private Rectangle _rect = Rectangle.Empty;
        private Rectangle _header = Rectangle.Empty;
        private string _title;
        private Point _mouse;

        public PaneFrame()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = SystemInformation.VirtualScreen;
            BackColor = Key;
            TransparencyKey = Key;
            DoubleBuffered = true;
            Text = ""Window to record"";
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; // layered, click-through, no taskbar, never activated
                return p;
            }
        }

        public void Show(Rectangle rect, Rectangle header, string title, Point mouse)
        {
            _rect = rect;
            _header = header;
            _title = title;
            _mouse = mouse;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None; // no soft edges: they would blend with the see-through color
            Point origin = Bounds.Location;
            if (_title != null && _rect.Width > 0)
            {
                Rectangle r = new Rectangle(_rect.X - origin.X, _rect.Y - origin.Y, _rect.Width, _rect.Height);
                using (Pen pen = new Pen(Green, 4f))
                {
                    pen.Alignment = PenAlignment.Inset;
                    g.DrawRectangle(pen, r);
                }
                Size text = TextRenderer.MeasureText(_title, _font);
                Rectangle chip = new Rectangle(r.X + 8, r.Y + 8, text.Width + 16, text.Height + 6);
                using (SolidBrush brush = new SolidBrush(Green))
                {
                    g.FillRectangle(brush, chip);
                }
                TextRenderer.DrawText(g, _title, _font, chip, Color.Black, Green, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                if (!_header.IsEmpty)
                {
                    // the tab header itself: where the click brings that window to the front
                    using (Pen pen = new Pen(Green, 3f))
                    {
                        pen.Alignment = PenAlignment.Inset;
                        g.DrawRectangle(pen, new Rectangle(_header.X - origin.X, _header.Y - origin.Y, _header.Width, _header.Height));
                    }
                }
                return;
            }
            string hint = ""Click an editor window to record it · Esc to cancel"";
            Rectangle monitor = Screen.FromPoint(_mouse).Bounds;
            Size size = TextRenderer.MeasureText(hint, _font);
            Rectangle pill = new Rectangle(monitor.X - origin.X + (monitor.Width - size.Width) / 2 - 10, monitor.Y - origin.Y + 60, size.Width + 20, size.Height + 8);
            Color dark = Color.FromArgb(20, 20, 20);
            using (SolidBrush brush = new SolidBrush(dark))
            {
                g.FillRectangle(brush, pill);
            }
            TextRenderer.DrawText(g, hint, _font, pill, Color.White, dark, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Live drawing on the recording (Unity's ✎ while it films): on while the draw file exists. A see-through
    /// form shows the strokes (filmed), a nearly invisible one under it takes the mouse (a see-through pixel would let the
    /// click through), a bar under the area (colours, Undo, Clear, Fade, Done) is kept out of the frames. Done or Esc
    /// removes the draw file, so Unity's button follows. ScreenDrawWindow's colours and 5 point line</summary>
    private sealed class Ink : IDisposable
    {
        public static readonly Color[] Colors = { Color.FromArgb(255, 38, 38), Color.FromArgb(255, 217, 26), Color.FromArgb(51, 217, 77), Color.White };
        public const long FADE_AFTER = 3000, FADE_FOR = 500;

        public sealed class Stroke
        {
            public Color Color;
            public List<Point> Points = new List<Point>();
            public long Ended = -1;
        }

        public readonly List<Stroke> Strokes = new List<Stroke>();
        public readonly Stopwatch Clock = Stopwatch.StartNew();
        public Color Color = Colors[0];
        public bool Fade;
        public float Width = 5f;
        private readonly Rectangle _area;
        private readonly string _drawFile;
        private InkCanvas _canvas;
        private InkInput _input;
        private InkBar _bar;
        private bool _on;

        public Ink(Rectangle area, string drawFile)
        {
            _area = area;
            _drawFile = drawFile;
        }

        public void Follow(bool wanted)
        {
            if (wanted == _on)
            {
                return;
            }
            _on = wanted;
            Strokes.Clear();
            if (wanted)
            {
                try
                {
                    if (_canvas == null)
                    {
                        _input = new InkInput(this, _area);
                        _canvas = new InkCanvas(this, _area);
                        _bar = new InkBar(this, _area);
                        using (Graphics g = _input.CreateGraphics())
                        {
                            Width = 5f * g.DpiX / 96f; // points to this monitor's pixels
                        }
                    }
                    _input.Show();
                    _canvas.Show();
                    _bar.Show();
                    _input.Activate(); // Esc comes here
                }
                catch (Exception)
                {
                    // no live drawing on this Windows: the recording goes on
                }
            }
            else
            {
                if (_input != null)
                {
                    _input.Hide();
                    _canvas.Hide();
                    _bar.Hide();
                }
                try
                {
                    File.Delete(_drawFile);
                }
                catch (Exception)
                {
                }
            }
            Changed();
        }

        /// <summary>Done, Esc: drawing off, back to normal clicks</summary>
        public void Stop()
        {
            Follow(false);
        }

        public void Changed()
        {
            if (_canvas != null)
            {
                _canvas.Invalidate();
                _bar.Invalidate();
            }
        }

        /// <summary>Fading strokes faded and dropped</summary>
        public void Tick()
        {
            if (!_on || !Fade || Strokes.Count == 0)
            {
                return;
            }
            long now = Clock.ElapsedMilliseconds;
            Strokes.RemoveAll(delegate (Stroke s) { return s.Ended >= 0 && now - s.Ended > FADE_AFTER + FADE_FOR; });
            _canvas.Invalidate();
        }

        public void Dispose()
        {
            if (_canvas != null)
            {
                _bar.Close();
                _canvas.Close();
                _input.Close();
                _bar.Dispose();
                _canvas.Dispose();
                _input.Dispose();
                _canvas = null;
            }
        }
    }

    /// <summary>The strokes, on a see-through, click-through form (filmed)</summary>
    private sealed class InkCanvas : Form
    {
        private static readonly Color Key = Color.FromArgb(255, 0, 255);
        private readonly Ink _ink;

        public InkCanvas(Ink ink, Rectangle area)
        {
            _ink = ink;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = area;
            BackColor = Key;
            TransparencyKey = Key;
            DoubleBuffered = true;
            Text = ""Drawing"";
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; // layered, click-through, no taskbar, never activated
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None; // no soft edges: they would blend with the see-through color
            long now = _ink.Clock.ElapsedMilliseconds;
            foreach (Ink.Stroke s in _ink.Strokes)
            {
                if (s.Points.Count == 0)
                {
                    continue;
                }
                if (_ink.Fade && s.Ended >= 0 && now - s.Ended > Ink.FADE_AFTER)
                {
                    continue; // a color key has no half-transparent: a fading stroke goes at once after its 3 s
                }
                using (Pen pen = new Pen(s.Color, _ink.Width))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    if (s.Points.Count == 1)
                    {
                        using (SolidBrush b = new SolidBrush(s.Color))
                        {
                            g.FillEllipse(b, s.Points[0].X - _ink.Width / 2, s.Points[0].Y - _ink.Width / 2, _ink.Width, _ink.Width);
                        }
                    }
                    else
                    {
                        g.DrawLines(pen, s.Points.ToArray());
                    }
                }
            }
        }
    }

    /// <summary>Takes the mouse over the area while drawing: 1 % opaque, so Windows gives it the clicks (filmed, unseen)</summary>
    private sealed class InkInput : Form
    {
        private readonly Ink _ink;
        private bool _down;

        public InkInput(Ink ink, Rectangle area)
        {
            _ink = ink;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = area;
            BackColor = Color.Black;
            Opacity = 0.01;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            Text = ""Drawing"";
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                _ink.Stop();
                return;
            }
            if (e.Control && e.KeyCode == Keys.Z && _ink.Strokes.Count > 0)
            {
                _ink.Strokes.RemoveAt(_ink.Strokes.Count - 1);
                _ink.Changed();
                return;
            }
            base.OnKeyDown(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }
            _down = true;
            Capture = true;
            Ink.Stroke s = new Ink.Stroke();
            s.Color = _ink.Color;
            s.Points.Add(e.Location);
            _ink.Strokes.Add(s);
            _ink.Changed();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (!_down || _ink.Strokes.Count == 0)
            {
                return;
            }
            List<Point> points = _ink.Strokes[_ink.Strokes.Count - 1].Points;
            Point last = points[points.Count - 1];
            if (Math.Abs(e.X - last.X) + Math.Abs(e.Y - last.Y) < 2)
            {
                return;
            }
            points.Add(e.Location);
            _ink.Changed();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!_down)
            {
                return;
            }
            _down = false;
            if (_ink.Strokes.Count > 0)
            {
                _ink.Strokes[_ink.Strokes.Count - 1].Ended = _ink.Clock.ElapsedMilliseconds;
            }
            _ink.Changed();
        }
    }

    /// <summary>Colours, Undo, Clear, Fade, Done under the area (else above it, else inside its bottom), never activated,
    /// kept out of the frames (Windows 10 2004+)</summary>
    private sealed class InkBar : Form
    {
        private static readonly Color Back = Color.FromArgb(26, 26, 26);
        private static readonly string[] Titles = { ""Undo"", ""Clear"", ""Fade"", ""Done"" };
        private readonly Ink _ink;
        private readonly Font _font = new Font(""Segoe UI"", 9f, FontStyle.Bold);
        private readonly List<Rectangle> _hits = new List<Rectangle>();
        private float _scale = 1f;

        public InkBar(Ink ink, Rectangle area)
        {
            _ink = ink;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Back;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = ""Drawing tools"";
            using (Graphics g = CreateGraphics())
            {
                _scale = g.DpiX / 96f;
            }
            int width = (int)(12 * _scale) + Ink.Colors.Length * (int)(28 * _scale);
            foreach (string t in Titles)
            {
                width += TextRenderer.MeasureText(t, _font).Width + (int)(26 * _scale);
            }
            Size size = new Size(width + (int)(6 * _scale), (int)(36 * _scale));
            Rectangle room = Screen.FromRectangle(area).WorkingArea;
            Point at = new Point(area.X + (area.Width - size.Width) / 2, area.Bottom + (int)(10 * _scale));
            if (at.Y + size.Height > room.Bottom)
            {
                at.Y = area.Y - size.Height - (int)(10 * _scale);
            }
            if (at.Y < room.Top)
            {
                at.Y = Math.Min(room.Bottom, area.Bottom) - size.Height - (int)(80 * _scale);
            }
            at.X = Math.Max(room.Left + 4, Math.Min(at.X, room.Right - size.Width - 4));
            Bounds = new Rectangle(at, size);
            SetWindowDisplayAffinity(Handle, 0x11);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x8000000; // no taskbar, never activated (clicks still come)
                return p;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            _hits.Clear();
            int x = (int)(12 * _scale);
            int mid = ClientSize.Height / 2;
            int dot = (int)(22 * _scale);
            foreach (Color c in Ink.Colors)
            {
                Rectangle r = new Rectangle(x, mid - dot / 2, dot, dot);
                using (SolidBrush b = new SolidBrush(c))
                {
                    g.FillEllipse(b, r);
                }
                if (c.ToArgb() == _ink.Color.ToArgb())
                {
                    using (Pen ring = new Pen(Color.White, 2f * _scale))
                    {
                        g.DrawEllipse(ring, Rectangle.Inflate(r, (int)(3 * _scale), (int)(3 * _scale)));
                    }
                }
                _hits.Add(r);
                x += (int)(28 * _scale);
            }
            for (int i = 0; i < Titles.Length; i++)
            {
                Size text = TextRenderer.MeasureText(Titles[i], _font);
                Rectangle r = new Rectangle(x, mid - (int)(12 * _scale), text.Width + (int)(20 * _scale), (int)(24 * _scale));
                Color back = i == 3 ? Color.FromArgb(217, 115, 64) : (i == 2 && _ink.Fade ? Color.FromArgb(76, 126, 255) : Color.FromArgb(82, 82, 82));
                using (SolidBrush b = new SolidBrush(back))
                {
                    g.FillRectangle(b, r);
                }
                TextRenderer.DrawText(g, Titles[i], _font, r, Color.White, back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                _hits.Add(r);
                x += r.Width + (int)(6 * _scale);
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            for (int i = 0; i < _hits.Count; i++)
            {
                if (!Rectangle.Inflate(_hits[i], 3, 3).Contains(e.Location))
                {
                    continue;
                }
                int button = i - Ink.Colors.Length;
                if (button < 0)
                {
                    _ink.Color = Ink.Colors[i];
                }
                else if (button == 0 && _ink.Strokes.Count > 0)
                {
                    _ink.Strokes.RemoveAt(_ink.Strokes.Count - 1);
                }
                else if (button == 1)
                {
                    _ink.Strokes.Clear();
                }
                else if (button == 2)
                {
                    _ink.Fade = !_ink.Fade;
                }
                else if (button == 3)
                {
                    _ink.Stop();
                    return;
                }
                _ink.Changed();
                return;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>The red outline round the filmed area: click-through, never focused, and left out of every screen capture by
    /// Windows (WDA_EXCLUDEFROMCAPTURE, Windows 10 2004+), so the clip never shows it; its ""● Recording 0:12"" label is a
    /// small form of its own (Pill) that takes clicks: a click stops the recording</summary>
    private sealed class Overlay : Form
    {
        private static readonly Color Red = Color.FromArgb(235, 64, 64);
        private Pill _pill;

        private Overlay(Rectangle area)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            Bounds = area;
            BackColor = Color.Magenta;
            TransparencyKey = Color.Magenta;
            DoubleBuffered = true;
            Text = ""Recording"";
        }

        public static Overlay Open(Rectangle area, string stopFile)
        {
            if (Build() < 19041)
            {
                return null; // older Windows would show it black in the frames: no outline there
            }
            Overlay overlay = null;
            try
            {
                overlay = new Overlay(area);
                if (!SetWindowDisplayAffinity(overlay.Handle, 0x11))
                {
                    overlay.Dispose();
                    return null;
                }
                overlay.Show();
                overlay._pill = Pill.Open(area, stopFile);
                overlay.Tick(0);
                return overlay;
            }
            catch (Exception)
            {
                if (overlay != null)
                {
                    overlay.Dispose();
                }
                return null;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; // layered, click-through, no taskbar, never activated
                return p;
            }
        }

        public void Tick(long ms)
        {
            if (_pill != null)
            {
                _pill.Tick(ms);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.None; // no soft edges: they would blend with the see-through color
            using (Pen pen = new Pen(Red, 4f))
            {
                pen.Alignment = PenAlignment.Inset;
                g.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _pill != null)
            {
                _pill.Close();
                _pill.Dispose();
                _pill = null;
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>""● Recording 0:12"" at the bottom of the filmed area, ""■ Stop"" under the mouse; a click writes the stop
    /// file (the recording ends as with the chat's button). Never focused, left out of the frames</summary>
    private sealed class Pill : Form
    {
        private static readonly Color Red = Color.FromArgb(235, 64, 64);
        private static readonly Color Dark = Color.FromArgb(200, 40, 40);
        private readonly Font _font = new Font(""Segoe UI"", 10f, FontStyle.Bold);
        private readonly Rectangle _area;
        private readonly string _stopFile;
        private int _seconds = -1;
        private string _label = """";
        private bool _hover;
        private bool _stopped;

        private Pill(Rectangle area, string stopFile)
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Red;
            DoubleBuffered = true;
            Cursor = Cursors.Hand;
            Text = ""Stop recording"";
            _area = area;
            _stopFile = stopFile;
        }

        public static Pill Open(Rectangle area, string stopFile)
        {
            Pill pill = null;
            try
            {
                pill = new Pill(area, stopFile);
                if (!SetWindowDisplayAffinity(pill.Handle, 0x11))
                {
                    pill.Dispose();
                    return null;
                }
                pill.Tick(0);
                pill.Show();
                return pill;
            }
            catch (Exception)
            {
                if (pill != null)
                {
                    pill.Dispose();
                }
                return null;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams p = base.CreateParams;
                p.ExStyle |= 0x80 | 0x8000000; // no taskbar, never activated (clicks still come)
                return p;
            }
        }

        public void Tick(long ms)
        {
            int seconds = (int)(ms / 1000);
            if (seconds == _seconds)
            {
                return;
            }
            _seconds = seconds;
            _label = _stopped ? ""● Saving…"" : ""● Recording "" + (seconds / 60) + "":"" + (seconds % 60).ToString(""00"");
            Size text = TextRenderer.MeasureText(""● Recording 00:00"", _font);
            Size size = new Size(text.Width + 24, text.Height + 8);
            Bounds = new Rectangle(_area.X + (_area.Width - size.Width) / 2, _area.Bottom - size.Height - 14, size.Width, size.Height);
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && !_stopped)
            {
                _stopped = true;
                _label = ""● Saving…"";
                Invalidate();
                try
                {
                    File.WriteAllText(_stopFile, """");
                }
                catch (Exception)
                {
                    // the chat's button or the time limit still end it
                }
            }
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color back = _hover && !_stopped ? Dark : Red;
            string text = _hover && !_stopped ? ""■ Stop"" : _label;
            using (SolidBrush brush = new SolidBrush(back))
            {
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
            TextRenderer.DrawText(e.Graphics, text, _font, ClientRectangle, Color.White, back, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _font.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
";

        /// <summary>Films `area` (Unity's window, the monitor holding it, or an area dragged on it within `chooseSeconds`)
        /// into `clip` (an .mp4); null when it is written, else why not ("nothing was recorded" when stopped before the first
        /// frame, ScreenRecorder.CANCELLED when the area's choice was given up). `started` is called on the main thread when the first frame is taken (the
        /// timer starts there), `saving` when filming ends and the encoding starts.</summary>
        public static async Task<string> Record(string clip, string stop, string draw, int maxSeconds, RecordArea area, int chooseSeconds, Action started, Action saving)
        {
            string frames = Path.Combine(Path.GetDirectoryName(clip), Path.GetFileNameWithoutExtension(clip));
            string done = clip + ".done";
            try
            {
                Directory.CreateDirectory(frames);
                string cs, dll;
                Tool(out cs, out dll);
                Rect unity = EditorGUIUtility.GetMainWindowPosition(); // points: the editor's guess, used if the window is not found
                float ppp = EditorGUIUtility.pixelsPerPoint;
                string script = Set("dir", frames) + Set("stop", stop) + Set("done", done) + Set("cs", cs) + Set("dll", dll)
                    + Set("max", maxSeconds) + Set("unityPid", Process.GetCurrentProcess().Id)
                    + Set("x", Mathf.RoundToInt(unity.x * ppp)) + Set("y", Mathf.RoundToInt(unity.y * ppp))
                    + Set("w", Mathf.RoundToInt(unity.width * ppp)) + Set("h", Mathf.RoundToInt(unity.height * ppp))
                    + Set("fps", FPS) + Set("maxW", MAX_WIDTH) + Set("maxH", MAX_HEIGHT)
                    + Set("mode", area == RecordArea.FullScreen ? "screen" : area == RecordArea.Selection ? "select" : area == RecordArea.EditorPane ? "pane" : "window")
                    + Set("panes", clip + ".panes")
                    + Set("choose", chooseSeconds) + Set("draw", draw) + SCRIPT;
                ProcessStartInfo info = new ProcessStartInfo(WindowsShell.PowerShell, "-NoProfile -NonInteractive -Sta " + WindowsShell.PowerShellArgs(script))
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true,
                };
                using (Process process = Process.Start(info))
                {
                    Task<string> errors = process.StandardError.ReadToEndAsync(); // read as it comes: a full pipe would stall it
                    string first = Path.Combine(frames, FIRST_FRAME);
                    bool going = false;
                    Stopwatch wait = Stopwatch.StartNew();
                    while (!process.HasExited)
                    {
                        if (!going && File.Exists(first))
                        {
                            going = true;
                            started?.Invoke();
                        }
                        if (wait.ElapsedMilliseconds > (maxSeconds + 30 + (ScreenRecorder.Picks(area) ? chooseSeconds : 0)) * 1000L)
                        {
                            Kill(process);
                            return ("the recording did not end");
                        }
                        await Task.Delay(100); // back on the main thread after each wait
                    }
                    saving?.Invoke();
                    string answer = File.Exists(done) ? File.ReadAllText(done) : null;
                    if (answer == null)
                    {
                        string why = errors.Wait(1000) ? errors.Result.Trim() : "";
                        return (why.Length > 0 ? "PowerShell: " + why.Split('\n')[0].Trim() : "PowerShell ended without a word");
                    }
                    string[] lines = answer.Split(new[] { '\n' }, 2);
                    if (lines[0].Trim() != "0")
                    {
                        string why = lines.Length > 1 ? lines[1].Trim() : "";
                        if (why == "nothing was recorded" && wait.ElapsedMilliseconds > 4000)
                        {
                            // stopped a while after the click and still no frame: said, not dropped without a word (the
                            // first recording compiles the recorder, and an antivirus may scan it: a few more seconds)
                            return ($"the recorder had not started after {wait.ElapsedMilliseconds / 1000} s (the first time it is built: wait for the timer to run, then stop)");
                        }
                        return (why.Length > 0 ? why : "the clip was not recorded");
                    }
                }
                return (await Encode(frames, clip));
            }
            catch (Exception e)
            {
                return (e.Message);
            }
            finally
            {
                Forget(done);
                try
                {
                    if (Directory.Exists(frames))
                    {
                        Directory.Delete(frames, true);
                    }
                }
                catch (Exception)
                {
                    // left there: the next recording's prune takes it
                }
            }
        }

        /// <summary>The frames listed in frames.txt ("index milliseconds" per line) encoded into an H.264 .mp4; null when
        /// written, else why not</summary>
        internal static Task<string> Encode(string frames, string clip)
        {
            List<string> files = new List<string>();
            List<long> times = new List<long>();
            string list = Path.Combine(frames, "frames.txt");
            if (File.Exists(list))
            {
                foreach (string line in File.ReadAllLines(list))
                {
                    string[] parts = line.Trim().Split(' ');
                    int index;
                    long ms;
                    if (parts.Length == 2 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out index)
                        && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out ms))
                    {
                        string file = Path.Combine(frames, "frame-" + index.ToString("00000", CultureInfo.InvariantCulture) + ".jpg");
                        if (File.Exists(file) && (times.Count == 0 || ms >= times[times.Count - 1]))
                        {
                            files.Add(file);
                            times.Add(ms);
                        }
                    }
                }
            }
            if (files.Count == 0)
            {
                return (Task.FromResult("nothing was recorded"));
            }
            return (new ClipEncoder(files, times, clip).Run());
        }

        /// <summary>One clip encoded a few frames per editor update; a script reload waits for it (a few seconds)</summary>
        private sealed class ClipEncoder
        {
            private readonly List<string> _files;
            private readonly List<long> _times;
            private readonly string _clip;
            private readonly TaskCompletionSource<string> _result = new TaskCompletionSource<string>();
            private MediaEncoder _encoder;
            private Texture2D _jpeg;
            private Texture2D _frame;
            private int _width, _height;
            private int _next;      // the clip's next frame
            private int _shown = -1; // the captured frame in _frame
            private int _total;
            private bool _locked;

            public ClipEncoder(List<string> files, List<long> times, string clip)
            {
                _files = files;
                _times = times;
                _clip = clip;
            }

            public Task<string> Run()
            {
                try
                {
                    _jpeg = new Texture2D(2, 2, TextureFormat.RGB24, false) { hideFlags = HideFlags.HideAndDontSave };
                    if (!_jpeg.LoadImage(File.ReadAllBytes(_files[0]), false))
                    {
                        Finish("the first frame could not be read");
                        return (_result.Task);
                    }
                    _width = _jpeg.width & ~1;
                    _height = _jpeg.height & ~1;
                    _frame = new Texture2D(_width, _height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                    // a steady frame rate over the frames' real times: a slow frame shows longer, a missed one repeats the last
                    _total = (int)((_times[_times.Count - 1] - _times[0]) * FPS / 1000) + 1;
                    VideoTrackAttributes video = new VideoTrackAttributes
                    {
                        frameRate = new MediaRational(FPS), width = (uint)_width, height = (uint)_height,
                        includeAlpha = false, bitRateMode = VideoBitrateMode.Medium,
                    };
                    _encoder = new MediaEncoder(_clip, video);
                }
                catch (Exception e)
                {
                    Finish("the video encoder could not start (" + e.Message + ")");
                    return (_result.Task);
                }
                EditorApplication.LockReloadAssemblies(); // a recompile now would leave a broken clip
                _locked = true;
                EditorApplication.update += Step;
                EditorApplication.quitting += Quit;
                return (_result.Task);
            }

            private void Step()
            {
                Stopwatch budget = Stopwatch.StartNew();
                try
                {
                    while (_next < _total && budget.ElapsedMilliseconds < BUDGET_MS)
                    {
                        long at = _times[0] + _next * 1000L / FPS;
                        int pick = Math.Max(0, _shown);
                        while (pick + 1 < _times.Count && _times[pick + 1] <= at)
                        {
                            pick++;
                        }
                        if (pick != _shown)
                        {
                            Load(pick);
                            _shown = pick;
                        }
                        _encoder.AddFrame(_frame);
                        _next++;
                    }
                    if (_next >= _total)
                    {
                        Finish(null);
                    }
                }
                catch (Exception e)
                {
                    Finish("the clip could not be encoded (" + e.Message + ")");
                }
            }

            /// <summary>A frame's JPEG into the encoder's texture (a frame not read keeps the one before)</summary>
            private void Load(int index)
            {
                if (!_jpeg.LoadImage(File.ReadAllBytes(_files[index]), false) || _jpeg.width < _width || _jpeg.height < _height)
                {
                    return;
                }
                if (_jpeg.width == _width && _jpeg.height == _height)
                {
                    _frame.SetPixels32(_jpeg.GetPixels32());
                }
                else
                {
                    _frame.SetPixels(_jpeg.GetPixels(0, _jpeg.height - _height, _width, _height));
                }
            }

            private void Quit()
            {
                Finish("Unity closed");
            }

            private void Finish(string reason)
            {
                EditorApplication.update -= Step;
                EditorApplication.quitting -= Quit;
                try
                {
                    _encoder?.Dispose();
                }
                catch (Exception e)
                {
                    reason = reason ?? "the clip could not be finished (" + e.Message + ")";
                }
                _encoder = null;
                if (_jpeg != null)
                {
                    UnityEngine.Object.DestroyImmediate(_jpeg);
                    _jpeg = null;
                }
                if (_frame != null)
                {
                    UnityEngine.Object.DestroyImmediate(_frame);
                    _frame = null;
                }
                if (_locked)
                {
                    _locked = false;
                    EditorApplication.UnlockReloadAssemblies();
                }
                if (reason != null)
                {
                    Forget(_clip);
                }
                _result.TrySetResult(reason);
            }
        }

        /// <summary>The recorder's source in Library/UnityEssentials.Claude/recorder, named by its hash so a changed
        /// recorder is compiled again (older copies removed)</summary>
        private static void Tool(out string cs, out string dll)
        {
            string folder = ClaudePaths.In("recorder");
            Directory.CreateDirectory(folder);
            string hash;
            using (SHA256 sha = SHA256.Create())
            {
                hash = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(RECORDER))).Replace("-", "").Substring(0, 12).ToLowerInvariant();
            }
            string name = "recorder-" + hash;
            cs = Path.Combine(folder, name + ".cs");
            dll = Path.Combine(folder, name + ".dll");
            if (!File.Exists(cs))
            {
                foreach (string old in Directory.GetFiles(folder, "recorder-*"))
                {
                    Forget(old);
                }
                File.WriteAllText(cs, RECORDER, new UTF8Encoding(false));
            }
        }

        private static string Set(string name, string value)
        {
            return ("$" + name + " = " + WindowsShell.PsQuote(value) + "\n");
        }

        private static string Set(string name, int value)
        {
            return ("$" + name + " = " + value.ToString(CultureInfo.InvariantCulture) + "\n");
        }

        private static void Kill(Process process)
        {
            try
            {
                process.Kill();
            }
            catch (Exception)
            {
                // ended meanwhile
            }
        }

        private static void Forget(string file)
        {
            try
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            catch (Exception)
            {
                // left there
            }
        }
    }
}
