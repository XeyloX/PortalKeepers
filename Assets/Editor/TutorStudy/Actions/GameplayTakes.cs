#if TUTOR_INPUT
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace TutorStudy
{
    // One explicitly armed take. Only sample controls bound to the gameplay
    // actions below. The take is never serialized, logged or sent anywhere.
    [InitializeOnLoad]
    public static class GameplayTakes
    {
        private struct Sample
        {
            public float time;
            public Key[] held;
            public Vector2 look;
        }
        private static readonly string[] actions = {"Move", "Jump", "Sprint", "Look", "Crouch", "Interact"};
        private static readonly List<Sample> take = new List<Sample>();
        private static readonly List<Sample> demonstration = new List<Sample>();
        private static Guid demoMap;
        private static string demoScheme;
        private static PlayerInput player;
        private static InputDevice[] original;
        private static Keyboard virtualKeys;
        private static Mouse virtualMouse;
        private static Gamepad virtualGamepad;
        private static Touchscreen virtualTouchscreen;
        private static List<InputDevice> ownedDevices;
        private static Dictionary<int, TouchPoint> activeTouches;
        private static int baselineKeyboards, baselineMice, baselineGamepads, baselineTouchscreens;
        private static KeyControl[] keys;
        private static Mouse sourceMouse;
        private static InputActionMap map;
        private static string scheme, recordedScheme, activeScheme;
        private static Guid recordedMap;
        private static bool autoDisabled, background, recording, started;
        private static Sample[] sequence;
        private static double armed, begin;
        private static int index, phaseIndex, frame;
        private static Vector3 startPosition;
        private static float farthest;
        private static MotionRun motion, demoBaseline, takeBaseline;
        private static string mode;
        private static InputPhase[] inputPhases;
        private static Key[][] inputKeys;
        private static Dictionary<GameObject, Vector3> baseline, phaseBaseline;
        private static Dictionary<GameObject, Quaternion> rotationBaseline, phaseBaselineRotation;
        private static Dictionary<string, string> propertyBaseline, phasePropertyBaseline;
        private static List<RuntimeChecks.Check> sequenceEvidence;
        private static double sequenceNextPhase, sequenceNextUntil;
        private static RuntimeMeasurements.Session measurementSession;
        private static RuntimeMeasurements.Config[] measurementConfigs;
        private static RuntimeMeasurements.Result[] measurementResults;
        private static CleanupReport cleanupReport;
        private static InputSettings originalSettings, temporarySettings;
        private static HideFlags originalSettingsFlags;
        private const double SequenceTimeout = 32;
        private static readonly RuntimeChecks.Check[] NoChecks = Array.Empty<RuntimeChecks.Check>();
        public static string[] Findings {get; private set;} = Array.Empty<string>();
        public static float Tolerance = .15f;
        public static bool Busy {get; private set;}
        public static string Status {get; private set;} = "Idle";
        public static int Count => take.Count;
        public static int DemoCount => demonstration.Count;

        private static Lessons.Check CheckInput(Lessons.Step s)
        {
            Lessons.Check Result(bool ok, string detail) =>
                new Lessons.Check {passed = ok, detail = ok ? "Verified" : detail};
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.InputSystem.InputActionAsset>(s.target);
            var action = asset ? asset.FindAction(s.property, false) : null;
            if(action == null) return Result(false, "Missing input action " + s.property);
            if(s.kind == "inputAction")
                return Result(action.expectedControlType == s.value &&
                    (string.IsNullOrEmpty(s.component) || action.type.ToString() == s.component),
                    "Check action type and expected control type.");
            if(s.kind == "inputComposite")
            {
                var bindings = action.bindings;
                for(int i = 0; i < bindings.Count; i++)
                {
                    if(!bindings[i].isComposite ||
                       !string.Equals((bindings[i].path ?? "").Split('(')[0], s.value, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var parts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    for(int j = i + 1; j < bindings.Count && bindings[j].isPartOfComposite; j++)
                    {
                        if(string.IsNullOrEmpty(s.component) ||
                           (bindings[j].groups ?? "").Split(';').Contains(s.component))
                            parts.Add(bindings[j].name + "=" + bindings[j].path);
                    }
                    if(s.alternatives != null && s.alternatives.Length > 0 && s.alternatives.All(parts.Contains))
                        return Result(true, "");
                }
                return Result(false, "Check that all required bindings belong to one composite.");
            }
            return Result(action.bindings.Any(b =>
                string.Equals(b.path, s.value, StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrEmpty(s.component) || b.name == s.component)), "Check the configured binding.");
        }
        private static bool IsKey(string name) =>
            !string.IsNullOrWhiteSpace(name) &&
            Enum.TryParse<Key>(name.Trim(), true, out var key) &&
            Enum.IsDefined(typeof(Key), key) && key != Key.None;

        static GameplayTakes()
        {
            Lessons.OptionalInputCheck = CheckInput;
            VirtualInput.Register((target, phases, approved, configs) => StartSequence(target, phases, approved, configs),
                () => Busy, () => Status, () => sequenceEvidence?.ToArray() ?? NoChecks, () => CancelSequence(), IsKey,
                () => cleanupReport, () => measurementResults);
            AssemblyReloadEvents.beforeAssemblyReload += Cancel;
            EditorApplication.playModeStateChanged += s => {if(s == PlayModeStateChange.ExitingPlayMode) Cancel();};
        }

        public static void Start(GameObject target, string operation)
        {
            if(Busy || !EditorApplication.isPlaying || EditorApplication.isPaused || !target || !target.scene.isLoaded)
                throw new InvalidOperationException("Choose a live player in unpaused Play mode.");
            if(InputSystem.settings.updateMode != InputSettings.UpdateMode.ProcessEventsInDynamicUpdate)
                throw new InvalidOperationException("Requires dynamic input updates.");
            var p = target.GetComponent<PlayerInput>();
            if(!p || !p.isActiveAndEnabled || !p.inputIsActive || p.currentActionMap == null ||
               string.IsNullOrEmpty(p.currentControlScheme) || PlayerInput.all.Count != 1)
                throw new InvalidOperationException("Requires a single active PlayerInput with a paired control scheme.");
            var devices = p.devices.ToArray();
            var keyboard = devices.OfType<Keyboard>().SingleOrDefault();
            var mouse = devices.OfType<Mouse>().SingleOrDefault();
            if(devices.Length != 2 || keyboard == null || mouse == null)
                throw new InvalidOperationException("Pair a keyboard and mouse first.");
            var current = p.currentActionMap;
            var controls = current.actions.Where(a => a.enabled && actions.Contains(a.name, StringComparer.OrdinalIgnoreCase))
                .SelectMany(a => a.controls).Distinct().ToArray();
            keys = controls.OfType<KeyControl>().Where(k => k.device == keyboard && k.keyCode != Key.None).ToArray();
            sourceMouse = controls.Contains(mouse.delta) ? mouse : null;
            if(operation == "record")
            {
                if(keys.Length == 0 && sourceMouse == null)
                    throw new InvalidOperationException("No supported gameplay bindings.");
            }
            else if(operation == "replay")
            {
                if(takeBaseline == null || Count < 2 || recordedMap != current.id || recordedScheme != p.currentControlScheme)
                    throw new InvalidOperationException("Record a take with this map and scheme first.");
                sequence = take.ToArray();
            }
            else if(operation == "repeat")
            {
                if(demoBaseline == null || DemoCount < 2 || demoMap != current.id || demoScheme != p.currentControlScheme)
                    throw new InvalidOperationException("Run the movement test with this map first.");
                sequence = demonstration.ToArray();
            }
            else if(operation == "probe")
            {
                if(!keys.Any(k => k.keyCode == Key.W && current.FindAction("Move")?.controls.Contains(k) == true))
                    throw new InvalidOperationException("The movement probe needs W bound to Move.");
                demoBaseline = null;
                demonstration.Clear();
                demoMap = current.id;
                demoScheme = p.currentControlScheme;
                sequence = new[] {
                    new Sample {held = new[] {Key.W}},
                    new Sample {time = .4f, held = Array.Empty<Key>()},
                    new Sample {time = .65f, held = Array.Empty<Key>()}
                };
            }
            else throw new ArgumentException("Unknown operation.");
            mode = operation;
            motion = new MotionRun();
            Findings = Array.Empty<string>();
            player = p;
            map = current;
            scheme = p.currentControlScheme;
            activeScheme = scheme;
            original = devices;
            background = Application.runInBackground;
            autoDisabled = p.neverAutoSwitchControlSchemes;
            recording = operation == "record";
            Busy = true;
            started = false;
            index = 0;
            farthest = 0;
            startPosition = p.transform.position;
            armed = EditorApplication.timeSinceStartup;
            try
            {
                if(!recording)
                {
                    Application.runInBackground = true;
                    p.neverAutoSwitchControlSchemes = true;
                    virtualKeys = InputSystem.AddDevice<Keyboard>();
                    virtualMouse = InputSystem.AddDevice<Mouse>();
                    p.SwitchCurrentControlScheme(scheme, virtualKeys, virtualMouse);
                }
                Status = recording ? "Focus the Game view within 5 seconds. Switch tabs to stop." : "Playing virtual input...";
                if(operation == "probe") InputSystem.onAfterUpdate += CaptureDemo;
                if(recording) InputSystem.onAfterUpdate += Tick;
                else InputSystem.onBeforeUpdate += Tick;
                EditorApplication.update += Guard;
            }
            catch {Finish("Start failed"); throw;}
        }

        private static bool InGame() => EditorWindow.focusedWindow != null &&
            EditorWindow.focusedWindow.GetType().Name == "GameView" &&
            UnityEditorInternal.InternalEditorUtility.isApplicationActive;

        private static void Guard()
        {
            if(!Busy) return;
            bool sequenceMode = mode == "sequence";
            double timeout = sequenceMode ? SequenceTimeout : 18;
            bool interrupted = !EditorApplication.isPlaying || EditorApplication.isPaused || !player ||
                !player.isActiveAndEnabled || player.currentActionMap != map ||
                player.currentControlScheme != activeScheme || !player.inputIsActive;
            bool timedOut = EditorApplication.timeSinceStartup - armed > timeout;
            if(interrupted || timedOut)
            {
                if(sequenceMode)
                    FinishSequence("CANCELLED", timedOut ? "Timed out" : "Interrupted");
                else Cancel();
                return;
            }
            if(recording && (started ? !InGame() : EditorApplication.timeSinceStartup - armed > 5))
                Finish(started ? "Recorded" : "No Game view focus");
        }
        private static void Capture(List<Sample> samples, float time, KeyControl[] bindings, Mouse mouse)
        {
            samples.Add(new Sample {
                time = time,
                held = bindings.Where(k => k.isPressed).Select(k => k.keyCode).ToArray(),
                look = mouse != null ? mouse.delta.ReadValue() : Vector2.zero
            });
        }

        // The test samples only its own virtual W control. It never touches the learner's take.
        private static void CaptureDemo()
        {
            if(!Busy || !started || InputState.currentUpdateType != InputUpdateType.Dynamic || DemoCount >= 1200) return;
            Capture(demonstration, DemoCount == 0 ? 0 : (float)(Time.realtimeSinceStartupAsDouble - begin),
                new[] {virtualKeys.wKey}, null);
        }
        private static void Tick()
        {
            if(!Busy || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            try
            {
                Guard();
                if(!Busy || (recording && !InGame())) return;
                double now = Time.realtimeSinceStartupAsDouble;
                if(!started)
                {
                    started = true;
                    begin = now;
                    startPosition = player.transform.position;
                    if(recording)
                    {
                        takeBaseline = null;
                        take.Clear();
                        recordedScheme = scheme;
                        recordedMap = map.id;
                    }
                }
                float elapsed = (float)(now - begin);
                motion.Add(elapsed, player.transform.position - startPosition);
                if(recording)
                {
                    if(elapsed >= 10 || Count >= 1200) {Finish("Recorded"); return;}
                    Capture(take, elapsed, keys, sourceMouse);
                    Status = "Recording " + Count + " samples";
                    return;
                }
                farthest = Mathf.Max(farthest, Vector3.Distance(player.transform.position, startPosition));
                if(index == sequence.Length) {Finish("Finished"); return;}
                if(sequence[index].time > elapsed) return;
                // Keep every key edge even if playback runs at a lower frame rate.
                var sample = sequence[index++];
                while(index < sequence.Length && sequence[index].time <= elapsed &&
                      sample.held.SequenceEqual(sequence[index].held))
                    sample.look += sequence[index++].look;
                InputSystem.QueueStateEvent(virtualKeys, new KeyboardState(sample.held));
                InputSystem.QueueDeltaStateEvent(virtualMouse.delta, sample.look);
            }
            catch(Exception e) {Finish("Stopped " + e.GetType().Name);}
        }

        public static void Cancel()
        {
            if(!Busy) return;
            if(mode == "sequence") CancelSequence();
            else Finish("Cancelled");
        }
        private static bool CancelSequence()
        {
            if(!Busy || mode != "sequence") return false;
            FinishSequence("CANCELLED", "Cancelled");
            return true;
        }

        private static bool StartSequence(GameObject target, InputPhase[] phases, bool approved,
            RuntimeMeasurements.Config[] configs)
        {
            if(!approved) throw new InvalidOperationException("Explicit approval required for virtual input.");
            if(Busy || PhysicalInput.Busy) throw new InvalidOperationException("Another input operation is already active.");
            if(!EditorApplication.isPlaying || EditorApplication.isPaused || !target || !target.scene.isLoaded)
                throw new InvalidOperationException("Choose a live player in unpaused Play mode.");
            if(configs != null && configs.Length > 0) RuntimeMeasurements.Validate(configs);
            var settings = InputSystem.settings;
            if(!settings || settings.updateMode != InputSettings.UpdateMode.ProcessEventsInDynamicUpdate)
                throw new InvalidOperationException("Requires dynamic input updates.");
            var p = target.GetComponent<PlayerInput>();
            if(!p || !p.isActiveAndEnabled || !p.inputIsActive || p.currentActionMap == null ||
               string.IsNullOrEmpty(p.currentControlScheme) || PlayerInput.all.Count != 1)
                throw new InvalidOperationException("Requires a single active PlayerInput with a paired control scheme.");
            bool usesGamepad = VirtualInput.UsesGamepad(phases);
            bool usesTouch = VirtualInput.UsesTouch(phases);
            bool legacyDevices = !usesGamepad && !usesTouch;
            var devices = p.devices.ToArray();
            if(legacyDevices)
            {
                var keyboard = devices.OfType<Keyboard>().SingleOrDefault();
                var mouse = devices.OfType<Mouse>().SingleOrDefault();
                if(devices.Length != 2 || keyboard == null || mouse == null)
                    throw new InvalidOperationException("Pair a keyboard and mouse first.");
            }
            else if(devices.Length == 0)
                throw new InvalidOperationException("PlayerInput has no paired devices to restore.");
            var parsed = new Key[phases.Length][];
            for(int i = 0; i < phases.Length; i++)
            {
                var phase = phases[i];
                var names = phase.keys ?? Array.Empty<string>();
                parsed[i] = new Key[names.Length];
                for(int k = 0; k < names.Length; k++)
                {
                    var name = (names[k] ?? "").Trim();
                    if(!IsKey(name))
                        throw new ArgumentException("Unknown key " + name);
                    Enum.TryParse<Key>(name, true, out parsed[i][k]);
                }
            }
            var starts = new Dictionary<GameObject, Vector3>();
            var rotations = new Dictionary<GameObject, Quaternion>();
            var properties = new Dictionary<string, string>();
            foreach(var phase in phases)
            foreach(var list in new[] {phase.assertions, phase.until})
            {
                if(list == null) continue;
                foreach(var step in list)
                {
                    if(step == null) continue;
                    var stepKind = (step.kind ?? "").Trim();
                    if(string.Equals(stepKind, "movement", StringComparison.OrdinalIgnoreCase))
                    {
                        var go = RuntimeChecks.Resolve(step.target);
                        if(!starts.ContainsKey(go)) starts[go] = go.transform.position;
                    }
                    else if(string.Equals(stepKind, "rotation", StringComparison.OrdinalIgnoreCase))
                    {
                        var go = RuntimeChecks.Resolve(step.target);
                        if(!rotations.ContainsKey(go)) rotations[go] = go.transform.rotation;
                    }
                    else if(string.Equals(stepKind, "propertyChange", StringComparison.OrdinalIgnoreCase))
                    {
                        string key = RuntimeChecks.PropertyBaselineKey(step);
                        if(!properties.ContainsKey(key) && RuntimeChecks.TryCaptureProperty(step, out string canonical, out _))
                            properties[key] = canonical;
                    }
                }
            }
            mode = "sequence";
            TutorEvidence.ResetSequence(inputPhases == null ? 0 : inputPhases.Length);
            motion = null;
            Findings = Array.Empty<string>();
            player = p;
            map = p.currentActionMap;
            scheme = p.currentControlScheme;
            activeScheme = scheme;
            original = devices;
            background = Application.runInBackground;
            autoDisabled = p.neverAutoSwitchControlSchemes;
            recording = false;
            Busy = true;
            started = true;
            index = 0;
            farthest = 0;
            startPosition = p.transform.position;
            armed = EditorApplication.timeSinceStartup;
            inputPhases = phases;
            inputKeys = parsed;
            baseline = starts;
            rotationBaseline = rotations;
            propertyBaseline = properties;
            phaseBaseline = null;
            phaseBaselineRotation = null;
            phasePropertyBaseline = null;
            sequenceEvidence = new List<RuntimeChecks.Check>();
            cleanupReport = null;
            measurementResults = null;
            measurementConfigs = configs != null && configs.Length > 0 ? configs : null;
            measurementSession = null;
            phaseIndex = -1;
            frame = -1;
            sequenceNextPhase = 0;
            sequenceNextUntil = 0;
            originalSettings = settings;
            originalSettingsFlags = settings.hideFlags;
            temporarySettings = null;
            keys = null;
            sourceMouse = null;
            sequence = null;
            virtualGamepad = null;
            virtualTouchscreen = null;
            ownedDevices = new List<InputDevice>();
            activeTouches = new Dictionary<int, TouchPoint>();
            baselineKeyboards = InputSystem.devices.OfType<Keyboard>().Count();
            baselineMice = InputSystem.devices.OfType<Mouse>().Count();
            baselineGamepads = InputSystem.devices.OfType<Gamepad>().Count();
            baselineTouchscreens = InputSystem.devices.OfType<Touchscreen>().Count();
            Status = "Starting virtual input.";
            try
            {
                // Clone rather than edit the persistent InputSettings asset.
                // InputManager destroys HideAndDontSave settings when replaced.
                if(originalSettings.hideFlags == HideFlags.HideAndDontSave)
                    originalSettings.hideFlags = HideFlags.DontSave;
                temporarySettings = UnityEngine.Object.Instantiate(originalSettings);
                if(!temporarySettings)
                    throw new InvalidOperationException("Could not clone Input System settings.");
                temporarySettings.hideFlags = HideFlags.HideAndDontSave;
                temporarySettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
                temporarySettings.editorInputBehaviorInPlayMode =
                    InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
                InputSystem.settings = temporarySettings;
                Application.runInBackground = true;
                p.neverAutoSwitchControlSchemes = true;
                if(legacyDevices)
                {
                    virtualKeys = InputSystem.AddDevice<Keyboard>("TutorStudyVirtualKeyboard");
                    virtualMouse = InputSystem.AddDevice<Mouse>("TutorStudyVirtualMouse");
                    ownedDevices.Add(virtualKeys);
                    ownedDevices.Add(virtualMouse);
                    p.SwitchCurrentControlScheme(scheme, virtualKeys, virtualMouse);
                }
                else
                {
                    if(VirtualInput.UsesKeyboardMouse(phases))
                    {
                        virtualKeys = InputSystem.AddDevice<Keyboard>("TutorStudyVirtualKeyboard");
                        virtualMouse = InputSystem.AddDevice<Mouse>("TutorStudyVirtualMouse");
                        ownedDevices.Add(virtualKeys);
                        ownedDevices.Add(virtualMouse);
                    }
                    if(usesGamepad)
                    {
                        virtualGamepad = InputSystem.AddDevice<Gamepad>("TutorStudyVirtualGamepad");
                        ownedDevices.Add(virtualGamepad);
                    }
                    if(usesTouch)
                    {
                        virtualTouchscreen = InputSystem.AddDevice<Touchscreen>("TutorStudyVirtualTouchscreen");
                        ownedDevices.Add(virtualTouchscreen);
                    }
                    var requestedDevices = ownedDevices.ToArray();
                    if(p.actions == null || p.actions.controlSchemes.Count == 0)
                        throw new InvalidOperationException("No control schemes are defined for the PlayerInput actions; cannot match requested virtual devices (" +
                            RequestedDeviceNames(phases) + ").");
                    if(!InputControlScheme.FindControlSchemeForDevices(requestedDevices, p.actions.controlSchemes,
                        out var match, out var matchResult))
                        throw new InvalidOperationException("No control scheme matches requested virtual devices (" +
                            RequestedDeviceNames(phases) + ").");
                    bool covered = true;
                    try
                    {
                        foreach(var device in requestedDevices)
                        {
                            bool found = false;
                            foreach(var matched in matchResult.devices)
                                if(ReferenceEquals(matched, device)) { found = true; break; }
                            if(!found) { covered = false; break; }
                        }
                    }
                    finally { matchResult.Dispose(); }
                    if(!covered)
                        throw new InvalidOperationException("Requested virtual devices (" + RequestedDeviceNames(phases) +
                            ") are not all covered by one control scheme; use separate device sequences.");
                    activeScheme = match.name;
                    p.SwitchCurrentControlScheme(match.name, requestedDevices);
                }
                if(measurementConfigs != null)
                {
                    measurementSession = new RuntimeMeasurements.Session();
                    float requested = 0f; foreach(var item in inputPhases) requested += item.duration; measurementSession.Start(measurementConfigs, target, CurrentClock(), requested);
                }
                InputSystem.onBeforeUpdate += SequenceTick;
                EditorApplication.update += Guard;
                return true;
            }
            catch(Exception e)
            {
                FinishSequence("ERROR", "Start failed: " + e.Message);
                throw;
            }
        }
        private static GameObject[] PhaseObjects(InputPhase phase)
        {
            var set = new HashSet<GameObject>();
            if(player != null) set.Add(player.gameObject);
            void Add(InputPhase item)
            {
                if(item == null) return;
                var steps = new List<RuntimeChecks.Step>();
                if(item.assertions != null) steps.AddRange(item.assertions);
                if(item.until != null) steps.AddRange(item.until);
                foreach(var step in steps)
                {
                    if(step == null || string.IsNullOrWhiteSpace(step.target)) continue;
                    try { set.Add(RuntimeChecks.Resolve(step.target)); }
                    catch { }
                }
            }
            Add(phase);
            if(phase != null && phase.until != null && phase.until.Length > 0)
            {
                var probe = new InputPhase { assertions = phase.until };
                Add(probe);
            }
            return set.Where(g => g != null).Take(12).ToArray();
        }
        private static Dictionary<GameObject, Vector3> CapturePhasePositions(InputPhase phase)
        {
            var map = new Dictionary<GameObject, Vector3>();
            foreach(var list in new[] {phase.assertions, phase.until})
            {
                if(list == null) continue;
                foreach(var step in list)
                {
                    if(step == null || !string.Equals((step.kind ?? "").Trim(), "movement",
                       StringComparison.OrdinalIgnoreCase)) continue;
                    var go = RuntimeChecks.Resolve(step.target);
                    if(!map.ContainsKey(go)) map[go] = go.transform.position;
                }
            }
            return map;
        }
        private static Dictionary<GameObject, Quaternion> CapturePhaseRotations(InputPhase phase)
        {
            var map = new Dictionary<GameObject, Quaternion>();
            foreach(var list in new[] {phase.assertions, phase.until})
            {
                if(list == null) continue;
                foreach(var step in list)
                {
                    if(step == null || !string.Equals((step.kind ?? "").Trim(), "rotation",
                       StringComparison.OrdinalIgnoreCase)) continue;
                    var go = RuntimeChecks.Resolve(step.target);
                    if(!map.ContainsKey(go)) map[go] = go.transform.rotation;
                }
            }
            return map;
        }
        private static Dictionary<string, string> CapturePhaseProperties(InputPhase phase)
        {
            var map = new Dictionary<string, string>();
            foreach(var list in new[] {phase.assertions, phase.until})
            {
                if(list == null) continue;
                foreach(var step in list)
                {
                    if(step == null || !string.Equals((step.kind ?? "").Trim(), "propertyChange",
                       StringComparison.OrdinalIgnoreCase)) continue;
                    string key = RuntimeChecks.PropertyBaselineKey(step);
                    if(!map.ContainsKey(key) && RuntimeChecks.TryCaptureProperty(step, out string canonical, out _))
                        map[key] = canonical;
                }
            }
            return map;
        }
        private static RuntimeMeasurements.Clock CurrentClock() => new RuntimeMeasurements.Clock {
            scaled = Time.time, unscaled = Time.unscaledTime, fixedTime = Time.fixedTime,
            real = Time.realtimeSinceStartup, frame = Time.frameCount
        };
        private static string PropertyBaselineFor(RuntimeChecks.Step step, Dictionary<string, string> map)
        {
            if(step == null || map == null) return null;
            try
            {
                string key = RuntimeChecks.PropertyBaselineKey(step);
                return map.TryGetValue(key, out string canonical) ? canonical : null;
            }
            catch { return null; }
        }
        private static RuntimeChecks.Check[] EvaluateSequence(RuntimeChecks.Step[] steps) =>
            RuntimeChecks.Evaluate(steps, new RuntimeChecks.Context {
                Measurements = measurementSession != null ? measurementSession.Results : Array.Empty<RuntimeMeasurements.Result>(),
                Position = go => phaseBaseline != null && phaseBaseline.TryGetValue(go, out var position)
                    ? position : (Vector3?)null,
                Rotation = go => phaseBaselineRotation != null && phaseBaselineRotation.TryGetValue(go, out var rotation)
                    ? rotation : (Quaternion?)null,
                SequencePosition = go => baseline != null && baseline.TryGetValue(go, out var sequencePosition)
                    ? sequencePosition : (Vector3?)null,
                SequenceRotation = go => rotationBaseline != null && rotationBaseline.TryGetValue(go, out var sequenceRotation)
                    ? sequenceRotation : (Quaternion?)null,
                PropertyBaseline = step => PropertyBaselineFor(step, phasePropertyBaseline),
                SequencePropertyBaseline = step => PropertyBaselineFor(step, propertyBaseline)
            });
        private static MouseState MouseStateFor(InputPhase phase)
        {
            var state = new MouseState
            {
                delta = new Vector2(phase.dx, phase.dy),
                scroll = new Vector2(0, phase.scroll)
            };
            if(phase.buttons != null)
                foreach(var raw in phase.buttons)
                {
                    var name = (raw ?? "").Trim().ToLowerInvariant();
                    MouseButton button;
                    switch(name)
                    {
                        case "left": button = MouseButton.Left; break;
                        case "right": button = MouseButton.Right; break;
                        case "middle": button = MouseButton.Middle; break;
                        default: throw new ArgumentException("Unknown mouse button " + raw);
                    }
                    state = state.WithButton(button, true);
                }
            return state;
        }
        private static string RequestedDeviceNames(InputPhase[] phases)
        {
            var names = new List<string>();
            if(VirtualInput.UsesKeyboardMouse(phases))
            {
                names.Add("keyboard");
                names.Add("mouse");
            }
            if(VirtualInput.UsesGamepad(phases)) names.Add("gamepad");
            if(VirtualInput.UsesTouch(phases)) names.Add("touchscreen");
            return names.Count == 0 ? "none" : string.Join("+", names);
        }

        private static GamepadState GamepadStateFor(InputPhase phase)
        {
            var state = new GamepadState {
                leftStick = new Vector2(phase.leftStickX, phase.leftStickY),
                rightStick = new Vector2(phase.rightStickX, phase.rightStickY),
                leftTrigger = phase.leftTrigger,
                rightTrigger = phase.rightTrigger
            };
            if(phase.gamepadButtons != null)
            {
                foreach(var raw in phase.gamepadButtons)
                {
                    var name = (raw ?? "").Trim().ToLowerInvariant();
                    GamepadButton button;
                    switch(name)
                    {
                        case "dpadup": button = GamepadButton.DpadUp; break;
                        case "dpaddown": button = GamepadButton.DpadDown; break;
                        case "dpadleft": button = GamepadButton.DpadLeft; break;
                        case "dpadright": button = GamepadButton.DpadRight; break;
                        case "north": button = GamepadButton.North; break;
                        case "east": button = GamepadButton.East; break;
                        case "south": button = GamepadButton.South; break;
                        case "west": button = GamepadButton.West; break;
                        case "leftstick": button = GamepadButton.LeftStick; break;
                        case "rightstick": button = GamepadButton.RightStick; break;
                        case "leftshoulder": button = GamepadButton.LeftShoulder; break;
                        case "rightshoulder": button = GamepadButton.RightShoulder; break;
                        case "start": button = GamepadButton.Start; break;
                        case "select": button = GamepadButton.Select; break;
                        default: throw new ArgumentException("Unknown gamepad button " + raw);
                    }
                    state = state.WithButton(button, true);
                }
            }
            return state;
        }

        private static Vector2 TouchPixels(float x, float y) =>
            new Vector2(x * Mathf.Max(1, Screen.width), y * Mathf.Max(1, Screen.height));

        private static void ApplyTouchPhase(InputPhase phase)
        {
            var current = new Dictionary<int, TouchPoint>();
            if(phase.touches != null)
                foreach(var touch in phase.touches)
                    if(touch != null) current[touch.id] = new TouchPoint {id = touch.id, x = touch.x, y = touch.y};
            if(activeTouches == null) activeTouches = new Dictionary<int, TouchPoint>();
            foreach(var previous in activeTouches)
            {
                if(current.ContainsKey(previous.Key)) continue;
                InputSystem.QueueStateEvent(virtualTouchscreen, new TouchState {
                    touchId = previous.Key, phase = TouchPhase.Ended,
                    position = TouchPixels(previous.Value.x, previous.Value.y)
                });
            }
            foreach(var pair in current)
            {
                activeTouches.TryGetValue(pair.Key, out var previous);
                bool existing = previous != null;
                bool moved = existing && (Mathf.Abs(previous.x - pair.Value.x) > .0001f ||
                    Mathf.Abs(previous.y - pair.Value.y) > .0001f);
                InputSystem.QueueStateEvent(virtualTouchscreen, new TouchState {
                    touchId = pair.Key,
                    phase = !existing ? TouchPhase.Began : moved ? TouchPhase.Moved : TouchPhase.Stationary,
                    position = TouchPixels(pair.Value.x, pair.Value.y)
                });
            }
            activeTouches = current;
        }

        private static void ApplySequencePhase()
        {
            var phase = inputPhases[phaseIndex];
            var clock = CurrentClock();
            string phaseLabel = string.IsNullOrWhiteSpace(phase.label) ? "phase " + (phaseIndex + 1) : phase.label.Trim();
            phaseBaseline = CapturePhasePositions(phase);
            phaseBaselineRotation = CapturePhaseRotations(phase);
            phasePropertyBaseline = CapturePhaseProperties(phase);
            if(measurementSession != null) measurementSession.BeginPhase(phaseIndex + 1, phaseLabel, clock, phase.duration);
            TutorEvidence.BeginPhase(phaseIndex + 1, phaseLabel, clock, PhaseObjects(phase), VirtualInput.DescribePhase(phase));
            frame = Time.frameCount;
            sequenceNextPhase = EditorApplication.timeSinceStartup + phase.duration;
            sequenceNextUntil = 0;
            if(virtualKeys != null) InputSystem.QueueStateEvent(virtualKeys, new KeyboardState(inputKeys[phaseIndex]));
            if(virtualMouse != null) InputSystem.QueueStateEvent(virtualMouse, MouseStateFor(phase));
            if(virtualGamepad != null) InputSystem.QueueStateEvent(virtualGamepad, GamepadStateFor(phase));
            if(virtualTouchscreen != null) ApplyTouchPhase(phase);
            Status = "Running virtual input phase " + (phaseIndex + 1) + "/" + inputPhases.Length + " " + phaseLabel;
        }
        private static void SequenceTick()
        {
            if(!Busy || mode != "sequence" || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            try
            {
                Guard();
                if(!Busy || mode != "sequence") return;
                if(measurementSession != null && measurementSession.Active)
                    measurementSession.Sample(CurrentClock());
                if(EditorApplication.timeSinceStartup - armed > SequenceTimeout)
                {
                    FinishSequence("CANCELLED", "Timed out");
                    return;
                }
                if(phaseIndex < 0)
                {
                    phaseIndex = 0;
                    ApplySequencePhase();
                    return;
                }
                if(Time.frameCount <= frame + 1) return;
                var now = EditorApplication.timeSinceStartup;
                var phase = inputPhases[phaseIndex];
                if(phase.until != null && phase.until.Length > 0)
                {
                    if(now < sequenceNextUntil) return;
                    sequenceNextUntil = now + .08;
                    var until = EvaluateSequence(phase.until);
                    if(!until.All(x => x.passed))
                    {
                        if(now < sequenceNextPhase) return;
                        if(measurementSession != null) measurementSession.EndPhase(phaseIndex + 1, CurrentClock());
                        TutorEvidence.EndPhase(phaseIndex + 1, CurrentClock());
                        sequenceEvidence.AddRange(until);
                        FinishSequence("FAIL", "Condition timed out");
                        return;
                    }
                    sequenceEvidence.AddRange(until);
                }
                else if(now < sequenceNextPhase) return;
                if(measurementSession != null) measurementSession.EndPhase(phaseIndex + 1, CurrentClock());
                TutorEvidence.EndPhase(phaseIndex + 1, CurrentClock());
                if(phase.assertions != null && phase.assertions.Length > 0) sequenceEvidence.AddRange(EvaluateSequence(phase.assertions));
                if(++phaseIndex >= inputPhases.Length)
                {
                    FinishSequence(sequenceEvidence.All(x => x.passed) ? "OK" : "FAIL", "Sequence complete");
                    return;
                }
                ApplySequencePhase();
            }
            catch(Exception e) {FinishSequence("ERROR", "Stopped " + e.GetType().Name + ": " + e.Message);}
        }
        private static void FinishSequence(string status, string detail)
        {
            if(!Busy || mode != "sequence") return;
            Busy = false;
            TutorEvidence.CloseSequence();
            InputSystem.onBeforeUpdate -= SequenceTick;
            EditorApplication.update -= Guard;
            var checks = sequenceEvidence != null ? sequenceEvidence.ToArray() : NoChecks;
            if(measurementSession != null)
            {
                try
                {
                    measurementSession.Finish(CurrentClock());
                    measurementResults = measurementSession.Results;
                }
                catch(Exception e)
                {
                    measurementResults = new[] {new RuntimeMeasurements.Result {
                        valid = false, error = e.GetType().Name + ": " + e.Message,
                        detail = "Measurement finish failed: " + e.Message}};
                    status = "ERROR";
                    detail += "; measurement: " + e.GetType().Name;
                }
                measurementSession = null;
            }
            var cleanupItems = new List<CleanupItem>();
            void AddItem(string name, bool restored, string note)
            {
                cleanupItems.Add(new CleanupItem {
                    name = name, restored = restored, status = restored ? "restored" : "failed",
                    detail = note ?? ""
                });
                if(!restored)
                {
                    status = "ERROR";
                    if(!string.IsNullOrEmpty(detail)) detail += "; ";
                    detail += "cleanup: " + name;
                }
            }
            void Attempt(string name, Action action, Func<bool> verify, Func<string> success, Func<string> failure)
            {
                try
                {
                    action?.Invoke();
                    bool ok = verify != null && verify();
                    string note;
                    if(ok) note = success != null ? success() : "Restored.";
                    else
                    {
                        try {note = failure != null ? failure() : "Restoration failed.";}
                        catch(Exception e) {note = "Restoration failed: " + e.GetType().Name;}
                    }
                    AddItem(name, ok, note);
                }
                catch(Exception e)
                {
                    AddItem(name, false, e.GetType().Name + ": " + e.Message);
                }
            }
            var cleanupPlayer = player;
            var cleanupOriginal = original;
            var cleanupScheme = scheme;
            var cleanupBackground = background;
            var cleanupAutoDisabled = autoDisabled;
            var cleanupOriginalSettings = originalSettings;
            var cleanupFlags = originalSettingsFlags;
            var cleanupTemp = temporarySettings;
            var cleanupKeys = virtualKeys;
            var cleanupMouse = virtualMouse;
            var cleanupGamepad = virtualGamepad;
            var cleanupTouch = virtualTouchscreen;
            var cleanupOwned = ownedDevices != null ? ownedDevices.ToArray() : Array.Empty<InputDevice>();
            var cleanupTouches = activeTouches != null ? activeTouches.Values.ToArray() : Array.Empty<TouchPoint>();
            Attempt("devices", null,
                () => cleanupOriginal != null && cleanupOriginal.Length > 0 && cleanupOriginal.All(d => d != null && d.added),
                () => "Original paired devices are present.",
                () => "Original input devices are unavailable.");
            Attempt("controlScheme", () =>
            {
                if(cleanupOriginal == null || !cleanupOriginal.All(d => d != null && d.added)) return;
                if(cleanupPlayer && cleanupPlayer.isActiveAndEnabled)
                    cleanupPlayer.SwitchCurrentControlScheme(cleanupScheme, cleanupOriginal);
            },
                () => cleanupPlayer != null && cleanupOriginal != null &&
                    cleanupOriginal.All(d => d != null && d.added) &&
                    string.Equals(cleanupPlayer.currentControlScheme, cleanupScheme, StringComparison.Ordinal) &&
                    cleanupPlayer.devices.ToArray().SequenceEqual(cleanupOriginal),
                () => "Original control scheme and paired devices restored.",
                () => cleanupPlayer == null ? "Player unavailable to restore control scheme." :
                    "Original devices unavailable or control scheme not restored.");
            Attempt("virtualDevices", () =>
            {
                foreach(var device in cleanupOwned)
                {
                    if(device == null || !device.added) continue;
                    if(device is Keyboard keyboard) InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                    else if(device is Mouse mouse) InputSystem.QueueStateEvent(mouse, new MouseState());
                    else if(device is Gamepad gamepad) InputSystem.QueueStateEvent(gamepad, new GamepadState());
                    else if(device is Touchscreen touch)
                        foreach(var point in cleanupTouches)
                            if(point != null)
                                InputSystem.QueueStateEvent(touch, new TouchState {
                                    touchId = point.id, phase = TouchPhase.Ended,
                                    position = TouchPixels(point.x, point.y)
                                });
                    InputSystem.RemoveDevice(device);
                }
            },
                () => cleanupOwned.All(d => d == null || (!d.added && !InputSystem.devices.Contains(d))) &&
                    (cleanupKeys == null || !cleanupKeys.added) && (cleanupMouse == null || !cleanupMouse.added) &&
                    (cleanupGamepad == null || !cleanupGamepad.added) && (cleanupTouch == null || !cleanupTouch.added),
                () => "Owned virtual input devices removed.",
                () => "Owned virtual input devices still present.");
            Attempt("heldInput", null,
                () => cleanupOwned.All(d => d == null || (!d.added && !InputSystem.devices.Contains(d))),
                () => "Held virtual keys, mouse buttons, gamepad controls and touches released; no temporary input devices remain.",
                () => "Held virtual input state or temporary devices remained.");
            Attempt("inputSettings", () =>
            {
                try {if(cleanupTemp != null) InputSystem.settings = cleanupOriginalSettings;}
                finally
                {
                    if(cleanupOriginalSettings != null) cleanupOriginalSettings.hideFlags = cleanupFlags;
                    if(cleanupTemp != null)
                    {
                        UnityEngine.Object.DestroyImmediate(cleanupTemp);
                        cleanupTemp = null;
                    }
                }
            },
                () => cleanupOriginalSettings != null && ReferenceEquals(InputSystem.settings, cleanupOriginalSettings),
                () => "Original Input System settings restored.",
                () => "Input System settings reference was not restored.");
            Attempt("inputSettingsHideFlags", null,
                () => cleanupOriginalSettings != null && cleanupOriginalSettings.hideFlags == cleanupFlags && cleanupTemp == null,
                () => "Original Input System hide flags restored and temporary settings destroyed.",
                () => "Input System hide flags not restored or temporary settings remained.");
            Attempt("backgroundBehavior", () => {Application.runInBackground = cleanupBackground;},
                () => Application.runInBackground == cleanupBackground,
                () => "Original background behavior restored.",
                () => "Background behavior not restored.");
            Attempt("autoSwitch", () => {if(cleanupPlayer) cleanupPlayer.neverAutoSwitchControlSchemes = cleanupAutoDisabled;},
                () => cleanupPlayer != null && cleanupPlayer.neverAutoSwitchControlSchemes == cleanupAutoDisabled,
                () => "Original PlayerInput auto-switch setting restored.",
                () => cleanupPlayer == null ? "Player unavailable to restore auto-switch setting." : "Auto-switch setting not restored.");
            bool independentOk = false;
            try
            {
                bool ownedAbsent = cleanupOwned.All(d => d == null || (!d.added && !InputSystem.devices.Contains(d)));
                bool countsRestored = InputSystem.devices.OfType<Keyboard>().Count() == baselineKeyboards &&
                    InputSystem.devices.OfType<Mouse>().Count() == baselineMice &&
                    InputSystem.devices.OfType<Gamepad>().Count() == baselineGamepads &&
                    InputSystem.devices.OfType<Touchscreen>().Count() == baselineTouchscreens;
                bool virtualAbsent = ownedAbsent && countsRestored;
                bool settingsRestored = cleanupOriginalSettings != null &&
                    ReferenceEquals(InputSystem.settings, cleanupOriginalSettings) &&
                    cleanupOriginalSettings.hideFlags == cleanupFlags && cleanupTemp == null;
                bool backgroundRestored = Application.runInBackground == cleanupBackground;
                bool playerRestored = cleanupPlayer == null ||
                    (cleanupPlayer.neverAutoSwitchControlSchemes == cleanupAutoDisabled &&
                     (cleanupOriginal == null || cleanupPlayer.devices.ToArray().SequenceEqual(cleanupOriginal)));
                independentOk = virtualAbsent && settingsRestored && backgroundRestored && playerRestored;
                AddItem("independentRestoration", independentOk,
                    "Independent live-state verification: virtualDevicesAbsent=" + virtualAbsent +
                    ";deviceCountsRestored=" + countsRestored +
                    ";settingsRestored=" + settingsRestored + ";backgroundRestored=" + backgroundRestored +
                    ";playerRestored=" + playerRestored);
            }
            catch(Exception e)
            {
                AddItem("independentRestoration", false, "Independent verification failed: " + e.GetType().Name + ": " + e.Message);
            }
            cleanupReport = new CleanupReport {
                overall = cleanupItems.All(i => i.restored) ? "full" :
                    cleanupItems.Any(i => i.restored) ? "partial" : "failed",
                items = cleanupItems.ToArray()
            };
            Status = status + (string.IsNullOrEmpty(detail) ? "" : " - " + detail) + " - " +
                checks.Count(c => c.passed) + "/" + checks.Length + " checks";
            Findings = checks.Where(c => !c.passed).Select(c => c.label + ": " + c.detail).ToArray();
            player = null;
            original = null;
            virtualKeys = null;
            virtualMouse = null;
            virtualGamepad = null;
            virtualTouchscreen = null;
            ownedDevices = null;
            activeTouches = null;
            baselineKeyboards = baselineMice = baselineGamepads = baselineTouchscreens = 0;
            activeScheme = null;
            originalSettings = null;
            temporarySettings = null;
            originalSettingsFlags = HideFlags.None;
            keys = null;
            sourceMouse = null;
            map = null;
            sequence = null;
            inputPhases = null;
            inputKeys = null;
            baseline = null;
            rotationBaseline = null;
            propertyBaseline = null;
            phaseBaseline = null;
            phaseBaselineRotation = null;
            phasePropertyBaseline = null;
            phaseIndex = -1;
            mode = null;
            measurementSession = null;
            measurementConfigs = null;
            TutorEvidence.CommitSequence();
            VirtualInput.NotifyFinished(status, detail, checks);
        }

        private static void Finish(string message)
        {
            Busy = false;
            InputSystem.onAfterUpdate -= CaptureDemo;
            InputSystem.onBeforeUpdate -= Tick;
            InputSystem.onAfterUpdate -= Tick;
            EditorApplication.update -= Guard;
            Status = message + (recording ? " - " + Count + " samples" :
                $" - peak displacement {farthest:F2} m");
            if(!recording)
            {
                try
                {
                    if(player && player.isActiveAndEnabled && original != null && original.All(d => d.added))
                        player.SwitchCurrentControlScheme(scheme, original);
                    else Status += " - player or device unavailable";
                }
                catch(Exception e) {Status += " - restore failed " + e.GetType().Name;}
                finally
                {
                    Application.runInBackground = background;
                    if(player) player.neverAutoSwitchControlSchemes = autoDisabled;
                    try {if(virtualKeys?.added == true) InputSystem.RemoveDevice(virtualKeys);}
                    finally {if(virtualMouse?.added == true) InputSystem.RemoveDevice(virtualMouse);}
                }
            }
            if(message == "Finished" && mode == "probe")
            {
                demoBaseline = motion;
                Findings = new[] {motion.Peak < .05f ?
                    "FAIL - W produced less than 0.05 m. Inspect the active motor and collisions." :
                    "Reference captured. Replay to compare relative movement."};
            }
            else if(message == "Recorded" && Count >= 2)
            {
                takeBaseline = motion;
                Findings = new[] {"Reference captured. Replay from the same spawn and facing."};
            }
            else if(message == "Finished" && (mode == "repeat" || mode == "replay"))
            {
                var reference = mode == "repeat" ? demoBaseline : takeBaseline;
                Findings = reference.Check(motion, Tolerance, mode == "repeat");
            }
            motion = null;
            player = null;
            original = null;
            virtualKeys = null;
            virtualMouse = null;
            keys = null;
            sourceMouse = null;
            map = null;
            sequence = null;
            mode = null;
            activeScheme = null;
        }
    }

    public sealed class TakesWindow : EditorWindow
    {
        private string warning;
        [MenuItem("Tools/Unity Tutor/Gameplay Takes")]
        private static void Open() => GetWindow<TakesWindow>("Gameplay Takes");
        private void OnInspectorUpdate() => Repaint();
        private void OnDisable() => GameplayTakes.Cancel();
        private void Run(string operation)
        {
            try {GameplayTakes.Start(Selection.activeGameObject, operation); warning = null;}
            catch(Exception e) {warning = e.Message;}
        }
        private void OnGUI()
        {
            GUILayout.Label("Select one active PlayerInput in Play mode.", EditorStyles.wordWrappedLabel);
            EditorGUILayout.HelpBox("Use a practice scene. Gameplay can run normal save logic. Recording samples only keys bound to Move, Jump, Sprint, Crouch, Interact and Look, plus bound mouse delta, while Game has focus. Takes stay in memory.", MessageType.Info);
            using(new EditorGUI.DisabledScope(GameplayTakes.Busy || !EditorApplication.isPlaying))
            {
                GameplayTakes.Tolerance = EditorGUILayout.Slider("Path tolerance (m)", GameplayTakes.Tolerance, .01f, 1);
                if(GUILayout.Button("Record up to 10 seconds")) Run("record");
                using(new EditorGUI.DisabledScope(GameplayTakes.Count < 2))
                    if(GUILayout.Button("Replay last take")) Run("replay");
                if(GUILayout.Button("Test forward movement (W)")) Run("probe");
                using(new EditorGUI.DisabledScope(GameplayTakes.DemoCount < 2))
                    if(GUILayout.Button("Replay virtual movement test")) Run("repeat");
            }
            if(GameplayTakes.Busy && GUILayout.Button("Stop")) GameplayTakes.Cancel();
            GUILayout.Label(GameplayTakes.Status, EditorStyles.wordWrappedLabel);
            foreach(var row in GameplayTakes.Findings) GUILayout.Label(row, EditorStyles.wordWrappedLabel);
            if(warning != null) EditorGUILayout.HelpBox(warning, MessageType.Warning);
        }
    }
}
#endif
