using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DesktopCar.Core;
using Microsoft.Win32;

namespace DesktopCar.Spike
{
    internal sealed class WindowsEnvironment : IObstacleProvider, IWorkAreaProvider, IDisposable
    {
        private static readonly TimeSpan WorkAreaCacheTtl = TimeSpan.FromMilliseconds(500);
        private const int DwmwaCloaked = 14;
        private const int GwlExStyle = -20;
        private const long WsExTransparent = 0x00000020L;
        private const long WsExToolWindow = 0x00000080L;
        private const long WsExLayered = 0x00080000L;
        private const long WsExNoActivate = 0x08000000L;

        private static readonly HashSet<string> IgnoredWindowClasses = new HashSet<string>(StringComparer.Ordinal)
        {
            "Progman",
            "WorkerW",
            "Shell_TrayWnd",
            "Shell_SecondaryTrayWnd",
            "Windows.UI.Core.CoreWindow",
            "XamlExplorerHostIslandWindow",
            "Xaml_WindowedPopupClass",
            "CEF-OSC-WIDGET"
        };

        private readonly Func<IntPtr> carHandle;
        private readonly Func<IntPtr> selectionHandle;
        private readonly Func<IntPtr> overlayHandle;
        private readonly Func<Rectangle[]> screenWorkAreasProvider;
        private readonly Stopwatch cacheClock = Stopwatch.StartNew();
        private readonly object cacheLock = new object();
        private Rectangle[] cachedWorkAreas;
        private TimeSpan cacheExpiresAt;
        private bool disposed;

        internal WindowsEnvironment(
            Func<IntPtr> carHandle,
            Func<IntPtr> selectionHandle,
            Func<IntPtr> overlayHandle = null,
            Func<Rectangle[]> screenWorkAreasProvider = null)
        {
            this.carHandle = carHandle;
            this.selectionHandle = selectionHandle;
            this.overlayHandle = overlayHandle;
            this.screenWorkAreasProvider = screenWorkAreasProvider ?? QuerySystemWorkAreas;
            SystemEvents.DisplaySettingsChanged += HandleDisplayOrPowerChanged;
            SystemEvents.PowerModeChanged += HandlePowerModeChanged;
        }

        internal void InvalidateDisplayCache()
        {
            lock (cacheLock)
            {
                cachedWorkAreas = null;
                cacheExpiresAt = TimeSpan.Zero;
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            SystemEvents.DisplaySettingsChanged -= HandleDisplayOrPowerChanged;
            SystemEvents.PowerModeChanged -= HandlePowerModeChanged;
        }

        private void HandleDisplayOrPowerChanged(object sender, EventArgs e)
            => InvalidateDisplayCache();

        private void HandlePowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume)
            {
                InvalidateDisplayCache();
            }
        }

        private static Rectangle[] QuerySystemWorkAreas()
        {
            var screens = Screen.AllScreens;
            if (screens == null || screens.Length == 0)
            {
                var primary = Screen.PrimaryScreen;
                return primary != null ? new[] { primary.WorkingArea } : Array.Empty<Rectangle>();
            }

            var areas = new Rectangle[screens.Length];
            for (var i = 0; i < screens.Length; i++)
            {
                areas[i] = screens[i].WorkingArea;
            }

            return areas;
        }

        public Rectangle GetWorkArea(Point point)
        {
            var areas = GetAllWorkAreas();
            if (areas.Count == 0)
            {
                return Screen.FromPoint(point).WorkingArea;
            }

            for (var i = 0; i < areas.Count; i++)
            {
                if (areas[i].Contains(point))
                {
                    return areas[i];
                }
            }

            var best = areas[0];
            var bestDist = double.MaxValue;
            for (var i = 0; i < areas.Count; i++)
            {
                var a = areas[i];
                var cx = Math.Min(Math.Max(point.X, a.Left), a.Right);
                var cy = Math.Min(Math.Max(point.Y, a.Top), a.Bottom);
                var dx = point.X - cx;
                var dy = point.Y - cy;
                var dist = (dx * dx) + (dy * dy);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = a;
                }
            }

            return best;
        }

        public IReadOnlyList<Rectangle> GetAllWorkAreas()
        {
            lock (cacheLock)
            {
                var now = cacheClock.Elapsed;
                if (cachedWorkAreas != null && now < cacheExpiresAt)
                {
                    return cachedWorkAreas;
                }

                var fresh = screenWorkAreasProvider() ?? Array.Empty<Rectangle>();
                cachedWorkAreas = fresh;
                cacheExpiresAt = now + WorkAreaCacheTtl;
                return fresh;
            }
        }

        public IEnumerable<Obstacle> GetObstacles()
        {
            var result = new List<Obstacle>();
            var selfCar = carHandle?.Invoke() ?? IntPtr.Zero;
            var selfSelection = selectionHandle?.Invoke() ?? IntPtr.Zero;
            var selfOverlay = overlayHandle?.Invoke() ?? IntPtr.Zero;

            EnumWindows((handle, _) =>
            {
                if (TryGetObstacleWindowInfo(handle, selfCar, selfSelection, selfOverlay, out var rect, out var name))
                {
                    result.Add(new Obstacle(rect, name));
                }

                return true;
            }, IntPtr.Zero);
            return result;
        }

        internal static bool ShouldIncludeObstacleWindow(
            IntPtr windowHandle,
            IntPtr carWindowHandle,
            IntPtr selectionWindowHandle,
            IntPtr overlayWindowHandle,
            bool isVisible,
            bool isIconic,
            bool isCloaked,
            long exStyle,
            Rectangle windowRect,
            string className)
        {
            if (windowHandle == IntPtr.Zero ||
                windowHandle == carWindowHandle ||
                (selectionWindowHandle != IntPtr.Zero && windowHandle == selectionWindowHandle) ||
                (overlayWindowHandle != IntPtr.Zero && windowHandle == overlayWindowHandle))
            {
                return false;
            }

            if (!isVisible || isIconic || isCloaked)
            {
                return false;
            }

            if ((exStyle & (WsExTransparent | WsExLayered)) == (WsExTransparent | WsExLayered))
            {
                return false;
            }

            if ((exStyle & (WsExToolWindow | WsExNoActivate)) == (WsExToolWindow | WsExNoActivate))
            {
                return false;
            }

            if (windowRect.Width < 24 || windowRect.Height < 24)
            {
                return false;
            }

            if (!string.IsNullOrEmpty(className) && IgnoredWindowClasses.Contains(className))
            {
                return false;
            }

            return true;
        }

        private static bool TryGetObstacleWindowInfo(
            IntPtr windowHandle,
            IntPtr selfCar,
            IntPtr selfSelection,
            IntPtr selfOverlay,
            out Rectangle windowRect,
            out string className)
        {
            windowRect = Rectangle.Empty;
            className = string.Empty;

            if (windowHandle == IntPtr.Zero ||
                windowHandle == selfCar ||
                (selfSelection != IntPtr.Zero && windowHandle == selfSelection) ||
                (selfOverlay != IntPtr.Zero && windowHandle == selfOverlay))
            {
                return false;
            }

            var isVisible = IsWindowVisible(windowHandle);
            var isIconic = IsIconic(windowHandle);
            if (!isVisible || isIconic)
            {
                return false;
            }

            var isCloaked = IsWindowCloaked(windowHandle);
            if (isCloaked)
            {
                return false;
            }

            var exStyle = GetWindowLongPtrCompat(windowHandle, GwlExStyle).ToInt64();
            if (!GetWindowRect(windowHandle, out var nativeRect))
            {
                return false;
            }

            windowRect = Rectangle.FromLTRB(nativeRect.Left, nativeRect.Top, nativeRect.Right, nativeRect.Bottom);
            className = GetWindowClassName(windowHandle);

            return ShouldIncludeObstacleWindow(
                windowHandle,
                selfCar,
                selfSelection,
                selfOverlay,
                isVisible,
                isIconic,
                isCloaked,
                exStyle,
                windowRect,
                className);
        }

        private static bool IsWindowCloaked(IntPtr windowHandle)
        {
            try
            {
                return DwmGetWindowAttribute(windowHandle, DwmwaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
            }
            catch
            {
                return false;
            }
        }

        private static IntPtr GetWindowLongPtrCompat(IntPtr hWnd, int nIndex)
        {
            return IntPtr.Size == 8 ? GetWindowLongPtr64(hWnd, nIndex) : new IntPtr(GetWindowLong32(hWnd, nIndex));
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr windowHandle, out NativeRect rectangle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsWindowVisible(IntPtr windowHandle);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr windowHandle);

        [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int GetClassName(IntPtr windowHandle, [Out] char[] className, int maxCount);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(
            IntPtr windowHandle,
            IntPtr insertAfter,
            int x,
            int y,
            int cx,
            int cy,
            int flags);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr hIcon);

        private delegate bool EnumWindowsProc(IntPtr windowHandle, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        private static string GetWindowClassName(IntPtr windowHandle)
        {
            var buffer = new char[128];
            var length = GetClassName(windowHandle, buffer, buffer.Length);
            return length > 0 ? new string(buffer, 0, Math.Min(length, buffer.Length)) : string.Empty;
        }
    }
}
