using System;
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

    [Serializable] public class InputPhase
    {
        public string[] keys;
        public float duration, dx, dy, scroll;
        public string[] buttons;
        public string label;
        public RuntimeChecks.Step[] assertions, until;
    }

    // Main-assembly facade so the portable read/action bridge stays usable
    // when the optional Input System assembly is not installed.
    public static class VirtualInput
    {
        private static Func<GameObject, InputPhase[], bool, RuntimeMeasurements.Config[], bool> starter;
        private static Func<bool> busy;
        private static Func<string> status;
        private static Func<RuntimeChecks.Check[]> evidence;
        private static Func<string, bool> keyValidator;
        private static Func<CleanupReport> cleanup;
        private static Func<RuntimeMeasurements.Result[]> measurements;
        private static Action cancel;
        public static event Action<string, string, RuntimeChecks.Check[]> Finished;
        public static bool Available => starter != null;
        public static bool Busy => busy != null && busy();
        public static string Status => status != null ? status() : "Unsupported";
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
                    var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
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
                if(p.assertions != null && p.assertions.Length > 0) RuntimeChecks.Validate(p.assertions);
                if(p.until != null && p.until.Length > 0) RuntimeChecks.Validate(p.until);
            }
            if(total > 25) throw new ArgumentException("Input sequence exceeds 25 seconds");
            if(configs != null && configs.Length > 0) RuntimeMeasurements.Validate(configs);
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
        public static bool Busy => VirtualInput.Busy;
        public static string Status => VirtualInput.Status;
        public static CleanupReport Cleanup => VirtualInput.Cleanup;
        public static RuntimeMeasurements.Result[] Measurements => VirtualInput.Measurements;
        public static void Start(GameObject target, InputPhase[] phases, bool approved,
            RuntimeMeasurements.Config[] configs = null) =>
            VirtualInput.Start(target, phases, approved, configs);
        public static void Cancel() => VirtualInput.Cancel();
    }
}
