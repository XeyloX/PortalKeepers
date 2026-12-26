using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TutorStudy;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

// Disposable fixture bootstrap for the dedicated MCP-driven Play Mode acceptance
// harness (v1.37). Launched with -executeMethod TutorMcpPlayFixture.Begin; it
// enters Play Mode in a disposable fixture project, exposes bridge trust for
// one dedicated client, waits for the external MCP driver to write stop.flag,
// then restores fixture state, revokes trust and exits the Editor.
public static class TutorMcpPlayFixture
{
    private const string ModeKey = "TutorMcpPlayFixture.Mode";
    private const string StageKey = "TutorMcpPlayFixture.Stage";
    private const string FrameKey = "TutorMcpPlayFixture.Frame";
    private const string ClientKey = "TutorMcpPlayFixture.Client";
    private const string DeadlineKey = "TutorMcpPlayFixture.DeadlineTicks";
    private const string StopReasonKey = "TutorMcpPlayFixture.StopReason";

    private static GameObject playerObject;
    private static PlayerInput player;
    private static InputActionAsset actions;
    private static Keyboard capturedKeyboard;
    private static Mouse capturedMouse;
    private static bool addedKeyboard, addedMouse;
    private static InputSettings.UpdateMode baselineUpdateMode;
    private static int baselineKeyboards, baselineMice, baselineGamepads, baselineTouchscreens;
    private static string baselineScheme = "";
    private static bool baselineAutoSwitch;

    private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    private static string Dir => Path.Combine(Root, "Library", "TutorAcceptance");
    private static string ReadyPath => Path.Combine(Dir, "ready.json");
    private static string ResultPath => Path.Combine(Dir, "result.txt");
    private static string StopPath => Path.Combine(Dir, "stop.flag");

    [Serializable]
    private class ReadyMarker
    {
        public string schema = "tutor-mcp-playmode-fixture-1";
        public bool ready = true;
        public bool playing;
        public string scheme = "";
        public bool inputSupported;
        public bool virtualInputAvailable;
        public bool physicalInputAvailable;
        public string clientId = "";
        public string unity = "";
        public int editorPid;
        public int keyboardCount;
        public int mouseCount;
        public int gamepadCount;
        public int touchscreenCount;
    }

    [InitializeOnLoadMethod]
    private static void Boot()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    private static string Arg(string name, string fallback)
    {
        var args = Environment.GetCommandLineArgs();
        for(int i = 0; i < args.Length - 1; i++)
            if(string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return fallback;
    }

    private static bool ValidClientId(string value)
    {
        if(string.IsNullOrEmpty(value) || value.Length > 64) return false;
        foreach(char c in value)
            if(!(char.IsLetterOrDigit(c) || c == '.' || c == '_' || c == '@' || c == '-')) return false;
        return true;
    }

    public static void Begin()
    {
        try
        {
            if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                WriteResult("FAIL editor was already in Play mode");
                EditorApplication.Exit(1);
                return;
            }
            Directory.CreateDirectory(Dir);
            TryDelete(ReadyPath);
            TryDelete(ResultPath);
            TryDelete(StopPath);
            string clientId = Arg("-tutorAcceptanceClient", "tutor-v137-acceptance").Trim();
            if(!ValidClientId(clientId)) throw new ArgumentException("Invalid -tutorAcceptanceClient value.");
            int timeoutSeconds = 240;
            int parsedTimeout;
            if(int.TryParse(Arg("-tutorAcceptanceTimeoutSeconds", "240"), out parsedTimeout))
                timeoutSeconds = Mathf.Clamp(parsedTimeout, 15, 1800);
            SessionState.SetString(ClientKey, clientId);
            SessionState.SetInt(ModeKey, 1);
            SessionState.SetInt(StageKey, 0);
            SessionState.SetInt(FrameKey, 0);
            SessionState.SetString(DeadlineKey, (DateTime.UtcNow.AddSeconds(timeoutSeconds)).Ticks.ToString());
            SessionState.SetString(StopReasonKey, "not-requested");
            // Per-client trust for the disposable fixture project only. The
            // generated trust key stays in the local trust store and is never
            // written to marker, result or log text by this fixture.
            TutorAutomation.EnableTrust(clientId);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }
        catch(Exception e)
        {
            WriteResult("FAIL begin: " + e.GetType().Name + ": " + e.Message);
            EditorApplication.Exit(1);
        }
    }

    private static void TryDelete(string path)
    {
        try { if(File.Exists(path)) File.Delete(path); } catch { }
    }

    private static void WriteAtomic(string path, string text)
    {
        Directory.CreateDirectory(Dir);
        string temp = path + ".tmp-" + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, text, new UTF8Encoding(false));
        if(File.Exists(path))
        {
            try { File.Replace(temp, path, null); }
            catch { try { File.Delete(path); File.Move(temp, path); } catch { } }
        }
        else File.Move(temp, path);
    }

    private static void WriteResult(string text)
    {
        try { WriteAtomic(ResultPath, text); } catch { }
    }

    private static bool Expired()
    {
        long ticks;
        if(!long.TryParse(SessionState.GetString(DeadlineKey, "0"), out ticks) || ticks <= 0) return false;
        return DateTime.UtcNow.Ticks > ticks;
    }

    private static void Fail(string message)
    {
        SessionState.SetInt(ModeKey, 0);
        try { CancelAndCleanup(); } catch { }
        WriteResult("FAIL " + message);
        try { EditorApplication.Exit(1); } catch { }
    }

    private static void Tick()
    {
        int mode = SessionState.GetInt(ModeKey, 0);
        if(mode == 0) return;
        if(Expired())
        {
            Fail("Timed out waiting for fixture driver.");
            return;
        }
        int stage = SessionState.GetInt(StageKey, 0);
        try
        {
            if(stage == 0)
            {
                if(EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                SessionState.SetInt(StageKey, 1);
                EditorApplication.EnterPlaymode();
                return;
            }
            if(stage == 1)
            {
                if(!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                SetupFixture();
                SessionState.SetInt(FrameKey, 0);
                SessionState.SetInt(StageKey, 2);
                return;
            }
            if(stage == 2)
            {
                if(!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                int frames = SessionState.GetInt(FrameKey, 0) + 1;
                SessionState.SetInt(FrameKey, frames);
                if(frames < 8) return;
                if(player == null || !player.isActiveAndEnabled || !player.inputIsActive)
                    throw new Exception("PlayerInput did not become active in fixture Play Mode.");
                if(player.currentControlScheme != "Keyboard&Mouse" || player.devices.Count < 2)
                    throw new Exception("Fixture control scheme/devices were not ready: scheme=" + player.currentControlScheme +
                        " devices=" + player.devices.Count);
                if(!VirtualInput.Available)
                    throw new Exception("Optional Input System virtual input support is unavailable in fixture project.");
                var marker = new ReadyMarker
                {
                    playing = EditorApplication.isPlaying,
                    scheme = player.currentControlScheme,
                    inputSupported = true,
                    virtualInputAvailable = VirtualInput.Available,
                    physicalInputAvailable = PhysicalInput.Available,
                    clientId = SessionState.GetString(ClientKey, ""),
                    unity = Application.unityVersion,
                    editorPid = System.Diagnostics.Process.GetCurrentProcess().Id,
                    keyboardCount = InputSystem.devices.OfType<Keyboard>().Count(),
                    mouseCount = InputSystem.devices.OfType<Mouse>().Count(),
                    gamepadCount = InputSystem.devices.OfType<Gamepad>().Count(),
                    touchscreenCount = InputSystem.devices.OfType<Touchscreen>().Count()
                };
                WriteAtomic(ReadyPath, JsonUtility.ToJson(marker));
                SessionState.SetInt(StageKey, 3);
                return;
            }
            if(stage == 3)
            {
                if(!EditorApplication.isPlaying && !EditorApplication.isPlayingOrWillChangePlaymode)
                {
                    WriteResult("FAIL Play mode exited unexpectedly before stop request");
                    SessionState.SetInt(ModeKey, 0);
                    EditorApplication.Exit(1);
                    return;
                }
                if(File.Exists(StopPath))
                {
                    SessionState.SetString(StopReasonKey, "requested");
                    SessionState.SetInt(StageKey, 4);
                    SessionState.SetInt(FrameKey, 0);
                }
                return;
            }
            if(stage == 4)
            {
                // Give any finished input a tick to settle before cleaning up.
                int frames = SessionState.GetInt(FrameKey, 0) + 1;
                SessionState.SetInt(FrameKey, frames);
                if(frames < 2) return;
                bool clean = CleanupAndVerifyFixture();
                try { EditorApplication.ExitPlaymode(); } catch { }
                if(!clean)
                {
                    string cleanupDetail = SessionState.GetString(StopReasonKey, "not-requested");
                    if(!cleanupDetail.StartsWith("cleanup-failed", StringComparison.Ordinal))
                        SessionState.SetString(StopReasonKey, "cleanup-failed");
                }
                SessionState.SetInt(StageKey, 5);
                return;
            }
            if(stage == 5)
            {
                if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
                string reason = SessionState.GetString(StopReasonKey, "requested");
                string clientId = SessionState.GetString(ClientKey, "");
                try
                {
                    if(!string.IsNullOrEmpty(clientId))
                    {
                        TutorAutomation.ClearClientScopes(clientId);
                        TutorAutomation.RevokeTrust(clientId);
                    }
                }
                catch { }
                bool ok = reason == "requested";
                WriteResult(ok ? "OK cleanup=full busy=false leakedVirtualDevices=0 stopReason=requested" :
                    "FAIL cleanup verification failed: " + reason);
                SessionState.SetInt(ModeKey, 0);
                EditorApplication.Exit(ok ? 0 : 1);
                return;
            }
            Fail("Unknown fixture stage " + stage);
        }
        catch(Exception e)
        {
            Fail("Stage " + stage + " failed: " + e.GetType().Name + ": " + e.Message);
        }
    }

    private static void SetupFixture()
    {
        actions = ScriptableObject.CreateInstance<InputActionAsset>();
        var map = actions.AddActionMap("Gameplay");
        map.AddAction("Move", InputActionType.Button, "<Keyboard>/w", groups: "Keyboard&Mouse");
        map.AddAction("Jump", InputActionType.Button, "<Keyboard>/space", groups: "Keyboard&Mouse");
        var walk = map.AddAction("Walk", InputActionType.Value);
        walk.expectedControlType = "Vector2";
        walk.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w", "Keyboard&Mouse")
            .With("Down", "<Keyboard>/s", "Keyboard&Mouse")
            .With("Left", "<Keyboard>/a", "Keyboard&Mouse")
            .With("Right", "<Keyboard>/d", "Keyboard&Mouse");
        var gamepadMove = map.AddAction("GamepadMove", InputActionType.Value, "<Gamepad>/leftStick", groups: "Gamepad");
        gamepadMove.expectedControlType = "Vector2";
        map.AddAction("GamepadJump", InputActionType.Button, "<Gamepad>/buttonSouth", groups: "Gamepad");
        var touchLook = map.AddAction("TouchLook", InputActionType.Value, "<Touchscreen>/primaryTouch/position", groups: "Touch");
        touchLook.expectedControlType = "Vector2";
        map.AddAction("TouchPress", InputActionType.Button, "<Touchscreen>/primaryTouch/press", groups: "Touch");
        actions.AddControlScheme("Keyboard&Mouse")
            .WithBindingGroup("Keyboard&Mouse")
            .WithRequiredDevice<Keyboard>()
            .WithRequiredDevice<Mouse>();
        actions.AddControlScheme("Gamepad")
            .WithBindingGroup("Gamepad")
            .WithRequiredDevice<Gamepad>();
        actions.AddControlScheme("Touch")
            .WithBindingGroup("Touch")
            .WithRequiredDevice<Touchscreen>();

        if(InputSystem.settings != null)
        {
            baselineUpdateMode = InputSystem.settings.updateMode;
        }
        capturedKeyboard = Keyboard.current;
        capturedMouse = Mouse.current;
        addedKeyboard = capturedKeyboard == null;
        addedMouse = capturedMouse == null;
        if(addedKeyboard) capturedKeyboard = InputSystem.AddDevice<Keyboard>();
        if(addedMouse) capturedMouse = InputSystem.AddDevice<Mouse>();

        playerObject = new GameObject("Player");
        playerObject.SetActive(false);
        player = playerObject.AddComponent<PlayerInput>();
        Type driverType = Type.GetType("TutorMcpPlayDriver, TutorMcpPlayFixtureRuntime") ?? Type.GetType("TutorMcpPlayDriver");
        if(driverType == null || !typeof(Component).IsAssignableFrom(driverType))
            throw new Exception("TutorMcpPlayDriver runtime component is unavailable.");
        playerObject.AddComponent(driverType);
        player.actions = actions;
        player.defaultActionMap = "Gameplay";
        player.defaultControlScheme = "Keyboard&Mouse";
        player.neverAutoSwitchControlSchemes = false;
        playerObject.SetActive(true);
        player.SwitchCurrentControlScheme("Keyboard&Mouse", capturedKeyboard, capturedMouse);
        baselineScheme = player.currentControlScheme;
        baselineAutoSwitch = player.neverAutoSwitchControlSchemes;
        // Track the pre-fixture device baseline so cleanup can remove devices
        // created only for this headless fixture and expect the original count.
        baselineKeyboards = InputSystem.devices.OfType<Keyboard>().Count() - (addedKeyboard ? 1 : 0);
        baselineMice = InputSystem.devices.OfType<Mouse>().Count() - (addedMouse ? 1 : 0);
        baselineGamepads = InputSystem.devices.OfType<Gamepad>().Count();
        baselineTouchscreens = InputSystem.devices.OfType<Touchscreen>().Count();
    }

    private static void CancelAndCleanup()
    {
        try { if(VirtualInput.Busy) VirtualInput.Cancel(); } catch { }
        try { if(PhysicalInput.Busy) PhysicalInput.Cancel(); } catch { }
        try { CleanupAndVerifyFixture(); } catch { }
    }

    private static bool CleanupAndVerifyFixture()
    {
        var issues = new List<string>();
        try
        {
            if(VirtualInput.Busy) VirtualInput.Cancel();
            if(PhysicalInput.Busy) PhysicalInput.Cancel();
            if(VirtualInput.Busy) issues.Add("virtual runner still busy after cancel");
            if(PhysicalInput.Busy) issues.Add("physical observer still busy after cancel");
            if(playerObject != null) UnityEngine.Object.Destroy(playerObject);
            if(actions != null) UnityEngine.Object.Destroy(actions);
            if(addedKeyboard && capturedKeyboard != null && capturedKeyboard.added) InputSystem.RemoveDevice(capturedKeyboard);
            if(addedMouse && capturedMouse != null && capturedMouse.added) InputSystem.RemoveDevice(capturedMouse);
            if(InputSystem.settings != null) InputSystem.settings.updateMode = baselineUpdateMode;
            int leaked = InputSystem.devices.Count(d => d != null && (d.name ?? "").StartsWith("TutorStudyVirtual", StringComparison.Ordinal));
            if(leaked > 0) issues.Add("virtually owned devices leaked: " + leaked);
            int keys = InputSystem.devices.OfType<Keyboard>().Count();
            int mice = InputSystem.devices.OfType<Mouse>().Count();
            int pads = InputSystem.devices.OfType<Gamepad>().Count();
            int touches = InputSystem.devices.OfType<Touchscreen>().Count();
            if(keys != baselineKeyboards) issues.Add("keyboard count " + keys + " != " + baselineKeyboards);
            if(mice != baselineMice) issues.Add("mouse count " + mice + " != " + baselineMice);
            if(pads != baselineGamepads) issues.Add("gamepad count " + pads + " != " + baselineGamepads);
            if(touches != baselineTouchscreens) issues.Add("touchscreen count " + touches + " != " + baselineTouchscreens);
        }
        catch(Exception e)
        {
            issues.Add("cleanup exception: " + e.GetType().Name + ": " + e.Message);
        }
        player = null;
        playerObject = null;
        actions = null;
        if(issues.Count > 0)
        {
            SessionState.SetString(StopReasonKey, "cleanup-failed: " + string.Join("; ", issues));
            return false;
        }
        return true;
    }
}
