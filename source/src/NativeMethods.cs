using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace DramaAdPopup
{
    public static class NativeMethods
    {
        public const int DWM_TNP_RECTDESTINATION = 0x00000001;
        public const int DWM_TNP_RECTSOURCE = 0x00000002;
        public const int DWM_TNP_OPACITY = 0x00000004;
        public const int DWM_TNP_VISIBLE = 0x00000008;
        public const int DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

        private const int DWMWA_CLOAKED = 14;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;

        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);

        private const int SW_SHOWNOACTIVATE = 4;
        private const int SW_SHOW = 5;
        private const int SW_RESTORE = 9;

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        private const uint WM_LBUTTONDOWN = 0x0201;
        private const uint WM_LBUTTONUP = 0x0202;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;

            public int Width { get { return Math.Max(0, Right - Left); } }
            public int Height { get { return Math.Max(0, Bottom - Top); } }
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct PSIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWPLACEMENT
        {
            public int length;
            public int flags;
            public int showCmd;
            public POINT ptMinPosition;
            public POINT ptMaxPosition;
            public RECT rcNormalPosition;
        }

        [ComImport]
        [Guid("56fdf342-fd6d-11d0-958a-006097c9a090")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ITaskbarList
        {
            [PreserveSig]
            int HrInit();
            [PreserveSig]
            int AddTab(IntPtr hwnd);
            [PreserveSig]
            int DeleteTab(IntPtr hwnd);
            [PreserveSig]
            int ActivateTab(IntPtr hwnd);
            [PreserveSig]
            int SetActiveAlt(IntPtr hwnd);
        }

        [ComImport]
        [Guid("56fdf344-fd6d-11d0-958a-006097c9a090")]
        private class TaskbarList
        {
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct DWM_THUMBNAIL_PROPERTIES
        {
            public int dwFlags;
            public RECT rcDestination;
            public RECT rcSource;
            public byte opacity;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fVisible;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fSourceClientAreaOnly;
        }

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        public static extern int DwmRegisterThumbnail(IntPtr hwndDestination, IntPtr hwndSource, out IntPtr phThumbnailId);

        [DllImport("dwmapi.dll")]
        public static extern int DwmUnregisterThumbnail(IntPtr hThumbnailId);

        [DllImport("dwmapi.dll")]
        public static extern int DwmUpdateThumbnailProperties(IntPtr hThumbnailId, ref DWM_THUMBNAIL_PROPERTIES ptnProperties);

        [DllImport("dwmapi.dll")]
        public static extern int DwmQueryThumbnailSourceSize(IntPtr hThumbnail, out PSIZE pSize);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowPlacement(IntPtr hWnd, ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPlacement(IntPtr hWnd, [In] ref WINDOWPLACEMENT lpwndpl);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        private const uint GA_ROOT = 2;

        [DllImport("user32.dll")]
        private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

        [DllImport("user32.dll")]
        private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, [MarshalAs(UnmanagedType.Bool)] bool bRedraw);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateRoundRectRgn(int nLeftRect, int nTopRect, int nRightRect, int nBottomRect, int nWidthEllipse, int nHeightEllipse);

        [DllImport("gdi32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr hObject);

        public static void HideFromAltTab(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
        }

        /// <summary>
        /// Applies native rounded corners on Windows 11 and falls back to SetWindowRgn on Windows 10.
        /// </summary>
        public static void ApplyRoundedCorners(IntPtr hwnd, int widthPx, int heightPx, int radiusPx)
        {
            if (hwnd == IntPtr.Zero || widthPx <= 0 || heightPx <= 0) return;

            int pref = DWMWCP_ROUND;
            int hr = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int));
            if (hr == 0)
            {
                // Clear any old region on Windows 11 so DWM anti-aliased rounding is used cleanly.
                SetWindowRgn(hwnd, IntPtr.Zero, true);
                return;
            }

            int diameter = Math.Max(2, radiusPx * 2);
            IntPtr hrgn = CreateRoundRectRgn(0, 0, widthPx + 1, heightPx + 1, diameter, diameter);
            if (hrgn != IntPtr.Zero)
            {
                if (SetWindowRgn(hwnd, hrgn, true) == 0)
                {
                    DeleteObject(hrgn);
                }
            }
        }

        public static List<WindowEntry> EnumerateVisibleAppWindows(uint selfPid)
        {
            var results = new List<WindowEntry>();
            var procNameCache = new Dictionary<uint, string>();

            EnumWindows((hWnd, lParam) =>
            {
                if (!IsWindowVisible(hWnd)) return true;

                int cloaked = 0;
                if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                {
                    return true;
                }

                int titleLen = GetWindowTextLength(hWnd);
                if (titleLen <= 0) return true;

                var titleSb = new StringBuilder(titleLen + 1);
                GetWindowText(hWnd, titleSb, titleSb.Capacity);
                string title = titleSb.ToString().Trim();
                if (string.IsNullOrEmpty(title)) return true;

                var classSb = new StringBuilder(128);
                GetClassName(hWnd, classSb, classSb.Capacity);
                string cls = classSb.ToString();
                if (cls == "Progman" || cls == "Shell_TrayWnd" || cls == "Windows.UI.Core.CoreWindow")
                {
                    if (title == "Program Manager") return true;
                }

                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pid == selfPid) return true;

                RECT rect;
                if (!GetWindowRect(hWnd, out rect)) return true;
                if (!IsIconic(hWnd) && (rect.Width < 60 || rect.Height < 60)) return true;

                string procName;
                if (!procNameCache.TryGetValue(pid, out procName))
                {
                    procName = ResolveProcessName(pid);
                    procNameCache[pid] = procName;
                }

                results.Add(new WindowEntry
                {
                    Hwnd = hWnd,
                    Title = title,
                    ProcessName = procName,
                    ProcessId = pid,
                    Width = rect.Width,
                    Height = rect.Height
                });
                return true;
            }, IntPtr.Zero);

            return results;
        }

        private static string ResolveProcessName(uint pid)
        {
            try
            {
                using (var proc = Process.GetProcessById((int)pid))
                {
                    return proc.ProcessName;
                }
            }
            catch
            {
                return "Unknown";
            }
        }

        public static bool IsTopLevelWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            return GetAncestor(hwnd, GA_ROOT) == hwnd;
        }

        public static CropRectRatio TryComputeChildRelativeCrop(IntPtr mainWnd, IntPtr childWnd)
        {
            if (mainWnd == IntPtr.Zero || childWnd == IntPtr.Zero ||
                !IsWindow(mainWnd) || !IsWindow(childWnd) ||
                IsIconic(mainWnd))
            {
                return null;
            }

            RECT m;
            RECT c;
            if (!GetWindowRect(mainWnd, out m) || !GetWindowRect(childWnd, out c)) return null;
            if (m.Width <= 10 || m.Height <= 10 || c.Width <= 10 || c.Height <= 10) return null;

            double left = (double)(c.Left - m.Left) / m.Width;
            double top = (double)(c.Top - m.Top) / m.Height;
            double right = (double)(c.Right - m.Left) / m.Width;
            double bottom = (double)(c.Bottom - m.Top) / m.Height;

            return new CropRectRatio(left, top, right, bottom).Clamped(0.1);
        }

        public static bool TryGetWindowBounds(IntPtr hwnd, out RECT rect)
        {
            rect = new RECT();
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            return GetWindowRect(hwnd, out rect);
        }

        public static void SendWindowToBottom(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            SetWindowPos(hwnd, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        /// <summary>
        /// Un-minimizes an external window without stealing foreground focus so DWM continues rendering.
        /// </summary>
        public static bool RestoreWindowWithoutFocus(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            if (!IsIconic(hwnd)) return true;

            IntPtr prevFg = GetForegroundWindow();

            var wp = new WINDOWPLACEMENT
            {
                length = Marshal.SizeOf(typeof(WINDOWPLACEMENT))
            };
            if (GetWindowPlacement(hwnd, ref wp))
            {
                wp.showCmd = SW_SHOWNOACTIVATE;
                SetWindowPlacement(hwnd, ref wp);
            }

            if (IsIconic(hwnd))
            {
                ShowWindow(hwnd, SW_RESTORE);
                if (prevFg != IntPtr.Zero && prevFg != hwnd)
                {
                    SetForegroundWindow(prevFg);
                }
            }

            SendWindowToBottom(hwnd);
            return !IsIconic(hwnd);
        }

        public static bool RemoveFromTaskbar(IntPtr hwnd)
        {
            return UpdateTaskbarTab(hwnd, remove: true);
        }

        public static bool AddToTaskbar(IntPtr hwnd)
        {
            return UpdateTaskbarTab(hwnd, remove: false);
        }

        private static bool UpdateTaskbarTab(IntPtr hwnd, bool remove)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return false;
            ITaskbarList taskbar = null;
            try
            {
                taskbar = (ITaskbarList)new TaskbarList();
                if (taskbar.HrInit() == 0)
                {
                    int hr = remove ? taskbar.DeleteTab(hwnd) : taskbar.AddTab(hwnd);
                    return hr == 0;
                }
            }
            catch
            {
                // Ignore shell COM errors (e.g., explorer restarting or non-interactive session).
            }
            finally
            {
                if (taskbar != null)
                {
                    try { Marshal.FinalReleaseComObject(taskbar); } catch { }
                }
            }
            return false;
        }

        public static void MoveWindowPosition(IntPtr hwnd, int x, int y, bool sendToBottom = false)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            if (IsIconic(hwnd))
            {
                RestoreWindowWithoutFocus(hwnd);
            }
            IntPtr insertAfter = sendToBottom ? HWND_BOTTOM : IntPtr.Zero;
            uint flags = SWP_NOSIZE | SWP_NOACTIVATE | (sendToBottom ? 0u : SWP_NOZORDER);
            SetWindowPos(hwnd, insertAfter, x, y, 0, 0, flags);
        }

        public static void BringWindowToFront(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd)) return;
            if (IsIconic(hwnd))
            {
                ShowWindow(hwnd, SW_RESTORE);
            }
            else
            {
                ShowWindow(hwnd, SW_SHOW);
            }
            SetForegroundWindow(hwnd);
        }

        /// <summary>
        /// Forwards a left mouse click from source-window pixel coordinates (relative to GetWindowRect)
        /// into the target window's client coordinate space via PostMessage.
        /// </summary>
        public static bool TryForwardLeftClick(IntPtr targetHwnd, int srcWinRelX, int srcWinRelY)
        {
            if (targetHwnd == IntPtr.Zero || !IsWindow(targetHwnd) || IsIconic(targetHwnd))
            {
                return false;
            }

            RECT winRect;
            if (!GetWindowRect(targetHwnd, out winRect)) return false;

            var pt = new POINT
            {
                X = winRect.Left + srcWinRelX,
                Y = winRect.Top + srcWinRelY
            };

            if (!ScreenToClient(targetHwnd, ref pt)) return false;

            IntPtr lParam = MakeLParam(pt.X, pt.Y);
            bool downOk = PostMessage(targetHwnd, WM_LBUTTONDOWN, new IntPtr(1), lParam);
            bool upOk = PostMessage(targetHwnd, WM_LBUTTONUP, IntPtr.Zero, lParam);
            return downOk && upOk;
        }

        private static IntPtr MakeLParam(int lowWord, int highWord)
        {
            int packed = (highWord << 16) | (lowWord & 0xFFFF);
            return new IntPtr(packed);
        }

        public static RECT ToNativeRect(IntRect r)
        {
            return new RECT { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };
        }
    }
}
