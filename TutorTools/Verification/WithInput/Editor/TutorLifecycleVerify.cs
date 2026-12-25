using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TutorStudy;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

public static class TutorLifecycleVerify
{
    private const string ModeKey = "TutorLifecycle.Mode";
    private const string StageKey = "TutorLifecycle.Stage";
    private const string FrameKey = "TutorLifecycle.Frame";
    private const string ResultKey = "TutorLifecycle.Result";
    private const string BaseKey = "TutorLifecycle.Base";

    private static GameObject playerObject;
    private static PlayerInput player;
    private static InputActionAsset actions;
    private static Keyboard capturedKeyboard;
    private static Mouse capturedMouse;
    private static bool addedKeyboard, addedMouse;
    private static InputSettings baselineSettings;
    private static HideFlags baselineFlags;
    private static InputSettings.BackgroundBehavior baselineBackground;
    private static InputSettings.EditorInputBehaviorInPlayMode baselineEditorBehavior;
    private static InputSettings.UpdateMode baselineUpdateMode;
    private static bool baselineRunInBackground;
    private static bool baselineAutoSwitch;
    private static string baselineScheme;
    private static InputDevice[] baselineDevices;
    private static int baselineKeyboards, baselineMice, baselineSettingsCount;
    private static bool exitHookRegistered;

    private static string RootDir => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    private static string ResultPath(string name) => Path.Combine(RootDir, "Library", "TutorLifecycle-" + name + ".txt");

    [InitializeOnLoadMethod]
    private static void Boot()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        Log("Boot subscribed; mode=" + SessionState.GetInt(ModeKey, 0) + " stage=" + SessionState.GetInt(StageKey, 0));
    }

    private static void Log(string message)
    {
        try { File.AppendAllText(Path.Combine(RootDir, "Library", "TutorLifecycle-debug.txt"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + message + "\n"); }
        catch { }
    }

    public static void BeginPlayExit()
    {
        Log("BeginPlayExit called; isPlaying=" + EditorApplication.isPlaying);
        SessionState.SetInt(ModeKey, 1);
        SessionState.SetInt(StageKey, 0);
        SessionState.SetInt(FrameKey, 0);
        SessionState.SetString(ResultKey, "");
        EditorApplication.EnterPlaymode();
        Log("EnterPlaymode requested; isPlaying=" + EditorApplication.isPlaying + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode);
    }

    private const string BaseValueKey = "TutorLifecycle.Baseline";
    private const string PreReloadKey = "TutorLifecycle.PreReload";
    private static bool reloadHookRegistered;

    [Serializable]
    private class BaselineData
    {
        public int flags, background, editorBehavior, updateMode, keyboards, mice, settingsCount;
        public bool runInBackground, autoSwitch;
        public string scheme;
        public int[] deviceIds;
    }

    public static void BeginReload()
    {
        Log("BeginReload called; isPlaying=" + EditorApplication.isPlaying);
        SessionState.SetInt(ModeKey, 2);
        SessionState.SetInt(StageKey, 0);
        SessionState.SetInt(FrameKey, 0);
        SessionState.SetString(ResultKey, "");
        SessionState.SetString(BaseValueKey, "");
        SessionState.SetString(PreReloadKey, "");
        reloadHookRegistered = false;
        EditorApplication.EnterPlaymode();
    }

    private static void OnBeforeReloadCheck()
    {
        if(SessionState.GetInt(ModeKey, 0) != 2) return;
        var issues = new List<string>();
        try
        {
            if(VirtualInput.Busy) issues.Add("runner still busy before reload");
            if(GameplayTakes.Busy) issues.Add("GameplayTakes still busy before reload");
            if(!ReferenceEquals(InputSystem.settings, baselineSettings)) issues.Add("settings reference not restored before reload");
            if(InputSystem.settings != null)
            {
                if(InputSystem.settings.hideFlags != baselineFlags) issues.Add("settings hide flags before reload");
                if(InputSystem.settings.backgroundBehavior != baselineBackground) issues.Add("background behavior before reload");
                if(InputSystem.settings.editorInputBehaviorInPlayMode != baselineEditorBehavior) issues.Add("editor input behavior before reload");
                if(InputSystem.settings.updateMode != baselineUpdateMode) issues.Add("update mode before reload");
            }
            if(Application.runInBackground != baselineRunInBackground) issues.Add("runInBackground before reload");
            if(player != null)
            {
                if(player.neverAutoSwitchControlSchemes != baselineAutoSwitch) issues.Add("neverAutoSwitch before reload");
                if(player.currentControlScheme != baselineScheme) issues.Add("control scheme before reload");
                if(!player.devices.ToArray().SequenceEqual(baselineDevices)) issues.Add("paired devices before reload");
            }
            else issues.Add("player missing before reload");
            int keys = InputSystem.devices.OfType<Keyboard>().Count();
            int mice = InputSystem.devices.OfType<Mouse>().Count();
            int settingsCount = Resources.FindObjectsOfTypeAll<InputSettings>().Length;
            if(keys != baselineKeyboards) issues.Add("keyboard count before reload " + keys + " != " + baselineKeyboards);
            if(mice != baselineMice) issues.Add("mouse count before reload " + mice + " != " + baselineMice);
            if(settingsCount != baselineSettingsCount) issues.Add("settings count before reload " + settingsCount + " != " + baselineSettingsCount);
            SessionState.SetString(PreReloadKey, issues.Count == 0 ? "OK" : "FAIL: " + string.Join("; ", issues));
        }
        catch(Exception e) { SessionState.SetString(PreReloadKey, "FAIL exception: " + e); }
    }

    private static void RequestReloadStage()
    {
        try
        {
            if(!VirtualInput.Busy) throw new Exception("Sequence ended before reload.");
            if(!reloadHookRegistered)
            {
                AssemblyReloadEvents.beforeAssemblyReload += OnBeforeReloadCheck;
                reloadHookRegistered = true;
            }
            var data = new BaselineData
            {
                flags = (int)baselineFlags, background = (int)baselineBackground,
                editorBehavior = (int)baselineEditorBehavior, updateMode = (int)baselineUpdateMode,
                keyboards = baselineKeyboards, mice = baselineMice, settingsCount = baselineSettingsCount,
                runInBackground = baselineRunInBackground, autoSwitch = baselineAutoSwitch,
                scheme = baselineScheme, deviceIds = baselineDevices.Select(d => d.deviceId).ToArray()
            };
            SessionState.SetString(BaseValueKey, JsonUtility.ToJson(data));
            SessionState.SetInt(StageKey, 4);
            SessionState.SetInt(FrameKey, 0);
            Log("Requesting script reload while sequence is busy");
            EditorUtility.RequestScriptReload();
        }
        catch(Exception e) { Finish("Reload", false, "Reload request failed: " + e); }
    }

    private static int lastLoggedStage = -1;
    private static void Tick()
    {
        int mode = SessionState.GetInt(ModeKey, 0);
        if(mode == 0) return;
        int stage = SessionState.GetInt(StageKey, 0);
        string modeLabel = mode == 1 ? "PlayExit" : "Reload";
        if(stage != lastLoggedStage)
        {
            lastLoggedStage = stage;
            Log("Tick mode=" + mode + " stage=" + stage + " isPlaying=" + EditorApplication.isPlaying + " willChange=" + EditorApplication.isPlayingOrWillChangePlaymode + " compiling=" + EditorApplication.isCompiling);
        }
        if(stage == 0)
        {
            if(!EditorApplication.isPlaying || EditorApplication.isCompiling)
                return;
            try
            {
                SetupFixture();
                SessionState.SetInt(StageKey, 1);
                SessionState.SetInt(FrameKey, 0);
            }
            catch(Exception e) { Finish(modeLabel, false, "Fixture setup failed: " + e); }
        }
        else if(stage == 1)
        {
            int frame = SessionState.GetInt(FrameKey, 0) + 1;
            SessionState.SetInt(FrameKey, frame);
            if(frame < 6) return;
            try
            {
                if(player == null || !player.isActiveAndEnabled || !player.inputIsActive)
                    throw new Exception("PlayerInput did not become active. scheme=" + (player != null ? player.currentControlScheme : "null") +
                        " devices=" + (player != null ? player.devices.Count : -1));
                CaptureBaseline();
                VirtualInput.Start(playerObject, new[]
                {
                    new InputPhase {keys = new[] {"W"}, duration = 3f}
                }, true);
                if(!VirtualInput.Busy) throw new Exception("VirtualInput did not become busy after start.");
                SessionState.SetInt(StageKey, 2);
                SessionState.SetInt(FrameKey, 0);
            }
            catch(Exception e) { Finish(modeLabel, false, "Start failed: " + e); }
        }
        else if(stage == 2)
        {
            int frame = SessionState.GetInt(FrameKey, 0) + 1;
            SessionState.SetInt(FrameKey, frame);
            if(frame < 3) return;
            try
            {
                if(!VirtualInput.Busy) throw new Exception("Sequence ended before lifecycle interrupt.");
                if(mode == 1)
                {
                    if(!exitHookRegistered)
                    {
                        EditorApplication.playModeStateChanged += OnPlayModeChanged;
                        exitHookRegistered = true;
                    }
                    EditorApplication.ExitPlaymode();
                }
                else RequestReloadStage();
            }
            catch(Exception e) { Finish(modeLabel, false, "Lifecycle request failed: " + e); }
        }
        else if(stage == 3 && mode == 1)
        {
            if(EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
            string detail = SessionState.GetString(ResultKey, "");
            bool ok = detail.StartsWith("OK", StringComparison.Ordinal);
            Finish("PlayExit", ok, detail);
        }
        else if(stage == 4 && mode == 2)
        {
            if(EditorApplication.isCompiling || !EditorApplication.isPlaying) return;
            int frame = SessionState.GetInt(FrameKey, 0) + 1;
            SessionState.SetInt(FrameKey, frame);
            if(frame < 5) return;
            var issues = new List<string>();
            string pre = SessionState.GetString(PreReloadKey, "FAIL: reload hook did not run");
            if(!pre.StartsWith("OK", StringComparison.Ordinal)) issues.Add("before reload: " + pre);
            BaselineData b = null;
            try { b = JsonUtility.FromJson<BaselineData>(SessionState.GetString(BaseValueKey, "")); } catch { }
            if(b == null) { Finish("Reload", false, "missing baseline"); return; }
            {
                if(VirtualInput.Busy) issues.Add("runner busy after reload");
                if(GameplayTakes.Busy) issues.Add("GameplayTakes busy after reload");
                if(InputSystem.settings == null) issues.Add("settings null after reload");
                else
                {
                    if((int)InputSystem.settings.hideFlags != b.flags) issues.Add("settings hide flags after reload " + InputSystem.settings.hideFlags + " != " + (HideFlags)b.flags);
                    if((int)InputSystem.settings.backgroundBehavior != b.background) issues.Add("background behavior after reload");
                    if((int)InputSystem.settings.editorInputBehaviorInPlayMode != b.editorBehavior) issues.Add("editor input behavior after reload");
                    if((int)InputSystem.settings.updateMode != b.updateMode) issues.Add("update mode after reload " + InputSystem.settings.updateMode + " != " + (InputSettings.UpdateMode)b.updateMode);
                }
                if(Application.runInBackground != b.runInBackground) issues.Add("runInBackground after reload");
                int keys = InputSystem.devices.OfType<Keyboard>().Count();
                int mice = InputSystem.devices.OfType<Mouse>().Count();
                int settingsCount = Resources.FindObjectsOfTypeAll<InputSettings>().Length;
                if(keys != b.keyboards) issues.Add("keyboard count after reload " + keys + " != " + b.keyboards);
                if(mice != b.mice) issues.Add("mouse count after reload " + mice + " != " + b.mice);
                if(settingsCount != b.settingsCount) issues.Add("settings count after reload " + settingsCount + " != " + b.settingsCount);
                var foundPlayer = UnityEngine.Object.FindFirstObjectByType<PlayerInput>();
                string playerNote = foundPlayer == null ? "player not resolved" :
                    "scheme=" + foundPlayer.currentControlScheme + " autoSwitch=" + foundPlayer.neverAutoSwitchControlSchemes +
                    " devices=" + foundPlayer.devices.Count;
                string detail = (issues.Count == 0 ? "OK" : "FAIL: " + string.Join("; ", issues)) +
                    " [reload pre=" + pre + "; settings=" + (InputSystem.settings != null ? InputSystem.settings.hideFlags + "/" + InputSystem.settings.backgroundBehavior + "/" + InputSystem.settings.editorInputBehaviorInPlayMode + "/" + InputSystem.settings.updateMode : "null") +
                    "; keyboards=" + keys + " mice=" + mice + " settingsCount=" + settingsCount +
                    "; runInBackground=" + Application.runInBackground + "; " + playerNote + "]";
                Finish("Reload", issues.Count == 0, detail);
            }
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if(SessionState.GetInt(ModeKey, 0) != 1 || state != PlayModeStateChange.ExitingPlayMode) return;
        try
        {
            var issues = new List<string>();
            if(VirtualInput.Busy) issues.Add("runner still busy");
            if(GameplayTakes.Busy) issues.Add("GameplayTakes still busy");
            if(!ReferenceEquals(InputSystem.settings, baselineSettings)) issues.Add("settings reference not restored");
            if(InputSystem.settings != null)
            {
                if(InputSystem.settings.hideFlags != baselineFlags) issues.Add("settings hide flags " + InputSystem.settings.hideFlags + " != " + baselineFlags);
                if(InputSystem.settings.backgroundBehavior != baselineBackground) issues.Add("background behavior not restored");
                if(InputSystem.settings.editorInputBehaviorInPlayMode != baselineEditorBehavior) issues.Add("editor input behavior not restored");
                if(InputSystem.settings.updateMode != baselineUpdateMode) issues.Add("update mode not restored");
            }
            if(Application.runInBackground != baselineRunInBackground) issues.Add("runInBackground not restored");
            if(player != null)
            {
                if(player.neverAutoSwitchControlSchemes != baselineAutoSwitch) issues.Add("neverAutoSwitchControlSchemes not restored");
                if(player.currentControlScheme != baselineScheme) issues.Add("control scheme " + player.currentControlScheme + " != " + baselineScheme);
                var current = player.devices.ToArray();
                if(!current.SequenceEqual(baselineDevices)) issues.Add("paired devices changed");
            }
            else issues.Add("player missing during exit hook");
            int keys = InputSystem.devices.OfType<Keyboard>().Count();
            int mice = InputSystem.devices.OfType<Mouse>().Count();
            if(keys != baselineKeyboards) issues.Add("keyboard count " + keys + " != " + baselineKeyboards);
            if(mice != baselineMice) issues.Add("mouse count " + mice + " != " + baselineMice);
            int settingsCount = Resources.FindObjectsOfTypeAll<InputSettings>().Length;
            if(settingsCount != baselineSettingsCount) issues.Add("settings count " + settingsCount + " != " + baselineSettingsCount);
            SessionState.SetString(ResultKey, (issues.Count == 0 ? "OK" : "FAIL: " + string.Join("; ", issues)) +
                " [baseline keyboards=" + baselineKeyboards + " mice=" + baselineMice + " settings=" + baselineSettingsCount +
                "; after cleanup keyboards=" + keys + " mice=" + mice + " settings=" + settingsCount +
                "; status=" + GameplayTakes.Status + "]");
        }
        catch(Exception e)
        {
            SessionState.SetString(ResultKey, "FAIL exception: " + e);
        }
        SessionState.SetInt(StageKey, 3);
    }

    private static void SetupFixture()
    {
        actions = ScriptableObject.CreateInstance<InputActionAsset>();
        var map = actions.AddActionMap("Gameplay");
        map.AddAction("Move", InputActionType.Button, "<Keyboard>/w", groups: "Keyboard&Mouse");
        actions.AddControlScheme("Keyboard&Mouse")
            .WithBindingGroup("Keyboard&Mouse")
            .WithRequiredDevice<Keyboard>()
            .WithRequiredDevice<Mouse>();

        capturedKeyboard = Keyboard.current;
        capturedMouse = Mouse.current;
        addedKeyboard = capturedKeyboard == null;
        addedMouse = capturedMouse == null;
        if(addedKeyboard) capturedKeyboard = InputSystem.AddDevice<Keyboard>();
        if(addedMouse) capturedMouse = InputSystem.AddDevice<Mouse>();

        playerObject = new GameObject("LifecyclePlayer");
        playerObject.SetActive(false);
        player = playerObject.AddComponent<PlayerInput>();
        player.actions = actions;
        player.defaultActionMap = "Gameplay";
        player.defaultControlScheme = "Keyboard&Mouse";
        player.neverAutoSwitchControlSchemes = false;
        playerObject.SetActive(true);
        player.SwitchCurrentControlScheme("Keyboard&Mouse", capturedKeyboard, capturedMouse);
    }

    private static void CaptureBaseline()
    {
        baselineSettings = InputSystem.settings;
        baselineFlags = baselineSettings.hideFlags;
        baselineBackground = baselineSettings.backgroundBehavior;
        baselineEditorBehavior = baselineSettings.editorInputBehaviorInPlayMode;
        baselineUpdateMode = baselineSettings.updateMode;
        baselineRunInBackground = Application.runInBackground;
        baselineAutoSwitch = player.neverAutoSwitchControlSchemes;
        baselineScheme = player.currentControlScheme;
        baselineDevices = player.devices.ToArray();
        baselineKeyboards = InputSystem.devices.OfType<Keyboard>().Count();
        baselineMice = InputSystem.devices.OfType<Mouse>().Count();
        baselineSettingsCount = Resources.FindObjectsOfTypeAll<InputSettings>().Length;
    }

    private static void Finish(string name, bool ok, string detail)
    {
        SessionState.SetInt(ModeKey, 0);
        SessionState.SetInt(StageKey, 0);
        try
        {
            File.WriteAllText(ResultPath(name), (ok ? "OK " : "FAIL ") + detail);
        }
        catch(Exception e) { Debug.LogError("TutorLifecycleVerify write failed: " + e); }
        EditorApplication.Exit(ok ? 0 : 1);
    }
}
