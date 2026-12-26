using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace TutorStudy
{
    [Serializable] public class CleanupItem
    {
        public string name, status, detail;
        public bool restored;
    }
    [Serializable] public class CleanupReport
    {
        public string overall = "unknown";
        public CleanupItem[] items = Array.Empty<CleanupItem>();
    }

    [Serializable] public class TouchPoint
    {
        public int id;
        public float x, y;
    }

    [Serializable] public class InputPhase
    {
        public string[] keys;
        public float duration, dx, dy, scroll;
        public string[] buttons;
        public string label;
        public RuntimeChecks.Step[] assertions, until;
        public string[] gamepadButtons;
        public float leftStickX, leftStickY, rightStickX, rightStickY, leftTrigger, rightTrigger;
        public TouchPoint[] touches;
    }

    // Main-assembly facade so the portable read/action bridge stays usable
    // when the optional Input System assembly is not installed.
    public static class VirtualInput
    {
        public const int MaxGamepadButtons = 14, MaxTouchPoints = 10;
        public static readonly string[] GamepadButtonNames = {
            "dpadup", "dpaddown", "dpadleft", "dpadright", "north", "east", "south", "west",
            "leftstick", "rightstick", "leftshoulder", "rightshoulder", "start", "select"
        };
        private static Func<GameObject, InputPhase[], bool, RuntimeMeasurements.Config[], bool> starter;
        private static Func<bool> busy;
        private static Func<string> status;
        private static Func<RuntimeChecks.Check[]> evidence;
        private static Func<string, bool> keyValidator;
        private static Func<CleanupReport> cleanup;
        private static Func<RuntimeMeasurements.Result[]> measurements;
        private static Action cancel;
        public static event Action<string, string, RuntimeChecks.Check[]> Finished;
        private static bool SequenceBusy => busy != null && busy();
        public static bool Available => starter != null;
        public static bool GamepadSupported => Available;
        public static bool TouchSupported => Available;
        public static bool Busy => SequenceBusy || PhysicalInput.Busy;
        public static string Status
        {
            get
            {
                if(SequenceBusy || status == null) return status != null ? status() : "Unsupported";
                if(PhysicalInput.Busy) return PhysicalInput.Status;
                return status();
            }
        }
        public static RuntimeChecks.Check[] Evidence =>
            evidence != null ? evidence() : Array.Empty<RuntimeChecks.Check>();
        public static CleanupReport Cleanup => cleanup != null ? cleanup() : null;
        public static RuntimeMeasurements.Result[] Measurements =>
            measurements != null ? measurements() : Array.Empty<RuntimeMeasurements.Result>();

        public static void Register(Func<GameObject, InputPhase[], bool, bool> onStart, Func<bool> isBusy,
            Func<string> getStatus, Func<RuntimeChecks.Check[]> getEvidence, Action onCancel,
            Func<string, bool> validateKey = null) =>
            Register((target, phases, approved, configs) => onStart(target, phases, approved),
                isBusy, getStatus, getEvidence, onCancel, validateKey, null, null);

        public static void Register(Func<GameObject, InputPhase[], bool, RuntimeMeasurements.Config[], bool> onStart,
            Func<bool> isBusy, Func<string> getStatus, Func<RuntimeChecks.Check[]> getEvidence, Action onCancel,
            Func<string, bool> validateKey = null, Func<CleanupReport> getCleanup = null,
            Func<RuntimeMeasurements.Result[]> getMeasurements = null)
        {
            starter = onStart;
            busy = isBusy;
            status = getStatus;
            evidence = getEvidence;
            cancel = onCancel;
            keyValidator = validateKey;
            cleanup = getCleanup;
            measurements = getMeasurements;
        }

        public static void Validate(InputPhase[] phases) => Validate(phases, null);

        public static void Validate(InputPhase[] phases, RuntimeMeasurements.Config[] configs)
        {
            if(phases == null || phases.Length < 1 || phases.Length > 64)
                throw new ArgumentException("Expected 1-64 input phases");
            double total = 0;
            foreach(var p in phases)
            {
                if(p == null || float.IsNaN(p.duration) || float.IsInfinity(p.duration) ||
                   p.duration < .05f || p.duration > 5f)
                    throw new ArgumentException("Input phase duration must be 0.05-5 seconds");
                if(!string.IsNullOrEmpty(p.label) && p.label.Length > 80)
                    throw new ArgumentException("Input phase label must be at most 80 characters");
                total += p.duration;
                if(float.IsNaN(p.dx) || float.IsInfinity(p.dx) ||
                   float.IsNaN(p.dy) || float.IsInfinity(p.dy) ||
                   Math.Abs(p.dx) > 10000 || Math.Abs(p.dy) > 10000)
                    throw new ArgumentException("Invalid mouse delta");
                if(float.IsNaN(p.scroll) || float.IsInfinity(p.scroll) || Math.Abs(p.scroll) > 10000)
                    throw new ArgumentException("Invalid mouse scroll");
                if(p.buttons != null)
                {
                    if(p.buttons.Length > 3)
                        throw new ArgumentException("Too many mouse buttons in an input phase");
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach(var raw in p.buttons)
                    {
                        if(string.IsNullOrWhiteSpace(raw))
                            throw new ArgumentException("Invalid mouse button");
                        string button = raw.Trim().ToLowerInvariant();
                        if(button != "left" && button != "right" && button != "middle")
                            throw new ArgumentException("Unknown mouse button " + raw.Trim());
                        if(!seen.Add(button))
                            throw new ArgumentException("Duplicate mouse button " + button);
                    }
                }
                if(p.keys != null)
                {
                    if(p.keys.Length > 64) throw new ArgumentException("Too many keys in an input phase");
                    foreach(var key in p.keys)
                    {
                        if(string.IsNullOrWhiteSpace(key))
                            throw new ArgumentException("Invalid input key");
                        if(keyValidator != null && !keyValidator(key.Trim()))
                            throw new ArgumentException("Unknown input key " + key.Trim());
                    }
                }
                ValidateGamepad(p);
                ValidateTouches(p);
                if(p.assertions != null && p.assertions.Length > 0) RuntimeChecks.Validate(p.assertions);
                if(p.until != null && p.until.Length > 0) RuntimeChecks.Validate(p.until);
            }
            if(total > 25) throw new ArgumentException("Input sequence exceeds 25 seconds");
            if(configs != null && configs.Length > 0) RuntimeMeasurements.Validate(configs);
        }

        private static void ValidateGamepad(InputPhase p)
        {
            if(p.gamepadButtons != null)
            {
                if(p.gamepadButtons.Length > MaxGamepadButtons)
                    throw new ArgumentException("Too many gamepad buttons in an input phase");
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach(var raw in p.gamepadButtons)
                {
                    if(string.IsNullOrWhiteSpace(raw))
                        throw new ArgumentException("Invalid gamepad button");
                    string button = raw.Trim().ToLowerInvariant();
                    if(Array.IndexOf(GamepadButtonNames, button) < 0)
                        throw new ArgumentException("Unknown gamepad button " + raw.Trim());
                    if(!seen.Add(button))
                        throw new ArgumentException("Duplicate gamepad button " + button);
                }
            }
            ValidateFiniteRange(p.leftStickX, -1f, 1f, "gamepad left stick x");
            ValidateFiniteRange(p.leftStickY, -1f, 1f, "gamepad left stick y");
            ValidateFiniteRange(p.rightStickX, -1f, 1f, "gamepad right stick x");
            ValidateFiniteRange(p.rightStickY, -1f, 1f, "gamepad right stick y");
            ValidateFiniteRange(p.leftTrigger, 0f, 1f, "gamepad left trigger");
            ValidateFiniteRange(p.rightTrigger, 0f, 1f, "gamepad right trigger");
        }

        private static void ValidateTouches(InputPhase p)
        {
            if(p.touches == null) return;
            if(p.touches.Length > MaxTouchPoints)
                throw new ArgumentException("Too many touch points in an input phase");
            var seen = new HashSet<int>();
            foreach(var touch in p.touches)
            {
                if(touch == null) throw new ArgumentException("Invalid touch point");
                if(touch.id < 1 || touch.id > 64)
                    throw new ArgumentException("Touch id must be 1-64");
                if(!seen.Add(touch.id))
                    throw new ArgumentException("Duplicate touch id " + touch.id);
                ValidateFiniteRange(touch.x, 0f, 1f, "touch x");
                ValidateFiniteRange(touch.y, 0f, 1f, "touch y");
            }
        }

        private static void ValidateFiniteRange(float value, float minimum, float maximum, string name)
        {
            if(float.IsNaN(value) || float.IsInfinity(value) || value < minimum || value > maximum)
                throw new ArgumentException("Invalid " + name + ": expected " + minimum.ToString(CultureInfo.InvariantCulture) +
                    " to " + maximum.ToString(CultureInfo.InvariantCulture));
        }

        private static bool IsGamepadUsed(InputPhase p) =>
            p != null && ((p.gamepadButtons != null && p.gamepadButtons.Length > 0) ||
                Math.Abs(p.leftStickX) > 0.0001f || Math.Abs(p.leftStickY) > 0.0001f ||
                Math.Abs(p.rightStickX) > 0.0001f || Math.Abs(p.rightStickY) > 0.0001f ||
                p.leftTrigger > 0.0001f || p.rightTrigger > 0.0001f);

        private static bool IsMouseUsed(InputPhase p) =>
            p != null && (Math.Abs(p.dx) > 0.0001f || Math.Abs(p.dy) > 0.0001f || Math.Abs(p.scroll) > 0.0001f ||
                (p.buttons != null && p.buttons.Length > 0));

        public static bool UsesGamepad(InputPhase[] phases)
        {
            if(phases == null) return false;
            foreach(var p in phases) if(IsGamepadUsed(p)) return true;
            return false;
        }

        public static bool UsesTouch(InputPhase[] phases)
        {
            if(phases == null) return false;
            foreach(var p in phases)
                if(p != null && p.touches != null && p.touches.Length > 0) return true;
            return false;
        }

        public static bool UsesKeyboardMouse(InputPhase[] phases)
        {
            if(phases == null) return false;
            foreach(var p in phases)
            {
                if(p == null) continue;
                if((p.keys != null && p.keys.Length > 0) || IsMouseUsed(p)) return true;
            }
            return false;
        }

        public static string DescribePhase(InputPhase p)
        {
            if(p == null) return "";
            var parts = new List<string>();
            if(p.keys != null && p.keys.Length > 0) parts.Add("keys=" + string.Join("+", p.keys));
            if(IsMouseUsed(p))
            {
                string buttons = p.buttons != null && p.buttons.Length > 0 ? string.Join("+", p.buttons) : "none";
                parts.Add("mouse=dx:" + p.dx.ToString("F2", CultureInfo.InvariantCulture) +
                    ",dy:" + p.dy.ToString("F2", CultureInfo.InvariantCulture) +
                    ",scroll:" + p.scroll.ToString("F2", CultureInfo.InvariantCulture) + ",buttons:" + buttons);
            }
            if(IsGamepadUsed(p))
            {
                string buttons = p.gamepadButtons != null && p.gamepadButtons.Length > 0
                    ? string.Join("+", p.gamepadButtons) : "none";
                parts.Add("gamepad=buttons:" + buttons +
                    ",ls:" + p.leftStickX.ToString("F2", CultureInfo.InvariantCulture) + "," +
                    p.leftStickY.ToString("F2", CultureInfo.InvariantCulture) +
                    ",rs:" + p.rightStickX.ToString("F2", CultureInfo.InvariantCulture) + "," +
                    p.rightStickY.ToString("F2", CultureInfo.InvariantCulture) +
                    ",lt:" + p.leftTrigger.ToString("F2", CultureInfo.InvariantCulture) +
                    ",rt:" + p.rightTrigger.ToString("F2", CultureInfo.InvariantCulture));
            }
            if(p.touches != null)
            {
                if(p.touches.Length == 0) parts.Add("touches=release");
                else
                {
                    var points = new List<string>();
                    foreach(var t in p.touches)
                        if(t != null) points.Add(t.id + "@" + t.x.ToString("F2", CultureInfo.InvariantCulture) + "," +
                            t.y.ToString("F2", CultureInfo.InvariantCulture));
                    parts.Add("touches=" + string.Join(";", points));
                }
            }
            string result = string.Join("|", parts);
            return result.Length > 240 ? result.Substring(0, 240) : result;
        }

        public static void Start(GameObject target, InputPhase[] phases, bool approved,
            RuntimeMeasurements.Config[] configs = null)
        {
            if(!Available)
                throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
            if(!approved)
                throw new InvalidOperationException("Explicit approval required for virtual input.");
            Validate(phases, configs);
            if(!starter(target, phases, approved, configs))
                throw new InvalidOperationException("Virtual input did not start.");
        }
        public static void Cancel()
        {
            if(cancel != null) cancel();
        }
        public static void NotifyFinished(string result, string detail, RuntimeChecks.Check[] checks) =>
            Finished?.Invoke(result, detail, checks ?? Array.Empty<RuntimeChecks.Check>());
    }

    public static class InputSequence
    {
        public static bool Supported => VirtualInput.Available;
        public static bool GamepadSupported => VirtualInput.GamepadSupported;
        public static bool TouchSupported => VirtualInput.TouchSupported;
        public static bool Busy => VirtualInput.Busy;
        public static string Status => VirtualInput.Status;
        public static CleanupReport Cleanup => VirtualInput.Cleanup;
        public static RuntimeMeasurements.Result[] Measurements => VirtualInput.Measurements;
        public static void Start(GameObject target, InputPhase[] phases, bool approved,
            RuntimeMeasurements.Config[] configs = null) =>
            VirtualInput.Start(target, phases, approved, configs);
        public static void Cancel() => VirtualInput.Cancel();
    }

    [Serializable] public class PhysicalInputReport
    {
        public string schema = PhysicalInput.Schema, version, status, detail, stopReason, startedUtc, endedUtc;
        public bool supported = true, approved, focusedOnly = true, backgroundCapture = false,
            activeOnlyWhileFocused = true, hardwareIdentityVerified = false, virtualDevicesExcluded = true,
            bounded = true, progressMutation = false;
        public float requestedDurationSeconds, observedDurationSeconds;
        public int sampleCount, maxSamples = PhysicalInput.MaxSamples, deviceCount, maxDevices = PhysicalInput.MaxDevices;
        public string[] devices, samples, limitations, items;
    }

    // Portable facade for explicitly authorized, focused, bounded observation of
    // live Input System devices. No Input System dependency lives in this assembly.
    public static class PhysicalInput
    {
        public const string Schema = "tutor-physical-input-1";
        public const float MinDurationSeconds = .1f, MaxDurationSeconds = 10f;
        public const int MaxSamples = 64, MaxDevices = 8;
        private static Func<GameObject, float, bool, bool> starter;
        private static Func<bool> busy;
        private static Func<string> status;
        private static Func<PhysicalInputReport> lastReport;
        private static Func<CleanupReport> cleanup;
        private static Action cancel;
        public static event Action<string, string, RuntimeChecks.Check[]> Finished;
        public static bool Available => starter != null;
        public static bool Busy => busy != null && busy();
        public static string Status => status != null ? status() : "Unsupported: optional Input System support is unavailable.";
        public static PhysicalInputReport LastReport => lastReport != null ? lastReport() : null;
        public static CleanupReport Cleanup => cleanup != null ? cleanup() : null;

        public static void Register(Func<GameObject, float, bool, bool> onStart, Func<bool> isBusy,
            Func<string> getStatus, Func<PhysicalInputReport> getLastReport, Action onCancel,
            Func<CleanupReport> getCleanup)
        {
            starter = onStart;
            busy = isBusy;
            status = getStatus;
            lastReport = getLastReport;
            cancel = onCancel;
            cleanup = getCleanup;
        }

        public static void Validate(float durationSeconds)
        {
            if(float.IsNaN(durationSeconds) || float.IsInfinity(durationSeconds) ||
               durationSeconds < MinDurationSeconds || durationSeconds > MaxDurationSeconds)
                throw new ArgumentException("Physical observation duration must be 0.1-10 seconds");
        }

        public static void Start(GameObject target, float durationSeconds, bool approved)
        {
            if(!Available)
                throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
            if(!approved)
                throw new InvalidOperationException("Explicit approval required for physical input observation.");
            Validate(durationSeconds);
            if(!starter(target, durationSeconds, approved))
                throw new InvalidOperationException("Physical input observation did not start.");
        }

        public static void Cancel()
        {
            if(cancel != null) cancel();
        }
        public static void NotifyFinished(string result, string detail, RuntimeChecks.Check[] checks) =>
            Finished?.Invoke(result, detail, checks ?? Array.Empty<RuntimeChecks.Check>());
    }
}
