using System;
using UnityEngine;

namespace TutorStudy
{
    [Serializable] public class InputPhase
    {
        public string[] keys;
        public float duration, dx, dy;
        public RuntimeChecks.Step[] assertions, until;
    }

    // Main-assembly facade so the portable read/action bridge stays usable
    // when the optional Input System assembly is not installed.
    public static class VirtualInput
    {
        private static Func<GameObject, InputPhase[], bool, bool> starter;
        private static Func<bool> busy;
        private static Func<string> status;
        private static Func<RuntimeChecks.Check[]> evidence;
        private static Func<string, bool> keyValidator;
        private static Action cancel;
        public static event Action<string, string, RuntimeChecks.Check[]> Finished;
        public static bool Available => starter != null;
        public static bool Busy => busy != null && busy();
        public static string Status => status != null ? status() : "Unsupported";
        public static RuntimeChecks.Check[] Evidence =>
            evidence != null ? evidence() : Array.Empty<RuntimeChecks.Check>();

        public static void Register(Func<GameObject, InputPhase[], bool, bool> onStart, Func<bool> isBusy,
            Func<string> getStatus, Func<RuntimeChecks.Check[]> getEvidence, Action onCancel,
            Func<string, bool> validateKey = null)
        {
            starter = onStart;
            busy = isBusy;
            status = getStatus;
            evidence = getEvidence;
            cancel = onCancel;
            keyValidator = validateKey;
        }

        public static void Validate(InputPhase[] phases)
        {
            if(phases == null || phases.Length < 1 || phases.Length > 64)
                throw new ArgumentException("Expected 1-64 input phases");
            double total = 0;
            foreach(var p in phases)
            {
                if(p == null || float.IsNaN(p.duration) || float.IsInfinity(p.duration) ||
                   p.duration < .05f || p.duration > 5f)
                    throw new ArgumentException("Input phase duration must be 0.05-5 seconds");
                total += p.duration;
                if(float.IsNaN(p.dx) || float.IsInfinity(p.dx) ||
                   float.IsNaN(p.dy) || float.IsInfinity(p.dy) ||
                   Math.Abs(p.dx) > 10000 || Math.Abs(p.dy) > 10000)
                    throw new ArgumentException("Invalid mouse delta");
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
        }

        public static void Start(GameObject target, InputPhase[] phases, bool approved)
        {
            if(!Available)
                throw new InvalidOperationException("Unsupported: optional Input System support is unavailable.");
            if(!approved)
                throw new InvalidOperationException("Explicit approval required for virtual input.");
            Validate(phases);
            if(!starter(target, phases, approved))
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
        public static void Start(GameObject target, InputPhase[] phases, bool approved) =>
            VirtualInput.Start(target, phases, approved);
        public static void Cancel() => VirtualInput.Cancel();
    }
}
