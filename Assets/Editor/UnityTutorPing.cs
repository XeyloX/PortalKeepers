using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

// Local editor-only teaching bridge. Accepts asset paths, never executable code.
[InitializeOnLoad]
internal static class UnityTutorPing
{
    private static readonly string Bridge = Path.GetFullPath(
        Path.Combine(Application.dataPath, "../Library/UnityTutor"));
    private static double nextCheck;
    private static double lastTick;
    private static double nextPing;
    private static int reportedSeconds = -1;
    private static double remaining;
    private static string activeId;
    private static string activePath;
    private static string activeGuid;
    private static UnityEngine.Object activeAsset;
    private static bool wasFocused;
    private static bool flashRequested;
    private static IntPtr flashedWindow;

    static UnityTutorPing()
    {
        EditorApplication.update += Poll;
        EditorApplication.projectWindowItemOnGUI += OnProjectItemGUI;
        AssemblyReloadEvents.beforeAssemblyReload += StopFlashing;
        EditorApplication.quitting += StopFlashing;
    }

    private static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode ||
            EditorApplication.timeSinceStartup < nextCheck)
            return;
        double now = EditorApplication.timeSinceStartup;
        nextCheck = now + 0.2;
        ReceiveRequest();
        Tick(now);
    }

    private static void ReceiveRequest()
    {
        // New protocol filename avoids an old, not-yet-reloaded script
        // consuming requests intended for the timed bridge.
        string request = Path.Combine(Bridge, "highlight-click.request");
        if (!File.Exists(request)) request = Path.Combine(Bridge, "highlight.request");
        if (!File.Exists(request)) request = Path.Combine(Bridge, "ping.request");
        if (!File.Exists(request)) return;

        string id = "";
        try
        {
            string[] lines = File.ReadAllLines(request);
            File.Delete(request);
            id = lines.Length > 0 ? lines[0] : "";
            if (lines.Length < 2 || lines.Length > 4)
                throw new ArgumentException("Expected ID, asset path, optional seconds and optional flash flag.");
            string path = lines[1].Trim();
            if (!path.StartsWith("Assets/", StringComparison.Ordinal) ||
                path.Contains("..") || path.Contains("\\"))
                throw new ArgumentException("Only project asset paths are allowed.");
            int seconds = 15;
            bool flash = true;
            if (lines.Length >= 3 &&
                (!int.TryParse(lines[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out seconds)
                 || seconds < 1 || seconds > 120))
                throw new ArgumentException("Duration must be 1 to 120 seconds.");
            if (lines.Length == 4 && !bool.TryParse(lines[3], out flash))
                throw new ArgumentException("Flash flag must be true or false.");
            Begin(id, path, seconds, flash);
        }
        catch (Exception exception)
        {
            WriteResult(id, "ERROR", exception.Message);
        }
    }

    private static void Begin(string id, string path, int seconds, bool flash)
    {
        UnityEngine.Object asset = AssetDatabase.LoadMainAssetAtPath(path);
        if (asset == null) throw new FileNotFoundException("Asset not found", path);
        UnityTutorQueue.Cancel();
        UnityTutorTools.ClearGuide();
        StopFlashing();
        activeId = id;
        activePath = path;
        activeGuid = AssetDatabase.AssetPathToGUID(path);
        activeAsset = asset;
        remaining = seconds;
        flashRequested = flash;
        wasFocused = false;
        reportedSeconds = -1;
        lastTick = EditorApplication.timeSinceStartup;
        nextPing = 0;
        WriteResult(id, "WAITING", path, seconds);
    }

    private static void OnProjectItemGUI(string guid, Rect rect)
    {
        // Detect the actual click, including clicking an already selected asset.
        Event evt = Event.current;
        if (activeId == null || string.IsNullOrEmpty(activeGuid) ||
            guid != activeGuid || evt == null ||
            evt.rawType != EventType.MouseDown || evt.button != 0 ||
            !rect.Contains(evt.mousePosition))
            return;

        // Do not consume the click: Unity still handles normal selection.
        Finish("FOUND", activePath);
    }

    private static void Tick(double now)
    {
        if (activeId == null) return;
        if (activeAsset == null)
        {
            Finish("ERROR", "Target asset was removed.");
            return;
        }
        bool focused = IsUnityForeground();
        if (!focused)
        {
            if (wasFocused || reportedSeconds < 0)
                WriteResult(activeId, "WAITING", activePath, (int)Math.Ceiling(remaining));
            if (flashRequested && flashedWindow == IntPtr.Zero) FlashTaskbar();
            wasFocused = false;
            reportedSeconds = (int)Math.Ceiling(remaining);
            lastTick = now;
            return;
        }

        if (!wasFocused)
        {
            StopFlashing();
            EditorUtility.FocusProjectWindow();
            nextPing = 0;
            reportedSeconds = -1;
        }
        else
        {
            remaining -= Math.Max(0, now - lastTick);
        }
        wasFocused = true;
        lastTick = now;
        if (remaining <= 0)
        {
            Finish("DONE", activePath);
            return;
        }
        if (now >= nextPing)
        {
            EditorGUIUtility.PingObject(activeAsset);
            nextPing = now + 0.8;
        }
        int seconds = (int)Math.Ceiling(remaining);
        if (seconds != reportedSeconds)
        {
            WriteResult(activeId, "ACTIVE", activePath, seconds);
            reportedSeconds = seconds;
        }
    }

    private static void Finish(string status, string detail)
    {
        StopFlashing();
        if (activeId != null) WriteResult(activeId, status, detail, 0);
        activeId = null;
        activeAsset = null;
        activeGuid = null;
        wasFocused = false;
    }

    internal static bool IsUnityForeground()
    {
#if UNITY_EDITOR_WIN
        GetWindowThreadProcessId(GetForegroundWindow(), out uint pid);
        using (Process process = Process.GetCurrentProcess())
            return pid == (uint)process.Id;
#else
        return EditorWindow.focusedWindow != null;
#endif
    }

    internal static void FlashTaskbar()
    {
#if UNITY_EDITOR_WIN
        if (flashedWindow != IntPtr.Zero) return;
        using (Process process = Process.GetCurrentProcess())
        {
            IntPtr window = process.MainWindowHandle;
            if (window == IntPtr.Zero) return;
            var info = new FlashInfo {
                size = (uint)Marshal.SizeOf(typeof(FlashInfo)),
                window = window, flags = 2 | 12, count = 0, timeout = 0
            };
            FlashWindowEx(ref info);
            flashedWindow = window;
        }
#endif
    }

    internal static void StopFlashing()
    {
#if UNITY_EDITOR_WIN
        if (flashedWindow == IntPtr.Zero) return;
        var info = new FlashInfo {
            size = (uint)Marshal.SizeOf(typeof(FlashInfo)),
            window = flashedWindow, flags = 0, count = 0, timeout = 0
        };
        FlashWindowEx(ref info);
        flashedWindow = IntPtr.Zero;
#endif
    }

    private static void WriteResult(string id, string status, string detail, int seconds = 0)
    {
        try
        {
            Directory.CreateDirectory(Bridge);
            File.WriteAllText(Path.Combine(Bridge, "ping.result"),
                id + "\n" + status + "\n" + detail + "\n" + seconds);
        }
        catch (IOException exception)
        {
            Debug.LogWarning("[Unity Tutor] " + exception.Message);
        }
    }

    [MenuItem("Tools/Unity Tutor/Ping README")]
    private static void PingReadme()
    {
        Begin("manual-readme", "Assets/Readme.asset", 20, true);
    }

    [MenuItem("Tools/Unity Tutor/Cancel Highlight")]
    internal static void CancelHighlight()
    {
        UnityTutorQueue.Cancel();
        if (activeId != null) Finish("CANCELLED", activePath);
        UnityTutorTools.ClearGuide();
    }

    internal static void CancelAssetPing()
    {
        if (activeId != null) Finish("CANCELLED", activePath);
    }

#if UNITY_EDITOR_WIN
    [StructLayout(LayoutKind.Sequential)]
    private struct FlashInfo
    {
        public uint size;
        public IntPtr window;
        public uint flags;
        public uint count;
        public uint timeout;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlashWindowEx(ref FlashInfo info);
#endif
}
