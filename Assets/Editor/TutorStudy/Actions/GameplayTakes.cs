#if TUTOR_INPUT
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;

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
        private static KeyControl[] keys;
        private static Mouse sourceMouse;
        private static InputActionMap map;
        private static string scheme, recordedScheme;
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
        private static Dictionary<GameObject, Vector3> baseline;
        private static List<RuntimeChecks.Check> sequenceEvidence;
        private static double sequenceNextPhase, sequenceNextUntil;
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
            VirtualInput.Register((target, phases, approved) => StartSequence(target, phases, approved),
                () => Busy, () => Status, () => sequenceEvidence?.ToArray() ?? NoChecks, () => CancelSequence(), IsKey);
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
                player.currentControlScheme != scheme || !player.inputIsActive;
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

        private static bool StartSequence(GameObject target, InputPhase[] phases, bool approved)
        {
            if(!approved) throw new InvalidOperationException("Explicit approval required for virtual input.");
            if(Busy) throw new InvalidOperationException("Another input operation is already active.");
            if(!EditorApplication.isPlaying || EditorApplication.isPaused || !target || !target.scene.isLoaded)
                throw new InvalidOperationException("Choose a live player in unpaused Play mode.");
            var settings = InputSystem.settings;
            if(!settings || settings.updateMode != InputSettings.UpdateMode.ProcessEventsInDynamicUpdate)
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
            foreach(var phase in phases)
            foreach(var list in new[] {phase.assertions, phase.until})
            {
                if(list == null) continue;
                foreach(var step in list)
                {
                    if(step == null || !string.Equals(step.kind?.Trim(), "movement",
                       StringComparison.OrdinalIgnoreCase)) continue;
                    var go = RuntimeChecks.Resolve(step.target);
                    if(!starts.ContainsKey(go)) starts[go] = go.transform.position;
                }
            }
            mode = "sequence";
            motion = null;
            Findings = Array.Empty<string>();
            player = p;
            map = p.currentActionMap;
            scheme = p.currentControlScheme;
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
            sequenceEvidence = new List<RuntimeChecks.Check>();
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
                virtualKeys = InputSystem.AddDevice<Keyboard>();
                virtualMouse = InputSystem.AddDevice<Mouse>();
                p.SwitchCurrentControlScheme(scheme, virtualKeys, virtualMouse);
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
        private static RuntimeChecks.Check[] EvaluateSequence(RuntimeChecks.Step[] steps) =>
            RuntimeChecks.Evaluate(steps,
                go => baseline != null && baseline.TryGetValue(go, out var position) ? position : (Vector3?)null);
        private static void ApplySequencePhase()
        {
            var phase = inputPhases[phaseIndex];
            frame = Time.frameCount;
            sequenceNextPhase = EditorApplication.timeSinceStartup + phase.duration;
            sequenceNextUntil = 0;
            InputSystem.QueueStateEvent(virtualKeys, new KeyboardState(inputKeys[phaseIndex]));
            InputSystem.QueueDeltaStateEvent(virtualMouse.delta, new Vector2(phase.dx, phase.dy));
            Status = "Running virtual input phase " + (phaseIndex + 1) + "/" + inputPhases.Length;
        }
        private static void SequenceTick()
        {
            if(!Busy || mode != "sequence" || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            try
            {
                Guard();
                if(!Busy || mode != "sequence") return;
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
                        sequenceEvidence.AddRange(until);
                        FinishSequence("FAIL", "Condition timed out");
                        return;
                    }
                    sequenceEvidence.AddRange(until);
                }
                else if(now < sequenceNextPhase) return;
                if(phase.assertions != null && phase.assertions.Length > 0)
                    sequenceEvidence.AddRange(EvaluateSequence(phase.assertions));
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
            InputSystem.onBeforeUpdate -= SequenceTick;
            EditorApplication.update -= Guard;
            var checks = sequenceEvidence != null ? sequenceEvidence.ToArray() : NoChecks;
            void Cleanup(Action action)
            {
                try {action();}
                catch(Exception e)
                {
                    status = "ERROR";
                    detail += " cleanup: " + e.GetType().Name;
                }
            }
            Cleanup(() => {
                if(original == null) return;
                if(!original.All(d => d != null && d.added))
                {
                    detail += "; original input devices unavailable";
                    return;
                }
                if(player && player.isActiveAndEnabled) player.SwitchCurrentControlScheme(scheme, original);
                else detail += "; player unavailable to restore control scheme";
            });
            Cleanup(() => {if(virtualKeys != null && virtualKeys.added) InputSystem.RemoveDevice(virtualKeys);});
            Cleanup(() => {if(virtualMouse != null && virtualMouse.added) InputSystem.RemoveDevice(virtualMouse);});
            Cleanup(() =>
            {
                try {if(temporarySettings != null) InputSystem.settings = originalSettings;}
                finally
                {
                    if(originalSettings != null) originalSettings.hideFlags = originalSettingsFlags;
                    if(temporarySettings != null)
                    {
                        var temporary = temporarySettings;
                        temporarySettings = null;
                        UnityEngine.Object.DestroyImmediate(temporary);
                    }
                }
            });
            Cleanup(() => {Application.runInBackground = background;});
            Cleanup(() => {if(player) player.neverAutoSwitchControlSchemes = autoDisabled;});
            Status = status + (string.IsNullOrEmpty(detail) ? "" : " - " + detail) + " - " +
                checks.Count(c => c.passed) + "/" + checks.Length + " checks";
            Findings = checks.Where(c => !c.passed).Select(c => c.label + ": " + c.detail).ToArray();
            player = null;
            original = null;
            virtualKeys = null;
            virtualMouse = null;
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
            phaseIndex = -1;
            mode = null;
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
