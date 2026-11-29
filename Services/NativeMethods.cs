using System.Runtime.InteropServices;
using System.Text;

namespace DesktopImageDisplay.Services;

internal static class NativeMethods
{
    public const int SW_SHOWNOACTIVATE = 4;
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TRANSPARENT = 0x20;
    public const int SWP_NOSIZE = 0x0001;
    public const int SWP_NOMOVE = 0x0002;
    public const int SWP_NOACTIVATE = 0x0010;
    public const int SWP_NOOWNERZORDER = 0x0200;
    public static readonly IntPtr HWND_BOTTOM = new(1);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public const uint GA_ROOT = 2;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    public static extern bool GetCursorPos(out POINT point);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr newValue);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint flags);

    [DllImport("user32.dll")]
    public static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    public static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("user32.dll")]
    public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder text, int maxCount);

    public static void SetClickThrough(IntPtr hWnd, bool enabled)
    {
        if (hWnd == IntPtr.Zero)
        {
            return;
        }

        var style = GetWindowLongPtr(hWnd, GWL_EXSTYLE).ToInt64();
        var updated = enabled
            ? style | WS_EX_TRANSPARENT
            : style & ~WS_EX_TRANSPARENT;

        if (style != updated)
        {
            SetWindowLongPtr(hWnd, GWL_EXSTYLE, new IntPtr(updated));
        }
    }

    public static void SetWindowBottom(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
        {
            return;
        }

        SetWindowPos(
            hWnd,
            HWND_BOTTOM,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    public static void SetTopmost(IntPtr hWnd, bool topmost)
    {
        if (hWnd == IntPtr.Zero)
        {
            return;
        }

        SetWindowPos(
            hWnd,
            topmost ? HWND_TOPMOST : HWND_NOTOPMOST,
            0,
            0,
            0,
            0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_NOOWNERZORDER);
    }

    public static bool IsDesktopWindow(IntPtr hWnd)
    {
        if (hWnd == IntPtr.Zero)
        {
            return false;
        }

        var root = GetAncestor(hWnd, GA_ROOT);
        if (root == IntPtr.Zero)
        {
            root = hWnd;
        }

        if (root == GetShellWindow())
        {
            return true;
        }

        var className = new StringBuilder(64);
        GetClassName(root, className, className.Capacity);
        var name = className.ToString();
        return name is "Progman" or "WorkerW" or "SHELLDLL_DefView" or "SysListView32";
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    public static void ActivateExistingWindow(string title)
    {
        // The first instance may still be creating its window, so try briefly.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var handle = FindWindowByTitle(title);
            if (handle != IntPtr.Zero)
            {
                ShowWindow(handle, SW_SHOWNOACTIVATE);
                SetWindowBottom(handle);
                return;
            }

            Thread.Sleep(150);
        }
    }

    private static IntPtr FindWindowByTitle(string title)
    {
        var result = IntPtr.Zero;
        EnumWindows((hWnd, _) =>
        {
            var text = new StringBuilder(256);
            GetWindowText(hWnd, text, text.Capacity);
            if (text.ToString() != title)
            {
                return true;
            }

            // A hidden window must still be found: the card can be hidden to the tray.
            result = hWnd;
            return false;
        }, IntPtr.Zero);

        return result;
    }
}
