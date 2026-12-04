using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using System.Runtime.InteropServices;

namespace UnityEssentials.BuildSetup
{
#if UNITY_STANDALONE_OSX
    /// <summary>
    /// 
    /// </summary>
    public static class MacOSMonitorUtils
    {
        private const string ObjCLib = "/usr/lib/libobjc.A.dylib";
        private const string CoreGraphicsLib = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

        [DllImport(ObjCLib)]
        private static extern IntPtr objc_getClass(string name);

        [DllImport(ObjCLib)]
        private static extern IntPtr sel_registerName(string selector);

        [DllImport(ObjCLib)]
        private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

        [DllImport(CoreGraphicsLib)]
        private static extern int CGGetActiveDisplayList(uint maxDisplays, IntPtr displayIDs, out uint displayCount);

        [DllImport(CoreGraphicsLib)]
        private static extern NSRect CGDisplayBounds(int display);

        [StructLayout(LayoutKind.Sequential)]
        private struct NSRect
        {
            public double x;
            public double y;
            public double width;
            public double height;
        }

        public static Vector2Int GetCurrentMonitorSize()
        {
            try
            {
                // Get NSApp and main window
                IntPtr nsApp = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
                if (nsApp == IntPtr.Zero) return Fallback();

                IntPtr mainWindow = objc_msgSend(nsApp, sel_registerName("mainWindow"));
                if (mainWindow == IntPtr.Zero) return Fallback();

                // Get window frame
                NSRect windowRect = Marshal.PtrToStructure<NSRect>(mainWindow); // This works for x64 Unity

                // Get list of displays
                uint maxDisplays = 16;
                IntPtr displayPtr = Marshal.AllocHGlobal(sizeof(int) * (int)maxDisplays);
                CGGetActiveDisplayList(maxDisplays, displayPtr, out uint count);

                int bestDisplay = 0;
                double bestOverlap = 0;

                for (int i = 0; i < count; i++)
                {
                    int displayId = Marshal.ReadInt32(displayPtr, i * sizeof(int));
                    NSRect bounds = CGDisplayBounds(displayId);

                    double overlap = Overlap(windowRect, bounds);
                    if (overlap > bestOverlap)
                    {
                        bestOverlap = overlap;
                        bestDisplay = displayId;
                    }
                }

                Marshal.FreeHGlobal(displayPtr);

                NSRect finalBounds = CGDisplayBounds(bestDisplay);
                return new Vector2Int((int)finalBounds.width, (int)finalBounds.height);
            }
            catch
            {
                return Fallback();
            }
        }

        private static double Overlap(NSRect a, NSRect b)
        {
            double x1 = Math.Max(a.x, b.x);
            double y1 = Math.Max(a.y, b.y);
            double x2 = Math.Min(a.x + a.width, b.x + b.width);
            double y2 = Math.Min(a.y + a.height, b.y + b.height);

            if (x2 < x1 || y2 < y1)
                return 0;

            return (x2 - x1) * (y2 - y1);
        }

        private static Vector2Int Fallback()
        {
            return new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);
        }
    }
    
    public static class MacFullScreen
    {
        private const string ObjCLib = "/usr/lib/libobjc.A.dylib";

        [DllImport(ObjCLib)]
        private static extern IntPtr objc_getClass(string name);

        [DllImport(ObjCLib)]
        private static extern IntPtr sel_registerName(string selector);

        [DllImport(ObjCLib)]
        private static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);

        public static void ToggleNativeFullScreen()
        {
            // Get NSApp
            IntPtr nsApp = objc_msgSend(objc_getClass("NSApplication"), sel_registerName("sharedApplication"));
            if (nsApp == IntPtr.Zero) return;

            // Get key window (Unity window)
            IntPtr window = objc_msgSend(nsApp, sel_registerName("keyWindow"));
            if (window == IntPtr.Zero) return;

            // Call [window toggleFullScreen:window]
            IntPtr sel = sel_registerName("toggleFullScreen:");
            objc_msgSend(window, sel);
        }
    }

#endif
}
