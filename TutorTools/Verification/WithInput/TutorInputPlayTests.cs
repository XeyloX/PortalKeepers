using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TutorStudy;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

public class TutorMoveDriver : MonoBehaviour
{
    public float Speed = 2f;
    private PlayerInput input;
    private InputAction move;

    private void Awake()
    {
        input = GetComponent<PlayerInput>();
    }

    private void Update()
    {
        if(input == null || input.actions == null) return;
        if(move == null) move = input.actions.FindAction("Move", false);
        if(move != null && move.ReadValue<float>() > .5f)
            transform.position += Vector3.forward * Speed * Time.deltaTime;
    }
}

public class TutorInputPlayTests
{
    private static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/TutorStudy"));
    private GameObject playerObject;
    private PlayerInput player;
    private InputActionAsset actions;
    private Keyboard originalKeyboard;
    private Mouse originalMouse;
    private bool addedKeyboard, addedMouse;
    private InputSettings.UpdateMode originalUpdateMode;

    private class RuntimeState
    {
        public InputSettings Settings;
        public HideFlags Flags;
        public InputSettings.BackgroundBehavior Background;
        public InputSettings.EditorInputBehaviorInPlayMode EditorBehavior;
        public InputSettings.UpdateMode UpdateMode;
        public bool RunInBackground;
        public bool NeverAutoSwitch;
        public string Scheme;
        public InputDevice[] Devices;
        public int KeyboardCount;
        public int MouseCount;
        public int GamepadCount;
        public int TouchscreenCount;
        public int TutorVirtualDeviceCount;
        public int SettingsCount;
    }

    private static void SetBridge(bool reads, bool actions)
    {
        if(LocalBridge.ReadsEnabled != reads) LocalBridge.Toggle();
        if(LocalBridge.ActionsEnabled != actions) LocalBridge.ToggleActions();
    }
    private static string NewId() => Guid.NewGuid().ToString("N");

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        if(VirtualInput.Busy) VirtualInput.Cancel();
        if(PhysicalInput.Busy) PhysicalInput.Cancel();
        SetBridge(false, false);
        yield return null;
        if(Directory.Exists(Root)) Directory.Delete(Root, true);
        Directory.CreateDirectory(Root);

        originalUpdateMode = InputSystem.settings.updateMode;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsInDynamicUpdate;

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

        originalKeyboard = Keyboard.current;
        originalMouse = Mouse.current;
        addedKeyboard = originalKeyboard == null;
        addedMouse = originalMouse == null;
        if(originalKeyboard == null) originalKeyboard = InputSystem.AddDevice<Keyboard>();
        if(originalMouse == null) originalMouse = InputSystem.AddDevice<Mouse>();

        playerObject = new GameObject("Player");
        playerObject.SetActive(false);
        player = playerObject.AddComponent<PlayerInput>();
        playerObject.AddComponent<TutorMoveDriver>();
        player.actions = actions;
        player.defaultActionMap = "Gameplay";
        player.defaultControlScheme = "Keyboard&Mouse";
        player.neverAutoSwitchControlSchemes = false;
        playerObject.SetActive(true);
        player.SwitchCurrentControlScheme("Keyboard&Mouse", originalKeyboard, originalMouse);
        yield return null;
        Assert.IsTrue(VirtualInput.Available, "Input System project should load optional support.");
        Assert.AreEqual(1, PlayerInput.all.Count);
        Assert.AreEqual(2, player.devices.Count);
        Assert.AreEqual(1, player.devices.OfType<Keyboard>().Count());
        Assert.AreEqual(1, player.devices.OfType<Mouse>().Count());
        Assert.AreEqual("Keyboard&Mouse", player.currentControlScheme);
        Assert.IsTrue(player.isActiveAndEnabled && player.inputIsActive);
        Assert.IsTrue(VirtualInput.Status != "Unsupported");
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        if(VirtualInput.Busy) VirtualInput.Cancel();
        if(PhysicalInput.Busy) PhysicalInput.Cancel();
        TutorAutomation.RegisterSceneFusionProbe(null);
        SetBridge(false, false);
        yield return null;
        if(playerObject != null) UnityEngine.Object.Destroy(playerObject);
        if(actions != null) UnityEngine.Object.Destroy(actions);
        if(addedKeyboard && originalKeyboard != null && originalKeyboard.added) InputSystem.RemoveDevice(originalKeyboard);
        if(addedMouse && originalMouse != null && originalMouse.added) InputSystem.RemoveDevice(originalMouse);
        if(InputSystem.settings != null) InputSystem.settings.updateMode = originalUpdateMode;
        yield return null;
    }

    private RuntimeState CaptureState()
    {
        var s = InputSystem.settings;
        return new RuntimeState
        {
            Settings = s,
            Flags = s.hideFlags,
            Background = s.backgroundBehavior,
            EditorBehavior = s.editorInputBehaviorInPlayMode,
            UpdateMode = s.updateMode,
            RunInBackground = Application.runInBackground,
            NeverAutoSwitch = player.neverAutoSwitchControlSchemes,
            Scheme = player.currentControlScheme,
            Devices = player.devices.ToArray(),
            KeyboardCount = InputSystem.devices.OfType<Keyboard>().Count(),
            MouseCount = InputSystem.devices.OfType<Mouse>().Count(),
            GamepadCount = InputSystem.devices.OfType<Gamepad>().Count(),
            TouchscreenCount = InputSystem.devices.OfType<Touchscreen>().Count(),
            TutorVirtualDeviceCount = InputSystem.devices.Count(d => d != null && (d.name ?? "").StartsWith("TutorStudyVirtual", StringComparison.Ordinal)),
            SettingsCount = Resources.FindObjectsOfTypeAll<InputSettings>().Length
        };
    }

    private void AssertRestored(RuntimeState before, string context)
    {
        Assert.IsFalse(VirtualInput.Busy, context + ": runner must not remain busy");
        Assert.AreSame(before.Settings, InputSystem.settings, context + ": InputSystem.settings reference was not restored");
        Assert.AreEqual(before.Flags, InputSystem.settings.hideFlags, context + ": settings hide flags");
        Assert.AreEqual(before.Background, InputSystem.settings.backgroundBehavior, context + ": background behavior");
        Assert.AreEqual(before.EditorBehavior, InputSystem.settings.editorInputBehaviorInPlayMode, context + ": editor input behavior");
        Assert.AreEqual(before.UpdateMode, InputSystem.settings.updateMode, context + ": update mode");
        Assert.AreEqual(before.RunInBackground, Application.runInBackground, context + ": runInBackground");
        Assert.AreEqual(before.NeverAutoSwitch, player.neverAutoSwitchControlSchemes, context + ": neverAutoSwitchControlSchemes");
        Assert.AreEqual(before.Scheme, player.currentControlScheme, context + ": control scheme");
        CollectionAssert.AreEquivalent(before.Devices, player.devices, context + ": paired devices");
        Assert.AreEqual(before.KeyboardCount, InputSystem.devices.OfType<Keyboard>().Count(), context + ": virtual keyboard was not removed");
        Assert.AreEqual(before.MouseCount, InputSystem.devices.OfType<Mouse>().Count(), context + ": virtual mouse was not removed");
        Assert.AreEqual(before.GamepadCount, InputSystem.devices.OfType<Gamepad>().Count(), context + ": virtual gamepad was not removed");
        Assert.AreEqual(before.TouchscreenCount, InputSystem.devices.OfType<Touchscreen>().Count(), context + ": virtual touchscreen was not removed");
        Assert.AreEqual(before.TutorVirtualDeviceCount, InputSystem.devices.Count(d => d != null && (d.name ?? "").StartsWith("TutorStudyVirtual", StringComparison.Ordinal)), context + ": Tutor virtual device leaked");
        Assert.AreEqual(before.SettingsCount, Resources.FindObjectsOfTypeAll<InputSettings>().Length, context + ": temporary settings leaked");
    }

    private static IEnumerator WaitRequest(LocalBridge.Request request,
        Action<LocalBridge.Response> observed,
        Func<LocalBridge.Response, bool> accept,
        Action<LocalBridge.Response> found,
        float timeout = 20)
    {
        Directory.CreateDirectory(Root);
        string input = Path.Combine(Root, "request.json");
        string staging = Path.Combine(Root, request.id + ".staging");
        File.WriteAllText(staging, JsonUtility.ToJson(request));
        if(File.Exists(input)) File.Delete(input);
        File.Move(staging, input);
        float end = Time.realtimeSinceStartup + timeout;
        string output = Path.Combine(Root, request.id + ".json");
        while(Time.realtimeSinceStartup < end)
        {
            if(File.Exists(output))
            {
                LocalBridge.Response response = null;
                try { response = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output)); }
                catch(IOException) { }
                if(response != null && response.id == request.id)
                {
                    observed?.Invoke(response);
                    if(accept(response))
                    {
                        found(response);
                        yield break;
                    }
                }
            }
            yield return null;
        }
        Assert.Fail("Timed out waiting for response " + request.id + " action " + request.action);
    }

    internal static IEnumerator SendFinal(LocalBridge.Request request, Action<LocalBridge.Response> found)
    {
        yield return WaitRequest(request, null, r => r.status != "RUNNING", found);
    }

    [UnityTest]
    public IEnumerator ApprovedVirtualSequenceMovesAndRestoresDevicesAndSettings()
    {
        SetBridge(true, true);
        var before = CaptureState();
        Assert.IsFalse(before.NeverAutoSwitch);
        var request = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[]
            {
                new InputPhase
                {
                    keys = new[] {"W"}, duration = .7f,
                    assertions = new[]
                    {
                        new RuntimeChecks.Step {label = "Player moved", kind = "movement", target = "Player",
                            distance = .2f, maxDistance = 5f, tolerance = .02f}
                    }
                }
            }
        };
        bool sawRunning = false;
        LocalBridge.Response observedRunning = null;
        LocalBridge.Response result = null;
        yield return WaitRequest(request, r => { if(!sawRunning && r.status == "RUNNING") { sawRunning = true; observedRunning = r; } },
            r => r.status != "RUNNING", r => result = r);
        Assert.IsTrue(sawRunning, "Start must write RUNNING before final response.");
        Assert.IsNotNull(observedRunning);
        Assert.IsTrue(observedRunning.busy, "RUNNING response should report busy.");
        Assert.AreEqual("OK", result.status, result.detail + " :: " +
            string.Join(" | ", (result.checks ?? Array.Empty<RuntimeChecks.Check>()).Select(c => c.label + "=" + c.detail)));
        Assert.IsTrue(result.busy == false);
        Assert.IsNotNull(result.checks);
        Assert.AreEqual(1, result.checks.Length, "Unexpected evidence: " + JsonUtility.ToJson(result.checks));
        Assert.IsTrue(result.checks[0].passed, result.checks[0].detail);
        StringAssert.StartsWith("Verified - ", result.checks[0].detail);
        var ev = result.evidence;
        Assert.IsNotNull(ev, "Sequence result must contain structured evidence.");
        Assert.AreEqual("tutor-evidence-1", ev.schema);
        Assert.IsTrue(ev.bounded);
        Assert.AreEqual("input.sequence", ev.action);
        Assert.AreEqual(1, ev.phases.Length, "One completed phase expected.");
        var phase = ev.phases[0];
        Assert.IsTrue(phase.closed, "Completed sequence phase must be closed.");
        Assert.AreEqual(1, phase.index);
        Assert.IsTrue(phase.after.Length > 0 && phase.before.Length > 0, "Before/after snapshots expected.");
        Assert.IsTrue(phase.endedScaled >= phase.startedScaled, "Phase timestamps must progress.");
        Assert.AreEqual(1, ev.checks.Length);
        Assert.AreEqual("movement", ev.checks[0].kind);
        Assert.AreEqual("Transform", ev.checks[0].component);
        Assert.AreEqual("movement", ev.checks[0].property);
        Assert.AreEqual("movement", ev.checks[0].category);
        Assert.IsTrue(ev.checks[0].passed);
        Assert.IsFalse(string.IsNullOrEmpty(ev.checks[0].actual));
        Assert.IsFalse(string.IsNullOrEmpty(ev.checks[0].explanation));
        Assert.AreEqual("measured", ev.checks[0].explanationBasis);
        Assert.IsTrue(ev.values.Any(v => v.kind == "movement" && v.component == "Transform" && v.property == "movement" && !string.IsNullOrEmpty(v.actual)));
        Assert.IsTrue(ev.prerequisites.Any(x => x.name == "trusted-request" && x.satisfied));
        Assert.IsTrue(ev.prerequisites.Any(x => x.name == "playmode" && x.satisfied));
        Assert.IsTrue(ev.logs.Length > 0 && ev.logs.Length <= 24);
        StringAssert.Contains("tutor-evidence-1", ev.summary);
        Assert.Greater(playerObject.transform.position.z, .2f, "The W phase must move the driver object.");
        Assert.IsNotNull(result.cleanup);
        Assert.AreEqual("full", result.cleanup.overall);
        var independent = result.cleanup.items.FirstOrDefault(i => i.name == "independentRestoration");
        Assert.IsNotNull(independent, "Independent live-state restoration item expected.");
        Assert.IsTrue(independent.restored, independent == null ? "missing item" : independent.detail);
        AssertRestored(before, "normal completion");
    }

    [UnityTest]
    public IEnumerator UntilConditionEndsEarlyAndPassesMovementEvidence()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var request = new LocalBridge.Request
        {
            id = NewId(), action = "input.start", approved = true,
            phases = new[]
            {
                new InputPhase
                {
                    keys = new[] {"W"}, duration = 3f,
                    until = new[]
                    {
                        new RuntimeChecks.Step {label = "early movement", kind = "movement", target = "Player",
                            distance = .1f, maxDistance = 5f, tolerance = .01f}
                    }
                }
            }
        };
        float runningAt = -1;
        float finishedAt = -1;
        LocalBridge.Response result = null;
        yield return WaitRequest(request,
            r => { if(runningAt < 0 && r.status == "RUNNING") runningAt = Time.realtimeSinceStartup; },
            r => r.status != "RUNNING",
            r => { result = r; finishedAt = Time.realtimeSinceStartup; });
        Assert.AreEqual("OK", result.status, result.detail);
        Assert.IsNotNull(result.checks);
        Assert.GreaterOrEqual(result.checks.Length, 1);
        Assert.IsTrue(result.checks.All(c => c.passed), string.Join(" | ", result.checks.Select(c => c.detail)));
        Assert.GreaterOrEqual(playerObject.transform.position.z, .09f);
        Assert.Greater(runningAt, 0);
        Assert.Less(finishedAt - runningAt, 2f, "until should complete the phase well before the 3 second duration.");
        AssertRestored(before, "until early completion");
    }

    [UnityTest]
    public IEnumerator InputCancelRestoresSettingsAndReportsBothResponses()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var run = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[] {new InputPhase {keys = new[] {"W"}, duration = 3f}}
        };
        bool running = false;
        yield return WaitRequest(run,
            r => { if(r.status == "RUNNING") running = true; },
            r => r.status == "RUNNING",
            r => { });
        Assert.IsTrue(running);
        Assert.IsTrue(VirtualInput.Busy, "Sequence must be busy before cancellation.");
        var cancel = new LocalBridge.Request {id = NewId(), action = "input.cancel"};
        LocalBridge.Response cancelResponse = null;
        yield return SendFinal(cancel, r => cancelResponse = r);
        Assert.AreEqual("OK", cancelResponse.status, cancelResponse.detail);
        Assert.AreEqual("Cancelled", cancelResponse.detail);
        Assert.IsFalse(cancelResponse.busy);
        string output = Path.Combine(Root, run.id + ".json");
        LocalBridge.Response final = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output));
        Assert.AreEqual("CANCELLED", final.status, final.detail);
        StringAssert.Contains("Cancelled", final.detail);
        AssertRestored(before, "input.cancel");
        var idleCancel = new LocalBridge.Request {id = NewId(), action = "input.cancel"};
        yield return SendFinal(idleCancel, r => cancelResponse = r);
        Assert.AreEqual("OK", cancelResponse.status, cancelResponse.detail);
        Assert.AreEqual("Idle", cancelResponse.detail);
    }

    [UnityTest]
    public IEnumerator StatusReportsInstalledVersionAndInputCapabilities()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var request = new LocalBridge.Request {id = NewId(), action = "status"};
        LocalBridge.Response status = null;
        yield return SendFinal(request, r => status = r);
        Assert.AreEqual("OK", status.status, status.detail);
        Assert.AreEqual(LocalBridge.Version, status.tutorVersion);
        Assert.AreEqual(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), status.projectPath);
        Assert.IsTrue(status.supported);
        StringAssert.Contains("Tutor Study " + LocalBridge.Version, status.detail);
        Assert.IsNotNull(status.capabilities);
        CollectionAssert.Contains(status.capabilities, "runtime.assert");
        CollectionAssert.Contains(status.capabilities, "lesson.current");
        CollectionAssert.Contains(status.capabilities, "input.sequence");
        CollectionAssert.Contains(status.capabilities, "input.status");
        CollectionAssert.Contains(status.capabilities, "input.cancel");
        AssertRestored(before, "status");
    }

    [UnityTest]
    public IEnumerator AcceleratedTimeoutRestoresSettingsAndReportsCancelled()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var run = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[] {new InputPhase {keys = new[] {"W"}, duration = 3f}}
        };
        bool running = false;
        yield return WaitRequest(run, r => { if(r.status == "RUNNING") running = true; },
            r => r.status == "RUNNING", r => { });
        Assert.IsTrue(running && VirtualInput.Busy);
        var armed = typeof(GameplayTakes).GetField("armed", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(armed, "GameplayTakes.armed timeout field should exist.");
        armed.SetValue(null, EditorApplication.timeSinceStartup - 40d);
        string output = Path.Combine(Root, run.id + ".json");
        LocalBridge.Response final = null;
        float end = Time.realtimeSinceStartup + 5f;
        while(Time.realtimeSinceStartup < end)
        {
            final = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output));
            if(final.status != "RUNNING") break;
            yield return null;
        }
        Assert.IsNotNull(final);
        Assert.AreEqual("CANCELLED", final.status, final.detail);
        StringAssert.Contains("Timed out", final.detail);
        AssertRestored(before, "accelerated timeout");
    }

    [UnityTest]
    public IEnumerator InvalidUnauthorizedAndUnsupportedRequestsReturnErrorsWithoutStateChanges()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var validPhases = new[] {new InputPhase {keys = new[] {"W"}, duration = .1f}};
        LocalBridge.Response response = null;

        yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "input.sequence",
            approved = false, phases = validPhases}, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Explicit approval", response.detail);
        AssertRestored(before, "unapproved start");

        yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "input.start",
            approved = true, phases = new[] {new InputPhase {keys = new[] {"NotARealKey"}, duration = .1f}}}, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Unknown input key", response.detail);
        AssertRestored(before, "unknown key");

        yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "input.sequence",
            approved = true, phases = new[] {new InputPhase {keys = new[] {"W"}, duration = .01f}}}, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("duration", response.detail);
        AssertRestored(before, "invalid duration");

        yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "play"}, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Unsupported action", response.detail);

        var status = new LocalBridge.Request {id = NewId(), action = "input.status"};
        yield return SendFinal(status, r => response = r);
        Assert.AreEqual("OK", response.status, response.detail);
        Assert.IsTrue(response.supported);
        Assert.IsFalse(response.busy);
        Assert.IsTrue(response.actionsEnabled);
        Assert.IsTrue(response.readsEnabled);
        AssertRestored(before, "input.status");

        SetBridge(true, false);
        yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "input.sequence",
            approved = true, phases = validPhases}, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Local actions this session is disabled", response.detail);
        AssertRestored(before, "actions-disabled start");
    }

    [UnityTest]
    public IEnumerator MouseButtonsPerPhaseBaselinesRotationMeasurementsAndCleanupEvidenceWork()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var moveDriver = playerObject.GetComponent<TutorMoveDriver>();
        bool driverWasEnabled = moveDriver.enabled;
        moveDriver.enabled = false;
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
        floor.name = "TutorGameplayFloor";
        floor.transform.position = new Vector3(0, -.5f, 0);
        floor.transform.localScale = new Vector3(40, 1, 40);
        playerObject.transform.position = new Vector3(0, 1.05f, 0);
        playerObject.transform.rotation = Quaternion.identity;
        var cc = playerObject.AddComponent<CharacterController>();
        cc.height = 2f;
        cc.radius = .5f;
        var probe = playerObject.AddComponent<TutorGameplayProbe>();
        Physics.SyncTransforms();
        cc.Move(Vector3.down * .2f);
        Assert.IsTrue(cc.isGrounded, "CharacterController should settle on the floor before the sequence.");
        yield return null;
        var request = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            measurements = new[]
            {
                new RuntimeMeasurements.Config {kind = "displacement", target = "Player"},
                new RuntimeMeasurements.Config {kind = "peakHeight", target = "Player"},
                new RuntimeMeasurements.Config {kind = "speed", target = "Player"},
                new RuntimeMeasurements.Config {kind = "velocity", target = "Player"},
                new RuntimeMeasurements.Config {kind = "grounding", target = "Player"},
                new RuntimeMeasurements.Config {kind = "landingTime", target = "Player"},
                new RuntimeMeasurements.Config {kind = "rotation", target = "Player"}
            },
            phases = new[]
            {
                new InputPhase
                {
                    keys = new[] {"W"}, duration = .5f,
                    assertions = new[]
                    {
                        new RuntimeChecks.Step {label = "phase1 forward", kind = "movement", target = "Player",
                            distance = .15f, maxDistance = 5f, tolerance = .05f, direction = Vector3.forward, directionTolerance = 10f}
                    }
                },
                new InputPhase
                {
                    keys = new[] {"D", "Q"}, buttons = new[] {"left", "right", "middle"}, scroll = 2f, dx = 3f, dy = 1f,
                    duration = .5f,
                    assertions = new[]
                    {
                        new RuntimeChecks.Step {label = "phase2 right", kind = "movement", target = "Player",
                            distance = .15f, maxDistance = 5f, tolerance = .05f, direction = Vector3.right, directionTolerance = 10f},
                        new RuntimeChecks.Step {label = "phase2 rotated", kind = "rotation", target = "Player",
                            mode = "delta", expected = "changed", tolerance = 1f}
                    }
                },
                new InputPhase
                {
                    keys = new[] {"Space"}, duration = 1.5f,
                    assertions = new[]
                    {
                        new RuntimeChecks.Step {label = "landed", kind = "grounded", target = "Player", expected = "true"},
                        new RuntimeChecks.Step {label = "phase3 stayed", kind = "movement", target = "Player",
                            expected = "still", tolerance = .25f}
                    }
                }
            }
        };
        LocalBridge.Response result = null;
        yield return SendFinal(request, r => result = r);
        Assert.AreEqual("OK", result.status, result.detail + " :: " +
            string.Join(" | ", (result.checks ?? Array.Empty<RuntimeChecks.Check>()).Select(c => c.label + ":" + c.detail)));
        Assert.IsNotNull(result.checks);
        Assert.IsTrue(result.checks.All(c => c.passed), string.Join(" | ", result.checks.Where(c => !c.passed).Select(c => c.detail)));
        Assert.IsTrue(probe.sawLeft && probe.sawRight && probe.sawMiddle, "Mouse button states were not observed.");
        Assert.Greater(probe.scroll, 0f, "Mouse scroll was not observed.");
        Assert.IsNotNull(result.cleanup);
        Assert.AreEqual("full", result.cleanup.overall, JsonUtility.ToJson(result.cleanup));
        Assert.IsTrue(result.cleanup.items.All(i => i.restored), JsonUtility.ToJson(result.cleanup));
        foreach(var name in new[] {"devices", "controlScheme", "virtualDevices", "heldInput", "inputSettings",
            "inputSettingsHideFlags", "backgroundBehavior", "autoSwitch"})
            Assert.IsTrue(result.cleanup.items.Any(i => i.name == name && i.restored), "Missing cleanup evidence " + name);
        Assert.IsNotNull(result.measurements);
        Assert.AreEqual(7, result.measurements.Length, JsonUtility.ToJson(result.measurements));
        Assert.IsTrue(result.measurements.All(m => m.valid && string.IsNullOrEmpty(m.error)), JsonUtility.ToJson(result.measurements));
        var peak = result.measurements.First(m => m.kind == "peakHeight");
        var landing = result.measurements.First(m => m.kind == "landingTime");
        var grounding = result.measurements.First(m => m.kind == "grounding");
        var displacement = result.measurements.First(m => m.kind == "displacement");
        var rotation = result.measurements.First(m => m.kind == "rotation");
        Assert.Greater(peak.maximum, .15f, JsonUtility.ToJson(peak));
        Assert.Greater(landing.landingTime, 0f, JsonUtility.ToJson(landing));
        Assert.GreaterOrEqual(grounding.transitions, 2, JsonUtility.ToJson(grounding));
        Assert.Greater(displacement.maximum, .15f, JsonUtility.ToJson(displacement));
        Assert.Greater(rotation.maximum, 1f, JsonUtility.ToJson(rotation));
        AssertRestored(before, "mouse/gameplay sequence");

        UnityEngine.Object.Destroy(probe);
        UnityEngine.Object.Destroy(cc);
        UnityEngine.Object.Destroy(floor);
        moveDriver.enabled = driverWasEnabled;
        yield return null;
    }

    [UnityTest]
    public IEnumerator VerifyRunInExistingPlaySessionEvaluatesAndPreservesPlay()
    {
        SetBridge(false, false);
        TutorAutomation.ClearAllScopes();
        TutorAutomation.RevokeTrust();
        try
        {
            var config = TutorAutomation.EnableTrust();
            LocalBridge.Response started = null;
            var begin = new LocalBridge.Request
            {
                id = NewId(), action = "task.begin", clientId = config.clientId, trustKey = config.trustKey,
                approved = true, capabilities = new[] {"playmode"}, ttlSeconds = 30
            };
            yield return SendFinalRaw(begin, r => started = r);
            Assert.AreEqual("OK", started.status, started.detail);
            LocalBridge.Response result = null;
            var verify = new LocalBridge.Request
            {
                id = NewId(), action = "verify.run", clientId = config.clientId, trustKey = config.trustKey,
                steps = new[] {new RuntimeChecks.Step {label = "Player exists", kind = "exists", target = "Player"}}
            };
            yield return SendFinalRaw(verify, r => result = r);
            Assert.AreEqual("OK", result.status, result.detail);
            Assert.IsNotNull(result.checks);
            Assert.AreEqual(1, result.checks.Length);
            Assert.IsTrue(result.checks[0].passed, result.checks[0].detail);
            Assert.IsTrue(EditorApplication.isPlaying, "Existing learner Play session must remain running.");
        }
        finally
        {
            TutorAutomation.ClearAllScopes();
            TutorAutomation.RevokeTrust();
            SetBridge(false, false);
        }
    }

    [UnityTest]
    public IEnumerator InspectionReportsActuatedVirtualMouseButtonsScrollAndMotionHistory()
    {
        var before = CaptureState();
        VirtualInput.Start(playerObject, new[] {
            new InputPhase { buttons = new[] {"left", "middle"}, dx = 4f, dy = 2f, scroll = 2f, duration = 1.5f }
        }, true);
        Assert.IsTrue(VirtualInput.Busy, "Virtual mouse sequence should start.");
        float end = Time.realtimeSinceStartup + 4f;
        LocalBridge.Response response = null;
        string text = null;
        while(Time.realtimeSinceStartup < end && VirtualInput.Busy)
        {
            yield return null;
            var mouse = Mouse.current;
            if(mouse == null || !mouse.leftButton.isPressed || !mouse.middleButton.isPressed ||
               mouse.scroll.ReadValue().y <= .01f) continue;
            response = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.input"});
            if(response == null || response.inspection == null) continue;
            text = string.Join("\n", response.inspection.items);
            if(text.Contains("left=true") && text.Contains("middle=true") &&
               text.Contains("input.motionPattern=active")) break;
        }
        Assert.IsNotNull(response, "Timed out waiting for inspect.input during virtual mouse actuation.");
        Assert.AreEqual("OK", response.status, response.detail);
        Assert.IsNotNull(response.inspection);
        Assert.IsNotNull(text, "Expected mouse inspection items.");
        StringAssert.Contains("mouse.current=available", text);
        StringAssert.Contains("mouse.state=delta=", text);
        StringAssert.Contains("left=true", text);
        StringAssert.Contains("middle=true", text);
        StringAssert.Contains("input.motionPattern=active", text);
        Assert.IsFalse(text.Contains("mouse.state=delta=(0.00, 0.00);position"), text);
        var mouseEvidence = response.inspection.evidence.FirstOrDefault(e => e.category == "input" && e.subject == "Mouse" && e.unit == "mouse-state");
        Assert.IsNotNull(mouseEvidence);
        Assert.AreEqual("observed", mouseEvidence.status, mouseEvidence.detail);
        StringAssert.Contains("left=true", mouseEvidence.actual);
        var motionEvidence = response.inspection.evidence.FirstOrDefault(e => e.category == "input" && e.subject == "InputMotion");
        Assert.IsNotNull(motionEvidence);
        StringAssert.Contains("active", motionEvidence.actual);

        float releaseEnd = Time.realtimeSinceStartup + 5f;
        while(VirtualInput.Busy && Time.realtimeSinceStartup < releaseEnd) yield return null;
        Assert.IsFalse(VirtualInput.Busy, "Virtual mouse sequence should finish and clean up.");
        yield return null;
        yield return null;
        Assert.IsFalse(Mouse.current.leftButton.isPressed, "Virtual left button should release.");
        Assert.IsFalse(Mouse.current.middleButton.isPressed, "Virtual middle button should release.");
        var released = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.input"});
        Assert.IsNotNull(released.inspection);
        Assert.AreEqual("OK", released.status, released.detail);
        string releasedText = string.Join("\n", released.inspection.items);
        StringAssert.Contains("left=false", releasedText);
        StringAssert.Contains("middle=false", releasedText);
        StringAssert.Contains("mouse.consumptionNote=", releasedText);
        AssertRestored(before, "virtual mouse inspection");
    }

    [UnityTest]
    public IEnumerator InspectionReportsPlayerInputActionsValuesAndControls()
    {
        Assert.AreSame(actions, player.actions, "Inspection must use the runtime PlayerInput actions instance.");
        var move = player.actions.FindAction("Move", false);
        var jump = player.actions.FindAction("Jump", false);
        var walk = player.actions.FindAction("Walk", false);
        Assert.IsNotNull(move);
        Assert.IsNotNull(jump);
        Assert.IsNotNull(walk);
        Assert.IsTrue(move.enabled && jump.enabled && walk.enabled,
            "Runtime actions should be enabled before verification.");
        Assert.Less(Mathf.Abs(move.ReadValue<float>()), .01f);
        Assert.Less(Mathf.Abs(jump.ReadValue<float>()), .01f);
        Assert.Less(walk.ReadValue<Vector2>().magnitude, .01f);

        VirtualInput.Start(playerObject, new[] {
            new InputPhase { keys = new[] {"W", "Space"}, duration = 1.2f }
        }, true);
        Assert.IsTrue(VirtualInput.Busy, "Virtual input sequence should start.");
        float end = Time.realtimeSinceStartup + 3f;
        bool observed = false;
        LocalBridge.Response pressedResponse = null;
        while(Time.realtimeSinceStartup < end && VirtualInput.Busy)
        {
            yield return null;
            if(move.ReadValue<float>() > .5f && jump.ReadValue<float>() > .5f && walk.ReadValue<Vector2>().y > .5f)
            {
                observed = true;
                pressedResponse = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.input"});
                break;
            }
        }
        Assert.IsTrue(observed, "Timed out waiting for W+Space virtual input to actuate Move, Jump and Walk.");
        Assert.IsNotNull(pressedResponse);
        Assert.IsNotNull(pressedResponse.inspection);
        Assert.AreEqual("OK", pressedResponse.status, pressedResponse.detail);
        string text = string.Join("\n", pressedResponse.inspection.items);
        var actionLines = text.Split('\n').Where(l => l.StartsWith("playerInput.action[", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(7, actionLines.Length, text);
        var moveLine = actionLines.FirstOrDefault(l => l.Contains("Gameplay.Move"));
        var jumpLine = actionLines.FirstOrDefault(l => l.Contains("Gameplay.Jump"));
        var walkLine = actionLines.FirstOrDefault(l => l.Contains("Gameplay.Walk"));
        Assert.IsNotNull(moveLine, text);
        Assert.IsNotNull(jumpLine, text);
        Assert.IsNotNull(walkLine, text);
        Assert.IsTrue(actionLines.Any(l => l.Contains("Gameplay.GamepadMove")), text);
        Assert.IsTrue(actionLines.Any(l => l.Contains("Gameplay.TouchLook")), text);
        StringAssert.Contains("playerInput.count=1", text);
        StringAssert.Contains("active=true", text);
        StringAssert.Contains("scheme=Keyboard&Mouse", text);
        StringAssert.Contains("defaultMap=Gameplay", text);
        StringAssert.Contains("pairedDevices=2", text);
        StringAssert.Contains("playerInput.actionCount=7", text);
        StringAssert.Contains("actionsSelection=runtime", text);
        StringAssert.Contains("playerInput.actionsInstance=", text);
        StringAssert.Contains("mouse.current=available", text);
        StringAssert.Contains("mouse.state=delta=", text);
        StringAssert.Contains("input.motionHistory.count=", text);
        StringAssert.Contains("input.motionPattern=", text);
        StringAssert.Contains("input.observationBound=64 devices, 24 action values, 8 motion samples", text);
        var cameraResponse = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.camera"});
        Assert.IsNotNull(cameraResponse.inspection);
        Assert.AreEqual("OK", cameraResponse.status, cameraResponse.detail);
        string cameraText = string.Join("\n", cameraResponse.inspection.items);
        StringAssert.Contains("cinemachine.package=", cameraText);
        StringAssert.Contains("camera.rotationSemantics=", cameraText);
        StringAssert.Contains("camera.safeAlternative=", cameraText);
        StringAssert.Contains("type=Button", moveLine);
        StringAssert.Contains("enabled=true", moveLine);
        StringAssert.Contains("controls=1", moveLine);
        StringAssert.Contains("value=", moveLine);
        Assert.IsFalse(moveLine.Contains("value=null"), moveLine);
        StringAssert.Contains("type=Button", jumpLine);
        StringAssert.Contains("controls=1", jumpLine);
        StringAssert.Contains("value=", jumpLine);
        Assert.IsFalse(jumpLine.Contains("value=null"), jumpLine);
        StringAssert.Contains("type=Value", walkLine);
        StringAssert.Contains("controls=4", walkLine);
        StringAssert.Contains("value=(", walkLine);
        Assert.IsFalse(walkLine.Contains("value=null"), walkLine);
        var actionEvidence = pressedResponse.inspection.evidence.FirstOrDefault(e => e.category == "input" && e.subject == "PlayerInputActions");
        Assert.IsNotNull(actionEvidence, "Expected structured PlayerInputActions evidence. Items:\n" + text);
        Assert.AreEqual("observed", actionEvidence.status, actionEvidence.detail);
        StringAssert.Contains("7 actions", actionEvidence.actual);
        Assert.IsFalse(string.IsNullOrEmpty(actionEvidence.source));
        Assert.IsFalse(string.IsNullOrEmpty(actionEvidence.timestampUtc));

        float releaseEnd = Time.realtimeSinceStartup + 5f;
        while(VirtualInput.Busy && Time.realtimeSinceStartup < releaseEnd) yield return null;
        Assert.IsFalse(VirtualInput.Busy, "Virtual input sequence should finish and clean up.");
        yield return null;
        yield return null;
        Assert.Less(Mathf.Abs(move.ReadValue<float>()), .01f, "Move should release to zero.");
        Assert.Less(Mathf.Abs(jump.ReadValue<float>()), .01f, "Jump should release to zero.");
        Assert.Less(walk.ReadValue<Vector2>().magnitude, .01f, "Walk should release to zero.");
        Assert.AreEqual("Keyboard&Mouse", player.currentControlScheme);
        Assert.AreEqual(2, player.devices.Count);
        Assert.IsTrue(player.isActiveAndEnabled && player.inputIsActive);
        var releasedResponse = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.input"});
        Assert.IsNotNull(releasedResponse.inspection);
        Assert.AreEqual("OK", releasedResponse.status, releasedResponse.detail);
        string releasedText = string.Join("\n", releasedResponse.inspection.items);
        var releasedLines = releasedText.Split('\n').Where(l => l.StartsWith("playerInput.action[", StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(7, releasedLines.Length, releasedText);
        var rMove = releasedLines.FirstOrDefault(l => l.Contains("Gameplay.Move"));
        var rJump = releasedLines.FirstOrDefault(l => l.Contains("Gameplay.Jump"));
        var rWalk = releasedLines.FirstOrDefault(l => l.Contains("Gameplay.Walk"));
        Assert.IsNotNull(rMove, releasedText);
        Assert.IsNotNull(rJump, releasedText);
        Assert.IsNotNull(rWalk, releasedText);
        StringAssert.Contains("value=0", rMove);
        StringAssert.Contains("value=0", rJump);
        StringAssert.Contains("value=(", rWalk);
        StringAssert.Contains("0", rWalk);
        Assert.IsFalse(releasedText.Contains("Gameplay.Move") && rMove.Contains("value=null"), rMove);
    }

    private IEnumerator SendFinalRaw(LocalBridge.Request request, Action<LocalBridge.Response> found)
    {
        Directory.CreateDirectory(Root);
        string input = Path.Combine(Root, "request.json");
        string staging = Path.Combine(Root, request.id + ".staging");
        File.WriteAllText(staging, JsonUtility.ToJson(request));
        if(File.Exists(input)) File.Delete(input);
        File.Move(staging, input);
        string output = Path.Combine(Root, request.id + ".json");
        float end = Time.realtimeSinceStartup + 20f;
        while(Time.realtimeSinceStartup < end)
        {
            if(File.Exists(output))
            {
                LocalBridge.Response response = null;
                try { response = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output)); }
                catch(IOException) { }
                if(response != null && response.id == request.id && response.status != "RUNNING")
                {
                    found(response);
                    yield break;
                }
            }
            yield return null;
        }
        Assert.Fail("Timed out waiting for response " + request.id + " action " + request.action);
    }
        [UnityTest]
        public IEnumerator InspectionReportsOptionalCinemachineBrainAndCameraFieldsWithFixtureStubs()
        {
            var brainGo = new GameObject("FixtureBrain");
            var camGo = new GameObject("FixtureCineCamera");
            try
            {
                var vcam = camGo.AddComponent<Cinemachine.CinemachineCamera>();
                vcam.Priority = 7;
                vcam.Lens.FieldOfView = 55f;
                vcam.Lens.NearClipPlane = .2f;
                vcam.Lens.FarClipPlane = 500f;
                var brain = brainGo.AddComponent<Cinemachine.CinemachineBrain>();
                brain.IsBlending = true;
                brain.ActiveVirtualCamera = vcam;
                yield return null;
                var response = LocalBridge.Inspect(new LocalBridge.Request {id = NewId(), action = "inspect.camera"});
                Assert.AreEqual("OK", response.status, response.detail);
                Assert.IsNotNull(response.inspection);
                string text = string.Join("\n", response.inspection.items);
                StringAssert.Contains("cinemachine.package=available", text);
                StringAssert.Contains("cinemachine.brainCount=1", text);
                StringAssert.Contains("cinemachine.cameraCount=1", text);
                var brainLine = text.Split('\n').FirstOrDefault(l => l.StartsWith("cinemachine.brain[", StringComparison.Ordinal));
                Assert.IsNotNull(brainLine, text);
                StringAssert.Contains("enabled=True", brainLine);
                StringAssert.Contains("blending=True", brainLine);
                StringAssert.Contains("activeVirtualCamera=FixtureCineCamera", brainLine);
                var camLine = text.Split('\n').FirstOrDefault(l => l.StartsWith("cinemachine.camera[", StringComparison.Ordinal));
                Assert.IsNotNull(camLine, text);
                StringAssert.Contains("name=FixtureCineCamera", camLine);
                StringAssert.Contains("enabled=True", camLine);
                StringAssert.Contains("priority=7", camLine);
                StringAssert.Contains("fov=55", camLine);
                StringAssert.Contains("near=0.2", camLine);
                StringAssert.Contains("far=500", camLine);
                Assert.IsTrue(response.inspection.evidence.Any(e => e.subject == "CinemachineBrain" && e.status == "observed"));
                Assert.IsTrue(response.inspection.evidence.Any(e => e.subject == "CinemachineCamera" && e.status == "observed"));
            }
            finally
            {
                UnityEngine.Object.Destroy(brainGo);
                UnityEngine.Object.Destroy(camGo);
            }
        }


    [UnityTest]
    public IEnumerator CollaborationModeBlocksUnsafeRequestsWhileSafeOperationsAndLearnerPlayRemain()
    {
        SetBridge(true, true);
        TutorAutomation.RegisterSceneFusionProbe(() => "connected");
        try
        {
            LocalBridge.Response response = null;
            var play = new LocalBridge.Request {id = NewId(), action = "play.enter", approved = true};
            yield return SendFinal(play, r => response = r);
            Assert.AreEqual("ERROR", response.status, response.detail);
            Assert.AreEqual(TutorCollaboration.BlockedCode, response.errorCode);
            StringAssert.Contains("Scene Fusion collaboration is connected", response.detail);
            Assert.IsFalse(TutorAutomation.AutomationActive, "Blocked Play request must not start automation.");
            Assert.IsTrue(EditorApplication.isPlaying, "Fixture Play Mode must remain active.");

            response = null;
            var sequence = new LocalBridge.Request
            {
                id = NewId(), action = "input.sequence", approved = true,
                phases = new[] {new InputPhase {keys = new[] {"W"}, duration = .2f}}
            };
            yield return SendFinal(sequence, r => response = r);
            Assert.AreEqual("ERROR", response.status, response.detail);
            Assert.AreEqual(TutorCollaboration.BlockedCode, response.errorCode);
            Assert.IsFalse(VirtualInput.Busy, "Blocked virtual input must not start.");

            response = null;
            var verify = new LocalBridge.Request
            {
                id = NewId(), action = "verify.run", approved = true,
                steps = new[] {new RuntimeChecks.Step {label = "Player exists", kind = "exists", target = "Player"}}
            };
            yield return SendFinal(verify, r => response = r);
            Assert.AreEqual("ERROR", response.status, response.detail);
            Assert.AreEqual(TutorCollaboration.BlockedCode, response.errorCode);
            Assert.IsFalse(TutorAutomation.AutomationActive);

            response = null;
            var exit = new LocalBridge.Request {id = NewId(), action = "play.exit", approved = true};
            yield return SendFinal(exit, r => response = r);
            Assert.AreEqual("ERROR", response.status, response.detail);
            Assert.AreEqual(TutorCollaboration.BlockedCode, response.errorCode);
            Assert.IsTrue(EditorApplication.isPlaying, "Learner-started Play Mode must be preserved.");
            Assert.IsFalse(TutorAutomation.OwnedPlay);

            response = null;
            var collab = new LocalBridge.Request {id = NewId(), action = "inspect.collaboration"};
            yield return SendFinal(collab, r => response = r);
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.inspection);
            string text = string.Join("\n", response.inspection.items);
            StringAssert.Contains("collaboration.sceneFusion=connected", text);
            StringAssert.Contains("collaboration.mode=collaboration-safety", text);
            StringAssert.Contains("collaboration.blockedActions=play.enter,play.exit,verify.run,input.sequence,input.start", text);
            StringAssert.Contains("collaboration.safeOperations=status,", text);
            StringAssert.Contains("runtime.assert", text);
            StringAssert.Contains("input.status", text);
            StringAssert.Contains("collaboration.playOwner=learner-or-external", text);
            Assert.IsNotNull(response.evidence);
            Assert.AreEqual("tutor-evidence-1", response.evidence.schema);
            Assert.IsTrue(response.evidence.values.Any(v => v.target == "SceneFusion" && v.actual.Contains("collaboration-safety")));
            Assert.IsTrue(response.evidence.values.Any(v => v.target == "SafeOperationPolicy"));

            response = null;
            var runtime = new LocalBridge.Request
            {
                id = NewId(), action = "runtime.assert",
                steps = new[] {new RuntimeChecks.Step {label = "Player exists", kind = "exists", target = "Player"}}
            };
            yield return SendFinal(runtime, r => response = r);
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.checks);
            Assert.AreEqual(1, response.checks.Length);
            Assert.IsTrue(response.checks[0].passed, response.checks[0].detail);
            Assert.IsNotNull(response.evidence);
            Assert.IsTrue(response.evidence.values.Length >= 1);

            response = null;
            var inputStatus = new LocalBridge.Request {id = NewId(), action = "input.status"};
            yield return SendFinal(inputStatus, r => response = r);
            Assert.AreEqual("OK", response.status, response.detail);
            Assert.IsNotNull(response.evidence);
            Assert.IsTrue(response.evidence.prerequisites.Any(p => p.name == "editor" && p.satisfied));
        }
        finally
        {
            TutorAutomation.RegisterSceneFusionProbe(null);
        }
    }

    [Serializable]
    private sealed class PhysicalEnvelope { public PhysicalInputReport physical; }

    private static PhysicalInputReport ReadPhysical(string id)
    {
        try
        {
            string path = Path.Combine(Root, id + ".json");
            return File.Exists(path) ? JsonUtility.FromJson<PhysicalEnvelope>(File.ReadAllText(path))?.physical : null;
        }
        catch(IOException) { return null; }
    }

    private static IEnumerator WaitFinalResponse(string id, Action<LocalBridge.Response> found, float timeout = 5f)
    {
        string output = Path.Combine(Root, id + ".json");
        float end = Time.realtimeSinceStartup + timeout;
        while(Time.realtimeSinceStartup < end)
        {
            LocalBridge.Response final = null;
            try { final = JsonUtility.FromJson<LocalBridge.Response>(File.ReadAllText(output)); }
            catch(IOException) { }
            if(final != null && final.status != "RUNNING")
            {
                found(final);
                yield break;
            }
            yield return null;
        }
        Assert.Fail("Timed out waiting for final response " + id);
    }

    [UnityTest]
    public IEnumerator GamepadVirtualSequenceMovesProbeMatchesSchemeAndRestoresDevices()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var probe = playerObject.AddComponent<TutorGamepadProbe>();
        try
        {
            var request = new LocalBridge.Request
            {
                id = NewId(), action = "input.sequence", approved = true,
                phases = new[]
                {
                    new InputPhase
                    {
                        duration = .4f, leftStickY = 1f, label = "stick forward",
                        assertions = new[]
                        {
                            new RuntimeChecks.Step {label = "gamepad moved", kind = "movement", target = "Player",
                                distance = .15f, maxDistance = 6f, tolerance = .02f}
                        }
                    },
                    new InputPhase {duration = .3f, gamepadButtons = new[] {"south"}, leftTrigger = .8f, rightStickX = .6f, label = "button trigger"},
                    new InputPhase {duration = .2f, gamepadButtons = Array.Empty<string>(), label = "release"}
                }
            };
            LocalBridge.Response result = null;
            yield return SendFinal(request, r => result = r);
            Assert.AreEqual("OK", result.status, result.detail);
            Assert.IsTrue(probe.sawLeftStick && probe.sawSouth && probe.sawLeftTrigger && probe.sawRightStick,
                "Gamepad probe did not observe virtual controls.");
            Assert.IsNotNull(result.checks);
            Assert.AreEqual(1, result.checks.Length);
            Assert.IsTrue(result.checks[0].passed, result.checks[0].detail);
            Assert.Greater(playerObject.transform.position.z, .05f, "Gamepad stick should move the probe forward.");
            Assert.IsNotNull(result.cleanup);
            Assert.AreEqual("full", result.cleanup.overall, JsonUtility.ToJson(result.cleanup));
            Assert.IsTrue(result.cleanup.items.Any(i => i.name == "virtualDevices" && i.restored), JsonUtility.ToJson(result.cleanup));
            Assert.IsTrue(result.cleanup.items.Any(i => i.name == "independentRestoration" && i.restored), JsonUtility.ToJson(result.cleanup));
            Assert.IsNotNull(result.evidence);
            Assert.AreEqual(3, result.evidence.phases.Length, JsonUtility.ToJson(result.evidence));
            Assert.IsTrue(result.evidence.phases.Any(p => !string.IsNullOrEmpty(p.input) && p.input.Contains("gamepad=")),
                "Per-phase evidence should include sanitized gamepad input.");
            Assert.AreEqual("Keyboard&Mouse", player.currentControlScheme, "Original control scheme should be restored.");
            AssertRestored(before, "gamepad sequence");
        }
        finally
        {
            if(probe != null) UnityEngine.Object.Destroy(probe);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator TouchVirtualSequenceTracksPhasesMatchesSchemeAndRestoresDevices()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var probe = playerObject.AddComponent<TutorTouchProbe>();
        try
        {
            var request = new LocalBridge.Request
            {
                id = NewId(), action = "input.sequence", approved = true,
                phases = new[]
                {
                    new InputPhase {duration = .3f, touches = new[] {new TouchPoint {id = 1, x = .25f, y = .5f}}, label = "touch began"},
                    new InputPhase {duration = .3f, touches = new[] {new TouchPoint {id = 1, x = .75f, y = .5f}}, label = "touch drag"},
                    new InputPhase {duration = .3f, touches = Array.Empty<TouchPoint>(), label = "touch release"}
                }
            };
            LocalBridge.Response result = null;
            yield return SendFinal(request, r => result = r);
            Assert.AreEqual("OK", result.status, result.detail);
            Assert.IsTrue(probe.sawBegan, "Touchscreen probe did not observe Began phase.");
            Assert.IsTrue(probe.sawMoved, "Touchscreen probe did not observe Moved/Stationary phase.");
            Assert.IsTrue(probe.sawEnded, "Touchscreen probe did not observe Ended phase.");
            Assert.Greater(probe.movedX, probe.downX, "Touch drag should move the primary touch right.");
            Assert.IsNotNull(result.cleanup);
            Assert.AreEqual("full", result.cleanup.overall, JsonUtility.ToJson(result.cleanup));
            Assert.IsNotNull(result.evidence);
            Assert.AreEqual(3, result.evidence.phases.Length, JsonUtility.ToJson(result.evidence));
            Assert.IsTrue(result.evidence.phases[0].input.Contains("touches=1@0.25,0.50"), result.evidence.phases[0].input);
            Assert.IsTrue(result.evidence.phases[2].input.Contains("touches=release"), result.evidence.phases[2].input);
            Assert.AreEqual("Keyboard&Mouse", player.currentControlScheme, "Original control scheme should be restored.");
            AssertRestored(before, "touch sequence");
        }
        finally
        {
            if(probe != null) UnityEngine.Object.Destroy(probe);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator GamepadAndTouchNegativeRequestsFailCleanlyWithoutLeaks()
    {
        SetBridge(true, true);
        var before = CaptureState();
        LocalBridge.Response response = null;
        yield return SendFinal(new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = false,
            phases = new[] {new InputPhase {duration = .1f, leftStickY = 1f}}
        }, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Explicit approval", response.detail);
        AssertRestored(before, "unapproved gamepad segment");

        response = null;
        yield return SendFinal(new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[] {new InputPhase {duration = .1f, gamepadButtons = new[] {"bogus"}}}
        }, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Unknown gamepad button", response.detail);
        AssertRestored(before, "invalid gamepad button");

        response = null;
        yield return SendFinal(new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[]
            {
                new InputPhase {duration = .2f, leftStickY = 1f, touches = new[] {new TouchPoint {id = 1, x = .5f, y = .5f}}}
            }
        }, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("control scheme", response.detail);
        AssertRestored(before, "mixed device scheme refusal");

        response = null;
        yield return SendFinal(new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[]
            {
                new InputPhase {duration = .1f, touches = new[]
                {
                    new TouchPoint {id = 1, x = .5f, y = .5f}, new TouchPoint {id = 1, x = .2f, y = .2f}
                }}
            }
        }, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Duplicate touch id", response.detail);
        AssertRestored(before, "duplicate touch id");
    }

    [UnityTest]
    public IEnumerator GamepadSequenceCancellationRestoresDevicesAndSettings()
    {
        SetBridge(true, true);
        var before = CaptureState();
        var run = new LocalBridge.Request
        {
            id = NewId(), action = "input.sequence", approved = true,
            phases = new[] {new InputPhase {duration = 3f, leftStickY = 1f}}
        };
        bool running = false;
        yield return WaitRequest(run, r => { if(r.status == "RUNNING") running = true; },
            r => r.status == "RUNNING", r => { });
        Assert.IsTrue(running, "Gamepad sequence should report RUNNING first.");
        Assert.IsTrue(VirtualInput.Busy, "Sequence must be busy before cancellation.");
        LocalBridge.Response cancelResponse = null;
        yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "input.cancel"}, r => cancelResponse = r);
        Assert.AreEqual("OK", cancelResponse.status, cancelResponse.detail);
        Assert.AreEqual("Cancelled", cancelResponse.detail);
        LocalBridge.Response final = null;
        yield return WaitFinalResponse(run.id, r => final = r);
        Assert.IsNotNull(final);
        Assert.AreEqual("CANCELLED", final.status, final.detail);
        StringAssert.Contains("Cancelled", final.detail);
        Assert.IsNotNull(final.cleanup);
        Assert.AreEqual("full", final.cleanup.overall, JsonUtility.ToJson(final.cleanup));
        AssertRestored(before, "gamepad cancellation");
    }

    [UnityTest]
    public IEnumerator PhysicalObservationRequiresApprovalFocusAndStopsWithoutBackgroundCapture()
    {
        SetBridge(true, true);
        var before = CaptureState();
        LocalBridge.Response response = null;
        yield return SendFinal(new LocalBridge.Request
        {
            id = NewId(), action = "input.observe", approved = false, durationSeconds = .5f
        }, r => response = r);
        Assert.AreEqual("ERROR", response.status, response.detail);
        StringAssert.Contains("Explicit approval", response.detail);
        AssertRestored(before, "unapproved physical observation");

        var focusField = typeof(PhysicalInputObserver).GetField("focusOverride", BindingFlags.Static | BindingFlags.NonPublic);
        Assert.IsNotNull(focusField, "PhysicalInputObserver focus test seam should exist.");
        Gamepad synthetic = null;
        bool originalAutoSwitch = player.neverAutoSwitchControlSchemes;
        try
        {
            player.neverAutoSwitchControlSchemes = true;
            focusField.SetValue(null, (Func<bool>)(() => false));
            response = null;
            yield return SendFinal(new LocalBridge.Request
            {
                id = NewId(), action = "input.observe", approved = true, durationSeconds = .5f
            }, r => response = r);
            Assert.AreEqual("ERROR", response.status, response.detail);
            StringAssert.Contains("focused Game view", response.detail);
            Assert.IsFalse(PhysicalInput.Busy);

            focusField.SetValue(null, (Func<bool>)(() => true));
            synthetic = InputSystem.AddDevice<Gamepad>("TutorSyntheticTestGamepad");
            InputSystem.QueueStateEvent(synthetic, new GamepadState {leftStick = new Vector2(0f, 1f), leftTrigger = .5f}.WithButton(GamepadButton.South));
            InputSystem.Update();
            yield return null;
            yield return null;
            Assert.IsTrue(synthetic.buttonSouth.isPressed, "Synthetic gamepad button state was not applied.");
            Assert.Greater(synthetic.leftStick.ReadValue().y, .5f, "Synthetic gamepad stick state was not applied.");
            Assert.AreEqual(1, InputSystem.devices.OfType<Gamepad>().Count(),
                "Unexpected extra gamepad devices: " + string.Join(",", InputSystem.devices.Select(d => d.name)));
            var observe = new LocalBridge.Request
            {
                id = NewId(), action = "input.observe", approved = true, durationSeconds = 2f
            };
            LocalBridge.Response runningObserve = null;
            yield return WaitRequest(observe, null, r => r.status == "RUNNING", r => runningObserve = r);
            Assert.IsNotNull(runningObserve);
            Assert.AreEqual("RUNNING", runningObserve.status, runningObserve.detail);
            Assert.IsTrue(PhysicalInput.Busy);
            yield return new WaitForSecondsRealtime(.3f);
            Assert.IsTrue(synthetic.buttonSouth.isPressed, "Synthetic state was lost before observation focus loss.");
            focusField.SetValue(null, (Func<bool>)(() => false));
            LocalBridge.Response result = null;
            yield return WaitFinalResponse(observe.id, r => result = r);
            Assert.IsNotNull(result);
            Assert.AreEqual("CANCELLED", result.status, result.detail);
            StringAssert.Contains("focus", result.detail.ToLowerInvariant());
            var physical = ReadPhysical(observe.id);
            Assert.IsNotNull(physical);
            Assert.AreEqual(PhysicalInput.Schema, physical.schema);
            Assert.AreEqual("focus-lost", physical.stopReason);
            Assert.IsTrue(physical.approved && physical.focusedOnly && physical.activeOnlyWhileFocused && physical.virtualDevicesExcluded);
            Assert.IsFalse(physical.backgroundCapture);
            Assert.IsFalse(physical.hardwareIdentityVerified);
            Assert.GreaterOrEqual(physical.sampleCount, 1);
            Assert.LessOrEqual(physical.sampleCount, PhysicalInput.MaxSamples);
            Assert.GreaterOrEqual(physical.deviceCount, 1);
            Assert.IsTrue(physical.devices.Any(d => d.StartsWith("Gamepad#")), string.Join(",", physical.devices));
            Assert.IsTrue(physical.samples.Any(s => s.Contains("gamepad(") && s.Contains("South")),
                string.Join(" | ", physical.samples));
            Assert.IsNotNull(result.cleanup);
            Assert.AreEqual("full", result.cleanup.overall, JsonUtility.ToJson(result.cleanup));
            Assert.IsFalse(PhysicalInput.Busy);
            int capturedSamples = physical.sampleCount;
            yield return new WaitForSecondsRealtime(.4f);
            Assert.IsFalse(PhysicalInput.Busy, "Observation must stay stopped after focus loss.");
            Assert.AreEqual("focus-lost", PhysicalInput.LastReport.stopReason);
            Assert.AreEqual(capturedSamples, PhysicalInput.LastReport.sampleCount, "No background samples may be captured after stop.");

            focusField.SetValue(null, (Func<bool>)(() => true));
            var cancelObserve = new LocalBridge.Request
            {
                id = NewId(), action = "input.observe", approved = true, durationSeconds = 3f
            };
            LocalBridge.Response running = null;
            yield return WaitRequest(cancelObserve, null, r => r.status == "RUNNING", r => running = r);
            Assert.IsNotNull(running);
            Assert.AreEqual("RUNNING", running.status, running.detail);
            Assert.IsTrue(PhysicalInput.Busy);
            LocalBridge.Response cancelResponse = null;
            yield return SendFinal(new LocalBridge.Request {id = NewId(), action = "input.cancel"}, r => cancelResponse = r);
            Assert.AreEqual("OK", cancelResponse.status, cancelResponse.detail);
            Assert.AreEqual("Cancelled", cancelResponse.detail);
            LocalBridge.Response final = null;
            yield return WaitFinalResponse(cancelObserve.id, r => final = r);
            Assert.IsNotNull(final);
            Assert.AreEqual("CANCELLED", final.status, final.detail);
            var cancelPhysical = ReadPhysical(cancelObserve.id);
            Assert.IsNotNull(cancelPhysical);
            Assert.AreEqual("cancelled", cancelPhysical.stopReason);
            Assert.IsNotNull(final.cleanup);
            Assert.AreEqual("full", final.cleanup.overall, JsonUtility.ToJson(final.cleanup));
            Assert.IsFalse(PhysicalInput.Busy);
            Assert.IsTrue(synthetic.added);
        }
        finally
        {
            focusField.SetValue(null, null);
            if(synthetic != null && synthetic.added) InputSystem.RemoveDevice(synthetic);
            player.neverAutoSwitchControlSchemes = originalAutoSwitch;
            if(VirtualInput.Busy) VirtualInput.Cancel();
            if(PhysicalInput.Busy) PhysicalInput.Cancel();
        }
        yield return null;
        AssertRestored(before, "physical observation");
    }
}

public class TutorGamepadProbe : MonoBehaviour
{
    public bool sawLeftStick, sawSouth, sawLeftTrigger, sawRightStick;
    private void Update()
    {
        var g = Gamepad.current;
        if(g == null) return;
        if(g.leftStick.ReadValue().y > .5f)
        {
            sawLeftStick = true;
            transform.position += Vector3.forward * 2f * Time.deltaTime;
        }
        if(g.buttonSouth.isPressed) sawSouth = true;
        if(g.leftTrigger.ReadValue() > .5f) sawLeftTrigger = true;
        if(g.rightStick.ReadValue().x > .25f) sawRightStick = true;
    }
}

public class TutorTouchProbe : MonoBehaviour
{
    public bool sawBegan, sawMoved, sawEnded;
    public float downX, movedX;
    private void Update()
    {
        var t = Touchscreen.current;
        if(t == null) return;
        var touch = t.primaryTouch;
        if(touch == null) return;
        TouchPhase phase = touch.phase.ReadValue();
        if(phase == TouchPhase.Began)
        {
            sawBegan = true;
            downX = touch.position.ReadValue().x;
        }
        else if(phase == TouchPhase.Moved || phase == TouchPhase.Stationary)
        {
            if(sawBegan) sawMoved = true;
            movedX = touch.position.ReadValue().x;
        }
        else if(phase == TouchPhase.Ended) sawEnded = true;
    }
}

public class TutorGameplayProbe : MonoBehaviour
{
    public bool sawLeft, sawRight, sawMiddle;
    public float scroll;
    public int groundedTransitions;
    public float peakHeight;
    public float landingTime;
    public float startY;
    private bool wasGrounded, jumped;
    private float vy;
    private CharacterController cc;

    private void Awake()
    {
        cc = GetComponent<CharacterController>();
        startY = transform.position.y;
        if(cc != null) wasGrounded = cc.isGrounded;
    }

    private void Update()
    {
        var k = Keyboard.current;
        var m = Mouse.current;
        if(m != null)
        {
            sawLeft |= m.leftButton.isPressed;
            sawRight |= m.rightButton.isPressed;
            sawMiddle |= m.middleButton.isPressed;
            scroll += Mathf.Abs(m.scroll.ReadValue().y);
        }
        if(k == null || cc == null) return;
        bool grounded = cc.isGrounded || Physics.Raycast(transform.position + Vector3.up * .1f, Vector3.down,
            out _, 1.2f, ~0, QueryTriggerInteraction.Ignore);
        if(k.spaceKey.isPressed && grounded && !jumped)
        {
            jumped = true;
            vy = 5f;
        }
        Vector3 horizontal = Vector3.zero;
        if(k.wKey.isPressed) horizontal += Vector3.forward;
        if(k.dKey.isPressed) horizontal += Vector3.right;
        if(k.qKey.isPressed) transform.Rotate(0, 180f * Time.deltaTime, 0);
        vy -= 9.81f * Time.deltaTime;
        if(vy < 0f && grounded) vy = -2f;
        cc.Move(horizontal * 2f * Time.deltaTime + Vector3.up * vy * Time.deltaTime);
        if(grounded && !wasGrounded)
        {
            groundedTransitions++;
            if(jumped && landingTime <= 0f) landingTime = Time.time;
        }
        wasGrounded = grounded;
        peakHeight = Mathf.Max(peakHeight, transform.position.y - startY);
    }
}

namespace Cinemachine
{
    public class CinemachineBrain : MonoBehaviour
    {
        public bool IsBlending;
        public CinemachineCamera ActiveVirtualCamera;
    }
    public class LensSettings
    {
        public float FieldOfView = 60f, NearClipPlane = .3f, FarClipPlane = 1000f;
    }
    public class CinemachineCamera : MonoBehaviour
    {
        public int Priority = 10;
        public LensSettings Lens = new LensSettings();
    }
}
