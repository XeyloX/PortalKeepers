using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEditor;

// A Windows-owned, click-through, non-activating instruction bubble.
// No keyboard/mouse hooks, input synthesis or desktop capture.
internal static class FloatingTutorMessage
{
    private static IntPtr handle;
    private static string lastText;
    private static Vector2 lastAnchor;
    internal static bool Visible { get; private set; }

    internal static Vector2 CursorPoint()
    {
#if UNITY_EDITOR_WIN
        if (GetCursorPos(out POINT p)) return new Vector2(p.x + 36, p.y - 155);
#endif
        return Vector2.zero;
    }

    internal static Vector2 EditorPoint(Vector2 point)
    {
        // Editor window positions are expressed in logical points.
        return point * EditorGUIUtility.pixelsPerPoint;
    }

    internal static void Show(string text, Vector2 anchor)
    {
#if UNITY_EDITOR_WIN
        if (!UnityTutorPing.IsUnityForeground()) { Hide(); return; }
        if (handle != IntPtr.Zero && !IsWindow(handle)) handle = IntPtr.Zero;
        if (handle != IntPtr.Zero && lastText == text && lastAnchor == anchor)
        { Visible = IsWindowVisible(handle); return; }
        using (var process = System.Diagnostics.Process.GetCurrentProcess())
        {
            IntPtr owner = process.MainWindowHandle;
            if (owner == IntPtr.Zero) { Hide(); return; }
            int width = Mathf.RoundToInt(360 * EditorGUIUtility.pixelsPerPoint);
            int height = Mathf.RoundToInt(Mathf.Clamp(115 + text.Length / 55 * 16, 130, 310) * EditorGUIUtility.pixelsPerPoint);
            var p = new POINT { x = Mathf.RoundToInt(anchor.x), y = Mathf.RoundToInt(anchor.y) };
            IntPtr monitor = MonitorFromPoint(p, 2);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (GetMonitorInfo(monitor, ref info))
            {
                width = Math.Min(width, info.work.right - info.work.left);
                height = Math.Min(height, info.work.bottom - info.work.top);
                p.x = Math.Max(info.work.left, Math.Min(p.x, info.work.right - width));
                p.y = Math.Max(info.work.top, Math.Min(p.y, info.work.bottom - height));
            }
            if (handle == IntPtr.Zero)
            {
                // WS_EX_NOACTIVATE | TOOLWINDOW | LAYERED | TRANSPARENT.
                // Owned popup, intentionally NOT globally topmost.
                handle = CreateWindowEx(0x080800A0, "STATIC", text,
                    0x80800000, p.x, p.y, width, height, owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (handle == IntPtr.Zero) return;
                SetLayeredWindowAttributes(handle, 0, 250, 2);
                SendMessage(handle, 0x30, GetStockObject(17), new IntPtr(1));
            }
            SetWindowText(handle, text);
            SetWindowPos(handle, IntPtr.Zero, p.x, p.y, width, height, 0x0010 | 0x0040);
            ShowWindow(handle, 4);
            lastText = text; lastAnchor = anchor; Visible = IsWindowVisible(handle);
        }
#endif
    }

    internal static void Hide()
    {
#if UNITY_EDITOR_WIN
        if (handle != IntPtr.Zero) DestroyWindow(handle);
#endif
        handle = IntPtr.Zero; lastText = null; Visible = false;
    }

#if UNITY_EDITOR_WIN
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int left, top, right, bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT monitor, work; public uint flags; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(POINT point, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style,
        int x, int y, int w, int h, IntPtr owner, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetWindowText(IntPtr window, string text);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
#endif
}
