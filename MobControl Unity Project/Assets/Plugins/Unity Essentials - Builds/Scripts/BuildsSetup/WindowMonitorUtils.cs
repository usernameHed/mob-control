using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Runtime.InteropServices;

namespace UnityEssentials.BuildSetup
{
#if UNITY_STANDALONE_WIN
    /// <summary>
    /// 
    /// </summary>
    public static class WindowMonitorUtils
    {
        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
    
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);
    
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);
    
        [DllImport("user32.dll")]
        static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
    
        const uint MONITOR_DEFAULTTONEAREST = 2;
    
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int left, top, right, bottom; }
    
        [StructLayout(LayoutKind.Sequential)]
        public struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }
    
        public static Vector2Int GetCurrentMonitorSize()
        {
            IntPtr hwnd = GetActiveWindow();
    
            MONITORINFO info = new MONITORINFO();
            info.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
    
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            {
                int width  = info.rcMonitor.right - info.rcMonitor.left;
                int height = info.rcMonitor.bottom - info.rcMonitor.top;
    
                return new Vector2Int(width, height);
            }
    
            // fallback (primary monitor)
            return new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);
        }
    }
#endif
}
