using System;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEditor;

// A Windows-owned, draggable, non-activating instruction bubble.
// No keyboard/mouse hooks, input synthesis or desktop capture.
internal static class FloatingTutorMessage
{
    private static IntPtr handle;
    private static IntPtr font;
    private static string lastText;
    private static Vector2 lastAnchor;
    private static Rect avoid;
    private static Vector2? draggedPosition;
    private static Vector2 placedPosition;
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

    internal static void Avoid(Rect editorRect)
    {
        float dpi = EditorGUIUtility.pixelsPerPoint;
        avoid = new Rect(editorRect.position * dpi, editorRect.size * dpi);
    }

    internal static void Show(string text, Vector2 anchor, string buttonLabel, bool enabled, Action onContinue)
    {
#if UNITY_EDITOR_WIN
        if (!UnityTutorPing.IsUnityForeground()) { Hide(); return; }
        if (handle != IntPtr.Zero && !IsWindow(handle)) handle = IntPtr.Zero;
        if (handle != IntPtr.Zero && GetWindowRect(handle, out RECT current))
        {
            var actual = new Vector2(current.left, current.top);
            if ((actual - placedPosition).sqrMagnitude > 16) draggedPosition = actual;
        }
        continuation = onContinue;
        if (handle != IntPtr.Zero && lastText == text && lastAnchor == anchor && lastButtonLabel == buttonLabel && lastEnabled == enabled)
        { Visible = IsWindowVisible(handle); return; }
        using (var process = System.Diagnostics.Process.GetCurrentProcess())
        {
            IntPtr owner = process.MainWindowHandle;
            if (owner == IntPtr.Zero) { Hide(); return; }
            int width = Mathf.RoundToInt(520 * EditorGUIUtility.pixelsPerPoint);
            int height = Mathf.RoundToInt(Mathf.Clamp(195 + text.Split('\n').Length * 22 + text.Length / 48 * 22, 210, 560) * EditorGUIUtility.pixelsPerPoint);
            var p = new POINT { x = Mathf.RoundToInt(anchor.x), y = Mathf.RoundToInt(anchor.y) };
            IntPtr monitor = MonitorFromPoint(p, 2);
            var info = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            if (GetMonitorInfo(monitor, ref info))
            {
                width = Math.Min(width, info.work.right - info.work.left);
                height = Math.Min(height, info.work.bottom - info.work.top);
                var work = Rect.MinMaxRect(info.work.left, info.work.top, info.work.right, info.work.bottom);
                var pos = draggedPosition ?? ChoosePosition(work, avoid, new Vector2(width,height), anchor);
                p.x = Mathf.RoundToInt(Mathf.Clamp(pos.x, work.xMin, work.xMax-width));
                p.y = Mathf.RoundToInt(Mathf.Clamp(pos.y, work.yMin, work.yMax-height));
            }
            if (handle == IntPtr.Zero)
            {
                // Caption provides native dragging; the client hit test passes clicks through.
                handle = CreateWindowEx(0x08080080, "STATIC", "Unity Tutor — drag to move",
                    0x80C00000, p.x, p.y, width, height, owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (handle == IntPtr.Zero) return;
                previousProc = SetWindowLongPtr(handle, -4, Marshal.GetFunctionPointerForDelegate(windowProc));
                SetLayeredWindowAttributes(handle, 0, 250, 2);
                font = CreateFont(-Mathf.RoundToInt(17 * EditorGUIUtility.pixelsPerPoint),0,0,0,400,0,0,0,1,0,0,5,0,"Segoe UI");
                body = CreateWindowEx(0, "STATIC", text, 0x50000000, 12, 8, width-32, height-48,
                    handle, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (body != IntPtr.Zero && font != IntPtr.Zero) SendMessage(body, 0x30, font, new IntPtr(1));
                button = CreateWindowEx(0, "BUTTON", buttonLabel, 0x50000000,
                    12, height-80, width-32, 32, handle, new IntPtr(1001), IntPtr.Zero, IntPtr.Zero);
                if (button == IntPtr.Zero || body == IntPtr.Zero) { Hide(); return; }
                if (font != IntPtr.Zero) SendMessage(button, 0x30, font, new IntPtr(1));
            }
            if (body != IntPtr.Zero)
            {
                SetWindowText(body, text);
                SetWindowPos(body, IntPtr.Zero,12,8,width-32,height-90,0x0014);
            }
            if (button != IntPtr.Zero)
            {
                SetWindowText(button, buttonLabel);
                EnableWindow(button, enabled);
                SetWindowPos(button, IntPtr.Zero,12,height-80,width-32,32,0x0014);
            }
            lastButtonLabel = buttonLabel; lastEnabled = enabled;
            SetWindowPos(handle, IntPtr.Zero, p.x, p.y, width, height, 0x0010 | 0x0040);
            ShowWindow(handle, 4);
            if (GetWindowRect(handle, out RECT actualRect)) placedPosition = new Vector2(actualRect.left,actualRect.top);
            lastText = text; lastAnchor = anchor; Visible = IsWindowVisible(handle);
        }
#endif
    }

    internal static void Hide()
    {
#if UNITY_EDITOR_WIN
        if (handle != IntPtr.Zero) DestroyWindow(handle);
        previousProc = IntPtr.Zero;
        body = button = IntPtr.Zero;
        continuation = null; lastButtonLabel = null;
        if (font != IntPtr.Zero) { DeleteObject(font); font = IntPtr.Zero; }
#endif
        handle = IntPtr.Zero; lastText = null; Visible = false;
    }

    internal static void ResetPlacement() { draggedPosition = null; avoid = Rect.zero; }
    internal static Vector2 ChoosePosition(Rect work, Rect target, Vector2 size, Vector2 fallback)
    {
        if (target.width <= 0 || target.height <= 0) return fallback;
        const float gap = 16;
        Vector2[] candidates = { new Vector2(target.xMin-size.x-gap,target.yMin+30),
            new Vector2(target.xMax+gap,target.yMin+30), new Vector2(target.xMin,target.yMax+gap),
            new Vector2(target.xMin,target.yMin-size.y-gap) };
        Vector2 best = fallback;
        float bestOverlap = float.PositiveInfinity;
        foreach (var candidate in candidates)
        {
            var pos = new Vector2(Mathf.Clamp(candidate.x,work.xMin,work.xMax-size.x),
                Mathf.Clamp(candidate.y,work.yMin,work.yMax-size.y));
            var rect = new Rect(pos,size);
            float overlap = Mathf.Max(0,Mathf.Min(rect.xMax,target.xMax)-Mathf.Max(rect.xMin,target.xMin)) *
                Mathf.Max(0,Mathf.Min(rect.yMax,target.yMax)-Mathf.Max(rect.yMin,target.yMin));
            if (overlap < bestOverlap) { best = pos; bestOverlap = overlap; }
        }
        return best;
    }

#if UNITY_EDITOR_WIN
    private static IntPtr body, button;
    private static Action continuation;
    private static string lastButtonLabel;
    private static bool lastEnabled;
    private static IntPtr previousProc;
    private delegate IntPtr WindowProc(IntPtr hwnd, uint msg, IntPtr wp, IntPtr lp);
    private static readonly WindowProc windowProc = HitTest;
    private static IntPtr HitTest(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp)
    {
        if (msg == 0x21) return new IntPtr(3); // MA_NOACTIVATE
        if (msg == 0x111 && lp == button && button != IntPtr.Zero && lastEnabled && continuation != null)
        {
            var callback = continuation;
            EditorApplication.delayCall += () => callback();
            return IntPtr.Zero;
        }
        IntPtr result = CallWindowProc(previousProc,hwnd,msg,wp,lp);
        // Keep the instruction body click-through, but allow the real button to receive clicks.
        if (msg == 0x84 && result.ToInt64() == 1)
        {
            long coords = lp.ToInt64();
            int x = (short)(coords & 0xffff), y = (short)((coords >> 16) & 0xffff);
            if (button != IntPtr.Zero && GetWindowRect(button, out RECT bounds) &&
                x >= bounds.left && x < bounds.right && y >= bounds.top && y < bounds.bottom) return result;
            return new IntPtr(-1);
        }
        return result;
    }
    [DllImport("user32.dll",EntryPoint="SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr hwnd,int index,IntPtr value);
    [DllImport("user32.dll",EntryPoint="CallWindowProcW")] private static extern IntPtr CallWindowProc(IntPtr proc,IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RECT rect);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateFont(int h,int w,int escapement,int orientation,int weight,uint italic,uint underline,uint strike,uint charset,uint output,uint clip,uint quality,uint pitch,string face);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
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
    [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr window, bool enabled);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll")] private static extern IntPtr GetStockObject(int index);
#endif
}
