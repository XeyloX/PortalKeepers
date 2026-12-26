#if TUTOR_INPUT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.LowLevel;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

namespace TutorStudy
{
    // Explicitly authorized, bounded observation of live Input System devices.
    // It only attaches an Editor update while a session is active, stops on
    // focus loss and never enables background capture or creates devices.
    [InitializeOnLoad]
    public static class PhysicalInputObserver
    {
        private const string VirtualPrefix = "TutorStudyVirtual";
        private const double SampleInterval = .2;
        private static bool busy, tickHooked, inputHooked;
        private static double startedAt, lastSampleAt;
        private static float durationSeconds;
        private static PhysicalInputReport activeReport, lastReport;
        private static CleanupReport cleanupReport;
        private static Func<bool> focusOverride;
        private static readonly List<string> samples = new List<string>();
        private static readonly List<string> devices = new List<string>();
        private static readonly List<InputDevice> observedDevices = new List<InputDevice>();

        static PhysicalInputObserver()
        {
            PhysicalInput.Register(Start, () => busy, () => Status, () => lastReport, Cancel, () => cleanupReport);
            AssemblyReloadEvents.beforeAssemblyReload += Cancel;
            EditorApplication.playModeStateChanged += state =>
            {
                if(state == PlayModeStateChange.ExitingPlayMode) Cancel();
            };
        }

        private static string Status => busy ? "Observing physical input..." :
            lastReport != null ? "Idle - " + lastReport.status : "Idle";

        private static bool Focused() => focusOverride != null ? focusOverride() : InFocusedGameView();

        private static bool InFocusedGameView() =>
            EditorApplication.isPlaying && !EditorApplication.isPaused &&
            EditorWindow.focusedWindow != null && EditorWindow.focusedWindow.GetType().Name == "GameView" &&
            UnityEditorInternal.InternalEditorUtility.isApplicationActive;

        private static bool Start(GameObject target, float seconds, bool approved)
        {
            if(!approved) throw new InvalidOperationException("Explicit approval required for physical input observation.");
            if(busy || VirtualInput.Busy) throw new InvalidOperationException("Another input operation is already active.");
            if(!EditorApplication.isPlaying || EditorApplication.isPaused)
                throw new InvalidOperationException("Physical input observation requires unpaused Play mode.");
            PhysicalInput.Validate(seconds);
            if(!Focused())
                throw new InvalidOperationException("Physical input observation requires the focused Game view; background capture is disabled.");
            try
            {
                busy = true;
                durationSeconds = seconds;
                startedAt = Time.realtimeSinceStartupAsDouble;
                lastSampleAt = double.NegativeInfinity;
                samples.Clear();
                devices.Clear();
                observedDevices.Clear();
                activeReport = new PhysicalInputReport {
                    version = LocalBridge.Version,
                    status = "observing",
                    detail = "Observing live Input System devices only while the Game view stays focused.",
                    startedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                    requestedDurationSeconds = seconds,
                    approved = true,
                    focusedOnly = true,
                    backgroundCapture = false,
                    activeOnlyWhileFocused = true,
                    hardwareIdentityVerified = false,
                    virtualDevicesExcluded = true,
                    bounded = true,
                    progressMutation = false,
                    maxSamples = PhysicalInput.MaxSamples,
                    maxDevices = PhysicalInput.MaxDevices
                };
                RefreshDevices();
                tickHooked = true;
                EditorApplication.update += Tick;
                inputHooked = true;
                InputSystem.onAfterUpdate += SampleTick;
                return true;
            }
            catch
            {
                ResetActive();
                throw;
            }
        }

        private static void ResetActive()
        {
            busy = false;
            if(tickHooked)
            {
                EditorApplication.update -= Tick;
                tickHooked = false;
            }
            if(inputHooked)
            {
                InputSystem.onAfterUpdate -= SampleTick;
                inputHooked = false;
            }
            samples.Clear();
            devices.Clear();
            observedDevices.Clear();
            activeReport = null;
            durationSeconds = 0f;
            startedAt = 0;
            lastSampleAt = double.NegativeInfinity;
        }

        private static bool IsEligible(InputDevice device) =>
            device != null && device.added &&
            !(device.name ?? "").StartsWith(VirtualPrefix, StringComparison.Ordinal) &&
            (device is Gamepad || device is Touchscreen || device is Keyboard || device is Mouse);

        private static void RefreshDevices()
        {
            observedDevices.Clear();
            devices.Clear();
            if(InputSystem.devices.Count == 0) return;
            var counts = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach(var device in InputSystem.devices)
            {
                if(!IsEligible(device)) continue;
                if(observedDevices.Count >= PhysicalInput.MaxDevices) break;
                observedDevices.Add(device);
                string kind = device.GetType().Name;
                counts.TryGetValue(kind, out int count);
                count++;
                counts[kind] = count;
                devices.Add(kind + "#" + count);
            }
        }

        private static void Tick()
        {
            if(!busy)
            {
                if(tickHooked)
                {
                    EditorApplication.update -= Tick;
                    tickHooked = false;
                }
                if(inputHooked)
                {
                    InputSystem.onAfterUpdate -= SampleTick;
                    inputHooked = false;
                }
                return;
            }
            try
            {
                if(!EditorApplication.isPlaying || EditorApplication.isPaused)
                {
                    Finish("CANCELLED", "Play mode interrupted; physical input observation stopped.", "interrupted");
                    return;
                }
                if(!Focused())
                {
                    Finish("CANCELLED", "Game view focus lost; background capture is disabled.", "focus-lost");
                    return;
                }
                if(Time.realtimeSinceStartupAsDouble - startedAt >= durationSeconds)
                    Finish("OK", "Physical input observation completed.", "completed");
            }
            catch(Exception e)
            {
                Finish("ERROR", "Physical input observation failed: " + e.GetType().Name, "error");
            }
        }

        private static void SampleTick()
        {
            if(!busy || InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            try
            {
                if(!EditorApplication.isPlaying || EditorApplication.isPaused)
                {
                    Finish("CANCELLED", "Play mode interrupted; physical input observation stopped.", "interrupted");
                    return;
                }
                if(!Focused())
                {
                    Finish("CANCELLED", "Game view focus lost; background capture is disabled.", "focus-lost");
                    return;
                }
                double now = Time.realtimeSinceStartupAsDouble;
                double elapsed = Math.Max(0, now - startedAt);
                if(double.IsNegativeInfinity(lastSampleAt) || now - lastSampleAt >= SampleInterval - .0001)
                {
                    lastSampleAt = now;
                    CaptureSample(elapsed);
                }
                if(elapsed >= durationSeconds)
                    Finish("OK", "Physical input observation completed.", "completed");
            }
            catch(Exception e)
            {
                Finish("ERROR", "Physical input observation failed: " + e.GetType().Name, "error");
            }
        }

        private static string Fmt(float value) => value.ToString("F2", CultureInfo.InvariantCulture);

        private static string DeviceState(InputDevice device)
        {
            if(device is Gamepad gamepad) return GamepadStateText(gamepad);
            if(device is Touchscreen touchscreen) return TouchscreenStateText(touchscreen);
            if(device is Keyboard keyboard) return KeyboardStateText(keyboard);
            if(device is Mouse mouse) return MouseStateText(mouse);
            return null;
        }

        private static string GamepadStateText(Gamepad g)
        {
            var pressed = new List<string>(8);
            void Add(ButtonControl control, string name)
            {
                if(control != null && control.isPressed) pressed.Add(name);
            }
            Add(g.buttonSouth, "South");
            Add(g.buttonEast, "East");
            Add(g.buttonWest, "West");
            Add(g.buttonNorth, "North");
            Add(g.leftShoulder, "LShoulder");
            Add(g.rightShoulder, "RShoulder");
            Add(g.leftStickButton, "LStick");
            Add(g.rightStickButton, "RStick");
            Add(g.startButton, "Start");
            Add(g.selectButton, "Select");
            if(g.dpad != null)
            {
                Add(g.dpad.up, "DpadUp");
                Add(g.dpad.down, "DpadDown");
                Add(g.dpad.left, "DpadLeft");
                Add(g.dpad.right, "DpadRight");
            }
            Vector2 left = g.leftStick.ReadValue();
            Vector2 right = g.rightStick.ReadValue();
            return "gamepad(pressed=" + (pressed.Count == 0 ? "none" : string.Join("+", pressed)) +
                ";ls=" + Fmt(left.x) + "," + Fmt(left.y) +
                ";rs=" + Fmt(right.x) + "," + Fmt(right.y) +
                ";lt=" + Fmt(g.leftTrigger.ReadValue()) +
                ";rt=" + Fmt(g.rightTrigger.ReadValue()) + ")";
        }

        private static string TouchscreenStateText(Touchscreen touchscreen)
        {
            var active = new List<string>(4);
            if(touchscreen.touches.Count > 0)
            {
                for(int i = 0; i < touchscreen.touches.Count && active.Count < 4; i++)
                {
                    var touch = touchscreen.touches[i];
                    if(touch == null) continue;
                    TouchPhase phase = touch.phase.ReadValue();
                    if(phase == TouchPhase.None) continue;
                    Vector2 position = touch.position.ReadValue();
                    active.Add(touch.touchId.ReadValue().ToString(CultureInfo.InvariantCulture) + "@" + phase + "," +
                        Fmt(position.x) + "," + Fmt(position.y));
                }
            }
            return "touchscreen(active=" + (active.Count == 0 ? "none" : string.Join("+", active)) + ")";
        }

        private static string KeyboardStateText(Keyboard keyboard)
        {
            var pressed = new List<string>(8);
            var keys = keyboard.allKeys;
            for(int i = 0; i < keys.Count && pressed.Count < 8; i++)
                if(keys[i] != null && keys[i].isPressed) pressed.Add(keys[i].keyCode.ToString());
            return "keyboard(pressed=" + (pressed.Count == 0 ? "none" : string.Join("+", pressed)) + ")";
        }

        private static string MouseStateText(Mouse mouse)
        {
            var pressed = new List<string>(3);
            if(mouse.leftButton != null && mouse.leftButton.isPressed) pressed.Add("Left");
            if(mouse.rightButton != null && mouse.rightButton.isPressed) pressed.Add("Right");
            if(mouse.middleButton != null && mouse.middleButton.isPressed) pressed.Add("Middle");
            Vector2 delta = mouse.delta.ReadValue();
            Vector2 scroll = mouse.scroll.ReadValue();
            return "mouse(pressed=" + (pressed.Count == 0 ? "none" : string.Join("+", pressed)) +
                ";delta=" + Fmt(delta.x) + "," + Fmt(delta.y) +
                ";scroll=" + Fmt(scroll.x) + "," + Fmt(scroll.y) + ")";
        }

        private static void CaptureSample(double elapsed)
        {
            if(samples.Count >= PhysicalInput.MaxSamples) return;
            RefreshDevices();
            var line = new StringBuilder();
            line.Append(elapsed.ToString("F2", CultureInfo.InvariantCulture)).Append('s');
            foreach(var device in observedDevices)
            {
                string state = DeviceState(device);
                if(string.IsNullOrEmpty(state)) continue;
                if(line.Length + state.Length + 2 > 220) break;
                line.Append('|').Append(state);
            }
            string text = line.ToString();
            if(text.Length > 220) text = text.Substring(0, 220);
            samples.Add(text);
        }

        private static string[] BuildItems(PhysicalInputReport r)
        {
            var items = new List<string> {
                "physical.schema=" + r.schema,
                "physical.status=" + r.status + ";stopReason=" + r.stopReason +
                    ";samples=" + r.sampleCount + "/" + r.maxSamples + ";devices=" + r.deviceCount + "/" + r.maxDevices,
                "physical.policy=approved=true;focusedOnly=true;backgroundCapture=false;activeOnlyWhileFocused=true;virtualDevicesExcluded=true;hardwareIdentityVerified=false;progressMutation=false",
                "physical.devices=" + (r.devices != null && r.devices.Length > 0 ? string.Join(",", r.devices) : "none"),
                "physical.durationSeconds=" + r.requestedDurationSeconds.ToString("F2", CultureInfo.InvariantCulture) +
                    ";observedSeconds=" + r.observedDurationSeconds.ToString("F2", CultureInfo.InvariantCulture)
            };
            return items.ToArray();
        }

        private static CleanupReport BuildCleanup(bool independent)
        {
            var items = new List<CleanupItem>();
            items.Add(new CleanupItem {
                name = "observationSession", restored = !busy && !tickHooked && !inputHooked,
                status = !busy && !tickHooked && !inputHooked ? "restored" : "failed",
                detail = "Explicit observation session stopped and Editor update/Input System sampling hooks removed."
            });
            items.Add(new CleanupItem {
                name = "backgroundCapture", restored = true, status = "restored",
                detail = "No background capture was enabled; observation runs only while approved and focused."
            });
            items.Add(new CleanupItem {
                name = "virtualDevices", restored = true, status = "restored",
                detail = "Observation created or owned zero Input System devices."
            });
            items.Add(new CleanupItem {
                name = "independentRestoration", restored = independent, status = independent ? "restored" : "failed",
                detail = "active=" + (busy ? "true" : "false") + ";updateHandlerHooked=" + (tickHooked ? "true" : "false") +
                    ";inputSamplerHooked=" + (inputHooked ? "true" : "false") +
                    ";backgroundCapture=false;ownedDevices=0"
            });
            return new CleanupReport {
                overall = items.All(i => i.restored) ? "full" : items.Any(i => i.restored) ? "partial" : "failed",
                items = items.ToArray()
            };
        }

        private static void Finish(string status, string detail, string stopReason)
        {
            if(!busy && activeReport == null) return;
            busy = false;
            if(tickHooked)
            {
                EditorApplication.update -= Tick;
                tickHooked = false;
            }
            if(inputHooked)
            {
                InputSystem.onAfterUpdate -= SampleTick;
                inputHooked = false;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            var report = activeReport ?? new PhysicalInputReport {version = LocalBridge.Version, approved = true};
            report.version = LocalBridge.Version;
            report.status = status;
            report.detail = detail;
            report.stopReason = stopReason;
            report.endedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            report.observedDurationSeconds = (float)Math.Max(0, now - startedAt);
            report.samples = samples.Take(PhysicalInput.MaxSamples).ToArray();
            report.sampleCount = report.samples.Length;
            report.devices = devices.Take(PhysicalInput.MaxDevices).ToArray();
            report.deviceCount = report.devices.Length;
            report.maxSamples = PhysicalInput.MaxSamples;
            report.maxDevices = PhysicalInput.MaxDevices;
            report.requestedDurationSeconds = durationSeconds;
            report.limitations = new[] {
                "Observation reads live Input System device controls only during an explicitly approved, focused Play Mode session; it stops immediately on focus loss, pause, Play Mode exit, cancellation or the requested duration and never runs as a background capture.",
                "Only Input System devices are observed, excluding Tutor-owned virtual devices named TutorStudyVirtual*; synthetic test devices can appear as Input System devices and hardware model or physical provenance is not verified.",
                "No screenshot, image, clipboard, text input buffer, network, telemetry or project/progress/scene write occurs; pressed control names and bounded axis/touch values are sampled at most every 0.2 seconds up to 64 samples and 8 devices.",
                "Observed device state is candidate evidence of delivered input, not proof gameplay consumed it, not a gameplay pass by itself and not mastery or independent knowledge."
            };
            report.items = BuildItems(report);
            bool independent = !busy && !tickHooked && !inputHooked && report != null;
            cleanupReport = BuildCleanup(independent);
            lastReport = report;
            activeReport = null;
            durationSeconds = 0f;
            ResetTransient();
            PhysicalInput.NotifyFinished(status, detail, Array.Empty<RuntimeChecks.Check>());
        }

        private static void ResetTransient()
        {
            samples.Clear();
            devices.Clear();
            observedDevices.Clear();
            startedAt = 0;
            lastSampleAt = double.NegativeInfinity;
        }

        public static void Cancel()
        {
            if(busy) Finish("CANCELLED", "Cancelled", "cancelled");
        }
    }
}
#endif
